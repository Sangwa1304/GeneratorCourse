using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Jarvis.Host.Services;

/// <summary>
/// Persistent local conversation and execution memory stored in SQLite.
/// </summary>
public sealed class JarvisMemoryStore : IAsyncDisposable
{
    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public JarvisMemoryStore(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        _databasePath = Path.GetFullPath(databasePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        var directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS ConversationEntries (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Role TEXT NOT NULL,
                    Content TEXT NOT NULL,
                    CreatedAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
                );

                CREATE INDEX IF NOT EXISTS IX_ConversationEntries_IdDesc
                    ON ConversationEntries(Id DESC);

                CREATE TABLE IF NOT EXISTS Experiences (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Kind TEXT NOT NULL,
                    Summary TEXT NOT NULL,
                    Details TEXT NOT NULL DEFAULT '',
                    Succeeded INTEGER NOT NULL,
                    CreatedAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
                );

                CREATE INDEX IF NOT EXISTS IX_Experiences_IdDesc
                    ON Experiences(Id DESC);

                CREATE TABLE IF NOT EXISTS Capabilities (
                    Name TEXT PRIMARY KEY COLLATE NOCASE,
                    Description TEXT NOT NULL DEFAULT '',
                    Status TEXT NOT NULL,
                    UpdatedAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
                );
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveConversationAsync(string role, string content, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO ConversationEntries(Role, Content) VALUES ($role, $content);
                DELETE FROM ConversationEntries
                WHERE Id NOT IN (SELECT Id FROM ConversationEntries ORDER BY Id DESC LIMIT 500);
                """;
            command.Parameters.AddWithValue("$role", role.Trim());
            command.Parameters.AddWithValue("$content", Limit(content ?? string.Empty, 8000));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveExperienceAsync(
        string kind,
        string summary,
        string details,
        bool succeeded,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO Experiences(Kind, Summary, Details, Succeeded)
                VALUES ($kind, $summary, $details, $succeeded);
                DELETE FROM Experiences
                WHERE Id NOT IN (SELECT Id FROM Experiences ORDER BY Id DESC LIMIT 1000);
                """;
            command.Parameters.AddWithValue("$kind", kind.Trim());
            command.Parameters.AddWithValue("$summary", Limit(summary ?? string.Empty, 1000));
            command.Parameters.AddWithValue("$details", Limit(details ?? string.Empty, 4000));
            command.Parameters.AddWithValue("$succeeded", succeeded ? 1 : 0);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertCapabilityAsync(
        string name,
        string description,
        string status,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO Capabilities(Name, Description, Status)
                VALUES ($name, $description, $status)
                ON CONFLICT(Name) DO UPDATE SET
                    Description = excluded.Description,
                    Status = excluded.Status,
                    UpdatedAtUtc = strftime('%Y-%m-%dT%H:%M:%fZ','now');
                """;
            command.Parameters.AddWithValue("$name", name.Trim());
            command.Parameters.AddWithValue("$description", Limit(description ?? string.Empty, 1000));
            command.Parameters.AddWithValue("$status", status.Trim());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> BuildCompactContextAsync(
        string? query = null,
        int maxCharacters = 6000,
        int recentMessages = 12,
        int recentExperiences = 4,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            var builder = new StringBuilder();
            var recentIds = new HashSet<long>();
            var safeMessageLimit = Math.Clamp(recentMessages, 0, 20);
            var safeExperienceLimit = Math.Clamp(recentExperiences, 0, 10);

            if (safeMessageLimit > 0)
            {
                await using var messages = connection.CreateCommand();
                messages.CommandText = """
                    SELECT Id, Role, Content, CreatedAtUtc FROM ConversationEntries
                    ORDER BY Id DESC LIMIT $limit;
                    """;
                messages.Parameters.AddWithValue("$limit", safeMessageLimit);

                await using var reader = await messages.ExecuteReaderAsync(cancellationToken);
                var entries = new List<(long Id, string Role, string Content, string CreatedAtUtc)>();
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetInt64(0);
                    recentIds.Add(id);
                    entries.Add((id, reader.GetString(1), Limit(reader.GetString(2), 1000), reader.GetString(3)));
                }

                entries.Reverse();
                var turns = new List<string>();

                for (var i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry.Role.Equals("user", StringComparison.OrdinalIgnoreCase))
                    {
                        var time = DateTimeOffset.TryParse(
                            entry.CreatedAtUtc,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal,
                            out var timestamp)
                            ? timestamp.ToLocalTime().ToString("HH'h':mm", CultureInfo.InvariantCulture)
                            : entry.CreatedAtUtc;

                        string? response = null;
                        if (i + 1 < entries.Count && entries[i + 1].Role.Equals("assistant", StringComparison.OrdinalIgnoreCase))
                        {
                            response = entries[++i].Content;
                        }

                        turns.Add(
                            $"{time}\nuser prompt: {QuoteForMemory(entry.Content)}" +
                            (response is null ? string.Empty : $"\nmodel response: {QuoteForMemory(response)}"));
                    }
                    else
                    {
                        turns.Add($"{entry.Role}: {QuoteForMemory(entry.Content)}");
                    }
                }

                if (turns.Count > 0)
                {
                    builder.AppendLine("Historique récent de la conversation :")
                        .AppendLine(string.Join("\n\n", turns));
                }
            }

            if (safeExperienceLimit > 0)
            {
                await using var experiences = connection.CreateCommand();
                experiences.CommandText = """
                    SELECT Kind, Summary, Succeeded FROM Experiences
                    ORDER BY Id DESC LIMIT $limit;
                    """;
                experiences.Parameters.AddWithValue("$limit", safeExperienceLimit);

                await using var reader = await experiences.ExecuteReaderAsync(cancellationToken);
                var rows = new List<string>();
                while (await reader.ReadAsync(cancellationToken))
                {
                    var status = reader.GetInt32(2) == 1 ? "réussi" : "échoué";
                    rows.Add($"- {reader.GetString(0)} ({status}) : {Limit(reader.GetString(1), 250)}");
                }

                if (rows.Count > 0)
                {
                    builder.AppendLine("Historique opérationnel :")
                        .AppendLine(string.Join("\n", rows));
                }
            }

            var terms = ExtractSearchTerms(query);
            if (terms.Length > 0)
            {
                var predicates = string.Join(" OR ", terms.Select((_, index) => $"Content LIKE $term{index} ESCAPE '\\'"));
                await using var relevant = connection.CreateCommand();
                relevant.CommandText = $"""
                    SELECT Id, Role, Content FROM ConversationEntries
                    WHERE ({predicates})
                    ORDER BY Id DESC LIMIT 6;
                    """;
                for (var i = 0; i < terms.Length; i++)
                {
                    relevant.Parameters.AddWithValue($"$term{i}", $"%{EscapeLike(terms[i])}%");
                }

                await using var reader = await relevant.ExecuteReaderAsync(cancellationToken);
                var matches = new List<string>();
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetInt64(0);
                    if (recentIds.Contains(id))
                        continue;

                    matches.Add($"- {reader.GetString(1)}: {QuoteForMemory(Limit(reader.GetString(2), 250))}");
                    if (matches.Count >= 2)
                        break;
                }

                if (matches.Count > 0)
                {
                    builder.AppendLine("Éléments d'historique pertinents :")
                        .AppendLine(string.Join("\n", matches));
                }
            }

            await using (var capabilities = connection.CreateCommand())
            {
                capabilities.CommandText = """
                    SELECT Name, Status FROM Capabilities
                    WHERE Status = 'Active' ORDER BY Name LIMIT 12;
                    """;
                await using var reader = await capabilities.ExecuteReaderAsync(cancellationToken);
                var names = new List<string>();
                while (await reader.ReadAsync(cancellationToken))
                    names.Add($"{reader.GetString(0)} [{reader.GetString(1)}]");

                if (names.Count > 0)
                {
                    builder.AppendLine("Capacités installées :")
                        .AppendLine(string.Join(", ", names));
                }
            }

            var context = builder.ToString().Trim();
            if (context.Length <= maxCharacters)
                return context;

            var safeMax = Math.Max(0, maxCharacters);
            return safeMax <= 1 ? context[..safeMax] : context[..(safeMax - 1)] + "…";
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        _gate.Dispose();
        await Task.CompletedTask;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private static string[] ExtractSearchTerms(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        return query
            .Split([' ', '\t', '\r', '\n', '.', ',', '?', '!', ':', ';', '"', '\'', '(', ')', '[', ']'],
                StringSplitOptions.RemoveEmptyEntries)
            .Where(term => term.Length >= 4 && term.All(char.IsLetterOrDigit))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .Select(term => term.Length > 32 ? term[..32] : term)
            .ToArray();
    }

    private static string EscapeLike(string value) =>
        value
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");

    private static string QuoteForMemory(string value) =>
        "\"" + value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n") + "\"";

    private static string Limit(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";
}
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace GeneratorCourse.Engine.Services;

/// <summary>
/// Persistent local generation history stored in SQLite.
/// </summary>
public sealed class CourseMemoryStore : IAsyncDisposable
{
    private const int MaxStoredEntries = 500;
    private const int MaxStoredContentLength = 8000;
    private const int MaxRecentEntryLength = 1000;

    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public CourseMemoryStore(string databasePath)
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
            ThrowIfDisposed();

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
            ThrowIfDisposed();

            await using var connection = await OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO ConversationEntries(Role, Content) VALUES ($role, $content);
                DELETE FROM ConversationEntries
                WHERE Id <= COALESCE(
                    (SELECT Id FROM ConversationEntries ORDER BY Id DESC LIMIT 1 OFFSET $keepMinusOne),
                    0
                );
                """;
            command.Parameters.AddWithValue("$role", role.Trim());
            command.Parameters.AddWithValue("$content", Limit(content ?? string.Empty, MaxStoredContentLength));
            command.Parameters.AddWithValue("$keepMinusOne", MaxStoredEntries - 1);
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
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();

            await using var connection = await OpenAsync(cancellationToken);
            var builder = new StringBuilder();
            var recentIds = new HashSet<long>();
            var safeMessageLimit = Math.Clamp(recentMessages, 0, 20);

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
                    entries.Add((id, reader.GetString(1), Limit(reader.GetString(2), MaxRecentEntryLength), reader.GetString(3)));
                }

                entries.Reverse();
                var turns = new List<string>(entries.Count);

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

            var terms = ExtractSearchTerms(query);
            if (terms.Length > 0)
            {
                var predicates = string.Join(" OR ", terms.Select((_, index) => $"Content LIKE $term{index} ESCAPE '\\'"));
                await using var relevant = connection.CreateCommand();
                relevant.CommandText = $"""
                    SELECT Id, Role, Content FROM ConversationEntries
                    WHERE ({predicates})
                    ORDER BY Id DESC LIMIT 8;
                    """;
                for (var i = 0; i < terms.Length; i++)
                {
                    relevant.Parameters.AddWithValue($"$term{i}", $"%{EscapeLike(terms[i])}%");
                }

                await using var reader = await relevant.ExecuteReaderAsync(cancellationToken);
                var matches = new List<string>(2);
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

            var context = builder.ToString().Trim();
            var safeMax = Math.Max(0, maxCharacters);
            if (context.Length <= safeMax)
                return context;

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

        await _gate.WaitAsync();
        try
        {
            if (_disposed)
                return;

            _disposed = true;
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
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
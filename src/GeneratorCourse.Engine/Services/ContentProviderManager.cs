using Microsoft.Extensions.Configuration;

namespace GeneratorCourse.Engine.Services;

/// <summary>
/// Routes content generation requests to the configured provider.
/// </summary>
public sealed class ContentProviderManager : IContentProvider, IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<IContentProvider> _providers;
    private List<IContentProvider> _ownedProviders;
    private bool _disposed;

    public string Name => _providers.Count switch
    {
        0 => "Aucun fournisseur configuré",
        1 => _providers[0].Name,
        _ => "LLM failover"
    };

    public ContentProviderManager(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
        var built = BuildConfiguredProviders();
        _providers = built;
        _ownedProviders = [.. built];
    }

    /// <summary>Selects one provider for this process lifetime using a session-only API key.</summary>
    public async Task SetSessionApiKeyAsync(string providerName, string apiKey, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("La clé API ne peut pas être vide.", nameof(apiKey));

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            var provider = CreateProvider(providerName, apiKey);
            var previousOwned = _ownedProviders;
            _ownedProviders = [provider];
            _providers = [provider];
            await DisposeProvidersAsync(previousOwned);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SetSessionApiKey(string providerName, string apiKey) =>
        SetSessionApiKeyAsync(providerName, apiKey).GetAwaiter().GetResult();

    /// <summary>Reloads provider settings and restores the configured provider list.</summary>
    public async Task<string> ReloadConfiguredProvidersAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();
            if (_config is IConfigurationRoot configurationRoot)
                configurationRoot.Reload();

            var built = BuildConfiguredProviders();
            var previousOwned = _ownedProviders;
            _ownedProviders = [.. built];
            _providers = built;
            await DisposeProvidersAsync(previousOwned);
            return Name;
        }
        finally
        {
            _gate.Release();
        }
    }

    public string ReloadConfiguredProviders() =>
        ReloadConfiguredProvidersAsync().GetAwaiter().GetResult();

    /// <summary>Preloads long-lived browser providers before the interactive command loop.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        foreach (var provider in _providers.OfType<ToolBazContentProvider>())
        {
            try
            {
                Console.WriteLine("[ToolBaz] Démarrage d'Edge et chargement de ToolBaz...");
                await provider.InitializeAsync(cancellationToken);
                Console.WriteLine("[ToolBaz] Edge est prêt. Le navigateur sera réutilisé pour les prochaines commandes.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"[ToolBaz] Préchargement impossible : {exception.Message}. Une nouvelle tentative sera faite à la première demande.");
            }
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
            await DisposeProvidersAsync(_ownedProviders);
            _ownedProviders.Clear();
            _providers = [];
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private IReadOnlyList<IContentProvider> BuildConfiguredProviders()
    {
        var geminiKey = _config["Llm:Gemini:ApiKey"]
            ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var openAiKey = _config["Llm:OpenAI:ApiKey"]
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var freeAiKey = _config["Llm:FreeAI:ApiKey"]
            ?? Environment.GetEnvironmentVariable("FREE_AI_KEY");
        var toolBazEnabled = !bool.TryParse(_config["Llm:ToolBaz:Enabled"], out var toolBazIsEnabled)
            || toolBazIsEnabled;

        var gemini = string.IsNullOrWhiteSpace(geminiKey)
            ? null
            : CreateProvider("Gemini", geminiKey);

        var openAiEnabled = bool.TryParse(_config["Llm:OpenAI:Enabled"], out var enabled) && enabled;
        var openAi = !openAiEnabled || string.IsNullOrWhiteSpace(openAiKey)
            ? null
            : CreateProvider("OpenAI", openAiKey);

        var freeAi = string.IsNullOrWhiteSpace(freeAiKey)
            ? null
            : CreateProvider("Free.ai", freeAiKey);

        var toolBaz = toolBazEnabled
            ? CreateProvider("ToolBaz", string.Empty)
            : null;

        var primary = (_config["Llm:PrimaryProvider"] ?? "ToolBaz").Trim();
        var providers = new Dictionary<string, IContentProvider?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Gemini"] = gemini,
            ["OpenAI"] = openAi,
            ["Free.ai"] = freeAi,
            ["FreeAI"] = freeAi,
            ["ToolBaz"] = toolBaz
        };

        var ordered = providers.TryGetValue(primary, out var selected)
            ? new IContentProvider?[] { selected, gemini, openAi, freeAi, toolBaz }
            : new IContentProvider?[] { gemini, openAi, freeAi, toolBaz };

        return ordered
            .Where(provider => provider is not null)
            .Cast<IContentProvider>()
            .Distinct()
            .ToArray();
    }

    private IContentProvider CreateProvider(string providerName, string apiKey)
    {
        if (providerName.Equals("Gemini", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleContentProvider(
                "Google Gemini",
                _config["Llm:Gemini:BaseUrl"] ?? "https://generativelanguage.googleapis.com/v1beta/openai",
                _config["Llm:Gemini:Model"] ?? "gemini-3.8-flash",
                apiKey,
                _http);
        }

        if (providerName.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleContentProvider(
                "OpenAI",
                _config["Llm:OpenAI:BaseUrl"] ?? "https://api.openai.com/v1",
                _config["Llm:OpenAI:Model"] ?? "gpt-4.1-mini",
                apiKey,
                _http);
        }

        if (providerName.Equals("Free.ai", StringComparison.OrdinalIgnoreCase)
            || providerName.Equals("FreeAI", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleContentProvider(
                "Free.ai",
                _config["Llm:FreeAI:BaseUrl"] ?? "https://api.free.ai",
                _config["Llm:FreeAI:Model"] ?? "qwen7b",
                apiKey,
                _http,
                _config["Llm:FreeAI:ChatPath"] ?? "/v1/chat/");
        }

        if (providerName.Equals("ToolBaz", StringComparison.OrdinalIgnoreCase))
        {
            var timeout = int.TryParse(_config["Llm:ToolBaz:GenerationTimeoutSeconds"], out var configuredTimeout)
                ? Math.Clamp(configuredTimeout, 10, 600)
                : 120;
            var headless = bool.TryParse(_config["Llm:ToolBaz:Headless"], out var configuredHeadless)
                && configuredHeadless;

            return new ToolBazContentProvider(
                _config["Llm:ToolBaz:Url"] ?? "https://toolbaz.com/writer/ai-writing-assistant",
                headless,
                timeout);
        }

        throw new ArgumentException(
            "Fournisseur inconnu. Choisis Gemini, OpenAI, Free.ai ou ToolBaz.", nameof(providerName));
    }

    public async Task<ContentGenerationResult> GenerateAsync(
        string command,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        var snapshot = _providers;
        if (snapshot.Count == 0)
            throw new InvalidOperationException(
                "Aucun fournisseur IA n'est configuré. Configure une clé API ou active ToolBaz.");

        var failures = new List<string>(snapshot.Count);

        foreach (var provider in snapshot)
        {
            try
            {
                return await provider.GenerateAsync(command, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ContentProviderException ex)
            {
                failures.Add($"{ex.Provider}: {ex.Message}");
                Console.WriteLine($"[LLM] {ex.Provider} indisponible. Essai du fournisseur suivant...");
            }
        }

        throw new InvalidOperationException(
            "Tous les fournisseurs IA configurés ont échoué : " + string.Join(" | ", failures));
    }

    private static async Task DisposeProvidersAsync(IEnumerable<IContentProvider> providers)
    {
        foreach (var provider in providers.OfType<IAsyncDisposable>())
        {
            try
            {
                await provider.DisposeAsync();
            }
            catch
            {
                // Best-effort cleanup when replacing providers.
            }
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
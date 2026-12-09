using System.Diagnostics;
using Microsoft.Extensions.Configuration;

namespace Jarvis.Host.Services;

/// <summary>
/// Routes requests to the configured cloud provider. The console key command can
/// replace this with one session-only provider whose API key is never persisted.
/// </summary>
public sealed class LlmProviderManager : ILlmProvider, IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private IReadOnlyList<ILlmProvider> _providers;
    private readonly HashSet<ILlmProvider> _ownedProviders = [];

    public string Name => _providers.Count switch
    {
        0 => "Aucun fournisseur configuré",
        1 => _providers[0].Name,
        _ => "LLM failover"
    };

    public LlmProviderManager(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
        _providers = BuildConfiguredProviders();
        foreach (var provider in _providers)
            _ownedProviders.Add(provider);
    }

    /// <summary>
    /// Selects exactly one cloud provider for this process lifetime.
    /// The supplied API key is held only by the in-memory provider instance.
    /// </summary>
    public void SetSessionApiKey(string providerName, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("La clé API ne peut pas être vide.", nameof(apiKey));

        var provider = CreateProvider(providerName, apiKey);
        _ownedProviders.Add(provider);
        _providers = [provider];
    }

    /// <summary>
    /// Reloads configuration sources (including manually edited JSON files)
    /// and restores the configured providers, replacing any session-only key.
    /// </summary>
    public string ReloadConfiguredProviders()
    {
        if (_config is IConfigurationRoot configurationRoot)
            configurationRoot.Reload();

        _providers = BuildConfiguredProviders();
        foreach (var provider in _providers)
            _ownedProviders.Add(provider);
        return Name;
    }

    /// <summary>Preloads long-lived browser providers before the interactive command loop.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        foreach (var provider in _providers.OfType<ToolBazLlmProvider>())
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
        foreach (var provider in _ownedProviders.OfType<IAsyncDisposable>())
            await provider.DisposeAsync();

        _ownedProviders.Clear();
    }

    private IReadOnlyList<ILlmProvider> BuildConfiguredProviders()
    {
        var geminiKey = _config["Llm:Gemini:ApiKey"]
            ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var openAiKey = _config["Llm:OpenAI:ApiKey"]
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var freeAiKey = _config["Llm:FreeAI:ApiKey"]
            ?? Environment.GetEnvironmentVariable("FREE_AI_API_KEY");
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
        var providers = new Dictionary<string, ILlmProvider?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Gemini"] = gemini,
            ["OpenAI"] = openAi,
            ["Free.ai"] = freeAi,
            ["FreeAI"] = freeAi,
            ["ToolBaz"] = toolBaz
        };
        var ordered = providers.TryGetValue(primary, out var selected)
            ? new ILlmProvider?[] { selected, gemini, openAi, freeAi, toolBaz }
            : new ILlmProvider?[] { gemini, openAi, freeAi, toolBaz };

        return ordered.Where(provider => provider is not null)
            .Cast<ILlmProvider>().Distinct().ToArray();
    }

    private ILlmProvider CreateProvider(string providerName, string apiKey)
    {
        if (providerName.Equals("Gemini", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleLlmProvider(
                "Google Gemini",
                _config["Llm:Gemini:BaseUrl"] ?? "https://generativelanguage.googleapis.com/v1beta/openai",
                _config["Llm:Gemini:Model"] ?? "gemini-3.8-flash",
                apiKey,
                _http);
        }

        if (providerName.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleLlmProvider(
                "OpenAI",
                _config["Llm:OpenAI:BaseUrl"] ?? "https://api.openai.com/v1",
                _config["Llm:OpenAI:Model"] ?? "gpt-4.1-mini",
                apiKey,
                _http);
        }

        if (providerName.Equals("Free.ai", StringComparison.OrdinalIgnoreCase)
            || providerName.Equals("FreeAI", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleLlmProvider(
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
            var headless = false;/*!bool.TryParse(_config["Llm:ToolBaz:Headless"], out var configuredHeadless)
                || configuredHeadless;*/

            return new ToolBazLlmProvider(
                _config["Llm:ToolBaz:Url"] ?? "https://toolbaz.com/writer/ai-writing-assistant",
                headless,
                timeout);
        }

        throw new ArgumentException(
            "Fournisseur inconnu. Choisis Gemini, OpenAI, Free.ai ou ToolBaz.", nameof(providerName));
    }

    public async Task<LlmPlanResult> CreatePlanAsync(
        string command,
        IReadOnlyCollection<string> installedCapabilities,
        CancellationToken cancellationToken)
    {
        if (_providers.Count == 0)
            throw new InvalidOperationException(
                "Aucun fournisseur IA externe n'est configuré. Utilise key ou configure une clé API.");

        var failures = new List<string>();

        foreach (var provider in _providers)
        {
            try
            { // Point d'arrêt : fournisseur sélectionné avant l'appel.
                return await provider.CreatePlanAsync(command, installedCapabilities, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (LlmProviderException ex)
            {
                failures.Add($"{ex.Provider}: {ex.Message}");
                Console.WriteLine($"[LLM] {ex.Provider} indisponible. Essai du fournisseur suivant...");
            }
        }

        throw new InvalidOperationException(
            "Tous les fournisseurs IA configurés ont échoué : " + string.Join(" | ", failures));
    }

    public async Task<string> RepairAsync(string prompt, CancellationToken cancellationToken)
    {
        if (_providers.Count == 0)
            throw new InvalidOperationException("Aucun fournisseur IA externe n'est configuré.");

        var failures = new List<string>();
        foreach (var provider in _providers)
        {
            try
            {
                return await provider.RepairAsync(prompt, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (LlmProviderException ex)
            {
                failures.Add($"{ex.Provider}: {ex.Message}");
            }
        }

        throw new InvalidOperationException(
            "Tous les fournisseurs IA configurés ont échoué pour la correction : " + string.Join(" | ", failures));
    }
}

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Jarvis.Host.Models;

namespace Jarvis.Host.Services;

/// <summary>
/// Client for providers exposing the OpenAI Chat Completions-compatible API.
/// </summary>
public sealed class OpenAiCompatibleLlmProvider(
    string name,
    string baseUrl,
    string model,
    string apiKey,
    HttpClient http,
    string chatPath = "/chat/completions") : ILlmProvider
{
    public string Name { get; } = name;

    public async Task<string> RepairAsync(string prompt, CancellationToken cancellationToken)
    {
        var payload = new
        {
            model,
            temperature = 0.1,
            max_tokens = 16384,
            messages = new object[]
            {
                new { role = "system", content = "Retourne uniquement les fichiers C# corrigés dans le format demandé." },
                new { role = "user", content = prompt }
            }
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri($"{baseUrl.TrimEnd('/')}/{chatPath.TrimStart('/')}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new LlmProviderException(Name, $"{Name} a refusé la correction (HTTP {(int)response.StatusCode}).", (int)response.StatusCode);

            using var document = JsonDocument.Parse(body);
            var content = document.RootElement.GetProperty("choices")[0]
                .GetProperty("message").GetProperty("content").GetString();
            return string.IsNullOrWhiteSpace(content)
                ? throw new InvalidOperationException("Le fournisseur a retourné une correction vide.")
                : content;
        }
        catch (LlmProviderException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new LlmProviderException(Name, $"Correction via {Name} impossible : {ex.Message}", null, ex);
        }
    }

    public async Task<LlmPlanResult> CreatePlanAsync(
        string command,
        IReadOnlyCollection<string> installedCapabilities,
        CancellationToken cancellationToken)
    {
        var installed = installedCapabilities.Count == 0
            ? "(aucune)"
            : string.Join(", ", installedCapabilities);

        var systemPrompt = $$"""
        Tu es le planificateur de Jarvis. Retourne toujours un seul document structuré par marqueurs @0 :
        @0 JARVIS RESPONSE
        @0.1 Intention
        @0.2 User Message
        Intention autorisée : conversation, clarification, execute_action ou create_capability.
        Pour conversation et clarification, ne produis aucune autre section après @0.2.
        Pour execute_action, ajoute @0.3 Parameters et @0.4 Capacity.
        Pour create_capability, ajoute @0.4 Capacity, @0.5 Contents avec des sous-sections @0.5.0 NomFichier.cs,
        contenant chacune un bloc C# complet, puis @0.6 Description, @0.7 Parameters, @0.8 Dependencies,
        @0.9 Permissions, @0.10 Conditions, @0.11 Steps, @0.12 Error Handling et @0.13 Expected Result.
        Au moins un fichier source doit implémenter Jarvis.Contracts.ICapability.
        Les caractères # éventuels sont décoratifs et ne doivent jamais servir à délimiter les sections.
        N'utilise jamais de JSON comme enveloppe de réponse.
        Le code proposé est non fiable. La validation C# et la confirmation humaine restent obligatoires.
        Les capacités installées sont : {{installed}}
        Réponds en français, directement à l'utilisateur. Ne parle jamais de lui à la troisième personne.
        """;

        var payload = new
        {
            model,
            temperature = 0.2,
            max_tokens = 8192,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = command }
            }
        };

        var endpoint = new Uri(
            $"{baseUrl.TrimEnd('/')}/{chatPath.TrimStart('/')}");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
// Point d'arrêt : endpoint, modèle et payload prêts, avant HTTP.

        string body;
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (Debugger.IsAttached)
                Debugger.Break(); // Point d'arrêt : statut HTTP et corps reçus.
            if (!response.IsSuccessStatusCode)
            {
                var detail = $"HTTP {(int)response.StatusCode}: {Limit(body)}";
                throw new LlmProviderException(Name,
                    $"{Name} a refusé la requête ({detail}).", (int)response.StatusCode);
            }
        }
        catch (LlmProviderException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new LlmProviderException(Name,
                $"Connexion à {Name} impossible : {ex.Message}", null, ex);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var content = root.GetProperty("choices")[0]
                .GetProperty("message").GetProperty("content").GetString();

            if (string.IsNullOrWhiteSpace(content))
                throw new InvalidOperationException("Le fournisseur a retourné un contenu vide.");

            var plan = JarvisResponseParser.Parse(content);

            if (Debugger.IsAttached)
                Debugger.Break(); // Point d'arrêt : réponse Jarvis analysée avant retour.

            LlmTokenUsage? usage = null;
            if (root.TryGetProperty("usage", out var usageElement))
            {
                var prompt = ReadInt(usageElement, "prompt_tokens");
                var completion = ReadInt(usageElement, "completion_tokens");
                var total = ReadInt(usageElement, "total_tokens");
                usage = new LlmTokenUsage(prompt, completion, total);
            }

            return new LlmPlanResult(plan, Name, model, usage);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new LlmProviderException(Name,
                $"Réponse {Name} non exploitable : {ex.Message}", null, ex);
        }
    }

    private static int ReadInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt32(out var result)
            ? result
            : 0;

    private static string Limit(string value) =>
        value.Length <= 1200 ? value : value[..1200] + "...";
}

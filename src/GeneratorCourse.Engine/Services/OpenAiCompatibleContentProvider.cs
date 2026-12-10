using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GeneratorCourse.Engine.Models;

namespace GeneratorCourse.Engine.Services;

/// <summary>
/// Client for providers exposing the OpenAI Chat Completions-compatible API.
/// </summary>
public sealed class OpenAiCompatibleContentProvider(
    string name,
    string baseUrl,
    string model,
    string apiKey,
    HttpClient http,
    string chatPath = "/chat/completions") : IContentProvider
{
    private const string SystemPrompt = """
        Tu es le moteur de génération de cours GeneratorCourse.
        Le message utilisateur contient le contrat complet de la tâche en cours.
        Respecte exclusivement ce contrat et retourne exactement un document Markdown brut.
        Les marqueurs @0 sont des délimiteurs structurels obligatoires : conserve leur syntaxe,
        leur ordre et les libellés prescrits. Ne produis aucun texte avant l'en-tête ni après
        la dernière section. Le statut doit être l'une des valeurs explicitement autorisées
        par le contrat et ne doit jamais être remplacé par une phrase libre.
        N'utilise aucune enveloppe JSON. N'applique aucune ancienne règle d'intention d'assistant.
        Réponds en français.
        """;

    public string Name { get; } = name;

    public async Task<ContentGenerationResult> GenerateAsync(
        string command,
        CancellationToken cancellationToken)
    {
        var payload = new
        {
            model,
            temperature = 0.2,
            max_tokens = 8192,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = command }
            }
        };

        var endpoint = new Uri($"{baseUrl.TrimEnd('/')}/{chatPath.TrimStart('/')}");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        string body;
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = $"HTTP {(int)response.StatusCode}: {Limit(body)}";
                throw new ContentProviderException(Name,
                    $"{Name} a refusé la requête ({detail}).", (int)response.StatusCode);
            }
        }
        catch (ContentProviderException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ContentProviderException(Name,
                $"Connexion à {Name} impossible : {ex.Message}", null, ex);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var choices = root.GetProperty("choices");
            if (choices.GetArrayLength() == 0)
                throw new InvalidOperationException("Le champ 'choices' est vide.");

            var content = choices[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            if (string.IsNullOrWhiteSpace(content))
                throw new InvalidOperationException("Le fournisseur a retourné un contenu vide.");

            var parsed = CourseResponseParser.Parse(content);

            TokenUsage? usage = null;
            if (root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object)
            {
                var prompt = ReadInt(usageElement, "prompt_tokens");
                var completion = ReadInt(usageElement, "completion_tokens");
                var total = ReadInt(usageElement, "total_tokens");
                usage = new TokenUsage(prompt, completion, total);
            }

            return new ContentGenerationResult(parsed, Name, model, usage);
        }
        catch (ContentProviderException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new ContentProviderException(Name,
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
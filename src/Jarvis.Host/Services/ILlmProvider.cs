using Jarvis.Host.Models;

namespace Jarvis.Host.Services;

public interface ILlmProvider
{
    string Name { get; }
    Task<LlmPlanResult> CreatePlanAsync(
        string command,
        IReadOnlyCollection<string> installedCapabilities,
        CancellationToken cancellationToken);

    Task<string> RepairAsync(string prompt, CancellationToken cancellationToken);
}

public sealed record LlmTokenUsage(int PromptTokens, int CompletionTokens, int TotalTokens);

public sealed record LlmPlanResult(
    EvolutionPlan Plan,
    string Provider,
    string Model,
    LlmTokenUsage? Usage);

public sealed class LlmProviderException(
    string provider,
    string message,
    int? statusCode = null,
    Exception? innerException = null) : Exception(message, innerException)
{
    public string Provider { get; } = provider;
    public int? StatusCode { get; } = statusCode;
}

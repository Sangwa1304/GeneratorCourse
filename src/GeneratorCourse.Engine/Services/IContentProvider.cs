using GeneratorCourse.Engine.Models;

namespace GeneratorCourse.Engine.Services;

public interface IContentProvider
{
    string Name { get; }
    Task<ContentGenerationResult> GenerateAsync(
        string command,
        CancellationToken cancellationToken);

}

public sealed record TokenUsage(int PromptTokens, int CompletionTokens, int TotalTokens);

public sealed record ContentGenerationResult(
    CourseGenerationResponse Response,
    string Provider,
    string Model,
    TokenUsage? Usage);

public sealed class ContentProviderException(
    string provider,
    string message,
    int? statusCode = null,
    Exception? innerException = null) : Exception(message, innerException)
{
    public string Provider { get; } = provider;
    public int? StatusCode { get; } = statusCode;
}

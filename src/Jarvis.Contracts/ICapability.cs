using System.Text.Json;

namespace Jarvis.Contracts;

public interface ICapability
{
    string Name { get; }
    string Description { get; }

    // Default implementation preserves compatibility with existing capabilities.
    Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    Task<JsonElement> ExecuteAsync(JsonElement input, CancellationToken cancellationToken);
}

using System.Text.Json;

namespace Jarvis.Contracts;

public enum CapabilityKind
{
    DotNetExtension,
    PythonWorker
}

public enum CapabilityLifecycleState
{
    Candidate,
    Compiled,
    Tested,
    Staged,
    Active,
    Disabled,
    Deprecated,
    Removed
}

public sealed record CapabilityResourceLimits
{
    public int TimeoutSeconds { get; init; } = 30;
    public long MaxMemoryMegabytes { get; init; } = 256;
}

public sealed record CapabilityCompatibility
{
    public string MinimumHostVersion { get; init; } = "1.0.0";
    public string ProtocolVersion { get; init; } = "1.0";
}

public sealed record CapabilityTestDefinition
{
    public required string Id { get; init; }
    public string Description { get; init; } = "";
    public bool Required { get; init; } = true;
}

public sealed record CapabilityManifest
{
    public int ManifestVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required string Version { get; init; }
    public CapabilityKind Kind { get; init; } = CapabilityKind.DotNetExtension;
    public required string EntryPoint { get; init; }
    public required string Description { get; init; }
    public string ProtocolVersion { get; init; } = "1.0";
    public JsonElement? InputSchema { get; init; }
    public JsonElement? OutputSchema { get; init; }
    public IReadOnlyCollection<string> Dependencies { get; init; } = [];
    public IReadOnlyCollection<string> Permissions { get; init; } = [];
    public CapabilityResourceLimits ResourceLimits { get; init; } = new();
    public CapabilityCompatibility Compatibility { get; init; } = new();
    public IReadOnlyCollection<CapabilityTestDefinition> Tests { get; init; } = [];
    public CapabilityLifecycleState LifecycleState { get; init; } = CapabilityLifecycleState.Candidate;
    public string ArtifactHash { get; init; } = "";
}

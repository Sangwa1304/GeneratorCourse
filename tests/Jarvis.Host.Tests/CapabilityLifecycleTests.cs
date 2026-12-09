using System.Security.Cryptography;
using System.Text.Json;
using Jarvis.Contracts;
using Jarvis.Host.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Jarvis.Host.Tests;

public sealed class CapabilityLifecycleTests
{
    [Theory]
    [InlineData(CapabilityLifecycleState.Candidate, false)]
    [InlineData(CapabilityLifecycleState.Compiled, false)]
    [InlineData(CapabilityLifecycleState.Disabled, false)]
    [InlineData(CapabilityLifecycleState.Deprecated, false)]
    [InlineData(CapabilityLifecycleState.Removed, false)]
    public void NonLaunchableStatesAreRejected(CapabilityLifecycleState state, bool allowCompiled)
    {
        var (assemblyPath, directory) = CreateFixture(state);
        try
        {
            var validator = new CapabilityManifestValidator();
            Assert.Throws<InvalidOperationException>(() =>
                validator.ReadAndValidate(assemblyPath, "SampleCapability", allowCompiled));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(CapabilityLifecycleState.Tested)]
    [InlineData(CapabilityLifecycleState.Staged)]
    [InlineData(CapabilityLifecycleState.Active)]
    public void LaunchableStatesAreAccepted(CapabilityLifecycleState state)
    {
        var (assemblyPath, directory) = CreateFixture(state);
        try
        {
            var manifest = new CapabilityManifestValidator()
                .ReadAndValidate(assemblyPath, "SampleCapability");
            Assert.Equal(state, manifest.LifecycleState);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CompiledStateIsAcceptedOnlyForLaunchTest()
    {
        var (assemblyPath, directory) = CreateFixture(CapabilityLifecycleState.Compiled);
        try
        {
            var validator = new CapabilityManifestValidator();
            Assert.Throws<InvalidOperationException>(() =>
                validator.ReadAndValidate(assemblyPath, "SampleCapability"));
            Assert.Equal(
                CapabilityLifecycleState.Compiled,
                validator.ReadAndValidate(assemblyPath, "SampleCapability", allowCompiled: true).LifecycleState);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ArtifactTamperingIsRejected()
    {
        var (assemblyPath, directory) = CreateFixture(CapabilityLifecycleState.Tested);
        try
        {
            File.AppendAllText(assemblyPath, "tampered");
            Assert.Throws<InvalidOperationException>(() =>
                new CapabilityManifestValidator().ReadAndValidate(assemblyPath, "SampleCapability"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task FailedInitializationDoesNotCacheTheCapability()
    {
        var assemblyPath = typeof(FailingCapability).Assembly.Location;
        var manifestPath = Path.Combine(Path.GetDirectoryName(assemblyPath)!, "capability.manifest.json");
        var originalManifest = File.Exists(manifestPath) ? File.ReadAllText(manifestPath) : null;
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(assemblyPath)));
        var manifest = CreateManifest(
            "FailingCapability",
            Path.GetFileName(assemblyPath),
            hash,
            CapabilityLifecycleState.Compiled);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest));

        FailingCapability.ConstructorCount = 0;
        try
        {
            var runtime = new CapabilityRuntime();
            var result = await runtime.TestLaunchAsync(assemblyPath, "FailingCapability");

            Assert.False(result.Success);
            Assert.Equal(1, FailingCapability.ConstructorCount);

            // Rendre le manifeste lançable permet de détecter si l'instance en échec a été mise en cache.
            await File.WriteAllTextAsync(
                manifestPath,
                JsonSerializer.Serialize(manifest with { LifecycleState = CapabilityLifecycleState.Tested }));

            _ = runtime.Load(assemblyPath, "FailingCapability");
            Assert.Equal(2, FailingCapability.ConstructorCount);
        }
        finally
        {
            if (originalManifest is null)
                File.Delete(manifestPath);
            else
                await File.WriteAllTextAsync(manifestPath, originalManifest);
        }
    }

    [Fact]
    public void InstalledCapabilityDiscoveryDoesNotRequireManifest()
    {
        var root = Path.Combine(Path.GetTempPath(), "JarvisCapabilityTests", Guid.NewGuid().ToString("N"));
        var artifactDirectory = Path.Combine(root, "LegacyCapability", "bin", "Release", "net10.0-windows");
        Directory.CreateDirectory(artifactDirectory);
        File.WriteAllBytes(Path.Combine(artifactDirectory, "LegacyCapability.dll"), new byte[] { 1, 3, 5 });

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Paths:Capabilities"] = root
                })
                .Build();
            var builder = new CapabilityBuilder(configuration);

            Assert.Contains("LegacyCapability", builder.GetInstalledCapabilities());
            Assert.True(builder.Exists("LegacyCapability"));
            Assert.False(File.Exists(builder.GetManifestPath("LegacyCapability")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MissingManifestCanBeReconstructedFromInstalledArtifact()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JarvisCapabilityTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var assemblyPath = Path.Combine(directory, "LegacyCapability.dll");
        File.WriteAllBytes(assemblyPath, new byte[] { 7, 8, 9, 10 });

        try
        {
            var validator = new CapabilityManifestValidator();
            Assert.True(validator.EnsureManifestExists(assemblyPath, "LegacyCapability"));
            Assert.False(validator.EnsureManifestExists(assemblyPath, "LegacyCapability"));

            var manifest = validator.ReadAndValidate(
                assemblyPath,
                "LegacyCapability",
                allowCompiled: true);

            Assert.Equal(CapabilityLifecycleState.Compiled, manifest.LifecycleState);
            Assert.Equal("LegacyCapability.dll", manifest.EntryPoint);
            Assert.Equal(64, manifest.ArtifactHash.Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ExistingInvalidManifestIsNotSilentlyReplaced()
    {
        var (assemblyPath, directory) = CreateFixture(CapabilityLifecycleState.Tested);
        var manifestPath = Path.Combine(directory, "capability.manifest.json");
        const string invalidManifest = "{ not valid json";
        File.WriteAllText(manifestPath, invalidManifest);

        try
        {
            var validator = new CapabilityManifestValidator();
            Assert.False(validator.EnsureManifestExists(assemblyPath, "SampleCapability"));
            Assert.Equal(invalidManifest, File.ReadAllText(manifestPath));
            Assert.Throws<InvalidOperationException>(() =>
                validator.ReadAndValidate(assemblyPath, "SampleCapability"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static (string AssemblyPath, string Directory) CreateFixture(CapabilityLifecycleState state)
    {
        var directory = Path.Combine(Path.GetTempPath(), "JarvisCapabilityTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var assemblyPath = Path.Combine(directory, "SampleCapability.dll");
        var bytes = new byte[] { 1, 2, 3, 4, 5 };
        File.WriteAllBytes(assemblyPath, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var manifest = CreateManifest("SampleCapability", Path.GetFileName(assemblyPath), hash, state);
        File.WriteAllText(
            Path.Combine(directory, "capability.manifest.json"),
            JsonSerializer.Serialize(manifest));
        return (assemblyPath, directory);
    }

    private static CapabilityManifest CreateManifest(
        string id,
        string entryPoint,
        string hash,
        CapabilityLifecycleState state) =>
        new()
        {
            Id = id,
            Version = "1.0.0",
            EntryPoint = entryPoint,
            Description = "Test capability",
            LifecycleState = state,
            ArtifactHash = hash
        };
}

public sealed class FailingCapability : ICapability
{
    public static int ConstructorCount;

    public FailingCapability() => Interlocked.Increment(ref ConstructorCount);

    public string Name => "FailingCapability";
    public string Description => "Capability used to test initialization failure.";

    public Task InitializeAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Expected initialization failure.");

    public Task<JsonElement> ExecuteAsync(JsonElement input, CancellationToken cancellationToken) =>
        Task.FromResult(input);
}

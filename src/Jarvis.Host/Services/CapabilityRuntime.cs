using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Jarvis.Contracts;

namespace Jarvis.Host.Services;

public sealed record CapabilityLaunchTestResult(bool Success, string Message, string? CapabilityName = null);

public sealed class CapabilityRuntime
{
    private readonly Dictionary<string, ICapability> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _loadedLock = new();
    private readonly CapabilityManifestValidator _manifestValidator = new();

    public ICapability Load(string assemblyPath, string expectedName)
    {
        _manifestValidator.ReadAndValidate(assemblyPath, expectedName);
        lock (_loadedLock)
        {
            if (_loaded.TryGetValue(expectedName, out var existing))
                return existing;

            var instance = CreateInstance(assemblyPath, expectedName);
            _loaded.Add(expectedName, instance);
            return instance;
        }
    }

    public async Task<CapabilityLaunchTestResult> TestLaunchAsync(
        string assemblyPath,
        string expectedName,
        CancellationToken ct = default)
    {
        try
        {
            // Ne pas mettre l'instance en cache avant la réussite complète du test.
            _manifestValidator.ReadAndValidate(assemblyPath, expectedName, allowCompiled: true);
            var capability = CreateInstance(assemblyPath, expectedName);

            if (string.IsNullOrWhiteSpace(capability.Name))
                throw new InvalidOperationException("La capacité ne déclare pas de nom.");
            if (string.IsNullOrWhiteSpace(capability.Description))
                throw new InvalidOperationException("La capacité ne déclare pas de description.");

            await capability.InitializeAsync(ct);
            _manifestValidator.MarkTested(assemblyPath, expectedName, capability.Description);

            lock (_loadedLock)
                _loaded[expectedName] = capability;

            return new CapabilityLaunchTestResult(
                true,
                "Chargement et initialisation réussis. La capacité est prête à être utilisée.",
                capability.Name);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CapabilityLaunchTestResult(false, ex.Message, expectedName);
        }
    }

    public Task<JsonElement> ExecuteAsync(ICapability capability, JsonElement input, CancellationToken ct) =>
        capability.ExecuteAsync(input, ct);

    private static ICapability CreateInstance(string assemblyPath, string expectedName)
    {
        var fullPath = Path.GetFullPath(assemblyPath);
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
        var implementations = assembly.GetTypes()
            .Where(type => !type.IsAbstract && !type.IsInterface && typeof(ICapability).IsAssignableFrom(type))
            .ToArray();

        if (implementations.Length != 1)
            throw new InvalidOperationException(
                $"L’assembly doit contenir exactement une implémentation ICapability (trouvé : {implementations.Length}).");

        var instance = (ICapability?)Activator.CreateInstance(implementations[0])
            ?? throw new InvalidOperationException($"Impossible d'instancier {implementations[0].FullName}.");

        if (!string.Equals(instance.Name, expectedName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Le nom déclaré par la capacité ne correspond pas au manifeste.");

        return instance;
    }
}

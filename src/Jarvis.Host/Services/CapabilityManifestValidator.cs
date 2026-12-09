using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jarvis.Contracts;

namespace Jarvis.Host.Services;

public sealed class CapabilityManifestValidator
{
    private const string ReconstructedDescription =
        "Métadonnées reconstruites automatiquement depuis un artefact de capacité existant.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public bool EnsureManifestExists(string assemblyPath, string expectedName)
    {
        var fullAssemblyPath = Path.GetFullPath(assemblyPath);
        if (!File.Exists(fullAssemblyPath))
            throw new FileNotFoundException("Artefact de capacité introuvable.", fullAssemblyPath);
        if (!Regex.IsMatch(expectedName ?? "", "^[A-Za-z_][A-Za-z0-9_]{0,63}$"))
            throw new InvalidOperationException("Identifiant de capacité invalide.");

        var manifestPath = GetManifestPath(fullAssemblyPath);
        if (File.Exists(manifestPath))
            return false;

        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullAssemblyPath)));
        var manifest = new CapabilityManifest
        {
            Id = expectedName,
            Version = "0.1.0",
            EntryPoint = Path.GetFileName(fullAssemblyPath),
            Description = ReconstructedDescription,
            LifecycleState = CapabilityLifecycleState.Compiled,
            ArtifactHash = hash
        };

        var temporaryPath = manifestPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(manifest, JsonOptions));
            try
            {
                File.Move(temporaryPath, manifestPath, overwrite: false);
                return true;
            }
            catch (IOException) when (File.Exists(manifestPath))
            {
                return false;
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public CapabilityManifest ReadAndValidate(
        string assemblyPath,
        string expectedName,
        bool allowCompiled = false)
    {
        var fullAssemblyPath = Path.GetFullPath(assemblyPath);
        if (!File.Exists(fullAssemblyPath))
            throw new FileNotFoundException("Artefact de capacité introuvable.", fullAssemblyPath);

        var manifestPath = GetManifestPath(fullAssemblyPath);
        if (!File.Exists(manifestPath))
            throw new InvalidOperationException($"Manifeste absent pour la capacité {expectedName}.");

        CapabilityManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<CapabilityManifest>(
                File.ReadAllText(manifestPath), JsonOptions)
                ?? throw new InvalidOperationException($"Manifeste invalide pour la capacité {expectedName}.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Le manifeste de {expectedName} est illisible.", ex);
        }

        if (manifest.ManifestVersion != 1)
            throw new InvalidOperationException($"Version de manifeste non supportée : {manifest.ManifestVersion}.");
        if (!Regex.IsMatch(manifest.Id ?? "", "^[A-Za-z_][A-Za-z0-9_]{0,63}$"))
            throw new InvalidOperationException("Identifiant de capacité invalide.");
        if (!string.Equals(manifest.Id, expectedName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("L’identifiant du manifeste ne correspond pas à la capacité demandée.");
        if (string.IsNullOrWhiteSpace(manifest.Version) || string.IsNullOrWhiteSpace(manifest.Description))
            throw new InvalidOperationException("La version et la description de la capacité sont obligatoires.");

        var launchable = manifest.LifecycleState is CapabilityLifecycleState.Tested
            or CapabilityLifecycleState.Staged or CapabilityLifecycleState.Active;
        if (!launchable && !(allowCompiled && manifest.LifecycleState == CapabilityLifecycleState.Compiled))
            throw new InvalidOperationException($"La capacité {expectedName} n’est pas lançable dans l’état {manifest.LifecycleState}.");

        if (!string.Equals(manifest.EntryPoint, Path.GetFileName(fullAssemblyPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Le point d’entrée du manifeste ne correspond pas à l’artefact.");
        if (manifest.ResourceLimits is null ||
            manifest.ResourceLimits.TimeoutSeconds <= 0 ||
            manifest.ResourceLimits.MaxMemoryMegabytes <= 0)
            throw new InvalidOperationException("Les limites de ressources doivent être strictement positives.");
        if (manifest.Permissions is null || manifest.Dependencies is null ||
            manifest.Permissions.Any(string.IsNullOrWhiteSpace) ||
            manifest.Dependencies.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("Le manifeste contient une permission ou une dépendance vide.");
        if (manifest.Compatibility is null ||
            string.IsNullOrWhiteSpace(manifest.Compatibility.MinimumHostVersion) ||
            string.IsNullOrWhiteSpace(manifest.ProtocolVersion))
            throw new InvalidOperationException("Les informations de compatibilité sont incomplètes.");
        if (!Regex.IsMatch(manifest.ArtifactHash ?? "", "^[A-Fa-f0-9]{64}$"))
            throw new InvalidOperationException("L’empreinte SHA-256 du manifeste est absente ou invalide.");
        if (manifest.Tests is null || manifest.Tests.Any(test => test is null || string.IsNullOrWhiteSpace(test.Id)))
            throw new InvalidOperationException("La liste des tests contient une définition invalide.");

        using var stream = File.OpenRead(fullAssemblyPath);
        var actualHash = Convert.ToHexString(SHA256.HashData(stream));
        if (!string.Equals(actualHash, manifest.ArtifactHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"L’empreinte de la capacité {expectedName} est invalide.");

        return manifest;
    }

    public void MarkTested(string assemblyPath, string expectedName, string? verifiedDescription = null)
    {
        var manifest = ReadAndValidate(assemblyPath, expectedName, allowCompiled: true);
        if (manifest.LifecycleState != CapabilityLifecycleState.Compiled)
            throw new InvalidOperationException("Seule une capacité compilée peut passer à l’état Tested.");

        var manifestPath = GetManifestPath(Path.GetFullPath(assemblyPath));
        var temporaryPath = manifestPath + ".tmp";
        var testedManifest = manifest with
        {
            LifecycleState = CapabilityLifecycleState.Tested,
            Description = string.IsNullOrWhiteSpace(verifiedDescription)
                ? manifest.Description
                : verifiedDescription.Trim()
        };
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(testedManifest, JsonOptions));
        File.Move(temporaryPath, manifestPath, overwrite: true);
    }

    private static string GetManifestPath(string assemblyPath) =>
        Path.Combine(
            Path.GetDirectoryName(assemblyPath)
                ?? throw new InvalidOperationException("Dossier de capacité introuvable."),
            "capability.manifest.json");
}

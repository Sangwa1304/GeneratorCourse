using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jarvis.Contracts;
using Jarvis.Host.Models;
using Microsoft.Extensions.Configuration;

namespace Jarvis.Host.Services;

public sealed partial class CapabilityBuilder(IConfiguration config)
{
    private const string TargetFramework = "net10.0-windows";

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly Regex ValidIdentifierRegex = BuildValidIdentifierRegex();
    private static readonly Regex ValidSourceFileRegex = BuildValidSourceFileRegex();

    private readonly string _capabilitiesRoot = Path.GetFullPath(
        config["Paths:Capabilities"] ?? "runtime/capabilities");
    private readonly string _proposalsRoot = Path.GetFullPath(
        config["Paths:Proposals"] ?? "runtime/proposals");

    public string GetAssemblyPath(string name)
    {
        var safeName = ValidateCapabilityName(name);
        return Path.Combine(_capabilitiesRoot, safeName, "bin", "Release", TargetFramework, $"{safeName}.dll");
    }

    public string GetManifestPath(string name)
    {
        var safeName = ValidateCapabilityName(name);
        return Path.Combine(_capabilitiesRoot, safeName, "capability.manifest.json");
    }

    public IReadOnlyCollection<string> GetInstalledCapabilities()
    {
        if (!Directory.Exists(_capabilitiesRoot))
            return [];

        return Directory.GetDirectories(_capabilitiesRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && ValidIdentifierRegex.IsMatch(name))
            .Where(name => File.Exists(GetAssemblyPath(name!)))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray()!;
    }

    public bool Exists(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !ValidIdentifierRegex.IsMatch(name.Trim()))
            return false;

        var safeName = name.Trim();
        return File.Exists(GetAssemblyPath(safeName));
    }

    public RepairSnapshot GetRepairSnapshot(string name, string buildOutput)
    {
        var safeName = ValidateCapabilityName(name);
        var projectDir = GetCapabilityDirectory(safeName);
        if (!Directory.Exists(projectDir))
            throw new DirectoryNotFoundException($"Projet de capacité introuvable : {safeName}.");

        var pseudonym = $"USER_{Guid.NewGuid():N}";
        var files = Directory.EnumerateFiles(projectDir, "*", SearchOption.TopDirectoryOnly)
            .Where(path => Path.GetExtension(path) is ".cs" or ".csproj")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                path => Path.GetFileName(path),
                path => Anonymize(File.ReadAllText(path), projectDir, pseudonym),
                StringComparer.OrdinalIgnoreCase);

        return new RepairSnapshot(files, Anonymize(buildOutput ?? string.Empty, projectDir, pseudonym));
    }

    public async Task ApplyRepairFilesAsync(
        string name,
        IReadOnlyDictionary<string, string> files,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
            throw new InvalidOperationException("Aucun fichier de correction fourni.");

        var safeName = ValidateCapabilityName(name);
        var projectDir = GetCapabilityDirectory(safeName);
        if (!Directory.Exists(projectDir))
            throw new DirectoryNotFoundException($"Projet de capacité introuvable : {safeName}.");

        ValidateSourceFiles(files, safeName);

        var existingSources = Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.TopDirectoryOnly).ToArray();
        foreach (var existingSource in existingSources)
        {
            if (!files.ContainsKey(Path.GetFileName(existingSource)))
                File.Delete(existingSource);
        }

        foreach (var (fileName, content) in files)
        {
            var cleanedContent = StripCodeFence(content);
            if (string.IsNullOrWhiteSpace(cleanedContent))
                throw new InvalidOperationException($"Le fichier de correction '{fileName}' est vide.");

            var destinationPath = EnsureChildPath(projectDir, fileName);
            await File.WriteAllTextAsync(destinationPath, cleanedContent, ct);
        }
    }

    public async Task<string> SaveProposalAsync(GeneratedCapability capability, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(capability);
        var safeName = ValidateCapabilityName(capability.Name);

        var proposalDirectory = EnsureChildPath(_proposalsRoot, safeName);
        Directory.CreateDirectory(proposalDirectory);

        var proposalPath = EnsureChildPath(proposalDirectory, "capability.md");
        await File.WriteAllTextAsync(proposalPath, capability.ProposalMarkdown ?? string.Empty, ct);
        return proposalPath;
    }

    public async Task BuildAsync(GeneratedCapability capability, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(capability);
        var safeName = ValidateCapabilityName(capability.Name);

        var projectDir = GetCapabilityDirectory(safeName);
        Directory.CreateDirectory(projectDir);

        var contractsPath = ResolveRepositoryPath(
            config["Paths:ContractsProject"] ?? "src/Jarvis.Contracts/Jarvis.Contracts.csproj");
        if (!File.Exists(contractsPath))
            throw new FileNotFoundException("Projet de contrats introuvable.", contractsPath);

        var escapedReference = SecurityElement.Escape(contractsPath);
        var projectContent = $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{TargetFramework}</TargetFramework>
                <UseWPF>true</UseWPF>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <AssemblyName>{safeName}</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{escapedReference}" />
              </ItemGroup>
            </Project>
            """;

        var sourceFiles = capability.SourceFiles.Count > 0
            ? capability.SourceFiles
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [$"{safeName}.cs"] = capability.SourceCode
            };

        ValidateSourceFiles(sourceFiles, safeName);

        // Supprime d'éventuels fichiers .cs résiduels d'une tentative précédente.
        foreach (var staleSource in Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.TopDirectoryOnly))
            File.Delete(staleSource);

        foreach (var (fileName, fileContent) in sourceFiles)
        {
            var source = StripCodeFence(fileContent);
            if (string.IsNullOrWhiteSpace(source))
                throw new InvalidOperationException($"Le fichier source '{fileName}' est vide.");

            var destinationPath = EnsureChildPath(projectDir, fileName);
            await File.WriteAllTextAsync(destinationPath, source, ct);
        }

        var proposalMarkdown = string.IsNullOrWhiteSpace(capability.ProposalMarkdown)
            ? $"# Proposition de capacité\n\n## Intention\ncreate_capability\n\n## Nouvelle capacité\n{safeName}\n"
            : capability.ProposalMarkdown;

        await File.WriteAllTextAsync(EnsureChildPath(projectDir, "capability.md"), proposalMarkdown, ct);
        await File.WriteAllTextAsync(EnsureChildPath(projectDir, $"{safeName}.csproj"), projectContent, ct);

        await RunDotnetBuildAsync(projectDir, $"{safeName}.csproj", safeName, ct);

        var assemblyPath = GetAssemblyPath(safeName);
        if (!File.Exists(assemblyPath))
            throw new InvalidOperationException($"Build terminé mais DLL introuvable : {assemblyPath}");

        var assemblyHash = await ComputeHashAsync(assemblyPath, ct);
        var manifest = new CapabilityManifest
        {
            Id = safeName,
            Version = "0.1.0",
            EntryPoint = $"{safeName}.dll",
            Description = capability.Description,
            LifecycleState = CapabilityLifecycleState.Compiled,
            ArtifactHash = assemblyHash
        };

        await File.WriteAllTextAsync(
            GetManifestPath(safeName),
            JsonSerializer.Serialize(manifest, ManifestJsonOptions),
            ct);
    }

    private static async Task RunDotnetBuildAsync(
        string projectDir,
        string projectFileName,
        string safeName,
        CancellationToken ct)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = projectDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("build");
        start.ArgumentList.Add(projectFileName);
        start.ArgumentList.Add("--configuration");
        start.ArgumentList.Add("Release");
        start.ArgumentList.Add("--no-incremental");
        start.ArgumentList.Add("--nologo");

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Impossible de démarrer dotnet build.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var output = string.IsNullOrWhiteSpace(stderr)
                ? stdout
                : $"{stdout}{Environment.NewLine}{stderr}".Trim();

            if (process.ExitCode != 0)
                throw new CapabilityBuildException($"Compilation de {safeName} échouée :\n{output}", output);
        }
        catch
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch { /* Best-effort process cleanup. */ }
            }
            throw;
        }
    }

    private static void ValidateSourceFiles(IReadOnlyDictionary<string, string> files, string safeName)
    {
        if (files.Count == 0)
            throw new InvalidOperationException($"Aucun fichier source fourni pour {safeName}.");

        foreach (var (fileName, content) in files)
        {
            if (fileName != Path.GetFileName(fileName) || !ValidSourceFileRegex.IsMatch(fileName))
                throw new InvalidOperationException($"Nom de fichier source interdit : '{fileName}'.");

            if (string.IsNullOrWhiteSpace(StripCodeFence(content)))
                throw new InvalidOperationException($"Le fichier source '{fileName}' est vide.");
        }

        if (!files.Values.Any(source => source.Contains("ICapability", StringComparison.Ordinal)))
            throw new InvalidOperationException($"Aucun fichier de {safeName} n'implémente ICapability.");
    }

    private string GetCapabilityDirectory(string safeName) =>
        EnsureChildPath(_capabilitiesRoot, safeName);

    private static string ValidateCapabilityName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Nom de capacité vide ou invalide.");

        var trimmed = name.Trim();
        if (!ValidIdentifierRegex.IsMatch(trimmed))
            throw new InvalidOperationException($"Nom de capacité invalide : '{name}'.");

        return trimmed;
    }

    private static string EnsureChildPath(string rootDirectory, string childName)
    {
        var fullRoot = Path.GetFullPath(rootDirectory);
        var candidate = Path.GetFullPath(Path.Combine(fullRoot, childName));
        var rootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar)
            ? fullRoot
            : fullRoot + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Chemin hors du répertoire autorisé : '{childName}'.");

        return candidate;
    }

    private static async Task<string> ComputeHashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }

    private static string Anonymize(string value, string projectDir, string pseudonym)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [projectDir] = ".",
            [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)] = pseudonym,
            [$"{Environment.UserDomainName}\\{Environment.UserName}"] = pseudonym,
            [Environment.UserName] = pseudonym
        };

        foreach (var (sensitive, replacement) in replacements
                     .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Key.Length >= 2)
                     .OrderByDescending(pair => pair.Key.Length))
        {
            value = value.Replace(sensitive, replacement, StringComparison.OrdinalIgnoreCase);
        }

        return value;
    }

    private static string StripCodeFence(string value)
    {
        var text = value.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal))
            return text;

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var codeLines = new List<string>(lines.Length);
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                break;

            codeLines.Add(lines[i]);
        }

        return string.Join(Environment.NewLine, codeLines).Trim();
    }

    private static string ResolveRepositoryPath(string path)
    {
        if (Path.IsPathFullyQualified(path))
            return Path.GetFullPath(path);

        var starts = new[]
        {
            new DirectoryInfo(AppContext.BaseDirectory),
            new DirectoryInfo(Environment.CurrentDirectory)
        };

        foreach (var start in starts)
        {
            for (var directory = start; directory is not null; directory = directory.Parent)
            {
                var candidate = Path.GetFullPath(Path.Combine(directory.FullName, path));
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));
    }

#if NET8_0_OR_GREATER
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildValidIdentifierRegex();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,63}\.cs$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildValidSourceFileRegex();
#else
    private static Regex BuildValidIdentifierRegex() =>
        new(@"^[A-Za-z_][A-Za-z0-9_]{0,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Regex BuildValidSourceFileRegex() =>
        new(@"^[A-Za-z_][A-Za-z0-9_]{0,63}\.cs$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
#endif
}
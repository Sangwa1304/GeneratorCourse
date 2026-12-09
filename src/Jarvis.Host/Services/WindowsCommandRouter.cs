using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Jarvis.Host.Services;

/// <summary>Small deterministic allowlist for common, low-risk Windows application launches.</summary>
public static class WindowsCommandRouter
{
    private static readonly (Regex Pattern, string Executable, string Label)[] Routes =
    [
        (new Regex(@"\b(chrome|google\s+chrome)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "chrome", "Google Chrome"),
        (new Regex(@"\b(edge|microsoft\s+edge)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "msedge", "Microsoft Edge"),
        (new Regex(@"\b(notepad|bloc[- ]notes?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "notepad", "Bloc-notes"),
        (new Regex(@"\b(calculator|calculatrice|calc)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "calc", "Calculatrice"),
        (new Regex(@"\b(file explorer|explorateur de fichiers|explorer)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "explorer", "Explorateur de fichiers")
    ];

    public static bool TryHandle(string command, out string result)
    {
        result = "";
        if (!Regex.IsMatch(command, @"\b(ouvre|ouvrir|lance|lancer|démarre|demarre|open|start)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return false;

        var route = Routes.FirstOrDefault(x => x.Pattern.IsMatch(command));
        if (route.Pattern is null)
            return false;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = route.Executable,
                UseShellExecute = true
            });
            result = $"{route.Label} a été lancé.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            result = $"Impossible de lancer {route.Label} : l'application est introuvable ou Windows a refusé le lancement.";
        }

        return true;
    }
}
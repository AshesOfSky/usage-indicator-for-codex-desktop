using System.IO;
using System.Text;

namespace UsageIndicatorForCodex.Services;

internal sealed record UsageReadDiagnostic(
    bool IsSuccessful,
    string SourcePreference,
    string SelectedSource,
    string SelectedPath,
    string AppServerStatus,
    string FailureStage,
    string FailureCategory)
{
    internal static UsageReadDiagnostic Succeeded(
        string sourcePreference,
        string selectedSource,
        string selectedPath) =>
        new(
            true,
            sourcePreference,
            selectedSource,
            selectedPath,
            "succeeded",
            "none",
            "none");

    internal static UsageReadDiagnostic Failed(
        string sourcePreference,
        string selectedSource,
        string selectedPath,
        string failureStage,
        string failureCategory) =>
        new(
            false,
            sourcePreference,
            selectedSource,
            selectedPath,
            "failed",
            failureStage,
            failureCategory);
}

internal sealed record UsageDiagnosticReport(
    string ProductVersion,
    CodexDesktopIdentity DesktopIdentity,
    bool CodexWindowFound,
    string StartupStatus,
    UsageReadDiagnostic Usage)
{
    internal int ExitCode => Usage.IsSuccessful ? 0 : 1;

    internal string Format()
    {
        var output = new StringBuilder();
        output.AppendLine($"application-version: {ProductVersion}");
        output.AppendLine($"codex-package-family: {DesktopIdentity.PrimaryPackageFamilyName}");
        output.AppendLine($"codex-app-user-model-id: {DesktopIdentity.PrimaryAppUserModelId}");
        output.AppendLine($"codex-window: {(CodexWindowFound ? "found" : "not-found")}");
        output.AppendLine($"startup: {StartupStatus}");
        output.AppendLine($"usage-source-preference: {Usage.SourcePreference}");
        output.AppendLine($"usage-source: {Usage.SelectedSource}");
        output.AppendLine($"usage-source-path: {Usage.SelectedPath}");
        output.AppendLine($"app-server: {Usage.AppServerStatus}");
        output.AppendLine($"failure-stage: {Usage.FailureStage}");
        output.Append($"failure-category: {Usage.FailureCategory}");
        return output.ToString();
    }
}

internal static class DiagnosticPathFormatter
{
    internal static string Format(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "unresolved";
        }

        var fullPath = Path.GetFullPath(path);
        foreach (var replacement in new[]
        {
            (Path: Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Token: "%LOCALAPPDATA%"),
            (Path: Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Token: "%APPDATA%"),
            (Path: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Token: "%USERPROFILE%")
        })
        {
            if (IsWithin(fullPath, replacement.Path)
                || string.Equals(fullPath, replacement.Path, StringComparison.OrdinalIgnoreCase))
            {
                return replacement.Token + fullPath[replacement.Path.Length..];
            }
        }

        return fullPath;
    }

    internal static bool IsWithin(string path, string directory)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(directory))
        {
            return false;
        }

        var fullPath = Path.GetFullPath(path);
        var fullDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        return fullPath.Length > fullDirectory.Length
            && fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase)
            && (fullPath[fullDirectory.Length] == Path.DirectorySeparatorChar
                || fullPath[fullDirectory.Length] == Path.AltDirectorySeparatorChar);
    }
}

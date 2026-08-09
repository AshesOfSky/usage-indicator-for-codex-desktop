using System.IO;
using Microsoft.Win32;

namespace UsageIndicatorForCodex.Services;

internal sealed record CodexDesktopAppIdentity(
    string PackageFamilyName,
    string ApplicationId)
{
    internal string AppUserModelId => $"{PackageFamilyName}!{ApplicationId}";
}

internal sealed class CodexDesktopIdentity
{
    internal const string DefaultPackageFamilyName = "OpenAI.Codex_2p2nqsd0c76g0";
    internal const string DefaultApplicationId = "App";
    private const string PackageRepositoryRegistryPath =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    private static readonly HashSet<string> NonApplicationSubkeys = new(
        new[] { "Capabilities", "FileAssociations", "URLAssociations" },
        StringComparer.OrdinalIgnoreCase);

    private CodexDesktopIdentity(IReadOnlyList<CodexDesktopAppIdentity> applications)
    {
        Applications = applications;
        PackageFamilyNames = applications
            .Select(application => application.PackageFamilyName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        AppUserModelIds = applications
            .Select(application => application.AppUserModelId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal IReadOnlyList<CodexDesktopAppIdentity> Applications { get; }
    internal IReadOnlyList<string> PackageFamilyNames { get; }
    internal IReadOnlyList<string> AppUserModelIds { get; }
    internal string PrimaryPackageFamilyName => Applications[0].PackageFamilyName;
    internal string PrimaryAppUserModelId => Applications[0].AppUserModelId;

    internal static CodexDesktopIdentity Discover()
    {
        var applications = new List<CodexDesktopAppIdentity>();
        try
        {
            using var repository = Registry.CurrentUser.OpenSubKey(PackageRepositoryRegistryPath);
            if (repository is not null)
            {
                foreach (var packageFullName in repository
                    .GetSubKeyNames()
                    .Where(name => name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase))
                    .Select(name => new
                    {
                        Name = name,
                        Version = GetPackageVersion(name)
                    })
                    .OrderByDescending(package => package.Version)
                    .ThenByDescending(package => package.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(package => package.Name))
                {
                    if (!TryGetPackageFamilyName(packageFullName, out var packageFamilyName))
                    {
                        continue;
                    }

                    using var package = repository.OpenSubKey(packageFullName);
                    var applicationIds = package?
                        .GetSubKeyNames()
                        .Where(name => !NonApplicationSubkeys.Contains(name))
                        .OrderBy(name => string.Equals(name, DefaultApplicationId, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                        .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToArray() ?? [];
                    foreach (var applicationId in applicationIds)
                    {
                        applications.Add(new CodexDesktopAppIdentity(packageFamilyName, applicationId));
                    }
                }
            }
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or System.Security.SecurityException)
        {
            // Registry discovery is best effort; the stable identity remains the fallback.
        }

        var fallback = new CodexDesktopAppIdentity(
            DefaultPackageFamilyName,
            DefaultApplicationId);
        if (!applications.Any(application =>
            string.Equals(
                application.AppUserModelId,
                fallback.AppUserModelId,
                StringComparison.OrdinalIgnoreCase)))
        {
            applications.Add(fallback);
        }

        return new CodexDesktopIdentity(applications);
    }

    internal static CodexDesktopIdentity FromPackageFullNames(
        IEnumerable<(string PackageFullName, string ApplicationId)> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        var applications = new List<CodexDesktopAppIdentity>();
        foreach (var package in packages)
        {
            if (TryGetPackageFamilyName(package.PackageFullName, out var packageFamilyName)
                && !string.IsNullOrWhiteSpace(package.ApplicationId))
            {
                applications.Add(new CodexDesktopAppIdentity(
                    packageFamilyName,
                    package.ApplicationId));
            }
        }

        if (applications.Count == 0)
        {
            applications.Add(new CodexDesktopAppIdentity(
                DefaultPackageFamilyName,
                DefaultApplicationId));
        }

        return new CodexDesktopIdentity(applications);
    }

    internal static bool TryGetPackageFamilyName(
        string packageFullName,
        out string packageFamilyName)
    {
        packageFamilyName = string.Empty;
        if (string.IsNullOrWhiteSpace(packageFullName))
        {
            return false;
        }

        var firstSeparator = packageFullName.IndexOf('_');
        var lastSeparator = packageFullName.LastIndexOf('_');
        if (firstSeparator <= 0
            || lastSeparator <= firstSeparator
            || lastSeparator == packageFullName.Length - 1)
        {
            return false;
        }

        packageFamilyName = string.Concat(
            packageFullName.AsSpan(0, firstSeparator),
            "_",
            packageFullName.AsSpan(lastSeparator + 1));
        return true;
    }

    internal static Version GetPackageVersion(string packageFullName)
    {
        if (string.IsNullOrWhiteSpace(packageFullName))
        {
            return new Version();
        }

        var firstSeparator = packageFullName.IndexOf('_');
        var secondSeparator = firstSeparator < 0
            ? -1
            : packageFullName.IndexOf('_', firstSeparator + 1);
        return firstSeparator > 0
            && secondSeparator > firstSeparator + 1
            && Version.TryParse(
                packageFullName[(firstSeparator + 1)..secondSeparator],
                out var version)
            ? version
            : new Version();
    }
}

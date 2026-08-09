using System.Diagnostics;
using System.IO;
using System.Text.Json;
using UsageIndicatorForCodex.Core;

namespace UsageIndicatorForCodex.Services;

public interface IUsageProvider
{
    Task<UsageSnapshot> ReadAsync(CancellationToken cancellationToken);
}

public sealed class CodexAppServerUsageProvider : IUsageProvider
{
    public static bool IsLiveUsageEnabled => true;

    public Task<UsageSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        new CodexCliAppServerReader().ReadAsync(cancellationToken);
}

public sealed class CodexCliAppServerReader
{
    internal const string CliPathEnvironmentVariable = "CODEX_CLI_PATH";
    internal const string UsageSourceEnvironmentVariable = "CODEX_USAGE_SOURCE";
    private readonly IReadOnlyList<string> _cliPaths;
    private readonly bool _isConfiguredPath;
    private readonly string? _codexHome;
    private readonly TimeSpan _timeout;
    private readonly string _appDataPath;
    private readonly string _localAppDataPath;
    private readonly UsageSourcePreference _sourcePreference;
    private string? _selectedCliPath;

    public CodexCliAppServerReader(string? codexHome = null)
    {
        var configuredPath = Environment.GetEnvironmentVariable(CliPathEnvironmentVariable);
        _appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _localAppDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _sourcePreference = ParseUsageSourcePreference(
            Environment.GetEnvironmentVariable(UsageSourceEnvironmentVariable));
        _cliPaths = ResolveCliPaths(
            configuredPath,
            Environment.GetEnvironmentVariable("PATH"),
            _appDataPath,
            _localAppDataPath,
            _sourcePreference.ToString());
        _isConfiguredPath = !string.IsNullOrWhiteSpace(configuredPath);
        _codexHome = codexHome;
        _timeout = TimeSpan.FromSeconds(20);
    }

    internal static string ResolveCliPath()
    {
        var configuredPath = Environment.GetEnvironmentVariable(CliPathEnvironmentVariable);
        var cliPaths = ResolveCliPaths(
            configuredPath,
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetEnvironmentVariable(UsageSourceEnvironmentVariable));
        return cliPaths.FirstOrDefault() ?? throw new InvalidOperationException("No Codex CLI launcher could be found.");
    }

    internal static IReadOnlyList<string> ResolveCliPaths(
        string? configuredPath,
        string? path,
        string appDataPath,
        string? localAppDataPath = null,
        string? sourcePreference = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return new[] { ValidateCliPath(configuredPath) };
        }

        var preference = ParseUsageSourcePreference(sourcePreference);
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (preference is UsageSourcePreference.Auto or UsageSourcePreference.Desktop)
        {
            AddCodexDesktopRuntimeCandidates(paths, seen, localAppDataPath);
        }

        if (preference is UsageSourcePreference.Auto or UsageSourcePreference.Path)
        {
            AddPathCandidates(paths, seen, path, "codex.exe");
            AddCandidate(paths, seen, Path.Combine(appDataPath, "npm", "codex.cmd"));
            AddPathCandidates(paths, seen, path, "codex.cmd");
        }

        return paths;
    }

    internal static UsageSourcePreference ParseUsageSourcePreference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return UsageSourcePreference.Auto;
        }

        if (string.Equals(value, "desktop", StringComparison.OrdinalIgnoreCase))
        {
            return UsageSourcePreference.Desktop;
        }

        if (string.Equals(value, "path", StringComparison.OrdinalIgnoreCase))
        {
            return UsageSourcePreference.Path;
        }

        throw new InvalidOperationException(
            $"The {UsageSourceEnvironmentVariable} value must be auto, desktop, or path.");
    }

    private static string ValidateCliPath(string cliPath)
    {
        var extension = Path.GetExtension(cliPath);
        if (!Path.IsPathFullyQualified(cliPath) ||
            (!string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"The {CliPathEnvironmentVariable} value must be a fully qualified .exe or .cmd path.");
        }

        return Path.GetFullPath(cliPath);
    }

    internal CodexCliAppServerReader(string cliPath, string? codexHome, TimeSpan timeout)
        : this(new[] { ValidateCliPath(cliPath) }, true, codexHome, timeout)
    {
    }

    internal CodexCliAppServerReader(IReadOnlyList<string> cliPaths, bool isConfiguredPath, string? codexHome, TimeSpan timeout)
    {
        _cliPaths = cliPaths;
        _isConfiguredPath = isConfiguredPath;
        _codexHome = codexHome;
        _timeout = timeout;
        _appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _localAppDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _sourcePreference = UsageSourcePreference.Auto;
    }

    internal string SourcePreference => _isConfiguredPath
        ? "configured"
        : _sourcePreference.ToString().ToLowerInvariant();

    internal string SelectedSource => DescribeSource(_selectedCliPath);

    internal string? SelectedCliPath => _selectedCliPath;

    internal static async Task<UsageReadDiagnostic> DiagnoseCurrentAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return await new CodexCliAppServerReader().DiagnoseAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            var configuredPath = Environment.GetEnvironmentVariable(
                CliPathEnvironmentVariable);
            return UsageReadDiagnostic.Failed(
                string.IsNullOrWhiteSpace(configuredPath) ? "invalid" : "configured",
                "unresolved",
                "unresolved",
                "discovery",
                "invalid-configuration");
        }
    }

    internal async Task<UsageReadDiagnostic> DiagnoseAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = await ReadAsync(cancellationToken);
            return UsageReadDiagnostic.Succeeded(
                SourcePreference,
                SelectedSource,
                DiagnosticPathFormatter.Format(_selectedCliPath));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (UsageReadException exception)
        {
            return UsageReadDiagnostic.Failed(
                SourcePreference,
                SelectedSource,
                DiagnosticPathFormatter.Format(_selectedCliPath),
                exception.Stage,
                exception.Category);
        }
        catch (Exception exception)
        {
            return UsageReadDiagnostic.Failed(
                SourcePreference,
                SelectedSource,
                DiagnosticPathFormatter.Format(_selectedCliPath),
                "unknown",
                CategorizeFailure(exception));
        }
    }

    public async Task<UsageSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        using var process = StartAppServer();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        var stderrTask = process.StandardError.ReadToEndAsync();
        try
        {
            await using var writer = process.StandardInput;
            using var reader = process.StandardOutput;

            await ExecuteStageAsync(
                "initialize",
                async () =>
                {
                    await SendAsync(writer, 1, "initialize", new
                    {
                        clientInfo = new { name = "usage-indicator-for-codex", version = ProductInfo.Version },
                        capabilities = new { experimentalApi = false }
                    }, timeout.Token);
                    using var initializeResponse = await ReadResponseAsync(reader, 1, timeout.Token);
                },
                timeout.Token,
                cancellationToken);

            var fingerprint = await ExecuteStageAsync(
                "account-read",
                async () =>
                {
                    await SendAsync(writer, 2, "account/read", new { refreshToken = false }, timeout.Token);
                    using var accountResponse = await ReadResponseAsync(reader, 2, timeout.Token);
                    return AppServerResponses.CreateAccountFingerprint(
                        accountResponse.RootElement.GetProperty("result"));
                },
                timeout.Token,
                cancellationToken);

            var usage = await ExecuteStageAsync(
                "rate-limits-read",
                async () =>
                {
                    await SendAsync(writer, 3, "account/rateLimits/read", null, timeout.Token);
                    using var usageResponse = await ReadResponseAsync(reader, 3, timeout.Token);
                    var result = usageResponse.RootElement.GetProperty("result");
                    return (
                        Windows: AppServerResponses.ExtractRateLimitWindows(result),
                        CreditExpiresAt: AppServerResponses.ExtractEarliestResetCreditExpiry(
                            result,
                            DateTimeOffset.UtcNow));
                },
                timeout.Token,
                cancellationToken);

            return IndicatorPresentation.SelectMostRestrictive(
                fingerprint,
                usage.Windows,
                usage.CreditExpiresAt);
        }
        finally
        {
            await StopProcessTreeAsync(process);
            _ = await stderrTask;
        }
    }

    private Process StartAppServer()
    {
        Exception? finalLaunchException = null;
        foreach (var cliPath in _cliPaths)
        {
            _selectedCliPath = cliPath;
            try
            {
                return StartAppServer(cliPath);
            }
            catch (Exception exception) when (IsLaunchFailure(exception))
            {
                finalLaunchException = exception;
                if (_isConfiguredPath)
                {
                    break;
                }
            }
        }

        throw new UsageReadException(
            "launch",
            _cliPaths.Count == 0 ? "source-not-found" : "launcher-unavailable",
            "Codex app-server could not be started.",
            finalLaunchException ?? new FileNotFoundException("No Codex CLI launcher could be found."));
    }

    private string DescribeSource(string? cliPath)
    {
        if (string.IsNullOrWhiteSpace(cliPath))
        {
            return "unresolved";
        }

        if (_isConfiguredPath)
        {
            return "configured-path";
        }

        var desktopRoot = Path.Combine(_localAppDataPath, "OpenAI", "Codex", "bin");
        if (DiagnosticPathFormatter.IsWithin(cliPath, desktopRoot))
        {
            return "desktop-runtime";
        }

        var npmCommand = Path.Combine(_appDataPath, "npm", "codex.cmd");
        if (string.Equals(Path.GetFullPath(cliPath), Path.GetFullPath(npmCommand), StringComparison.OrdinalIgnoreCase))
        {
            return "npm-command";
        }

        return string.Equals(Path.GetExtension(cliPath), ".exe", StringComparison.OrdinalIgnoreCase)
            ? "path-executable"
            : "path-command";
    }

    private static async Task ExecuteStageAsync(
        string stage,
        Func<Task> operation,
        CancellationToken timeoutToken,
        CancellationToken callerToken)
    {
        await ExecuteStageAsync(
            stage,
            async () =>
            {
                await operation();
                return true;
            },
            timeoutToken,
            callerToken);
    }

    private static async Task<T> ExecuteStageAsync<T>(
        string stage,
        Func<Task<T>> operation,
        CancellationToken timeoutToken,
        CancellationToken callerToken)
    {
        try
        {
            return await operation();
        }
        catch (OperationCanceledException) when (callerToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (timeoutToken.IsCancellationRequested)
        {
            throw new UsageReadException(
                stage,
                "timeout",
                $"Codex app-server timed out during {stage}.");
        }
        catch (Exception exception)
        {
            throw new UsageReadException(
                stage,
                CategorizeFailure(exception),
                $"Codex app-server failed during {stage}.",
                exception);
        }
    }

    private static string CategorizeFailure(Exception exception) => exception switch
    {
        JsonException => "malformed-response",
        KeyNotFoundException => "incompatible-response",
        InvalidDataException => "incompatible-response",
        InvalidOperationException => "request-rejected-or-incompatible",
        IOException => "io-error",
        System.ComponentModel.Win32Exception => "process-error",
        _ => "unexpected-error"
    };

    private Process StartAppServer(string cliPath)
    {
        if (!File.Exists(cliPath))
        {
            throw new FileNotFoundException("The configured Codex CLI is absent.", cliPath);
        }

        var startInfo = new ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (string.Equals(Path.GetExtension(cliPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.FileName = cliPath;
            startInfo.ArgumentList.Add("app-server");
            startInfo.ArgumentList.Add("--stdio");
        }
        else
        {
            startInfo.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
            startInfo.Arguments = CreateAppServerArguments(cliPath);
        }
        if (!string.IsNullOrWhiteSpace(_codexHome))
        {
            startInfo.Environment["CODEX_HOME"] = _codexHome;
        }

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Codex app-server could not be started.");
        return process;
    }

    internal static string CreateAppServerCommand(string cliPath) =>
        $"\"{cliPath}\" app-server --stdio";

    internal static string CreateAppServerArguments(string cliPath) =>
        $"/d /s /c \"{CreateAppServerCommand(cliPath)}\"";

    private static void AddPathCandidates(ICollection<string> paths, ISet<string> seen, string? path, string fileName)
    {
        foreach (var directory in (path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                AddCandidate(paths, seen, Path.Combine(directory.Trim().Trim('"'), fileName));
            }
            catch (ArgumentException)
            {
                // Ignore malformed PATH entries and continue checking the remaining entries.
            }
        }
    }

    private static void AddCodexDesktopRuntimeCandidates(
        ICollection<string> paths,
        ISet<string> seen,
        string? localAppDataPath)
    {
        if (string.IsNullOrWhiteSpace(localAppDataPath))
        {
            return;
        }

        var binRoot = Path.Combine(localAppDataPath, "OpenAI", "Codex", "bin");
        try
        {
            var candidates = Directory
                .EnumerateDirectories(binRoot)
                .Select(directory => Path.Combine(directory, "codex.exe"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenBy(candidate => candidate, StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in candidates)
            {
                AddCandidate(paths, seen, candidate);
            }

            AddCandidate(paths, seen, Path.Combine(binRoot, "codex.exe"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Desktop runtime discovery is a best-effort automatic fallback.
        }
    }

    private static void AddCandidate(ICollection<string> paths, ISet<string> seen, string cliPath)
    {
        var fullPath = Path.GetFullPath(cliPath);
        if (File.Exists(fullPath) && seen.Add(fullPath))
        {
            paths.Add(fullPath);
        }
    }

    private static bool IsLaunchFailure(Exception exception) =>
        exception is FileNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception;

    internal static async Task StopProcessTreeAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync();
        }
        catch (InvalidOperationException)
        {
            // The process exited between the state check and termination request.
        }
    }

    private static async Task SendAsync(StreamWriter writer, int id, string method, object? parameters, CancellationToken cancellationToken)
    {
        var request = JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters });
        await writer.WriteLineAsync(request.AsMemory(), cancellationToken);
        await writer.FlushAsync(cancellationToken);
    }

    private static async Task<JsonDocument> ReadResponseAsync(StreamReader reader, int expectedId, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new InvalidOperationException("Codex app-server closed before returning usage data.");
            }

            var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.Number || idElement.GetInt32() != expectedId)
            {
                document.Dispose();
                continue;
            }

            if (root.TryGetProperty("error", out _))
            {
                document.Dispose();
                throw new InvalidOperationException("Codex app-server rejected the usage request.");
            }

            if (!root.TryGetProperty("result", out _))
            {
                document.Dispose();
                throw new InvalidOperationException("Codex app-server returned no usage result.");
            }

            return document;
        }
    }

}

internal enum UsageSourcePreference
{
    Auto,
    Desktop,
    Path
}

internal sealed class UsageReadException : InvalidOperationException
{
    internal UsageReadException(
        string stage,
        string category,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Stage = stage;
        Category = category;
    }

    internal string Stage { get; }
    internal string Category { get; }
}

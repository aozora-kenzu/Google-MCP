using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Storage;

namespace GoogleMCP.Core.SystemServices;

// Pengecekan, unduh, verifikasi SHA-256, dan restart atomic update portabel via GitHub Releases
public sealed partial class GitHubUpdateService
{
    public const string RepoOwner = "aozora-kenzu";
    public const string RepoName = "Google-MCP";
    public const string BinaryName = "GoogleMCP.exe";
    public const string ChecksumName = "GoogleMCP.exe.sha256";
    public const long MaxExeDownloadBytes = 350L * 1024 * 1024;
    public const long MaxSha256DownloadBytes = 1L * 1024 * 1024;
    public static string CurrentVersion { get; } = ResolveCurrentVersion();

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictSemVerRegex();

    [GeneratedRegex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictSha256Regex();

    internal static bool IsValidSemVer(string? version)
        => !string.IsNullOrWhiteSpace(version)
           && !version.Contains("..", StringComparison.Ordinal)
           && StrictSemVerRegex().IsMatch(version.Trim());

    public static bool IsAllowedGitHubDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;

        var host = uri.Host;
        if (string.IsNullOrWhiteSpace(host)) return false;

        if (host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return (host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase))
               && !host.StartsWith('.');
    }

    internal static string ResolveCurrentVersion()
    {
        var entry = Assembly.GetEntryAssembly();
        var asm = entry?.GetName().Name?.StartsWith("GoogleMCP", StringComparison.OrdinalIgnoreCase) == true
            ? entry
            : typeof(GitHubUpdateService).Assembly;

        var infoVersion = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            return ExtractCleanVersion(infoVersion);
        }

        var v = asm.GetName().Version;
        return v is not null ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "1.0.0";
    }

    internal static string ExtractCleanVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "1.0.0";
        var cleaned = raw.Trim().TrimStart('v', 'V');
        var plusIdx = cleaned.IndexOf('+');
        if (plusIdx >= 0) cleaned = cleaned[..plusIdx];
        return string.IsNullOrWhiteSpace(cleaned) ? "1.0.0" : cleaned;
    }

    private readonly HttpClient _http;
    private readonly PortablePaths _paths;
    private readonly AppLogService _log;

    public GitHubUpdateService(HttpClient http, PortablePaths paths, AppLogService log)
    {
        _http = http;
        _paths = paths;
        _log = log;
    }

    public async Task<UpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", $"GoogleMCP/{CurrentVersion}");
        req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");

        try
        {
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var statusLabel = (int)resp.StatusCode == 404
                    ? "No GitHub releases published yet"
                    : $"Unable to check updates (HTTP {(int)resp.StatusCode})";
                return new UpdateInfo
                {
                    IsUpdateAvailable = false,
                    CurrentVersion = CurrentVersion,
                    LatestVersion = CurrentVersion,
                    ReleaseTitle = statusLabel,
                    ReleasePageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases"
                };
            }

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var root = JsonNode.Parse(json);
            var tag = root?["tag_name"]?.GetValue<string>()?.Trim() ?? CurrentVersion;
            var rawLatest = tag.TrimStart('v', 'V');
            var hasValidSemVer = IsValidSemVer(rawLatest);
            var latest = hasValidSemVer ? rawLatest : CurrentVersion;

            var exeUrl = string.Empty;
            var shaUrl = string.Empty;
            if (root?["assets"] is JsonArray assets)
            {
                foreach (var asset in assets)
                {
                    var name = asset?["name"]?.GetValue<string>() ?? string.Empty;
                    var dl = asset?["browser_download_url"]?.GetValue<string>() ?? string.Empty;
                    if (name.Equals(BinaryName, StringComparison.OrdinalIgnoreCase))
                    {
                        exeUrl = dl;
                    }
                    else if (name.Equals(ChecksumName, StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl = dl;
                    }
                }
            }

            var info = new UpdateInfo
            {
                CurrentVersion = CurrentVersion,
                LatestVersion = latest,
                IsUpdateAvailable = hasValidSemVer && CompareSemVer(latest, CurrentVersion) > 0,
                ReleaseTitle = root?["name"]?.GetValue<string>() ?? $"GoogleMCP v{latest}",
                ReleaseNotes = root?["body"]?.GetValue<string>() ?? string.Empty,
                ReleasePageUrl = root?["html_url"]?.GetValue<string>() ?? $"https://github.com/{RepoOwner}/{RepoName}/releases",
                ExeDownloadUrl = exeUrl,
                Sha256DownloadUrl = shaUrl
            };

            _log.Info("Updater", $"Update check complete: current={CurrentVersion}, latest={latest}, available={info.IsUpdateAvailable}");
            return info;
        }
        catch (Exception ex)
        {
            _log.Warn("Updater", $"Update check failed: {ex.Message}");
            return new UpdateInfo
            {
                IsUpdateAvailable = false,
                CurrentVersion = CurrentVersion,
                LatestVersion = CurrentVersion,
                ReleaseTitle = $"Update check failed: {ex.Message}",
                ReleasePageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases"
            };
        }
    }

    public async Task<(bool Success, string Message, string? ScriptPath)> DownloadAndPrepareUpdateAsync(
        UpdateInfo info,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.ExeDownloadUrl))
        {
            return (false, $"No {BinaryName} asset found in the latest release.", null);
        }

        if (string.IsNullOrWhiteSpace(info.Sha256DownloadUrl))
        {
            return (false, $"Release is missing {ChecksumName} checksum asset. Update aborted for security.", null);
        }

        if (!IsValidSemVer(info.LatestVersion))
        {
            return (false, $"Invalid release version format '{info.LatestVersion}'.", null);
        }

        if (!IsAllowedGitHubDownloadUrl(info.ExeDownloadUrl) || !IsAllowedGitHubDownloadUrl(info.Sha256DownloadUrl))
        {
            return (false, "Release asset URL is not an allowed HTTPS GitHub domain.", null);
        }

        _paths.EnsureDirectories();
        var stagedExe = Path.Combine(_paths.UpdatesDirectory, "staged-update.exe.new");

        progress?.Report("Downloading release executable...");
        using (var resp = await _http.GetAsync(info.ExeDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            var finalUri = resp.RequestMessage?.RequestUri?.AbsoluteUri;
            if (!string.IsNullOrWhiteSpace(finalUri) && !IsAllowedGitHubDownloadUrl(finalUri))
            {
                return (false, "Release binary redirected to an untrusted host.", null);
            }

            if (resp.Content.Headers.ContentLength is long contentLen && contentLen > MaxExeDownloadBytes)
            {
                return (false, "Release binary exceeds maximum allowed size.", null);
            }

            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(stagedExe);
            if (await CopyBoundedAsync(src, dst, MaxExeDownloadBytes, ct).ConfigureAwait(false))
            {
                await dst.DisposeAsync().ConfigureAwait(false);
                try { File.Delete(stagedExe); } catch { }
                return (false, "Release binary exceeds maximum allowed size.", null);
            }
        }

        progress?.Report("Verifying SHA-256 checksum...");
        string shaText;
        using (var shaResp = await _http.GetAsync(info.Sha256DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            shaResp.EnsureSuccessStatusCode();
            var finalShaUri = shaResp.RequestMessage?.RequestUri?.AbsoluteUri;
            if (!string.IsNullOrWhiteSpace(finalShaUri) && !IsAllowedGitHubDownloadUrl(finalShaUri))
            {
                try { File.Delete(stagedExe); } catch { }
                return (false, "SHA-256 checksum redirected to an untrusted host.", null);
            }

            await using var shaStream = await shaResp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var shaMem = new MemoryStream();
            if (await CopyBoundedAsync(shaStream, shaMem, MaxSha256DownloadBytes, ct).ConfigureAwait(false))
            {
                try { File.Delete(stagedExe); } catch { }
                return (false, "SHA-256 checksum file exceeds maximum allowed size.", null);
            }

            shaText = Encoding.UTF8.GetString(shaMem.ToArray());
        }

        var expected = ParseSha256(shaText);
        if (string.IsNullOrWhiteSpace(expected))
        {
            try { File.Delete(stagedExe); } catch { }
            return (false, "Invalid SHA-256 checksum file format.", null);
        }

        var actual = await ComputeSha256Async(stagedExe, ct).ConfigureAwait(false);
        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(stagedExe); } catch { }
            return (false, $"SHA-256 mismatch. Expected {expected}, got {actual}.", null);
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            return (false, "Cannot locate running executable path.", null);
        }

        var backupExe = currentExe + ".bak";
        var scriptPath = Path.Combine(_paths.UpdatesDirectory, "apply-update.ps1");
        var configPath = Path.Combine(_paths.UpdatesDirectory, "apply-update.config.json");

        var configJson = JsonSerializer.Serialize(new
        {
            TargetPid = Environment.ProcessId,
            CurrentExe = currentExe,
            StagedExe = stagedExe,
            BackupExe = backupExe
        });
        await File.WriteAllTextAsync(configPath, configJson, new UTF8Encoding(false), ct).ConfigureAwait(false);

        const string script = """
            $ErrorActionPreference = 'Stop'
            $scriptDir = Split-Path -Parent $PSCommandPath
            $configPath = Join-Path $scriptDir 'apply-update.config.json'
            if (-not (Test-Path -LiteralPath $configPath)) { exit 1 }

            $cfg = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $targetPid = [int]$cfg.TargetPid
            $currentExe = [string]$cfg.CurrentExe
            $stagedExe = [string]$cfg.StagedExe
            $backupExe = [string]$cfg.BackupExe

            try { Wait-Process -Id $targetPid -Timeout 30 -ErrorAction SilentlyContinue } catch { }
            Start-Sleep -Milliseconds 600

            try {
                if (Test-Path -LiteralPath $backupExe) { Remove-Item -LiteralPath $backupExe -Force -ErrorAction SilentlyContinue }
                Move-Item -LiteralPath $currentExe -Destination $backupExe -Force
                Move-Item -LiteralPath $stagedExe -Destination $currentExe -Force

                $newProc = Start-Process -FilePath $currentExe -PassThru
                $startupHealthy = $true
                for ($i = 0; $i -lt 5; $i++) {
                    Start-Sleep -Milliseconds 500
                    if ($null -eq $newProc -or $newProc.HasExited) {
                        $startupHealthy = $false
                        break
                    }
                }

                if ($startupHealthy) {
                    if (Test-Path -LiteralPath $backupExe) { Remove-Item -LiteralPath $backupExe -Force -ErrorAction SilentlyContinue }
                } else {
                    if (Test-Path -LiteralPath $backupExe) {
                        if (Test-Path -LiteralPath $currentExe) { Remove-Item -LiteralPath $currentExe -Force -ErrorAction SilentlyContinue }
                        Move-Item -LiteralPath $backupExe -Destination $currentExe -Force
                        Start-Process -FilePath $currentExe
                    }
                }
            } catch {
                if (Test-Path -LiteralPath $backupExe) {
                    if (Test-Path -LiteralPath $currentExe) { Remove-Item -LiteralPath $currentExe -Force -ErrorAction SilentlyContinue }
                    Move-Item -LiteralPath $backupExe -Destination $currentExe -Force
                }
                if (Test-Path -LiteralPath $currentExe) {
                    Start-Process -FilePath $currentExe
                }
            } finally {
                if (Test-Path -LiteralPath $configPath) { Remove-Item -LiteralPath $configPath -Force -ErrorAction SilentlyContinue }
                if ($PSCommandPath -and (Test-Path -LiteralPath $PSCommandPath)) { Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue }
            }
            """;

        await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(true), ct).ConfigureAwait(false);
        return (true, "Update staged and verified. Ready to restart.", scriptPath);
    }

    public static void CleanupLeftoverBackups(string? processPath = null, string? updatesDirectory = null)
    {
        var exePath = string.IsNullOrWhiteSpace(processPath) ? Environment.ProcessPath : processPath;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            var backupPath = exePath + ".bak";
            if (File.Exists(backupPath))
            {
                try { File.Delete(backupPath); } catch { }
            }
        }

        if (!string.IsNullOrWhiteSpace(updatesDirectory) && Directory.Exists(updatesDirectory))
        {
            var cutoffUtc = DateTime.UtcNow.AddMinutes(-2);
            try
            {
                foreach (var file in Directory.EnumerateFiles(updatesDirectory))
                {
                    var name = Path.GetFileName(file);
                    var isTemp = name.Equals("apply-update.ps1", StringComparison.OrdinalIgnoreCase)
                                 || name.Equals("apply-update.config.json", StringComparison.OrdinalIgnoreCase)
                                 || name.Equals("staged-update.exe.new", StringComparison.OrdinalIgnoreCase);
                    if (isTemp && File.GetLastWriteTimeUtc(file) < cutoffUtc)
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
            catch { }
        }
    }

    public static void LaunchUpdaterScript(string scriptPath)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        Process.Start(psi);
    }

    public static int CompareSemVer(string a, string b)
    {
        var (coreA, preA) = ParseSemVer(a);
        var (coreB, preB) = ParseSemVer(b);

        for (var i = 0; i < 3; i++)
        {
            var cmp = coreA[i].CompareTo(coreB[i]);
            if (cmp != 0) return Math.Sign(cmp);
        }

        var hasPreA = preA.Length > 0;
        var hasPreB = preB.Length > 0;
        if (!hasPreA && !hasPreB) return 0;
        if (!hasPreA) return 1;
        if (!hasPreB) return -1;

        var len = Math.Min(preA.Length, preB.Length);
        for (var i = 0; i < len; i++)
        {
            var idA = preA[i];
            var idB = preB[i];
            if (string.Equals(idA, idB, StringComparison.Ordinal)) continue;

            var isNumA = IsAsciiDigits(idA);
            var isNumB = IsAsciiDigits(idB);
            if (isNumA && isNumB && ulong.TryParse(idA, out var numA) && ulong.TryParse(idB, out var numB))
            {
                var numCmp = numA.CompareTo(numB);
                if (numCmp != 0) return Math.Sign(numCmp);
            }
            else if (isNumA != isNumB)
            {
                return isNumA ? -1 : 1;
            }
            else
            {
                var ordCmp = string.CompareOrdinal(idA, idB);
                if (ordCmp != 0) return Math.Sign(ordCmp);
            }
        }

        return Math.Sign(preA.Length.CompareTo(preB.Length));
    }

    public static string ParseSha256(string shaFileContent)
    {
        if (string.IsNullOrWhiteSpace(shaFileContent)) return string.Empty;
        var token = shaFileContent.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (string.IsNullOrEmpty(token) || !StrictSha256Regex().IsMatch(token)) return string.Empty;
        return token.ToLowerInvariant();
    }

    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task<bool> CopyBoundedAsync(Stream src, Stream dst, long maxBytes, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes) return true;
            await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        return false;
    }

    private static (int[] Core, string[] PreRelease) ParseSemVer(string? version)
    {
        var raw = (version ?? string.Empty).Trim().TrimStart('v', 'V');
        var plusIdx = raw.IndexOf('+');
        if (plusIdx >= 0) raw = raw[..plusIdx];

        string corePart;
        string[] preRelease;
        var dashIdx = raw.IndexOf('-');
        if (dashIdx >= 0)
        {
            corePart = raw[..dashIdx];
            var prePart = raw[(dashIdx + 1)..];
            preRelease = string.IsNullOrWhiteSpace(prePart) ? [] : prePart.Split('.', StringSplitOptions.RemoveEmptyEntries);
        }
        else
        {
            corePart = raw;
            preRelease = [];
        }

        var parts = corePart.Split('.');
        var core = new int[3];
        for (var i = 0; i < 3 && i < parts.Length; i++)
        {
            int.TryParse(parts[i], out core[i]);
        }

        return (core, preRelease);
    }

    private static bool IsAsciiDigits(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (var ch in value)
        {
            if (ch < '0' || ch > '9') return false;
        }
        return true;
    }
}

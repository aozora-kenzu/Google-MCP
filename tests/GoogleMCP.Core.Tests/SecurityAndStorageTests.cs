using GoogleMCP.Core.Models;
using GoogleMCP.Core.Security;
using GoogleMCP.Core.Storage;
using GoogleMCP.Core.SystemServices;
using Xunit;

namespace GoogleMCP.Core.Tests;

public sealed class SecurityAndStorageTests : IDisposable
{
    private readonly string _tempDir;

    public SecurityAndStorageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GoogleMCP_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void DpapiSecretStore_EncryptDecryptRoundTrip_Succeeds()
    {
        const string secret = "gmcp_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
        var encrypted = DpapiSecretStore.Encrypt(secret);

        Assert.StartsWith(DpapiSecretStore.Prefix, encrypted);
        Assert.NotEqual(secret, encrypted);
        Assert.True(DpapiSecretStore.TryDecrypt(encrypted, out var decrypted));
        Assert.Equal(secret, decrypted);

        // Mengenkripsi ciphertext yang sudah terenkripsi tidak boleh double-encrypt
        var reEncrypted = DpapiSecretStore.Encrypt(encrypted);
        Assert.Equal(encrypted, reEncrypted);
    }

    [Fact]
    public void DpapiSecretStore_CorruptPayload_ReturnsFalseGracefully()
    {
        var ok = DpapiSecretStore.TryDecrypt("dpapi:not-valid-base64!!!", out var plain);
        Assert.False(ok);
        Assert.Equal(string.Empty, plain);
    }

    [Fact]
    public void DpapiSecretStore_Mask_RedactsMiddleCharacters()
    {
        Assert.Equal("gmcp_0...DEFG", DpapiSecretStore.Mask("gmcp_0123456789ABCDEFG"));
        Assert.Equal("********", DpapiSecretStore.Mask("shortkey"));
    }

    [Fact]
    public void SecretRedactor_ValidatesApiKeyFormat_AndRedactsSensitiveTokens()
    {
        var validKey = "gmcp_" + new string('A', 43);
        Assert.True(SecretRedactor.IsValidApiKeyFormat(validKey));
        Assert.False(SecretRedactor.IsValidApiKeyFormat("gmcp_too_short"));
        Assert.False(SecretRedactor.IsValidApiKeyFormat("sk-1234567890"));

        var redactor = new SecretRedactor();
        redactor.RegisterSecret("MyCustomSecret#9988");

        var sample = $"Authorization: Bearer {validKey} | ya29.a0AfB_byC1234567890abcdef | GOCSPX-secretValue1234567890 | \"password\":\"SuperSecret123\" | custom=MyCustomSecret%239988";
        var redacted = redactor.Redact(sample);

        Assert.DoesNotContain(validKey, redacted);
        Assert.DoesNotContain("ya29.a0AfB_byC1234567890abcdef", redacted);
        Assert.DoesNotContain("GOCSPX-secretValue1234567890", redacted);
        Assert.DoesNotContain("SuperSecret123", redacted);
        Assert.DoesNotContain("MyCustomSecret%239988", redacted);
        Assert.Contains(SecretRedactor.Replacement, redacted);
    }

    [Fact]
    public void SettingsStore_PersistsDpapiSecrets_AndEnforcesAnimationMutualExclusivity()
    {
        var paths = new PortablePaths(_tempDir);
        var redactor = new SecretRedactor();
        var store = new SettingsStore(paths, redactor);

        var settings = store.Load();
        Assert.True(settings.ForceSmoothAnimations);
        Assert.False(settings.ReducedMotion);
        Assert.Equal(AppSettings.DefaultServerBaseUrl, settings.ServerBaseUrl);

        var apiKey = "gmcp_" + new string('z', 43);
        store.SetApiKey(settings, apiKey);
        store.SetClientSecret(settings, "GOCSPX-test-secret-value-1234");
        settings.ForceSmoothAnimations = true;
        settings.ReducedMotion = true; // Harus dinormalisasi ke false karena ForceSmoothAnimations aktif
        store.Save(settings);

        var rawFile = File.ReadAllText(paths.SettingsFile);
        Assert.DoesNotContain(apiKey, rawFile);
        Assert.DoesNotContain("GOCSPX-test-secret-value-1234", rawFile);

        var reloaded = store.Load();
        Assert.Equal(apiKey, store.GetApiKey(reloaded));
        Assert.Equal("GOCSPX-test-secret-value-1234", store.GetClientSecret(reloaded));
        Assert.True(reloaded.ForceSmoothAnimations);
        Assert.False(reloaded.ReducedMotion);

        // Pastikan secret terdaftar di redactor setelah load
        Assert.Equal("key=[REDACTED]", redactor.Redact($"key={apiKey}"));
    }

    [Fact]
    public void WindowStateService_ClampsOffscreenBounds()
    {
        var clamped = WindowStateService.ClampToVirtualBounds(
            new WindowState { X = -5000, Y = 9999, Width = 300, Height = 200, IsMaximized = true },
            minX: 0, minY: 0, maxX: 1920, maxY: 1080);

        Assert.Equal(940, clamped.Width);
        Assert.Equal(620, clamped.Height);
        Assert.Equal(0, clamped.X);
        Assert.Equal(1080 - 620, clamped.Y);
        Assert.True(clamped.IsMaximized);
    }

    [Fact]
    public void GitHubUpdateService_SemVerShaAndHostValidation_WorkProperly()
    {
        Assert.True(GitHubUpdateService.CompareSemVer("1.1.0", "1.0.0") > 0);
        Assert.True(GitHubUpdateService.CompareSemVer("1.0.0", "1.0.0-beta.1") > 0);
        Assert.Equal(0, GitHubUpdateService.CompareSemVer("v1.0.0", "1.0.0"));

        var validHash = new string('a', 64);
        Assert.Equal(validHash, GitHubUpdateService.ParseSha256($"{validHash}  GoogleMCP.exe\r\n"));
        Assert.Equal(string.Empty, GitHubUpdateService.ParseSha256("not-a-sha256"));

        Assert.Equal("aozora-kenzu", GitHubUpdateService.RepoOwner);
        Assert.Equal("Google-MCP", GitHubUpdateService.RepoName);
        Assert.True(GitHubUpdateService.IsAllowedGitHubDownloadUrl("https://github.com/aozora-kenzu/Google-MCP/releases/download/v1.0.0/GoogleMCP.exe"));
        Assert.True(GitHubUpdateService.IsAllowedGitHubDownloadUrl("https://objects.githubusercontent.com/abc/GoogleMCP.exe"));
        Assert.False(GitHubUpdateService.IsAllowedGitHubDownloadUrl("http://github.com/aozora-kenzu/Google-MCP/GoogleMCP.exe"));
        Assert.False(GitHubUpdateService.IsAllowedGitHubDownloadUrl("https://evil.example.com/GoogleMCP.exe"));
    }
}

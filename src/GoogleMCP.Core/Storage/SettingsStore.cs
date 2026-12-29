using GoogleMCP.Core.Models;
using GoogleMCP.Core.Security;

namespace GoogleMCP.Core.Storage;

// Penyimpanan pengaturan aplikasi portabel lengkap dengan enkripsi DPAPI & sinkronisasi SecretRedactor
public sealed class SettingsStore
{
    private readonly PortablePaths _paths;
    private readonly SecretRedactor _redactor;

    public SettingsStore(PortablePaths paths, SecretRedactor redactor)
    {
        _paths = paths;
        _redactor = redactor;
        _paths.EnsureDirectories();
    }

    public AppSettings Load()
    {
        var settings = JsonFileStore.LoadOrDefault(_paths.SettingsFile, () => new AppSettings());

        if (string.IsNullOrWhiteSpace(settings.ServerBaseUrl))
        {
            settings.ServerBaseUrl = AppSettings.DefaultServerBaseUrl;
        }
        if (settings.LoopbackPort is < 1024 or > 65535)
        {
            settings.LoopbackPort = AppSettings.DefaultLoopbackPort;
        }
        if (string.IsNullOrWhiteSpace(settings.LoopbackPath))
        {
            settings.LoopbackPath = AppSettings.DefaultLoopbackPath;
        }

        // Pastikan saling eksklusif antara ForceSmoothAnimations dan ReducedMotion
        if (settings.ForceSmoothAnimations && settings.ReducedMotion)
        {
            settings.ReducedMotion = false;
        }

        RefreshRedactor(settings);
        return settings;
    }

    public void Save(AppSettings settings)
    {
        // Pastikan saling eksklusif sebelum disimpan
        if (settings.ForceSmoothAnimations && settings.ReducedMotion)
        {
            settings.ReducedMotion = false;
        }

        JsonFileStore.SaveAtomic(_paths.SettingsFile, settings);
        RefreshRedactor(settings);
    }

    public string GetApiKey(AppSettings settings)
        => DpapiSecretStore.Decrypt(settings.EncryptedApiKey);

    public void SetApiKey(AppSettings settings, string? plainApiKey)
    {
        var trimmed = plainApiKey?.Trim() ?? string.Empty;
        settings.EncryptedApiKey = string.IsNullOrEmpty(trimmed)
            ? string.Empty
            : DpapiSecretStore.Encrypt(trimmed);
        RefreshRedactor(settings);
    }

    public string GetClientSecret(AppSettings settings)
        => DpapiSecretStore.Decrypt(settings.EncryptedClientSecret);

    public void SetClientSecret(AppSettings settings, string? plainClientSecret)
    {
        var trimmed = plainClientSecret?.Trim() ?? string.Empty;
        settings.EncryptedClientSecret = string.IsNullOrEmpty(trimmed)
            ? string.Empty
            : DpapiSecretStore.Encrypt(trimmed);
        RefreshRedactor(settings);
    }

    private void RefreshRedactor(AppSettings settings)
    {
        var secrets = new List<string>();
        var apiKey = DpapiSecretStore.Decrypt(settings.EncryptedApiKey);
        if (!string.IsNullOrWhiteSpace(apiKey)) secrets.Add(apiKey);
        var clientSecret = DpapiSecretStore.Decrypt(settings.EncryptedClientSecret);
        if (!string.IsNullOrWhiteSpace(clientSecret)) secrets.Add(clientSecret);
        _redactor.ReplaceRegistered(secrets);
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GoogleMCP.App.Services;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Security;
using GoogleMCP.Core.Services;
using GoogleMCP.Core.Storage;
using GoogleMCP.Core.SystemServices;

namespace GoogleMCP.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    public const string DonateUrl = "https://sociabuzz.com/akz_team/tribe";
    public const string GitHubRepoUrl = "https://github.com/aozora-kenzu/Google-MCP";
    public const string GitHubProfileUrl = "https://github.com/aozora-kenzu";
    public const string WebsiteUrl = "https://botsec.dev";
    public const string TelegramUrl = "https://t.me/AozoraKZ";
    public const string SupportEmail = "aozora@botsec.dev";

    private readonly PortablePaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly GoogleMcpApiClient _apiClient;
    private readonly GoogleOAuthLoopbackService _oauthService;
    private readonly McpRpcClient _mcpClient;
    private readonly GitHubUpdateService _updateService;
    private readonly AppLogService _log;
    private readonly Action _onRequestAppShutdownForUpdate;

    private readonly Dictionary<string, IReadOnlyList<string>> _serverScopeOverrides = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _oauthCts;
    private Func<Task>? _pendingConfirmAction;
    private UpdateInfo? _latestUpdateInfo;

    public Func<string, Task>? CopyToClipboardRequested { get; set; }

    // Metadata statis & runtime untuk dialog About
    public string AppVersion => GitHubUpdateService.CurrentVersion;
    public string AppVersionBadge => $"v{AppVersion}";
    public string AppFolderPath => _paths.AppDirectory;
    public string DataFolderPath => _paths.DataDirectory;

    // Navigasi utama: overview | account | oauth | tester | config | settings
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverviewTab))]
    [NotifyPropertyChangedFor(nameof(IsAccountTab))]
    [NotifyPropertyChangedFor(nameof(IsOAuthTab))]
    [NotifyPropertyChangedFor(nameof(IsTesterTab))]
    [NotifyPropertyChangedFor(nameof(IsConfigTab))]
    [NotifyPropertyChangedFor(nameof(IsSettingsTab))]
    [NotifyPropertyChangedFor(nameof(ActiveSectionTitle))]
    private string _activeTab = "overview";

    public bool IsOverviewTab => ActiveTab == "overview";
    public bool IsAccountTab => ActiveTab == "account";
    public bool IsOAuthTab => ActiveTab == "oauth";
    public bool IsTesterTab => ActiveTab == "tester";
    public bool IsConfigTab => ActiveTab == "config";
    public bool IsSettingsTab => ActiveTab == "settings";

    public string ActiveSectionTitle => ActiveTab switch
    {
        "overview" => "Overview",
        "account" => "Account & API Key",
        "oauth" => "Google BYO OAuth & Products",
        "tester" => "MCP Endpoint Tester",
        "config" => "AI Client Configuration",
        "settings" => "Application Settings",
        _ => "Overview"
    };

    // Status Server & Health
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _busyMessage = string.Empty;
    [ObservableProperty] private bool _serverOnline;
    [ObservableProperty] private string _serverHealthText = "Checking...";
    [ObservableProperty] private string _serverVersion = "-";
    [ObservableProperty] private string _serverBaseUrl = AppSettings.DefaultServerBaseUrl;
    [ObservableProperty] private string _mcpEndpointUrl = "https://google-mcp.botsec.dev/mcp";

    // Status Akun & API Key
    [ObservableProperty] private string _accountEmailInput = string.Empty;
    [ObservableProperty] private string _accountPasswordInput = string.Empty;
    [ObservableProperty] private bool _isRegisterMode = true;
    [ObservableProperty] private bool _hasActiveApiKey;
    [ObservableProperty] private string _signedInEmail = "Not signed in";
    [ObservableProperty] private string _activeApiKeyRaw = string.Empty;
    [ObservableProperty] private bool _revealApiKey;
    [ObservableProperty] private bool _showOneTimeKeyBanner;
    [ObservableProperty] private string _oneTimeKeyBannerTitle = string.Empty;

    public string ActiveApiKeyDisplay => string.IsNullOrWhiteSpace(ActiveApiKeyRaw)
        ? "No API key stored locally"
        : RevealApiKey ? ActiveApiKeyRaw : DpapiSecretStore.Mask(ActiveApiKeyRaw);

    public string AuthModeTitle => IsRegisterMode ? "Create New Account (Register)" : "Recover Existing Account (Login)";
    public string AuthModeDescription => IsRegisterMode
        ? "Creates a new account on the aggregator server and issues a one-time gmcp_ API key."
        : "Issues a fresh API key for your existing record and restores saved Google credentials & tokens. Old API key is revoked immediately.";
    public string AuthSubmitButtonText => IsRegisterMode ? "Register Account" : "Sign In & Recover";

    // Status Koneksi Google & BYO OAuth
    [ObservableProperty] private string _clientIdInput = string.Empty;
    [ObservableProperty] private string _clientSecretInput = string.Empty;
    [ObservableProperty] private bool _revealClientSecret;
    [ObservableProperty] private bool _hasLocalClientSecret;
    [ObservableProperty] private bool _credentialsProvisioned;
    [ObservableProperty] private bool _googleConnected;
    [ObservableProperty] private bool _reconnectRequired;
    [ObservableProperty] private string _connectionBadgeText = "Not Configured";
    [ObservableProperty] private string _connectionBadgeColor = "#7d8590";
    [ObservableProperty] private string _tokenExpirySummary = "No Google token active";
    [ObservableProperty] private string _grantedScopesSummary = "No Google scopes granted yet";
    [ObservableProperty] private bool _isOAuthInProgress;
    [ObservableProperty] private string _oAuthStatusMessage = string.Empty;
    [ObservableProperty] private bool _showGoogleCloudGuide = true;

    // Loopback settings
    [ObservableProperty] private string _loopbackPortText = AppSettings.DefaultLoopbackPort.ToString();
    [ObservableProperty] private string _loopbackPathInput = AppSettings.DefaultLoopbackPath;

    public string LoopbackRedirectUri
    {
        get
        {
            var port = int.TryParse(LoopbackPortText, out var p) && p is >= 1024 and <= 65535
                ? p
                : AppSettings.DefaultLoopbackPort;
            return GoogleOAuthLoopbackService.BuildRedirectUri(port, LoopbackPathInput);
        }
    }

    public int SelectedProductsCount => Products.Count(p => p.IsSelected);
    public int ConnectedProductsCount => Products.Count(p => p.IsConnected);
    public string RequiredScopesPreview
    {
        get
        {
            var selected = Products.Where(p => p.IsSelected).Select(p => p.Id).ToList();
            var scopes = GoogleProductCatalog.CollectScopes(selected, _serverScopeOverrides);
            return scopes.Count == 0
                ? "Select at least one product to calculate required OAuth scopes."
                : string.Join(Environment.NewLine, scopes);
        }
    }

    // MCP Endpoint Tester
    [ObservableProperty] private string _mcpResponseOutput = "// Run initialize, ping, tools/list, or tools/call to inspect /mcp output.";
    [ObservableProperty] private string _mcpLastMeta = "Ready";
    [ObservableProperty] private bool _mcpLastWasError;
    [ObservableProperty] private bool _mcpHasElicitationWarning;
    [ObservableProperty] private McpToolItemViewModel? _selectedMcpTool;
    [ObservableProperty] private string _toolArgumentsJson = "{}";
    [ObservableProperty] private string _toolFilterText = string.Empty;

    // Client Config Generator
    [ObservableProperty] private bool _revealConfigApiKey;
    [ObservableProperty] private string _standardMcpJsonSnippet = string.Empty;
    [ObservableProperty] private string _vsCodeMcpJsonSnippet = string.Empty;
    [ObservableProperty] private string _curlTestSnippet = string.Empty;

    // Application Settings (Animations & Updates)
    [ObservableProperty] private bool _forceSmoothAnimations = true;
    [ObservableProperty] private bool _reducedMotion;
    [ObservableProperty] private bool _checkUpdatesOnStartup = true;

    // Collapsible Live Logs Drawer
    [ObservableProperty] private bool _isLogsPanelOpen;
    [ObservableProperty] private string _logLevelFilter = "ALL"; // ALL | INFO | WARN | ERROR

    // About Modal & Updater
    [ObservableProperty] private bool _isAboutModalOpen;
    [ObservableProperty] private bool _isCheckingUpdates;
    [ObservableProperty] private bool _isDownloadingUpdate;
    [ObservableProperty] private bool _hasUpdateAvailable;
    [ObservableProperty] private string _updateStatusText = "Not checked yet.";
    [ObservableProperty] private string _updateLatestVersionText = string.Empty;

    // Custom Confirmation Modal (menggantikan OS MessageBox)
    [ObservableProperty] private bool _isConfirmModalOpen;
    [ObservableProperty] private string _confirmTitle = string.Empty;
    [ObservableProperty] private string _confirmMessage = string.Empty;
    [ObservableProperty] private string _confirmButtonText = "Confirm";
    [ObservableProperty] private bool _confirmIsDestructive;

    public ObservableCollection<ProductSelectionItem> Products { get; } = [];
    public ObservableCollection<McpToolItemViewModel> DiscoveredTools { get; } = [];
    public ObservableCollection<McpToolItemViewModel> FilteredTools { get; } = [];
    public ObservableCollection<LogItemViewModel> VisibleLogs { get; } = [];
    public ObservableCollection<ToastNotification> Toasts { get; } = [];

    private readonly List<LogItemViewModel> _allLogs = [];

    public MainWindowViewModel(
        PortablePaths paths,
        SettingsStore settingsStore,
        AppSettings settings,
        GoogleMcpApiClient apiClient,
        GoogleOAuthLoopbackService oauthService,
        McpRpcClient mcpClient,
        GitHubUpdateService updateService,
        AppLogService log,
        Action onRequestAppShutdownForUpdate)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _settings = settings;
        _apiClient = apiClient;
        _oauthService = oauthService;
        _mcpClient = mcpClient;
        _updateService = updateService;
        _log = log;
        _onRequestAppShutdownForUpdate = onRequestAppShutdownForUpdate;

        // Muat pengaturan awal
        _serverBaseUrl = settings.ServerBaseUrl;
        _mcpEndpointUrl = string.IsNullOrWhiteSpace(settings.McpUrl)
            ? $"{GoogleMcpApiClient.NormalizeBaseUrl(settings.ServerBaseUrl)}/mcp"
            : settings.McpUrl;
        _accountEmailInput = settings.SavedEmail;
        _signedInEmail = string.IsNullOrWhiteSpace(settings.SavedEmail) ? "Not signed in" : settings.SavedEmail;
        _activeApiKeyRaw = settingsStore.GetApiKey(settings);
        _hasActiveApiKey = !string.IsNullOrWhiteSpace(_activeApiKeyRaw);
        _clientIdInput = settings.ClientId;
        var savedSecret = settingsStore.GetClientSecret(settings);
        _clientSecretInput = savedSecret;
        _hasLocalClientSecret = !string.IsNullOrWhiteSpace(savedSecret);
        _loopbackPortText = settings.LoopbackPort.ToString();
        _loopbackPathInput = settings.LoopbackPath;
        _forceSmoothAnimations = settings.ForceSmoothAnimations;
        _reducedMotion = settings.ReducedMotion;
        _checkUpdatesOnStartup = settings.CheckUpdatesOnStartup;
        _isLogsPanelOpen = settings.LogsPanelOpen;

        // Bangun daftar 9 produk Google Workspace
        var savedSet = new HashSet<string>(settings.SelectedProducts ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var def in GoogleProductCatalog.All)
        {
            var item = new ProductSelectionItem(def, savedSet.Contains(def.Id));
            item.SelectionChanged += OnProductSelectionChanged;
            Products.Add(item);
        }

        // Hubungkan stream live logs
        foreach (var entry in _log.GetRecentEntries())
        {
            AddLogItem(LogItemViewModel.From(entry));
        }
        _log.LogAdded += entry =>
        {
            Dispatcher.UIThread.Post(() => AddLogItem(LogItemViewModel.From(entry)));
        };

        RefreshClientConfigSnippets();
        UpdateConnectionBadge();
    }

    public async Task InitializeOnStartupAsync()
    {
        _log.Info("App", $"GoogleMCP v{AppVersion} started (portable data: {_paths.DataDirectory})");
        await RefreshServerHealthAndInfoAsync(silent: true);

        if (HasActiveApiKey)
        {
            await RefreshStatusAsync(silent: true);
        }

        if (CheckUpdatesOnStartup)
        {
            await CheckUpdatesInternalAsync(silent: true);
        }
    }

    partial void OnActiveApiKeyRawChanged(string value)
    {
        HasActiveApiKey = !string.IsNullOrWhiteSpace(value);
        OnPropertyChanged(nameof(ActiveApiKeyDisplay));
        RefreshClientConfigSnippets();
        UpdateConnectionBadge();
    }

    partial void OnRevealApiKeyChanged(bool value) => OnPropertyChanged(nameof(ActiveApiKeyDisplay));

    partial void OnIsRegisterModeChanged(bool value)
    {
        OnPropertyChanged(nameof(AuthModeTitle));
        OnPropertyChanged(nameof(AuthModeDescription));
        OnPropertyChanged(nameof(AuthSubmitButtonText));
    }

    partial void OnLoopbackPortTextChanged(string value) => OnPropertyChanged(nameof(LoopbackRedirectUri));
    partial void OnLoopbackPathInputChanged(string value) => OnPropertyChanged(nameof(LoopbackRedirectUri));
    partial void OnMcpEndpointUrlChanged(string value) => RefreshClientConfigSnippets();
    partial void OnRevealConfigApiKeyChanged(bool value) => RefreshClientConfigSnippets();
    partial void OnToolFilterTextChanged(string value) => RebuildFilteredTools();
    partial void OnLogLevelFilterChanged(string value) => RebuildVisibleLogs();

    partial void OnForceSmoothAnimationsChanged(bool value)
    {
        if (value && ReducedMotion)
        {
            ReducedMotion = false;
        }
        AppAnimationPolicy.Configure(ForceSmoothAnimations, ReducedMotion);
        PersistSettings();
    }

    partial void OnReducedMotionChanged(bool value)
    {
        if (value && ForceSmoothAnimations)
        {
            ForceSmoothAnimations = false;
        }
        AppAnimationPolicy.Configure(ForceSmoothAnimations, ReducedMotion);
        PersistSettings();
    }

    partial void OnCheckUpdatesOnStartupChanged(bool value) => PersistSettings();
    partial void OnIsLogsPanelOpenChanged(bool value) => PersistSettings();

    private void OnProductSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedProductsCount));
        OnPropertyChanged(nameof(RequiredScopesPreview));
        PersistSettings();
    }

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (!string.IsNullOrWhiteSpace(tab))
        {
            ActiveTab = tab;
        }
    }

    [RelayCommand]
    private void SetAuthMode(string mode)
    {
        IsRegisterMode = string.Equals(mode, "register", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void ToggleRevealApiKey() => RevealApiKey = !RevealApiKey;

    [RelayCommand]
    private void ToggleRevealClientSecret() => RevealClientSecret = !RevealClientSecret;

    [RelayCommand]
    private void ToggleLogsPanel() => IsLogsPanelOpen = !IsLogsPanelOpen;

    [RelayCommand]
    private void ToggleGoogleCloudGuide() => ShowGoogleCloudGuide = !ShowGoogleCloudGuide;

    [RelayCommand]
    private void DismissOneTimeKeyBanner() => ShowOneTimeKeyBanner = false;

    [RelayCommand]
    private void OpenAboutModal() => IsAboutModalOpen = true;

    [RelayCommand]
    private void CloseAboutModal() => IsAboutModalOpen = false;

    [RelayCommand]
    private void SetLogFilter(string level)
    {
        LogLevelFilter = string.IsNullOrWhiteSpace(level) ? "ALL" : level.ToUpperInvariant();
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _log.ClearBuffer();
        _allLogs.Clear();
        VisibleLogs.Clear();
        ShowToast("Live log buffer cleared.", "info");
    }

    [RelayCommand]
    private async Task CopyLogsAsync()
    {
        var text = string.Join(Environment.NewLine, VisibleLogs.Select(l => l.FullLine));
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowToast("No logs to copy.", "warn");
            return;
        }
        await CopyTextAsync(text, "Copied logs to clipboard.");
    }

    [RelayCommand]
    private void SelectAllProducts()
    {
        foreach (var p in Products) p.IsSelected = true;
    }

    [RelayCommand]
    private void ClearProductSelection()
    {
        foreach (var p in Products) p.IsSelected = false;
    }

    [RelayCommand]
    private void SelectCorePresetProducts()
    {
        var core = new HashSet<string>(["drive", "gmail", "docs", "sheets", "calendar"], StringComparer.OrdinalIgnoreCase);
        foreach (var p in Products) p.IsSelected = core.Contains(p.Id);
    }

    // === SERVER HEALTH & STATUS ===

    [RelayCommand]
    private Task RefreshAllAsync() => RefreshAllInternalAsync();

    private async Task RefreshAllInternalAsync()
    {
        await RefreshServerHealthAndInfoAsync(silent: false);
        if (HasActiveApiKey)
        {
            await RefreshStatusAsync(silent: false);
        }
    }

    private async Task RefreshServerHealthAndInfoAsync(bool silent)
    {
        var baseUrl = GoogleMcpApiClient.NormalizeBaseUrl(ServerBaseUrl);
        ServerBaseUrl = baseUrl;
        var health = await _apiClient.GetHealthAsync(baseUrl);

        if (health.Success && health.Data is not null)
        {
            ServerOnline = health.Data.Ok;
            ServerVersion = string.IsNullOrWhiteSpace(health.Data.Version) ? "1.3.0" : health.Data.Version;
            ServerHealthText = $"Online v{ServerVersion} ({health.LatencyMs}ms)";

            var info = await _apiClient.GetServiceInfoAsync(baseUrl);
            if (info.Success && info.Data is not null)
            {
                if (!string.IsNullOrWhiteSpace(info.Data.McpUrl))
                {
                    McpEndpointUrl = info.Data.McpUrl;
                }

                if (info.Data.Products.Count > 0)
                {
                    _serverScopeOverrides.Clear();
                    foreach (var p in info.Data.Products)
                    {
                        if (!string.IsNullOrWhiteSpace(p.Id) && p.Scopes.Count > 0)
                        {
                            _serverScopeOverrides[p.Id] = p.Scopes;
                            var uiItem = Products.FirstOrDefault(x => x.Id.Equals(p.Id, StringComparison.OrdinalIgnoreCase));
                            uiItem?.UpdateScopes(p.Scopes);
                        }
                    }
                    OnPropertyChanged(nameof(RequiredScopesPreview));
                }
            }

            if (!silent)
            {
                ShowToast($"Server online ({ServerVersion}, {health.LatencyMs} ms).", "success");
            }
        }
        else
        {
            ServerOnline = false;
            ServerHealthText = "Offline / Unreachable";
            if (!silent)
            {
                ShowToast($"Server health check failed: {health.ErrorMessage}", "error");
            }
        }
    }

    [RelayCommand]
    private Task RefreshStatusCommandAsync() => RefreshStatusAsync(silent: false);

    private async Task RefreshStatusAsync(bool silent)
    {
        if (!HasActiveApiKey)
        {
            if (!silent) ShowToast("Sign in or register an account first.", "warn");
            return;
        }

        IsBusy = true;
        BusyMessage = "Checking server status...";
        try
        {
            var res = await _apiClient.GetStatusAsync(ServerBaseUrl, ActiveApiKeyRaw);
            if (!res.Success || res.Data is null)
            {
                if (res.StatusCode == 401)
                {
                    ShowToast("API key rejected (401). Sign in again to recover your account.", "error");
                }
                else if (!silent)
                {
                    ShowToast($"Status check failed: {res.ErrorMessage}", "error");
                }
                return;
            }

            ApplyServerStatus(res.Data);
            if (!silent)
            {
                ShowToast("Account & Google connection status synced.", "success");
            }
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    private void ApplyServerStatus(ServerStatusResponse status)
    {
        if (!string.IsNullOrWhiteSpace(status.Email))
        {
            SignedInEmail = status.Email;
            if (string.IsNullOrWhiteSpace(AccountEmailInput)) AccountEmailInput = status.Email;
            _settings.SavedEmail = status.Email;
        }

        if (!string.IsNullOrWhiteSpace(status.McpUrl))
        {
            McpEndpointUrl = status.McpUrl;
            _settings.McpUrl = status.McpUrl;
        }

        CredentialsProvisioned = status.CredentialsConfigured;
        GoogleConnected = status.Connected;
        if (status.Connected)
        {
            ReconnectRequired = false;
        }

        if (!string.IsNullOrWhiteSpace(status.ClientId))
        {
            ClientIdInput = status.ClientId;
            _settings.ClientId = status.ClientId;
        }

        if (status.TokenExpiresAtUtc is DateTimeOffset exp)
        {
            var local = exp.ToLocalTime();
            var remaining = exp - DateTimeOffset.UtcNow;
            TokenExpirySummary = remaining > TimeSpan.Zero
                ? $"{local:yyyy-MM-dd HH:mm} (in {(int)remaining.TotalMinutes}m; server auto-refreshes)"
                : $"{local:yyyy-MM-dd HH:mm} (expired; server auto-refreshes on next MCP call)";
        }
        else
        {
            TokenExpirySummary = status.Connected
                ? "Active (server auto-refreshes access token)"
                : "No Google token stored on server";
        }

        GrantedScopesSummary = status.GrantedScopes.Count > 0
            ? $"{status.GrantedScopes.Count} scope(s) granted"
            : "No Google scopes granted yet";

        if (status.Products.Count > 0)
        {
            var statusMap = status.Products.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var prod in Products)
            {
                if (statusMap.TryGetValue(prod.Id, out var st))
                {
                    prod.IsSelected = st.Selected;
                    prod.IsConnected = st.Connected;
                }
                else
                {
                    prod.IsConnected = false;
                }
            }
        }
        else
        {
            foreach (var prod in Products)
            {
                prod.IsConnected = prod.IsSelected && status.Connected;
            }
        }

        OnPropertyChanged(nameof(SelectedProductsCount));
        OnPropertyChanged(nameof(ConnectedProductsCount));
        UpdateConnectionBadge();
        PersistSettings();
    }

    // === ACCOUNT (REGISTER / LOGIN / ROTATE / LOCAL SIGN OUT) ===

    [RelayCommand]
    private async Task SubmitAuthAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        BusyMessage = IsRegisterMode ? "Registering account..." : "Signing in & recovering account...";
        try
        {
            var baseUrl = GoogleMcpApiClient.NormalizeBaseUrl(ServerBaseUrl);
            var res = IsRegisterMode
                ? await _apiClient.RegisterAsync(baseUrl, AccountEmailInput, AccountPasswordInput)
                : await _apiClient.LoginAsync(baseUrl, AccountEmailInput, AccountPasswordInput);

            if (!res.Success || res.Data is null)
            {
                if (res.StatusCode == 409 && IsRegisterMode)
                {
                    IsRegisterMode = false;
                    ShowToast("Email already registered (409). Switched to Login recovery mode.", "warn");
                }
                else
                {
                    ShowToast(res.ErrorMessage, "error");
                }
                return;
            }

            // Password tidak pernah disimpan ke disk; bersihkan segera dari input
            AccountPasswordInput = string.Empty;

            SignedInEmail = string.IsNullOrWhiteSpace(res.Data.Email) ? AccountEmailInput.Trim() : res.Data.Email;
            McpEndpointUrl = string.IsNullOrWhiteSpace(res.Data.McpUrl) ? $"{baseUrl}/mcp" : res.Data.McpUrl;
            ActiveApiKeyRaw = res.Data.ApiKey;
            RevealApiKey = true;
            ShowOneTimeKeyBanner = true;
            OneTimeKeyBannerTitle = IsRegisterMode
                ? "Account Created - Copy Your One-Time API Key"
                : "Account Recovered - New API Key Issued (Old Key Revoked)";

            _settings.SavedEmail = SignedInEmail;
            _settings.McpUrl = McpEndpointUrl;
            _settingsStore.SetApiKey(_settings, ActiveApiKeyRaw);
            PersistSettings();

            ShowToast(IsRegisterMode
                ? "Account registered and API key encrypted locally (DPAPI)."
                : "Logged in! Record recovered and new API key saved locally.", "success");

            await RefreshStatusAsync(silent: true);
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    [RelayCommand]
    private void RequestRotateApiKey()
    {
        if (!HasActiveApiKey)
        {
            ShowToast("Sign in first before rotating your API key.", "warn");
            return;
        }

        OpenConfirmModal(
            title: "Rotate Active API Key?",
            message: "This immediately revokes your current API key and issues a new one-time gmcp_ key. You will need to update your AI clients (Antigravity, Cursor, Claude, VS Code) with the new key. Your saved Google credentials and tokens will remain intact.",
            confirmLabel: "Rotate API Key",
            isDestructive: true,
            onConfirm: ExecuteRotateApiKeyAsync);
    }

    private async Task ExecuteRotateApiKeyAsync()
    {
        IsBusy = true;
        BusyMessage = "Rotating API key...";
        try
        {
            var res = await _apiClient.RotateApiKeyAsync(ServerBaseUrl, ActiveApiKeyRaw);
            if (!res.Success || res.Data is null || string.IsNullOrWhiteSpace(res.Data.ApiKey))
            {
                ShowToast($"API key rotation failed: {res.ErrorMessage}", "error");
                return;
            }

            ActiveApiKeyRaw = res.Data.ApiKey;
            RevealApiKey = true;
            ShowOneTimeKeyBanner = true;
            OneTimeKeyBannerTitle = "API Key Rotated - Update Your AI Clients Now";

            _settingsStore.SetApiKey(_settings, ActiveApiKeyRaw);
            PersistSettings();
            ShowToast("API key rotated and saved securely with Windows DPAPI.", "success");
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    [RelayCommand]
    private void RequestLocalSignOut()
    {
        OpenConfirmModal(
            title: "Clear Local Session?",
            message: "This removes the locally stored API key and Client Secret from data/settings.json on this PC. Your account and Google tokens on the server remain untouched and can be recovered anytime via Login.",
            confirmLabel: "Clear Local Session",
            isDestructive: true,
            onConfirm: () =>
            {
                ActiveApiKeyRaw = string.Empty;
                ClientSecretInput = string.Empty;
                HasLocalClientSecret = false;
                SignedInEmail = "Not signed in";
                CredentialsProvisioned = false;
                GoogleConnected = false;
                ReconnectRequired = false;
                ShowOneTimeKeyBanner = false;
                foreach (var p in Products) p.IsConnected = false;
                _settings.SavedEmail = string.Empty;
                _settingsStore.SetApiKey(_settings, string.Empty);
                _settingsStore.SetClientSecret(_settings, string.Empty);
                PersistSettings();
                UpdateConnectionBadge();
                ShowToast("Local session cleared from portable storage.", "info");
                return Task.CompletedTask;
            });
    }

    // === GOOGLE BYO OAUTH & CREDENTIALS ===

    [RelayCommand]
    private async Task SaveCredentialsAsync()
    {
        if (IsBusy) return;
        if (!HasActiveApiKey)
        {
            ShowToast("Register or sign in on the Account tab first.", "warn");
            ActiveTab = "account";
            return;
        }

        var selectedIds = Products.Where(p => p.IsSelected).Select(p => p.Id).ToList();
        if (selectedIds.Count == 0)
        {
            ShowToast("Select at least one Google Workspace product.", "warn");
            return;
        }

        IsBusy = true;
        BusyMessage = "Saving BYO OAuth credentials to server...";
        try
        {
            var res = await _apiClient.UpdateCredentialsAsync(
                ServerBaseUrl,
                ActiveApiKeyRaw,
                ClientIdInput,
                ClientSecretInput,
                selectedIds);

            if (!res.Success || res.Data is null)
            {
                ShowToast($"Failed to save credentials: {res.ErrorMessage}", "error");
                return;
            }

            CredentialsProvisioned = true;
            ReconnectRequired = res.Data.ReconnectRequired;
            if (res.Data.ReconnectRequired)
            {
                GoogleConnected = false;
                foreach (var p in Products) p.IsConnected = false;
            }

            _settings.ClientId = ClientIdInput.Trim();
            if (!string.IsNullOrWhiteSpace(ClientSecretInput))
            {
                _settingsStore.SetClientSecret(_settings, ClientSecretInput);
                HasLocalClientSecret = true;
            }
            PersistSettings();
            UpdateConnectionBadge();

            ShowToast(res.Data.ReconnectRequired
                ? "Credentials saved! Client ID or product selection changed - click 'Connect Google' to authorize."
                : "BYO OAuth credentials and selected products saved to server.",
                res.Data.ReconnectRequired ? "warn" : "success");

            await RefreshStatusAsync(silent: true);
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    [RelayCommand]
    private async Task ConnectGoogleAsync()
    {
        if (IsOAuthInProgress || IsBusy) return;
        if (!HasActiveApiKey)
        {
            ShowToast("Register or sign in on the Account tab first.", "warn");
            ActiveTab = "account";
            return;
        }

        var selectedIds = Products.Where(p => p.IsSelected).Select(p => p.Id).ToList();
        if (selectedIds.Count == 0)
        {
            ShowToast("Select at least one Google Workspace product first.", "warn");
            return;
        }

        if (string.IsNullOrWhiteSpace(ClientIdInput) || string.IsNullOrWhiteSpace(ClientSecretInput))
        {
            ShowToast("Enter both Google Client ID and Client Secret locally to complete OAuth 2.0 PKCE token exchange.", "warn");
            return;
        }

        // Pastikan kredensial & pilihan produk tersinkron ke server sebelum Connect Google
        var credRes = await _apiClient.UpdateCredentialsAsync(
            ServerBaseUrl,
            ActiveApiKeyRaw,
            ClientIdInput,
            ClientSecretInput,
            selectedIds);
        if (!credRes.Success)
        {
            ShowToast($"Could not sync credentials to server: {credRes.ErrorMessage}", "error");
            return;
        }

        _settings.ClientId = ClientIdInput.Trim();
        _settingsStore.SetClientSecret(_settings, ClientSecretInput);
        HasLocalClientSecret = true;
        PersistSettings();

        var scopes = GoogleProductCatalog.CollectScopes(selectedIds, _serverScopeOverrides);
        var port = int.TryParse(LoopbackPortText, out var parsedPort) && parsedPort is >= 1024 and <= 65535
            ? parsedPort
            : AppSettings.DefaultLoopbackPort;

        _oauthCts?.Cancel();
        _oauthCts?.Dispose();
        _oauthCts = new CancellationTokenSource();

        IsOAuthInProgress = true;
        OAuthStatusMessage = $"Waiting for Google consent callback on {LoopbackRedirectUri}...";
        try
        {
            var tokenResult = await _oauthService.AuthorizeInteractiveAsync(
                ClientIdInput.Trim(),
                ClientSecretInput.Trim(),
                scopes,
                port,
                LoopbackPathInput,
                onBrowserUrlReady: _ =>
                {
                    Dispatcher.UIThread.Post(() =>
                        OAuthStatusMessage = $"Browser opened. Approve consent to complete loopback callback on {LoopbackRedirectUri}...");
                },
                ct: _oauthCts.Token);

            if (!tokenResult.Success)
            {
                OAuthStatusMessage = tokenResult.ErrorMessage;
                ShowToast(tokenResult.ErrorMessage, "error");
                return;
            }

            OAuthStatusMessage = "Uploading encrypted OAuth tokens to aggregator server...";
            var uploadRes = await _apiClient.UploadTokensAsync(
                ServerBaseUrl,
                ActiveApiKeyRaw,
                tokenResult.RefreshToken,
                tokenResult.AccessToken,
                tokenResult.ExpiresAtEpochSeconds,
                tokenResult.Scopes);

            if (!uploadRes.Success)
            {
                OAuthStatusMessage = $"Token upload failed: {uploadRes.ErrorMessage}";
                ShowToast($"Failed to upload tokens to server: {uploadRes.ErrorMessage}", "error");
                return;
            }

            GoogleConnected = true;
            ReconnectRequired = false;
            OAuthStatusMessage = "Google Workspace connected! Your /mcp endpoint is now live 24/7.";
            ShowToast("Google OAuth connected and tokens stored securely on server!", "success");
            await RefreshStatusAsync(silent: true);
        }
        finally
        {
            IsOAuthInProgress = false;
            UpdateConnectionBadge();
        }
    }

    [RelayCommand]
    private void CancelOAuth()
    {
        if (!IsOAuthInProgress) return;
        _oauthCts?.Cancel();
        OAuthStatusMessage = "Google OAuth login cancelled.";
        ShowToast("Cancelled Google OAuth loopback wait.", "info");
    }

    [RelayCommand]
    private void RequestDeleteCredentials()
    {
        if (!HasActiveApiKey)
        {
            ShowToast("Sign in first.", "warn");
            return;
        }

        OpenConfirmModal(
            title: "Delete Stored Google Credentials?",
            message: "This deletes your Google OAuth Client Secret and refresh/access tokens from the aggregator server. Your account and active API key remain valid so you can re-provision anytime.",
            confirmLabel: "Delete Credentials",
            isDestructive: true,
            onConfirm: ExecuteDeleteCredentialsAsync);
    }

    private async Task ExecuteDeleteCredentialsAsync()
    {
        IsBusy = true;
        BusyMessage = "Deleting credentials on server...";
        try
        {
            var res = await _apiClient.DeleteCredentialsAsync(ServerBaseUrl, ActiveApiKeyRaw);
            if (!res.Success)
            {
                ShowToast($"Delete failed: {res.ErrorMessage}", "error");
                return;
            }

            CredentialsProvisioned = false;
            GoogleConnected = false;
            ReconnectRequired = false;
            TokenExpirySummary = "No Google token active";
            GrantedScopesSummary = "No Google scopes granted yet";
            foreach (var p in Products) p.IsConnected = false;
            UpdateConnectionBadge();
            ShowToast("Google credentials and tokens deleted from server.", "success");
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    // === MCP ENDPOINT TESTER ===

    [RelayCommand]
    private Task TestMcpInitializeAsync() => RunMcpMethodAsync("initialize");

    [RelayCommand]
    private Task TestMcpPingAsync() => RunMcpMethodAsync("ping");

    [RelayCommand]
    private Task TestMcpListToolsAsync() => RunMcpMethodAsync("tools/list");

    [RelayCommand]
    private async Task TestMcpCallToolAsync()
    {
        if (IsBusy) return;
        if (SelectedMcpTool is null)
        {
            ShowToast("Run 'List Tools' and select a tool first.", "warn");
            return;
        }

        IsBusy = true;
        BusyMessage = $"Calling {SelectedMcpTool.Name}...";
        try
        {
            var res = await _mcpClient.CallToolAsync(McpEndpointUrl, ActiveApiKeyRaw, SelectedMcpTool.Name, ToolArgumentsJson);
            ApplyMcpResult(res);
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    private async Task RunMcpMethodAsync(string method)
    {
        if (IsBusy) return;
        if (!HasActiveApiKey)
        {
            ShowToast("Register or sign in first to get an API key.", "warn");
            ActiveTab = "account";
            return;
        }

        IsBusy = true;
        BusyMessage = $"Sending MCP {method}...";
        try
        {
            var res = method switch
            {
                "initialize" => await _mcpClient.InitializeAsync(McpEndpointUrl, ActiveApiKeyRaw),
                "ping" => await _mcpClient.PingAsync(McpEndpointUrl, ActiveApiKeyRaw),
                "tools/list" => await _mcpClient.ListToolsAsync(McpEndpointUrl, ActiveApiKeyRaw),
                _ => await _mcpClient.PingAsync(McpEndpointUrl, ActiveApiKeyRaw)
            };

            ApplyMcpResult(res);

            if (res.Success && method == "tools/list")
            {
                DiscoveredTools.Clear();
                foreach (var t in res.Tools)
                {
                    DiscoveredTools.Add(McpToolItemViewModel.From(t));
                }
                RebuildFilteredTools();
                if (SelectedMcpTool is null && FilteredTools.Count > 0)
                {
                    SelectedMcpTool = FilteredTools[0];
                }
            }
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
        }
    }

    private void ApplyMcpResult(McpRpcResult res)
    {
        McpLastWasError = !res.Success;
        McpHasElicitationWarning = res.HasElicitationPayload;
        McpResponseOutput = string.IsNullOrWhiteSpace(res.FormattedResponse)
            ? res.ErrorMessage
            : res.FormattedResponse;

        var transport = res.WasSseStream ? "SSE" : "JSON";
        McpLastMeta = res.Success
            ? $"{res.Method} OK • HTTP {res.StatusCode} • {transport} • {res.LatencyMs} ms"
            : $"{res.Method} ERROR • HTTP {res.StatusCode} • {res.LatencyMs} ms";

        ShowToast(res.Success
            ? $"MCP {res.Method} succeeded ({res.LatencyMs} ms)."
            : $"MCP {res.Method} failed: {res.ErrorMessage}",
            res.Success ? "success" : "error");
    }

    private void RebuildFilteredTools()
    {
        FilteredTools.Clear();
        var filter = ToolFilterText?.Trim() ?? string.Empty;
        foreach (var tool in DiscoveredTools)
        {
            if (string.IsNullOrEmpty(filter)
                || tool.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || tool.Description.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                FilteredTools.Add(tool);
            }
        }
    }

    // === SETTINGS & CLIPBOARD ===

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        if (!int.TryParse(LoopbackPortText, out var port) || port is < 1024 or > 65535)
        {
            ShowToast("Loopback port must be between 1024 and 65535.", "error");
            return;
        }

        ServerBaseUrl = GoogleMcpApiClient.NormalizeBaseUrl(ServerBaseUrl);
        McpEndpointUrl = $"{ServerBaseUrl}/mcp";
        _settings.ServerBaseUrl = ServerBaseUrl;
        _settings.McpUrl = McpEndpointUrl;
        _settings.LoopbackPort = port;
        _settings.LoopbackPath = string.IsNullOrWhiteSpace(LoopbackPathInput) ? AppSettings.DefaultLoopbackPath : LoopbackPathInput.Trim();
        PersistSettings();
        RefreshClientConfigSnippets();
        ShowToast("Settings saved to data/settings.json.", "success");
        await RefreshServerHealthAndInfoAsync(silent: true);
    }

    [RelayCommand]
    private void ResetServerDefaults()
    {
        ServerBaseUrl = AppSettings.DefaultServerBaseUrl;
        McpEndpointUrl = $"{AppSettings.DefaultServerBaseUrl}/mcp";
        LoopbackPortText = AppSettings.DefaultLoopbackPort.ToString();
        LoopbackPathInput = AppSettings.DefaultLoopbackPath;
        PersistSettings();
        RefreshClientConfigSnippets();
        ShowToast("Restored default aggregator URL and loopback port (8765).", "info");
    }

    [RelayCommand]
    private Task CopyApiKeyAsync()
        => string.IsNullOrWhiteSpace(ActiveApiKeyRaw)
            ? Task.Run(() => Dispatcher.UIThread.Post(() => ShowToast("No API key stored locally.", "warn")))
            : CopyTextAsync(ActiveApiKeyRaw, "API key copied to clipboard.");

    [RelayCommand]
    private Task CopyMcpUrlAsync() => CopyTextAsync(McpEndpointUrl, "MCP endpoint URL copied.");

    [RelayCommand]
    private Task CopyRedirectUriAsync() => CopyTextAsync(LoopbackRedirectUri, "Loopback Redirect URI copied.");

    [RelayCommand]
    private Task CopyStandardConfigAsync()
        => CopyTextAsync(ClientConfigGenerator.BuildStandardMcpServersJson(McpEndpointUrl, ActiveApiKeyRaw, revealSecret: true),
            "Copied standard MCP JSON config (with real API key).");

    [RelayCommand]
    private Task CopyVsCodeConfigAsync()
        => CopyTextAsync(ClientConfigGenerator.BuildVsCodeMcpJson(McpEndpointUrl, ActiveApiKeyRaw, revealSecret: true),
            "Copied VS Code mcp.json config (with real API key).");

    [RelayCommand]
    private Task CopyCurlSnippetAsync()
        => CopyTextAsync(ClientConfigGenerator.BuildCurlTestCommand(McpEndpointUrl, ActiveApiKeyRaw, revealSecret: true),
            "Copied curl test command.");

    [RelayCommand]
    private Task CopyMcpResponseAsync()
        => CopyTextAsync(McpResponseOutput, "MCP response copied to clipboard.");

    [RelayCommand]
    private void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Unable to open URL: {ex.Message}", "error");
        }
    }

    [RelayCommand]
    private void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Unable to open folder: {ex.Message}", "error");
        }
    }

    // === PORTABLE AUTO/MANUAL UPDATER ===

    [RelayCommand]
    private Task CheckForUpdatesAsync() => CheckUpdatesInternalAsync(silent: false);

    private async Task CheckUpdatesInternalAsync(bool silent)
    {
        if (IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        UpdateStatusText = "Checking GitHub Releases...";
        try
        {
            var info = await _updateService.CheckForUpdatesAsync();
            _latestUpdateInfo = info;
            HasUpdateAvailable = info.IsUpdateAvailable;
            UpdateLatestVersionText = $"v{info.LatestVersion}";

            if (info.IsUpdateAvailable)
            {
                UpdateStatusText = $"Update available: v{info.LatestVersion} (current v{info.CurrentVersion})";
                ShowToast($"GoogleMCP v{info.LatestVersion} is available! Open About to update.", "info");
            }
            else
            {
                UpdateStatusText = string.IsNullOrWhiteSpace(info.ReleaseTitle) || info.ReleaseTitle.StartsWith("GoogleMCP", StringComparison.OrdinalIgnoreCase)
                    ? $"Up to date (v{info.CurrentVersion})"
                    : info.ReleaseTitle;
                if (!silent)
                {
                    ShowToast(UpdateStatusText, "info");
                }
            }
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    [RelayCommand]
    private void RequestDownloadAndApplyUpdate()
    {
        if (_latestUpdateInfo is null || !_latestUpdateInfo.IsUpdateAvailable)
        {
            ShowToast("No newer release available.", "info");
            return;
        }

        OpenConfirmModal(
            title: $"Update to GoogleMCP v{_latestUpdateInfo.LatestVersion}?",
            message: "GoogleMCP will download the new portable executable, verify its SHA-256 checksum, safely replace the .exe without touching your data/ folder, and restart automatically.",
            confirmLabel: "Download & Restart",
            isDestructive: false,
            onConfirm: ExecuteUpdateAsync);
    }

    private async Task ExecuteUpdateAsync()
    {
        if (_latestUpdateInfo is null || IsDownloadingUpdate) return;
        IsDownloadingUpdate = true;
        try
        {
            var progress = new Progress<string>(msg => Dispatcher.UIThread.Post(() => UpdateStatusText = msg));
            var (success, message, scriptPath) = await _updateService.DownloadAndPrepareUpdateAsync(_latestUpdateInfo, progress);
            if (!success || string.IsNullOrWhiteSpace(scriptPath))
            {
                UpdateStatusText = message;
                ShowToast(message, "error");
                return;
            }

            UpdateStatusText = "Verified! Restarting GoogleMCP...";
            GitHubUpdateService.LaunchUpdaterScript(scriptPath);
            _onRequestAppShutdownForUpdate();
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    // === CONFIRMATION MODAL ===

    private void OpenConfirmModal(string title, string message, string confirmLabel, bool isDestructive, Func<Task> onConfirm)
    {
        ConfirmTitle = title;
        ConfirmMessage = message;
        ConfirmButtonText = confirmLabel;
        ConfirmIsDestructive = isDestructive;
        _pendingConfirmAction = onConfirm;
        IsConfirmModalOpen = true;
    }

    [RelayCommand]
    private void CancelConfirmModal()
    {
        IsConfirmModalOpen = false;
        _pendingConfirmAction = null;
    }

    [RelayCommand]
    private async Task AcceptConfirmModalAsync()
    {
        var action = _pendingConfirmAction;
        IsConfirmModalOpen = false;
        _pendingConfirmAction = null;
        if (action is not null)
        {
            await action();
        }
    }

    // === HELPERS ===

    public void ShowToast(string message, string kind = "info")
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowToast(message, kind));
            return;
        }

        ToastNotification? toast = null;
        toast = new ToastNotification
        {
            Message = message,
            Kind = kind,
            DismissCommand = new RelayCommand(() => DismissToast(toast))
        };
        Toasts.Add(toast);
        while (Toasts.Count > 4)
        {
            Toasts.RemoveAt(0);
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(4200);
            Dispatcher.UIThread.Post(() => Toasts.Remove(toast));
        });
    }

    [RelayCommand]
    private void DismissToast(ToastNotification? toast)
    {
        if (toast is not null) Toasts.Remove(toast);
    }

    private async Task CopyTextAsync(string text, string successToast)
    {
        if (CopyToClipboardRequested is null) return;
        try
        {
            await CopyToClipboardRequested(text);
            ShowToast(successToast, "success");
        }
        catch (Exception ex)
        {
            ShowToast($"Clipboard error: {ex.Message}", "error");
        }
    }

    private void RefreshClientConfigSnippets()
    {
        StandardMcpJsonSnippet = ClientConfigGenerator.BuildStandardMcpServersJson(McpEndpointUrl, ActiveApiKeyRaw, RevealConfigApiKey);
        VsCodeMcpJsonSnippet = ClientConfigGenerator.BuildVsCodeMcpJson(McpEndpointUrl, ActiveApiKeyRaw, RevealConfigApiKey);
        CurlTestSnippet = ClientConfigGenerator.BuildCurlTestCommand(McpEndpointUrl, ActiveApiKeyRaw, RevealConfigApiKey);
    }

    private void UpdateConnectionBadge()
    {
        if (!HasActiveApiKey)
        {
            ConnectionBadgeText = "Sign In Required";
            ConnectionBadgeColor = "#7d8590";
        }
        else if (ReconnectRequired)
        {
            ConnectionBadgeText = "Reconnect Required";
            ConnectionBadgeColor = "#e3b341";
        }
        else if (GoogleConnected)
        {
            ConnectionBadgeText = "Google Connected";
            ConnectionBadgeColor = "#3fb950";
        }
        else if (CredentialsProvisioned)
        {
            ConnectionBadgeText = "Awaiting Google OAuth";
            ConnectionBadgeColor = "#58a6ff";
        }
        else
        {
            ConnectionBadgeText = "OAuth Not Configured";
            ConnectionBadgeColor = "#d29922";
        }
    }

    private void PersistSettings()
    {
        _settings.ServerBaseUrl = ServerBaseUrl;
        _settings.McpUrl = McpEndpointUrl;
        _settings.ClientId = ClientIdInput.Trim();
        _settings.SelectedProducts = Products.Where(p => p.IsSelected).Select(p => p.Id).ToList();
        if (int.TryParse(LoopbackPortText, out var p) && p is >= 1024 and <= 65535)
        {
            _settings.LoopbackPort = p;
        }
        _settings.LoopbackPath = string.IsNullOrWhiteSpace(LoopbackPathInput) ? AppSettings.DefaultLoopbackPath : LoopbackPathInput.Trim();
        _settings.ForceSmoothAnimations = ForceSmoothAnimations;
        _settings.ReducedMotion = ReducedMotion;
        _settings.CheckUpdatesOnStartup = CheckUpdatesOnStartup;
        _settings.LogsPanelOpen = IsLogsPanelOpen;
        _settingsStore.Save(_settings);
    }

    private void AddLogItem(LogItemViewModel item)
    {
        _allLogs.Add(item);
        if (_allLogs.Count > 500) _allLogs.RemoveAt(0);

        if (MatchesLogFilter(item))
        {
            VisibleLogs.Add(item);
            if (VisibleLogs.Count > 500) VisibleLogs.RemoveAt(0);
        }
    }

    private void RebuildVisibleLogs()
    {
        VisibleLogs.Clear();
        foreach (var item in _allLogs)
        {
            if (MatchesLogFilter(item)) VisibleLogs.Add(item);
        }
    }

    private bool MatchesLogFilter(LogItemViewModel item)
        => LogLevelFilter == "ALL" || item.Level.Equals(LogLevelFilter, StringComparison.OrdinalIgnoreCase);
}

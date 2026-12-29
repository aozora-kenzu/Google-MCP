using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using GoogleMCP.App.Services;
using GoogleMCP.App.ViewModels;
using GoogleMCP.App.Views;
using GoogleMCP.Core.Security;
using GoogleMCP.Core.Services;
using GoogleMCP.Core.Storage;
using GoogleMCP.Core.SystemServices;

namespace GoogleMCP.App;

public sealed class App : Application
{
    private HttpClient? _httpClient;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var paths = new PortablePaths();
            paths.EnsureDirectories();
            GitHubUpdateService.CleanupLeftoverBackups(Environment.ProcessPath, paths.UpdatesDirectory);

            var redactor = new SecretRedactor();
            Program.ActiveRedactor = redactor;

            var log = new AppLogService(paths, redactor);
            var settingsStore = new SettingsStore(paths, redactor);
            var settings = settingsStore.Load();

            AppAnimationPolicy.Configure(settings.ForceSmoothAnimations, settings.ReducedMotion);

            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            var apiClient = new GoogleMcpApiClient(_httpClient, log);
            var oauthService = new GoogleOAuthLoopbackService(_httpClient, log);
            var mcpClient = new McpRpcClient(_httpClient, log);
            var updateService = new GitHubUpdateService(_httpClient, paths, log);
            var windowStateService = new WindowStateService(paths);

            var vm = new MainWindowViewModel(
                paths,
                settingsStore,
                settings,
                apiClient,
                oauthService,
                mcpClient,
                updateService,
                log,
                onRequestAppShutdownForUpdate: () =>
                {
                    Program.InstanceGuard?.ReleaseForRestart();
                    desktop.Shutdown();
                });

            var mainWindow = new MainWindow(vm, windowStateService);
            desktop.MainWindow = mainWindow;

            desktop.Exit += (_, _) =>
            {
                _httpClient?.Dispose();
                Program.InstanceGuard?.Dispose();
            };

            if (Program.InstanceGuard is not null)
            {
                Program.InstanceGuard.ActivateRequested += () =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (mainWindow.WindowState == Avalonia.Controls.WindowState.Minimized)
                        {
                            mainWindow.WindowState = Avalonia.Controls.WindowState.Normal;
                        }
                        mainWindow.Topmost = true;
                        mainWindow.Activate();
                        mainWindow.Topmost = false;
                        vm.ShowToast("GoogleMCP is already running (focused active window).", "info");
                    });
                };
                Program.InstanceGuard.StartListening();
            }

            var captureDir = ResolveScreenshotDir(desktop.Args);
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                mainWindow.Opened += async (_, _) =>
                {
                    await CaptureUiScreenshotsAsync(mainWindow, vm, captureDir);
                    desktop.Shutdown();
                };
            }
            else
            {
                _ = vm.InitializeOnStartupAsync();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static string? ResolveScreenshotDir(string[]? args)
    {
        if (args is null) return null;
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--capture-screenshots", StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static async Task CaptureUiScreenshotsAsync(MainWindow window, MainWindowViewModel vm, string outputDir)
    {
        try
        {
            Directory.CreateDirectory(outputDir);
            window.WindowState = Avalonia.Controls.WindowState.Normal;
            window.Width = 1240;
            window.Height = 800;

            await vm.InitializeOnStartupAsync();
            await Task.Delay(500);

            var shots = new (string Tab, string FileName)[]
            {
                ("overview", "hero-overview.png"),
                ("account", "account-apikey.png"),
                ("oauth", "google-oauth.png"),
                ("tester", "mcp-tester.png")
            };

            foreach (var (tab, file) in shots)
            {
                vm.SelectTabCommand.Execute(tab);
                await Task.Delay(250);
                var size = new PixelSize((int)Math.Max(1, window.Bounds.Width), (int)Math.Max(1, window.Bounds.Height));
                using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
                rtb.Render(window);
                rtb.Save(Path.Combine(outputDir, file), PngBitmapEncoderOptions.Default);
            }
        }
        catch
        {
            // Abaikan error capture agar proses tetap keluar bersih
        }
    }
}

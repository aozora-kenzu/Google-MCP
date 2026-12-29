using Avalonia;
using GoogleMCP.Core.Security;
using GoogleMCP.Core.Storage;
using GoogleMCP.Core.SystemServices;

namespace GoogleMCP.App;

internal static class Program
{
    private static readonly SecretRedactor FallbackRedactor = new();
    private static readonly Lock CrashLogLock = new();

    public static SingleInstanceGuard? InstanceGuard { get; private set; }
    internal static SecretRedactor? ActiveRedactor { get; set; }

    [STAThread]
    public static void Main(string[] args)
    {
        var paths = new PortablePaths();
        paths.EnsureDirectories();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var source = e.IsTerminating
                ? "AppDomain.UnhandledException (Terminating)"
                : "AppDomain.UnhandledException";
            WriteRedactedCrashLog(paths, source, e.ExceptionObject);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            WriteRedactedCrashLog(paths, "TaskScheduler.UnobservedTaskException", e.Exception);
        };

        InstanceGuard = new SingleInstanceGuard(paths.AppDirectory);
        if (!InstanceGuard.IsPrimaryInstance)
        {
            InstanceGuard.NotifyExistingInstance();
            InstanceGuard.Dispose();
            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            WriteRedactedCrashLog(paths, "Main.UI", ex);
            throw;
        }
        finally
        {
            InstanceGuard?.Dispose();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    internal static string RedactText(string? text)
        => (ActiveRedactor ?? FallbackRedactor).Redact(text);

    internal static void WriteRedactedCrashLog(PortablePaths paths, string source, object? exceptionOrObject)
    {
        try
        {
            Directory.CreateDirectory(paths.LogsDirectory);
            var rawDetails = exceptionOrObject switch
            {
                Exception ex => ex.ToString(),
                not null => exceptionOrObject.ToString() ?? "Unknown unhandled exception",
                _ => "Unknown unhandled exception"
            };
            var safeDetails = RedactText(rawDetails);
            var crashLog = Path.Combine(paths.LogsDirectory, "crash.log");
            var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{source}] {safeDetails}{Environment.NewLine}{Environment.NewLine}";
            lock (CrashLogLock)
            {
                File.AppendAllText(crashLog, entry);
            }
        }
        catch
        {
            // Jangan lempar exception baru dari crash logger
        }
    }
}

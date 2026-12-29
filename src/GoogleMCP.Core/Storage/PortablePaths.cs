namespace GoogleMCP.Core.Storage;

// Mengelola seluruh path portabel di folder data/ tepat di sebelah executable (zero Registry, zero %AppData%)
public sealed class PortablePaths
{
    public string AppDirectory { get; }
    public string DataDirectory { get; }
    public string LogsDirectory { get; }
    public string UpdatesDirectory { get; }
    public string SettingsFile { get; }
    public string WindowStateFile { get; }

    public PortablePaths(string? appDirectoryOverride = null)
    {
        AppDirectory = !string.IsNullOrWhiteSpace(appDirectoryOverride)
            ? Path.GetFullPath(appDirectoryOverride)
            : ResolveExecutableDirectory();

        DataDirectory = Path.Combine(AppDirectory, "data");
        LogsDirectory = Path.Combine(DataDirectory, "logs");
        UpdatesDirectory = Path.Combine(DataDirectory, "updates");
        SettingsFile = Path.Combine(DataDirectory, "settings.json");
        WindowStateFile = Path.Combine(DataDirectory, "window-state.json");
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(UpdatesDirectory);
    }

    public string GetDailyLogFile(DateTimeOffset timestamp)
        => Path.Combine(LogsDirectory, $"googlemcp-{timestamp:yyyy-MM-dd}.log");

    private static string ResolveExecutableDirectory()
    {
        var procPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(procPath))
        {
            var hostName = Path.GetFileNameWithoutExtension(procPath);
            if (!hostName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var dir = Path.GetDirectoryName(procPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    return dir;
                }
            }
        }

        return AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}

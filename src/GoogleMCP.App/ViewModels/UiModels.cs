using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using GoogleMCP.Core.Models;

namespace GoogleMCP.App.ViewModels;

// Model item pilihan 9 produk Google Workspace pada layar Overview & OAuth Setup
public sealed partial class ProductSelectionItem : ObservableObject
{
    public string Id { get; }
    public string Label { get; }
    public string NamespacePrefix { get; }
    public string IconName { get; }
    public string Description { get; }
    public string GoogleCloudApiName { get; }
    public string McpServiceHint { get; }
    public IReadOnlyList<string> Scopes { get; private set; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isConnected;

    public string ScopeSummary => string.Join(", ", Scopes.Select(s => s.Replace(GoogleProductCatalog.ScopePrefix, string.Empty, StringComparison.OrdinalIgnoreCase)));
    public string StatusText => IsConnected ? "Connected" : IsSelected ? "Selected" : "Inactive";
    public string StatusColor => IsConnected ? "#3fb950" : IsSelected ? "#58a6ff" : "#7d8590";

    public event Action? SelectionChanged;

    public ProductSelectionItem(GoogleProductDefinition def, bool selected)
    {
        Id = def.Id;
        Label = def.Label;
        NamespacePrefix = def.NamespacePrefix;
        IconName = def.IconName;
        Description = def.Description;
        GoogleCloudApiName = def.GoogleCloudApiName;
        McpServiceHint = def.McpServiceHint;
        Scopes = def.Scopes;
        _isSelected = selected;
    }

    public void UpdateScopes(IReadOnlyList<string> newScopes)
    {
        if (newScopes.Count == 0) return;
        Scopes = newScopes;
        OnPropertyChanged(nameof(Scopes));
        OnPropertyChanged(nameof(ScopeSummary));
    }

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusColor));
        SelectionChanged?.Invoke();
    }

    partial void OnIsConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusColor));
    }
}

// Item toast notifikasi dalam aplikasi (menggantikan MessageBox OS)
public sealed class ToastNotification
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Message { get; init; } = string.Empty;
    public string Kind { get; init; } = "info"; // info, success, warn, error
    public ICommand? DismissCommand { get; init; }

    public string AccentColor => Kind switch
    {
        "success" => "#3fb950",
        "warn" => "#e3b341",
        "error" => "#f85149",
        _ => "#58a6ff"
    };

    public string IconName => Kind switch
    {
        "success" => "check-badge",
        "warn" => "alert",
        "error" => "alert",
        _ => "info"
    };
}

// Item log untuk panel Live Logs collapsible di bagian bawah
public sealed class LogItemViewModel
{
    public string Timestamp { get; init; } = string.Empty;
    public string Level { get; init; } = "INFO";
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string FullLine { get; init; } = string.Empty;

    public string LevelColor => Level switch
    {
        "ERROR" => "#f85149",
        "WARN" => "#e3b341",
        _ => "#58a6ff"
    };

    public static LogItemViewModel From(AppLogEntry entry) => new()
    {
        Timestamp = entry.FormattedTime,
        Level = entry.Level,
        Category = entry.Category,
        Message = entry.Message,
        FullLine = entry.FormattedLine
    };
}

// Item tool hasil panggilan MCP tools/list
public sealed class McpToolItemViewModel
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string ProductNamespace { get; init; } = string.Empty;
    public string InputSchemaPretty { get; init; } = "{}";

    public string DisplayDescription => string.IsNullOrWhiteSpace(Description) ? "No description provided." : Description;

    public static McpToolItemViewModel From(McpToolInfo info) => new()
    {
        Name = info.Name,
        Description = info.Description,
        ProductNamespace = info.ProductNamespace,
        InputSchemaPretty = info.InputSchemaPretty
    };
}

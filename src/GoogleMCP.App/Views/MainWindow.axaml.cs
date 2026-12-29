using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GoogleMCP.App.ViewModels;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.SystemServices;

namespace GoogleMCP.App.Views;

public partial class MainWindow : Window
{
    private readonly WindowStateService _windowStateService;
    private PixelPoint _lastNormalPosition;
    private Size _lastNormalSize = new(1240, 800);

    public MainWindow()
    {
        InitializeComponent();
        _windowStateService = new WindowStateService(new Core.Storage.PortablePaths());
    }

    public MainWindow(MainWindowViewModel viewModel, WindowStateService windowStateService)
    {
        InitializeComponent();
        _windowStateService = windowStateService;
        DataContext = viewModel;

        viewModel.CopyToClipboardRequested = async text =>
        {
            if (Clipboard is not null)
            {
                await Clipboard.SetTextAsync(text);
            }
        };

        RestoreWindowState();

        PositionChanged += (_, _) => CaptureNormalBounds();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty || e.Property == WindowStateProperty)
            {
                CaptureNormalBounds();
            }
        };
        Closing += (_, _) => SaveWindowState();
    }

    private void RestoreWindowState()
    {
        try
        {
            var saved = _windowStateService.Load();
            var screens = Screens.All;
            if (screens.Count > 0)
            {
                double minX = screens.Min(s => (double)s.WorkingArea.X);
                double minY = screens.Min(s => (double)s.WorkingArea.Y);
                double maxX = screens.Max(s => (double)(s.WorkingArea.X + s.WorkingArea.Width));
                double maxY = screens.Max(s => (double)(s.WorkingArea.Y + s.WorkingArea.Height));
                saved = WindowStateService.ClampToVirtualBounds(saved, minX, minY, maxX, maxY);
            }

            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = saved.Width;
            Height = saved.Height;
            Position = new PixelPoint((int)Math.Round(saved.X), (int)Math.Round(saved.Y));
            _lastNormalPosition = Position;
            _lastNormalSize = new Size(Width, Height);

            if (saved.IsMaximized)
            {
                WindowState = Avalonia.Controls.WindowState.Maximized;
            }
        }
        catch
        {
            // Gunakan posisi default CenterScreen bila pemulihan state gagal
        }
    }

    private void CaptureNormalBounds()
    {
        if (WindowState == Avalonia.Controls.WindowState.Normal && Bounds.Width >= MinWidth && Bounds.Height >= MinHeight)
        {
            _lastNormalPosition = Position;
            _lastNormalSize = new Size(Bounds.Width, Bounds.Height);
        }
    }

    private void SaveWindowState()
    {
        try
        {
            CaptureNormalBounds();
            var state = new Core.Models.WindowState
            {
                X = _lastNormalPosition.X,
                Y = _lastNormalPosition.Y,
                Width = _lastNormalSize.Width > 0 ? _lastNormalSize.Width : Width,
                Height = _lastNormalSize.Height > 0 ? _lastNormalSize.Height : Height,
                IsMaximized = WindowState == Avalonia.Controls.WindowState.Maximized
            };
            _windowStateService.Save(state);
        }
        catch
        {
            // Abaikan error tulis window-state saat shutdown
        }
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is not Button)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        ToggleMaximizeRestore();
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
        => WindowState = Avalonia.Controls.WindowState.Minimized;

    private void OnMaximizeRestoreClick(object? sender, RoutedEventArgs e)
        => ToggleMaximizeRestore();

    private void OnCloseClick(object? sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximizeRestore()
    {
        WindowState = WindowState == Avalonia.Controls.WindowState.Maximized
            ? Avalonia.Controls.WindowState.Normal
            : Avalonia.Controls.WindowState.Maximized;
    }
}

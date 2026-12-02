using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Platform;
using MyrkgardCompanion.App.ViewModels;

namespace MyrkgardCompanion.App.Views;

/// <summary>Janela de eventos (Fenda, cerco, chefes do Abismo e de campo).</summary>
public partial class EventsWindow : Window, IOverlayHostWindow
{
    private readonly OsdWindowSupport _osd;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public OsdWindowSupport Osd => _osd;

    public EventsWindow()
    {
        InitializeComponent();
        _osd = new OsdWindowSupport(this);
        _timer.Tick += (_, _) => (DataContext as EventsViewModel)?.Refresh();
        Opened += (_, _) => { (DataContext as EventsViewModel)?.Refresh(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e) => _osd.BeginMove(e);
    private void OnResizePointerPressed(object? sender, PointerPressedEventArgs e) => _osd.BeginResize(e);
    private void OnPointerMovedDrag(object? sender, PointerEventArgs e) => _osd.OnPointerMoved(e);
    private void OnPointerReleasedDrag(object? sender, PointerReleasedEventArgs e) => _osd.OnPointerReleased(e);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}

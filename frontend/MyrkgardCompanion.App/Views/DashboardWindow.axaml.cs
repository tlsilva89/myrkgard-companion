using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Layout;
using MyrkgardCompanion.App.ViewModels;

namespace MyrkgardCompanion.App.Views;

/// <summary>Janela principal do Myrkgard (estado, configurações, sobre).</summary>
public partial class DashboardWindow : Window
{
    private readonly OsdWindowSupport _osd;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public DashboardWindow()
    {
        InitializeComponent();
        // Janela normal (não é overlay): mesmo suporte só para arrastar sem decoração do sistema.
        _osd = new OsdWindowSupport(this);
        _timer.Tick += (_, _) => (DataContext as DashboardViewModel)?.Refresh();
        Opened += (_, _) => { (DataContext as DashboardViewModel)?.Refresh(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e) => _osd.BeginMove(e);
    private void OnPointerMovedDrag(object? sender, PointerEventArgs e) => _osd.OnPointerMoved(e);
    private void OnPointerReleasedDrag(object? sender, PointerReleasedEventArgs e) => _osd.OnPointerReleased(e);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}

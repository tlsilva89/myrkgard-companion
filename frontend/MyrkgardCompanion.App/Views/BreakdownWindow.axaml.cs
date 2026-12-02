using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyrkgardCompanion.App.Core.Platform;

namespace MyrkgardCompanion.App.Views;

/// <summary>Detalhamento por skill de um jogador (abre ao clicar numa linha do overlay).</summary>
public partial class BreakdownWindow : Window, IOverlayHostWindow
{
    private readonly OsdWindowSupport _osd;

    public OsdWindowSupport Osd => _osd;

    public BreakdownWindow()
    {
        InitializeComponent();
        _osd = new OsdWindowSupport(this);
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e) => _osd.BeginMove(e);
    private void OnResizePointerPressed(object? sender, PointerPressedEventArgs e) => _osd.BeginResize(e);
    private void OnPointerMovedDrag(object? sender, PointerEventArgs e) => _osd.OnPointerMoved(e);
    private void OnPointerReleasedDrag(object? sender, PointerReleasedEventArgs e) => _osd.OnPointerReleased(e);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}

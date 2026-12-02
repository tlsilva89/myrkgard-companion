using System.ComponentModel;
using AionFlex.Core.Interfaces;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.Hosting;
using AionFlex.Linux.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AionFlex.Linux.App.Views;

/// <summary>
/// Overlay de DPS do Myrkgard. Porta do OverlayWindow.xaml.cs original (WS_EX_LAYERED|TRANSPARENT|NOACTIVATE +
/// TopmostKeeper) para X11/XWayland via <see cref="OsdWindowSupport"/>. Posição, tamanho, trava e transparência
/// são lembrados (OverlaySettingsStore).
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly OsdWindowSupport _osd;
    private readonly OverlaySettingsStore? _settings;
    private readonly ISkillIconService? _icons;
    private readonly EventsService? _events;
    private readonly KiskTimersService? _timers;
    private readonly CustomEventsStore? _custom;
    private readonly Dictionary<int, BreakdownWindow> _breakdowns = new();
    private EventsWindow? _eventsWindow;
    private readonly DispatcherTimer _saveDebounce = new() { Interval = TimeSpan.FromMilliseconds(800) };

    public OverlayWindow() : this(null, null, null, null, null) { }

    public OverlayWindow(OverlaySettingsStore? settings, ISkillIconService? icons, EventsService? events,
        KiskTimersService? timers, CustomEventsStore? custom)
    {
        _timers = timers;
        _custom = custom;
        _settings = settings;
        _icons = icons;
        _events = events;
        InitializeComponent();
        _osd = new OsdWindowSupport(this);
        RestoreBounds();

        _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); SaveBounds(); };
        PositionChanged += (_, _) => { _saveDebounce.Stop(); _saveDebounce.Start(); };
        Opened += (_, _) => { Console.WriteLine("[overlay] " + _osd.Describe()); ApplyInputRegion(); };
        SizeChanged += (_, _) => { ApplyInputRegion(); _saveDebounce.Stop(); _saveDebounce.Start(); };
        Closing += (_, _) =>
        {
            SaveBounds();
            foreach (var w in _breakdowns.Values.ToList()) w.Close();
            _eventsWindow?.Close();
        };
        DataContextChanged += (_, _) => AttachViewModel();
    }

    private OverlayViewModel? Vm => DataContext as OverlayViewModel;
    private bool Locked => Vm?.IsLocked ?? false;

    private void AttachViewModel()
    {
        if (Vm is not { } vm) return;
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.BreakdownRequested += (_, row) => OpenBreakdown(vm, row);
        vm.EventsRequested += (_, _) => OpenEvents();
    }

    private void OpenEvents()
    {
        if (_events is null || _settings is null || _timers is null || _custom is null) return;
        if (_eventsWindow is not null) { _eventsWindow.Activate(); return; }
        _eventsWindow = new EventsWindow { DataContext = new EventsViewModel(_events, _timers!, _custom!, _settings) };
        var x = Position.X + (int)(Bounds.Width * RenderScaling) - 6;
        var screen = Screens.ScreenFromWindow(this)?.WorkingArea;
        if (screen is { } area && x + 340 * RenderScaling > area.Right)
            x = Position.X - (int)(340 * RenderScaling) + 6;
        _eventsWindow.Position = new PixelPoint(x, Position.Y);
        _eventsWindow.Closed += (_, _) => _eventsWindow = null;
        _eventsWindow.Show();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverlayViewModel.IsLocked))
            Dispatcher.UIThread.Post(ApplyInputRegion, DispatcherPriority.Render);
    }

    /// <summary>Travado: só o botão de cadeado recebe mouse; o resto atravessa para o jogo.</summary>
    private void ApplyInputRegion() =>
        _osd.SetClickableOnly(Locked ? [this.FindControl<Button>("LockButton")!] : null);

    // ---- detalhamento por skill ------------------------------------------------------------------

    private void OpenBreakdown(OverlayViewModel vm, PlayerRowViewModel row)
    {
        if (_icons is null) return;
        if (_breakdowns.TryGetValue(row.PlayerId, out var existing))
        {
            existing.Activate();
            return;
        }
        var window = new BreakdownWindow { DataContext = new BreakdownViewModel(vm, _icons, row) };
        // Abre ao lado do overlay (à direita; à esquerda se não couber na tela)
        var screen = Screens.ScreenFromWindow(this)?.WorkingArea;
        var x = Position.X + (int)(Bounds.Width * RenderScaling) - 6;
        if (screen is { } area && x + 380 * RenderScaling > area.Right)
            x = Position.X - (int)(380 * RenderScaling) + 6;
        window.Position = new PixelPoint(x, Position.Y + 30 * _breakdowns.Count);
        window.Closed += (_, _) =>
        {
            _breakdowns.Remove(row.PlayerId);
            (window.DataContext as IDisposable)?.Dispose();
        };
        _breakdowns[row.PlayerId] = window;
        window.Show();
    }

    private void OnRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((sender as Control)?.DataContext is PlayerRowViewModel row)
            Vm?.OpenBreakdownCommand.Execute(row);
    }

    // ---- posição / tamanho -----------------------------------------------------------------------

    private void RestoreBounds()
    {
        if (_settings?.Current is not { } s) return;
        Width = Math.Max(MinWidth, s.Width);
        Height = Math.Max(MinHeight, s.Height);
        if (s.X is { } x && s.Y is { } y) Position = new PixelPoint(x, y);
    }

    private void SaveBounds()
    {
        if (_settings is null) return;
        var s = _settings.Current;
        s.X = Position.X;
        s.Y = Position.Y;
        s.Width = Width;
        s.Height = Height;
        _settings.Save();
    }

    // ---- arrastar / redimensionar ----------------------------------------------------------------

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!Locked) _osd.BeginMove(e);
    }

    private void OnResizePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!Locked) _osd.BeginResize(e);
    }

    private void OnDragPointerMoved(object? sender, PointerEventArgs e) => _osd.OnPointerMoved(e);

    private void OnResizePointerMoved(object? sender, PointerEventArgs e) => _osd.OnPointerMoved(e);

    private void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_osd.OnPointerReleased(e)) SaveBounds();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}

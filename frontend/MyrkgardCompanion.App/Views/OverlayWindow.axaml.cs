using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Reactive;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.App.Core.Platform;
using MyrkgardCompanion.App.ViewModels;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.App.Views;

/// <summary>Overlay de DPS do Myrkgard Companion com suporte OSD/click-through (X11/XWayland e Windows).</summary>
public partial class OverlayWindow : Window, IOverlayHostWindow
{
    private readonly OsdWindowSupport _osd;
    private readonly OverlaySettingsStore? _settings;
    private readonly ISkillIconService? _icons;
    private readonly EventsService? _events;
    private readonly IKiskTimersClient? _timers;
    private readonly CustomEventsStore? _custom;
    private readonly Dictionary<int, BreakdownWindow> _breakdowns = new();
    private EventsWindow? _eventsWindow;
    private readonly DispatcherTimer _saveDebounce = new() { Interval = TimeSpan.FromMilliseconds(800) };

    public OverlayWindow() : this(null, null, null, null, null) { }

    public OsdWindowSupport Osd => _osd;

    public OverlayWindow(OverlaySettingsStore? settings, ISkillIconService? icons, EventsService? events,
        IKiskTimersClient? timers, CustomEventsStore? custom)
    {
        _timers = timers;
        _custom = custom;
        _settings = settings;
        _icons = icons;
        _events = events;
        InitializeComponent();
        _osd = new OsdWindowSupport(this);
        RestoreBounds();

        // Travado, os botões vizinhos somem e o cadeado muda de lugar depois do Opened:
        // a ilha clicável acompanha o retângulo real do botão.
        var lockButton = this.FindControl<Button>("LockButton");
        if (lockButton is not null)
            lockButton.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty || e.Property == IsVisibleProperty) ApplyInputRegion();
            };

        _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); SaveBounds(); };
        PositionChanged += (_, _) =>
        {
            // Reposicionamento do gerenciador de janelas (Show depois do Alt+Tab) não vira posição salva.
            if (_osd.IsSettlingPosition || !IsVisible) return;
            _saveDebounce.Stop();
            _saveDebounce.Start();
        };
        // A altura útil só existe depois que o layout roda: acompanhar o Bounds da área das linhas é o
        // que dá o número certo de linhas (SizeChanged da janela chega cedo demais, com altura zero).
        var rowsArea = this.FindControl<Panel>("RowsArea");
        rowsArea?.GetObservable(BoundsProperty).Subscribe(new AnonymousObserver<Rect>(_ => ApplyResponsiveLayout()));

        var firstOpen = true;
        Opened += (_, _) =>
        {
            // Opened dispara a cada Show (o overlay some e volta com o foco do jogo).
            if (firstOpen)
            {
                firstOpen = false;
                Console.WriteLine("[overlay] " + _osd.Describe());
                // Sem posição salva, a primeira escolhida pelo gerenciador de janelas vira a desejada.
                if (_settings?.Current is not { X: not null, Y: not null }) _osd.RememberPosition();
            }
            ApplyInputRegion();
            ApplyResponsiveLayout();
        };
        SizeChanged += (_, _) =>
        {
            ApplyInputRegion();
            ApplyResponsiveLayout();
            _saveDebounce.Stop();
            _saveDebounce.Start();
        };
        Closing += (_, _) =>
        {
            SaveBounds();
            foreach (var w in _breakdowns.Values.ToList()) w.Close();
            _eventsWindow?.Close();
        };
        DataContextChanged += (_, _) => AttachViewModel();
    }

    /// <summary>
    /// Devolve o overlay ao tamanho e à posição padrão. Serve quando ele acaba fora da área visível
    /// (monitor desligado, resolução trocada) e não dá mais para arrastá-lo de volta.
    /// </summary>
    public void ResetBounds()
    {
        Width = 360;
        Height = 280;
        var tela = Screens.ScreenFromWindow(this)?.WorkingArea ?? Screens.Primary?.WorkingArea;
        var destino = tela is { } area
            ? new PixelPoint(area.X + 80, area.Y + 120)
            : new PixelPoint(80, 120);

        _osd.SetWantedPosition(destino);
        Position = destino;
        SaveBounds();
    }

    /// <summary>Janela filha do overlay aberta (detalhamento, eventos): também só aparece com o jogo em foco.</summary>
    public event EventHandler<Window>? CompanionWindowOpened;

    /// <summary>Mostra/esconde o overlay e as janelas filhas juntos (regra: só com o AION 2 em foco).</summary>
    public void SetGameVisible(bool visible)
    {
        var windows = new List<Window> { this };
        windows.AddRange(_breakdowns.Values);
        if (_eventsWindow is not null) windows.Add(_eventsWindow);
        foreach (var w in windows)
        {
            var osd = (w as IOverlayHostWindow)?.Osd;
            if (visible && !w.IsVisible)
            {
                if (osd is not null) osd.ShowKeepingPosition();
                else w.Show();
            }
            else if (!visible && w.IsVisible)
            {
                if (osd is not null) osd.HideKeepingPosition();
                else w.Hide();
            }
        }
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
        CompanionWindowOpened?.Invoke(this, _eventsWindow);
        _eventsWindow.Show();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverlayViewModel.IsLocked))
            Dispatcher.UIThread.Post(ApplyInputRegion, DispatcherPriority.Render);
    }

    /// <summary>Travado: só o botão de cadeado recebe mouse; o resto atravessa para o jogo.</summary>
    /// <summary>Repassa o tamanho disponível ao view model, que decide linhas e colunas visíveis.</summary>
    private void ApplyResponsiveLayout()
    {
        if (Vm is not { } vm) return;

        var area = this.FindControl<Panel>("RowsArea");

        // O medidor vem primeiro: o aviso de chefe cede altura até caberem duas linhas inteiras. Sem
        // isto, numa janela baixa o aviso ocupava tudo e sobrava meia linha cortada no rodapé.
        if (this.FindControl<ScrollViewer>("BannerArea") is { IsVisible: true } banner && area is not null)
        {
            var moldura = Bounds.Height - area.Bounds.Height - banner.Bounds.Height;   // cabeçalho + rodapé
            var tetoDoAviso = Bounds.Height - moldura - 2 * OverlayViewModel.RowPitch;
            banner.MaxHeight = Math.Max(0, tetoDoAviso);
        }

        vm.ApplyLayout(area?.Bounds.Height ?? 0, Bounds.Width);
    }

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
        CompanionWindowOpened?.Invoke(this, window);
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
        if (s.X is not { } x || s.Y is not { } y) return;
        var position = new PixelPoint(x, y);
        Position = position;
        // Posição desejada, para repor depois de cada Show: o KWin recentra a janela OSD ao mapeá-la.
        _osd.SetWantedPosition(position);
    }

    private void SaveBounds()
    {
        if (_settings is null || _osd.IsSettlingPosition) return;
        var s = _settings.Current;
        // A posição do usuário, não a que o gerenciador de janelas por acaso deu à janela.
        s.X = _osd.WantedPosition.X;
        s.Y = _osd.WantedPosition.Y;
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

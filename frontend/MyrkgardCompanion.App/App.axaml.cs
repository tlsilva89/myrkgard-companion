using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.App.Core.Services;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.App.ViewModels;
using MyrkgardCompanion.App.Views;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Infrastructure;

namespace MyrkgardCompanion.App;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _services;
    private OverlayWindow? _overlay;
    private DashboardWindow? _dashboard;
    private TrayIcon? _tray;
    private NativeMenuItem? _overlayTrayItem;
    private GameFocusWatcher? _focus;
    private bool _hiddenByUser;
    private bool _isShuttingDown;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var opts = AppOptions.Current;
        var services = new ServiceCollection();
        services.AddLogging(b => b.ClearProviders()
            .SetMinimumLevel(opts.Verbose ? LogLevel.Debug : LogLevel.Information)
            .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; }));

        services.AddMyrkgardBackend();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<ClipboardService>();
        services.AddSingleton<OverlaySettingsStore>();
        services.AddSingleton<CustomEventsStore>();
        services.AddSingleton<EventsViewModel>();
        services.AddSingleton<ScheduleViewModel>();
        services.AddSingleton<PetsViewModel>();
        services.AddSingleton<OverlayViewModel>();
        services.AddSingleton<FightsViewModel>();
        services.AddSingleton<TrainingViewModel>();
        services.AddSingleton<DashboardViewModel>();

        _services = services.BuildServiceProvider();
        GameDataBootstrap.LoadGameDataAsync(_services).GetAwaiter().GetResult();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var overlayVm = _services.GetRequiredService<OverlayViewModel>();
            var dashboardVm = _services.GetRequiredService<DashboardViewModel>();

            _overlay = new OverlayWindow(
                _services.GetRequiredService<OverlaySettingsStore>(),
                _services.GetRequiredService<ISkillIconService>(),
                _services.GetRequiredService<EventsService>(),
                _services.GetRequiredService<IKiskTimersClient>(),
                _services.GetRequiredService<CustomEventsStore>()) { DataContext = overlayVm };

            _dashboard = new DashboardWindow { DataContext = dashboardVm };
            _dashboard.Closing += (_, e) =>
            {
                if (_isShuttingDown) return;
                // Fechar o painel principal minimiza para a bandeja (o overlay continua rodando)
                e.Cancel = true;
                _dashboard.Hide();
            };

            overlayVm.DashboardRequested += (_, _) => ShowDashboard();
            dashboardVm.ToggleOverlayRequested += (_, _) => ToggleOverlayVisibility();

            // A janela desktop principal abre de imediato (para segunda tela), junto com o overlay do jogo.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = _dashboard;
            desktop.ShutdownRequested += (_, _) => Shutdown();

            BuildTray(desktop);
            BuildFocusWatcher();
            overlayVm.Start(opts.Demo);
            _overlay.Show();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ToggleOverlayVisibility()
    {
        if (_overlay is null) return;
        if (_overlay.IsVisible)
        {
            _overlay.Hide();
            _hiddenByUser = true;
        }
        else
        {
            _overlay.Show();
            _hiddenByUser = false;
        }
        SyncOverlayVisibilityUi();
    }

    private void SyncOverlayVisibilityUi()
    {
        var visible = _overlay?.IsVisible ?? false;
        if (_overlayTrayItem is not null)
            _overlayTrayItem.Header = visible ? "Esconder overlay" : "Mostrar overlay";
        if (_services?.GetService<DashboardViewModel>() is { } dvm)
            dvm.IsOverlayVisible = visible;
    }

    private void BuildTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _overlayTrayItem = new NativeMenuItem("Esconder overlay");
        _overlayTrayItem.Click += (_, _) => ToggleOverlayVisibility();

        var dashboardItem = new NativeMenuItem("Abrir Myrkgard Companion");
        dashboardItem.Click += (_, _) => ShowDashboard();

        var eventsItem = new NativeMenuItem("Eventos…");
        eventsItem.Click += (_, _) =>
        {
            ShowDashboard();
            if (_services?.GetService<DashboardViewModel>() is { } dvm) dvm.Section = "schedule";
        };

        var resetItem = new NativeMenuItem("Zerar medidor");
        resetItem.Click += (_, _) => _services?.GetService<OverlayViewModel>()?.ResetCommand.Execute(null);

        var quitItem = new NativeMenuItem("Sair");
        quitItem.Click += (_, _) => { Shutdown(); desktop.Shutdown(); };

        _tray = new TrayIcon
        {
            ToolTipText = "Myrkgard Companion",
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://MyrkgardCompanion/Assets/myrkgard.png"))),
            Menu = new NativeMenu { dashboardItem, _overlayTrayItem, eventsItem, new NativeMenuItemSeparator(), resetItem, quitItem },
        };
        _tray.Clicked += (_, _) => ShowDashboard();
        TrayIcon.SetIcons(this, new TrayIcons { _tray });
    }

    /// <summary>
    /// Só o overlay acompanha o foco do jogo (some no Alt+Tab); a janela desktop principal permanece
    /// sempre visível na segunda tela.
    /// </summary>
    private void BuildFocusWatcher()
    {
        if (_services is null || _overlay is null) return;
        var settings = _services.GetRequiredService<OverlaySettingsStore>();
        _focus = new GameFocusWatcher();
        _focus.Track(_overlay);
        _focus.FocusChanged += (_, focused) =>
        {
            if (!settings.Current.HideWhenUnfocused || _hiddenByUser || _overlay is null) return;
            if (focused) _overlay.Show(); else _overlay.Hide();
            SyncOverlayVisibilityUi();
        };
        _focus.Start();
    }

    private void ShowDashboard()
    {
        if (_dashboard is null) return;
        if (!_dashboard.IsVisible) _dashboard.Show();
        if (_dashboard.WindowState == WindowState.Minimized) _dashboard.WindowState = WindowState.Normal;
        _dashboard.Activate();
    }

    private void Shutdown()
    {
        _isShuttingDown = true;
        _services?.GetService<OverlayViewModel>()?.Dispose();
        _focus?.Dispose();
        _tray?.Dispose();
        _overlay?.Close();
        _dashboard?.Close();
        _services?.Dispose();
    }
}

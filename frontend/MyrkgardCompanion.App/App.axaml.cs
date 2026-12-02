using AionFlex.Core.Interfaces;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.App.ViewModels;
using AionFlex.Linux.App.Views;
using AionFlex.Linux.Hosting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.App;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _services;
    private OverlayWindow? _overlay;
    private DashboardWindow? _dashboard;
    private TrayIcon? _tray;
    private GameFocusWatcher? _focus;
    private bool _hiddenByUser;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var opts = AppOptions.Current;
        var services = new ServiceCollection();
        services.AddLogging(b => b.ClearProviders()
            .SetMinimumLevel(opts.Verbose ? LogLevel.Debug : LogLevel.Information)
            .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; }));
        services.AddAionFlexPipeline();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<OverlaySettingsStore>();
        services.AddSingleton<CustomEventsStore>();
        services.AddSingleton<ScheduleViewModel>();
        services.AddSingleton<PetsViewModel>();
        services.AddSingleton<OverlayViewModel>();
        services.AddSingleton<DashboardViewModel>();
        _services = services.BuildServiceProvider();
        // Dados de jogo (nomes de skills/mobs) — no original: App.OnStartup → ReloadAsync() de cada repositório
        PipelineStartup.LoadGameDataAsync(_services).GetAwaiter().GetResult();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = _services.GetRequiredService<OverlayViewModel>();
            _overlay = new OverlayWindow(_services.GetRequiredService<OverlaySettingsStore>(),
                _services.GetRequiredService<ISkillIconService>(),
                _services.GetRequiredService<EventsService>(),
                _services.GetRequiredService<KiskTimersService>(),
                _services.GetRequiredService<CustomEventsStore>()) { DataContext = vm };
            vm.DashboardRequested += (_, _) => ShowDashboard();

            // Fechar o overlay não encerra o app: ele vive na bandeja (como o original na system tray).
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = _overlay;
            desktop.ShutdownRequested += (_, _) => Shutdown();
            BuildTray(desktop);
            BuildFocusWatcher();
            vm.Start(opts.Demo);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void BuildTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var overlayItem = new NativeMenuItem("Esconder overlay");
        overlayItem.Click += (_, _) =>
        {
            if (_overlay is null) return;
            if (_overlay.IsVisible) { _overlay.Hide(); _hiddenByUser = true; }
            else { _overlay.Show(); _hiddenByUser = false; }
            overlayItem.Header = _overlay.IsVisible ? "Esconder overlay" : "Mostrar overlay";
        };

        var dashboardItem = new NativeMenuItem("Painel do Myrkgard…");
        dashboardItem.Click += (_, _) => ShowDashboard();

        var eventsItem = new NativeMenuItem("Eventos…");
        eventsItem.Click += (_, _) => _services?.GetService<OverlayViewModel>()?.OpenEventsCommand.Execute(null);

        var resetItem = new NativeMenuItem("Zerar medidor");
        resetItem.Click += (_, _) => _services?.GetService<OverlayViewModel>()?.ResetCommand.Execute(null);

        var quitItem = new NativeMenuItem("Sair");
        quitItem.Click += (_, _) => { Shutdown(); desktop.Shutdown(); };

        _tray = new TrayIcon
        {
            ToolTipText = "Myrkgard",
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AionFlexLinux/Assets/myrkgard.png"))),
            Menu = new NativeMenu { overlayItem, dashboardItem, eventsItem, new NativeMenuItemSeparator(), resetItem, quitItem },
        };
        _tray.Clicked += (_, _) => ShowDashboard();
        TrayIcon.SetIcons(this, new TrayIcons { _tray });
    }

    /// <summary>Overlays somem no Alt+Tab e voltam ao entrar no jogo (ver GameFocusWatcher).</summary>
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
        };
        _focus.Start();
    }

    private void ShowDashboard()
    {
        if (_services is null) return;
        if (_dashboard is not null) { _dashboard.Activate(); return; }
        _dashboard = new DashboardWindow { DataContext = _services.GetRequiredService<DashboardViewModel>() };
        _focus?.Track(_dashboard);
        _dashboard.Closed += (_, _) => _dashboard = null;
        _dashboard.Show();
    }

    private void Shutdown()
    {
        _services?.GetService<OverlayViewModel>()?.Dispose();
        _focus?.Dispose();
        _tray?.Dispose();
        _services?.Dispose();
    }
}

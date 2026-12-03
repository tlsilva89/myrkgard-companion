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
using MyrkgardCompanion.Infrastructure.Logging;

namespace MyrkgardCompanion.App;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _services;
    private OverlayWindow? _overlay;
    private DashboardWindow? _dashboard;
    private TrayIcon? _tray;
    private NativeMenuItem? _overlayTrayItem;
    private OverlayViewModel? _overlayVm;
    private bool _overlayShown;
    private OverlaySettingsStore? _settings;
    private GameFocusWatcher? _focus;
    /// <summary>Preferência do usuário (botão Mostrar/Esconder overlay e bandeja).</summary>
    private bool _overlayEnabled = true;
    /// <summary>AION 2 em foco. Sem como detectar (Wayland nativo) ou no modo demo, vale sempre verdadeiro.</summary>
    private bool _gameFocused = true;
    private bool _isShuttingDown;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var opts = AppOptions.Current;
        var services = new ServiceCollection();
        // Console para quem abre pelo terminal, e arquivo para todo o resto: sem o arquivo não há como
        // olhar depois o que o app viu durante o jogo (no Windows ele nem tem console).
        var nivel = opts.Verbose ? LogLevel.Debug : LogLevel.Information;
        var backendOptions = new CompanionOptions();
        services.AddLogging(b => b.ClearProviders()
            .SetMinimumLevel(nivel)
            .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; })
            .AddMyrkgardFileLog(backendOptions.LogDirectory, nivel));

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

            _overlayVm = overlayVm;
            _settings = _services.GetRequiredService<OverlaySettingsStore>();
            // No modo sob demanda o overlay acompanha o combate e os avisos, não só o foco do jogo.
            overlayVm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(OverlayViewModel.HasActivity)) ApplyOverlayVisibility();
            };

            overlayVm.DashboardRequested += (_, _) => ShowDashboard();
            dashboardVm.ToggleOverlayRequested += (_, _) => ToggleOverlayVisibility();
            dashboardVm.OverlayVisibilityRuleChanged += (_, _) => ApplyOverlayVisibility();
            dashboardVm.OverlayResetRequested += (_, _) => _overlay?.ResetBounds();

            // A janela desktop principal abre de imediato (para segunda tela), junto com o overlay do jogo.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = _dashboard;
            desktop.ShutdownRequested += (_, _) => Shutdown();

            if (!opts.Demo) RestoreLocalIdentity();
            BuildTray(desktop);
            overlayVm.Start(opts.Demo);
            // O overlay só aparece com o AION 2 em foco: o watcher decide já na primeira leitura.
            BuildFocusWatcher(opts.Demo);
            ApplyOverlayVisibility();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Recupera quem é o jogador de uma execução anterior e passa a guardar cada identidade nova.
    /// Sem isto, reabrir o app no meio da sessão deixa o medidor sem saber separar a luta do jogador
    /// das brigas alheias, até a próxima troca de mapa (ver <see cref="LocalIdentityStore"/>).
    /// </summary>
    private void RestoreLocalIdentity()
    {
        if (_services is null) return;   // modo demo não entra aqui: a identidade de lá é fictícia
        var store = _services.GetRequiredService<ICombatDataStore>();
        var parser = _services.GetRequiredService<IPacketParser>();
        var identity = new LocalIdentityStore(ConfigPaths.Directory);

        if (identity.Load() is { } saved) store.SetLocalPlayer(saved.EntityId, saved.Nickname);
        parser.LocalPlayerDiscovered += (_, e) => identity.Save(e.EntityId, e.Nickname);
    }

    private void ToggleOverlayVisibility()
    {
        _overlayEnabled = !_overlayEnabled;
        ApplyOverlayVisibility();
    }

    /// <summary>
    /// Visível = o usuário quer o overlay E o AION 2 está em foco. No modo "só quando houver algo"
    /// (OverlaySettings.OverlayOnlyWhenActive) ele ainda precisa de um combate em andamento ou de um
    /// aviso na tela, e some sozinho alguns segundos depois que a luta acaba.
    /// </summary>
    private void ApplyOverlayVisibility()
    {
        var wanted = _overlayEnabled && _gameFocused;
        var motivo = !_overlayEnabled ? "desligado pelo usuário"
            : !_gameFocused ? "jogo fora de foco"
            : "jogo em foco";

        // O modo de apresentação decide o resto: em "sempre visível" HasActivity é sempre verdadeiro.
        if (wanted && _overlayVm is { } vm)
        {
            wanted = vm.HasActivity;
            motivo = $"modo {vm.Appearance.ToKey()}: {(wanted ? "condição atendida" : "nada em tela")}";
        }

        // Registrado só na mudança: é o que responde depois "por que o overlay não subiu?".
        if (wanted != _overlayShown)
        {
            _overlayShown = wanted;
            _services?.GetService<ILogger<App>>()?.LogInformation(
                "Overlay {Estado} ({Motivo})", wanted ? "visível" : "oculto", motivo);
        }

        _overlay?.SetGameVisible(wanted);
        SyncOverlayVisibilityUi();
    }

    private void SyncOverlayVisibilityUi()
    {
        // Reflete a preferência: com o jogo fora de foco o overlay some, mas continua "ligado".
        if (_overlayTrayItem is not null)
            _overlayTrayItem.Header = _overlayEnabled ? "Esconder overlay" : "Mostrar overlay";
        if (_services?.GetService<DashboardViewModel>() is { } dvm)
            dvm.IsOverlayVisible = _overlayEnabled;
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
    /// Regra do produto: o overlay (e suas janelas filhas) só aparece com o AION 2 em foco — some no
    /// Alt+Tab e quando o Painel está na frente. O Painel continua sempre visível (ex.: segunda tela).
    /// Exceções: modo demo (não há jogo) e sistemas onde não dá para saber o foco (Wayland nativo).
    /// </summary>
    private void BuildFocusWatcher(bool demo)
    {
        if (_overlay is null || demo) return;
        _focus = new GameFocusWatcher();
        if (!_focus.IsAvailable) return;

        _gameFocused = false; // até a primeira leitura dizer o contrário
        _focus.Track(_overlay);
        _overlay.CompanionWindowOpened += (_, w) => _focus.Track(w);
        _focus.FocusChanged += (_, focused) =>
        {
            _gameFocused = focused;
            ApplyOverlayVisibility();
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

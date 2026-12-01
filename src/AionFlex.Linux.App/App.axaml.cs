using AionFlex.Linux.App.Services;
using AionFlex.Linux.App.ViewModels;
using AionFlex.Linux.App.Views;
using AionFlex.Linux.Hosting;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.App;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _services;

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
        services.AddSingleton<OverlayViewModel>();
        _services = services.BuildServiceProvider();
        // Dados de jogo (nomes de skills/mobs) — no original: App.OnStartup → ReloadAsync() de cada repositório
        PipelineStartup.LoadGameDataAsync(_services).GetAwaiter().GetResult();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = _services.GetRequiredService<OverlayViewModel>();
            desktop.MainWindow = new OverlayWindow(_services.GetRequiredService<OverlaySettingsStore>(),
                _services.GetRequiredService<AionFlex.Core.Interfaces.ISkillIconService>(),
                _services.GetRequiredService<EventsService>()) { DataContext = vm };
            desktop.ShutdownRequested += (_, _) => Shutdown();
            vm.Start(opts.Demo);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Shutdown()
    {
        _services?.GetService<OverlayViewModel>()?.Dispose();
        _services?.Dispose();
    }
}

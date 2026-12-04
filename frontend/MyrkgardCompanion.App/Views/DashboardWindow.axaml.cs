using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MyrkgardCompanion.App.Core.Components;
using MyrkgardCompanion.App.ViewModels;

namespace MyrkgardCompanion.App.Views;

/// <summary>
/// Janela desktop principal do Myrkgard Companion (pensada para ficar aberta na segunda tela
/// enquanto o overlay acompanha o jogo).
/// </summary>
public partial class DashboardWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public DashboardWindow()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => (DataContext as DashboardViewModel)?.Refresh();
        Opened += (_, _) => { (DataContext as DashboardViewModel)?.Refresh(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>"Onde estou": abre o mapa do jogador e centraliza a vista nele.</summary>
    private void OnGoToPlayerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DashboardViewModel vm) return;
        vm.Pets.GoToPlayerCommand.Execute(null);
        this.FindControl<PetAtlasMapControl>("PetMap")?.FocusPlayer();
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        BeginMoveDrag(e);
    }

    private void OnResizePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginResizeDrag(WindowEdge.SouthEast, e);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnPetRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((sender as Control)?.DataContext is PetRowViewModel row && DataContext is DashboardViewModel vm)
            vm.Pets.SelectPetCommand.Execute(row);
    }

    private async void OnAuthorGitHubClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null)
                await launcher.LaunchUriAsync(new Uri("https://github.com/tlsilva89"));
        }
        catch { }
    }

    private async void OnOpenReleasesClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var url = (DataContext as DashboardViewModel)?.LatestReleaseUrl ?? "https://github.com/tlsilva89/myrkgard-companion/releases";
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null)
                await launcher.LaunchUriAsync(new Uri(url));
        }
        catch { }
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}

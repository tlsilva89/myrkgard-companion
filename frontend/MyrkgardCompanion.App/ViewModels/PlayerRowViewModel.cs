using CommunityToolkit.Mvvm.ComponentModel;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma linha do medidor. Sem tipos Avalonia (ícone/cor resolvidos por conversores na view).</summary>
public sealed partial class PlayerRowViewModel : ObservableObject
{
    [ObservableProperty] private int _playerId;
    [ObservableProperty] private int _rank;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _job = "Unknown";
    [ObservableProperty] private string _dpsText = string.Empty;
    [ObservableProperty] private string _damageText = string.Empty;
    [ObservableProperty] private string _shareText = string.Empty;
    [ObservableProperty] private double _barFraction;
    [ObservableProperty] private bool _isLocalPlayer;
}

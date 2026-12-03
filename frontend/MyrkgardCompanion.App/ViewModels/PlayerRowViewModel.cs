using CommunityToolkit.Mvvm.ComponentModel;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma linha do medidor. Sem tipos Avalonia (ícone/cor resolvidos por conversores na view).</summary>
public sealed partial class PlayerRowViewModel : ObservableObject
{
    [ObservableProperty] private int _playerId;
    [ObservableProperty] private int _rank;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _job = "Unknown";
    [ObservableProperty] private string _powerText = string.Empty;
    [ObservableProperty] private string _powerTooltip = string.Empty;
    [ObservableProperty] private string _dpsText = string.Empty;
    [ObservableProperty] private string _damageText = string.Empty;
    [ObservableProperty] private string _shareText = string.Empty;
    [ObservableProperty] private double _barFraction;
    [ObservableProperty] private bool _isLocalPlayer;

    public bool HasPower => !string.IsNullOrEmpty(PowerText);

    partial void OnPowerTextChanged(string value) => OnPropertyChanged(nameof(HasPower));
}

/// <summary>Uma linha de membro em sala do Party Finder ou grupo/aliança ativa (GS e CP).</summary>
public sealed partial class RoomMemberRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _job = "Unknown";
    [ObservableProperty] private string _levelText = string.Empty;
    [ObservableProperty] private string _gearScoreText = "—";
    [ObservableProperty] private string _combatPowerText = "—";
    [ObservableProperty] private string _legionText = string.Empty;
    [ObservableProperty] private bool _isLeader;
    [ObservableProperty] private bool _isReady;
    [ObservableProperty] private bool _showReady;
    [ObservableProperty] private bool _isLocalPlayer;

    public bool HasLegion => !string.IsNullOrEmpty(LegionText);

    partial void OnLegionTextChanged(string value) => OnPropertyChanged(nameof(HasLegion));
}

public sealed record PowerDisplayOption(string Key, string Name);

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.App.ViewModels;

public sealed record TrainingRunOption(TrainingRun Run)
{
    public string Display => $"{Run.Label} · {NumberFormat.Compact(Run.Dps)} DPS ({NumberFormat.Clock(Run.ActualDurationMs)})";
    public override string ToString() => Display;
}

public sealed record TrainingSkillDeltaRow(
    string SkillName,
    string DpsAText,
    string DpsBText,
    string DeltaText,
    bool IsPositive);

/// <summary>Aba Treino no Dashboard: cronômetro configurável em boneco e comparação A/B por skill.</summary>
public sealed partial class TrainingViewModel : ObservableObject
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly TrainingSessionService _training;

    public TrainingViewModel(TrainingSessionService training)
    {
        _training = training;
        _training.RunCompleted += (_, _) => RefreshRuns();
        RefreshRuns();
    }

    public ObservableCollection<TrainingRunOption> Runs { get; } = new();
    public ObservableCollection<TrainingSkillDeltaRow> SkillDeltas { get; } = new();

    [ObservableProperty] private string _runLabel = "";
    [ObservableProperty] private int _selectedDurationSeconds = 60;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _timerText = "01:00";
    [ObservableProperty] private string _statusText = "Pronto para iniciar sessão de treino.";
    [ObservableProperty] private bool _hasRuns;

    [ObservableProperty] private TrainingRunOption? _selectedRunA;
    [ObservableProperty] private TrainingRunOption? _selectedRunB;
    [ObservableProperty] private bool _hasComparison;
    [ObservableProperty] private string _comparisonSummary = "";
    [ObservableProperty] private string _comparisonDeltaText = "";
    [ObservableProperty] private bool _comparisonPositive;

    public bool IsDur30 => SelectedDurationSeconds == 30;
    public bool IsDur60 => SelectedDurationSeconds == 60;
    public bool IsDur120 => SelectedDurationSeconds == 120;
    public bool IsDur180 => SelectedDurationSeconds == 180;
    public bool IsDur300 => SelectedDurationSeconds == 300;
    public bool IsDurFree => SelectedDurationSeconds == 0;

    [RelayCommand]
    private void SelectDuration(string seconds)
    {
        if (int.TryParse(seconds, out var s))
            SelectedDurationSeconds = s;
    }

    partial void OnSelectedDurationSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(IsDur30));
        OnPropertyChanged(nameof(IsDur60));
        OnPropertyChanged(nameof(IsDur120));
        OnPropertyChanged(nameof(IsDur180));
        OnPropertyChanged(nameof(IsDur300));
        OnPropertyChanged(nameof(IsDurFree));
        if (!IsRunning) TimerText = value > 0 ? NumberFormat.Clock(value * 1000L) : "∞";
    }

    [RelayCommand]
    private void StartTraining()
    {
        _training.Start(SelectedDurationSeconds, RunLabel);
        IsRunning = true;
        StatusText = SelectedDurationSeconds > 0
            ? $"Treino em andamento ({SelectedDurationSeconds}s) — ataque o boneco!"
            : "Treino livre em andamento — clique em Parar para salvar.";
        Tick();
    }

    [RelayCommand]
    private void StopTraining()
    {
        var saved = _training.StopAndSave();
        IsRunning = false;
        StatusText = saved is null
            ? "Treino encerrado sem dano registrado."
            : $"Sessão salva: {saved.Label} · {NumberFormat.Compact(saved.Dps)} DPS";
        RunLabel = "";
        RefreshRuns();
    }

    [RelayCommand]
    private void DeleteRun(TrainingRunOption? option)
    {
        if (option is null) return;
        _training.DeleteRun(option.Run.Id);
        RefreshRuns();
    }

    partial void OnSelectedRunAChanged(TrainingRunOption? value) => RecomputeComparison();
    partial void OnSelectedRunBChanged(TrainingRunOption? value) => RecomputeComparison();

    public void Tick()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var completed = _training.Tick(now);
        IsRunning = _training.IsRunning;

        if (completed is not null)
        {
            StatusText = $"Tempo concluído! {completed.Label}: {NumberFormat.Compact(completed.Dps)} DPS";
            RefreshRuns();
            return;
        }

        if (IsRunning)
        {
            var rem = _training.Remaining(now);
            TimerText = rem is { } r
                ? NumberFormat.Clock((long)r.TotalMilliseconds)
                : NumberFormat.Clock((long)_training.Elapsed(now).TotalMilliseconds);
        }
    }

    public void RefreshRuns()
    {
        var prevA = SelectedRunA?.Run.Id;
        var prevB = SelectedRunB?.Run.Id;

        var list = _training.GetRuns(50);
        Runs.Clear();
        foreach (var r in list) Runs.Add(new TrainingRunOption(r));
        HasRuns = Runs.Count > 0;

        SelectedRunA = Runs.FirstOrDefault(r => r.Run.Id == prevA) ?? (Runs.Count >= 2 ? Runs[1] : Runs.FirstOrDefault());
        SelectedRunB = Runs.FirstOrDefault(r => r.Run.Id == prevB) ?? Runs.FirstOrDefault();
        RecomputeComparison();
    }

    private void RecomputeComparison()
    {
        SkillDeltas.Clear();
        if (SelectedRunA is null || SelectedRunB is null || SelectedRunA.Run.Id == SelectedRunB.Run.Id)
        {
            HasComparison = false;
            return;
        }

        var cmp = TrainingSessionService.Compare(SelectedRunA.Run, SelectedRunB.Run);
        HasComparison = true;
        ComparisonPositive = cmp.DpsDelta >= 0;
        var sign = cmp.DpsDelta >= 0 ? "+" : "";
        ComparisonDeltaText = $"{sign}{NumberFormat.Compact(cmp.DpsDelta)} DPS ({sign}{cmp.DpsDeltaPercent.ToString("0.0", Inv)}%)";
        ComparisonSummary = $"Crit: {(cmp.CritRateDelta >= 0 ? "+" : "")}{cmp.CritRateDelta.ToString("0.0", Inv)} pp · " +
                            $"A={NumberFormat.Compact(cmp.RunA.Dps)} → B={NumberFormat.Compact(cmp.RunB.Dps)}";

        foreach (var s in cmp.SkillDeltas.Take(10))
        {
            var sSign = s.DpsDelta >= 0 ? "+" : "";
            SkillDeltas.Add(new TrainingSkillDeltaRow(
                s.SkillName,
                NumberFormat.Compact(s.DpsA),
                NumberFormat.Compact(s.DpsB),
                $"{sSign}{NumberFormat.Compact(s.DpsDelta)} ({sSign}{s.DpsDeltaPercent.ToString("0", Inv)}%)",
                s.DpsDelta >= 0));
        }
    }
}

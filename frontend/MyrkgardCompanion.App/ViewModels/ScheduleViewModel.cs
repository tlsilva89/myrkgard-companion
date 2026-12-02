using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Linha editável de um evento da agenda do Myrkgard.</summary>
public sealed partial class ScheduleRowViewModel : ObservableObject
{
    private readonly CustomEvent _model;
    private readonly Action _save;

    public ScheduleRowViewModel(CustomEvent model, Action save)
    {
        _model = model;
        _save = save;
        _name = model.Name;
        _location = model.Location;
        _times = string.Join(", ", model.Times);
        _leadMinutes = model.LeadMinutes;
        _enabled = model.Enabled;
        Kind = model.Kind;
        foreach (var d in WeekDays) d.IsOn = model.Days.Count == 0 || model.Days.Contains(d.Day);
    }

    public CustomEvent Model => _model;
    public string Kind { get; }

    public ObservableCollection<WeekDayToggle> WeekDays { get; } = new(
        new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }
            .Select(d => new WeekDayToggle(d)));

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _location;
    /// <summary>Horários locais separados por vírgula: "22:00, 02:00".</summary>
    [ObservableProperty] private string _times;
    [ObservableProperty] private int _leadMinutes;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string _nextText = "—";

    public void Commit()
    {
        _model.Name = Name;
        _model.Location = Location;
        _model.Times = Times.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        _model.LeadMinutes = Math.Clamp(LeadMinutes, 1, 180);
        _model.Enabled = Enabled;
        _model.Days = WeekDays.All(d => d.IsOn) ? new() : WeekDays.Where(d => d.IsOn).Select(d => d.Day).ToList();
        _save();
        RefreshNext();
    }

    public void RefreshNext()
    {
        var next = _model.NextOccurrence(DateTime.Now);
        NextText = next is null
            ? "sem horário válido"
            : $"{Fmt(next.Value)} · {Countdown(next.Value - DateTime.Now)}";
    }

    private static string Fmt(DateTime at)
    {
        var today = DateTime.Now.Date;
        var day = at.Date == today ? "hoje" : at.Date == today.AddDays(1) ? "amanhã" : at.ToString("ddd");
        return $"{day} {at:HH:mm}";
    }

    private static string Countdown(TimeSpan t) =>
        t.TotalHours >= 1 ? $"em {(int)t.TotalHours}h{t.Minutes:D2}" :
        t.TotalMinutes >= 1 ? $"em {(int)t.TotalMinutes}min" : $"em {Math.Max(0, t.Seconds)}s";

    partial void OnNameChanged(string value) => Commit();
    partial void OnLocationChanged(string value) => Commit();
    partial void OnTimesChanged(string value) => Commit();
    partial void OnLeadMinutesChanged(int value) => Commit();
    partial void OnEnabledChanged(bool value) => Commit();
}

public sealed partial class WeekDayToggle : ObservableObject
{
    private static readonly string[] Labels = ["S", "T", "Q", "Q", "S", "S", "D"];

    public WeekDayToggle(DayOfWeek day)
    {
        Day = day;
        Label = Labels[((int)day + 6) % 7];
    }

    public DayOfWeek Day { get; }
    public string Label { get; }
    [ObservableProperty] private bool _isOn = true;
}

/// <summary>
/// Agenda do Myrkgard: eventos cadastrados pelo usuário (Shugo, chefe do Abismo, cubo oculto, cerco…).
/// A agenda é nossa — horários em hora local, guardados em events.json na pasta de configuração (ConfigPaths).
/// O overlay avisa quando um evento está dentro da antecedência dele.
/// </summary>
public sealed partial class ScheduleViewModel : ObservableObject
{
    private readonly CustomEventsStore _store;

    public ScheduleViewModel(CustomEventsStore store)
    {
        _store = store;
        foreach (var e in store.Events) Rows.Add(new ScheduleRowViewModel(e, Save));
        RefreshAll();
    }

    public ObservableCollection<ScheduleRowViewModel> Rows { get; } = new();
    public bool HasRows => Rows.Count > 0;

    [RelayCommand]
    private void Add(string? preset)
    {
        var (name, kind, local) = preset switch
        {
            "shugo" => ("Festival Shugo", "Shugo", ""),
            "abyss" => ("Chefe do Abismo", "AbyssBoss", "Reshanta"),
            "cube" => ("Cubo oculto", "Cube", ""),
            "siege" => ("Cerco de Artefato", "Siege", ""),
            _ => ("Novo evento", "Custom", ""),
        };
        var model = new CustomEvent { Name = name, Kind = kind, Location = local, Times = { "20:00" } };
        _store.Events.Add(model);
        var row = new ScheduleRowViewModel(model, Save);
        Rows.Add(row);
        row.RefreshNext();
        Save();
        OnPropertyChanged(nameof(HasRows));
    }

    [RelayCommand]
    private void Remove(ScheduleRowViewModel? row)
    {
        if (row is null) return;
        _store.Events.Remove(row.Model);
        Rows.Remove(row);
        Save();
        OnPropertyChanged(nameof(HasRows));
    }

    public void RefreshAll()
    {
        foreach (var r in Rows) r.RefreshNext();
    }

    private void Save() => _store.Save();
}

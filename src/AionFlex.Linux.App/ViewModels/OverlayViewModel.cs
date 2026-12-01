using System.Collections.ObjectModel;
using System.Globalization;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using AionFlex.Linux.App.Services;
using AionFlex.Linux.Hosting;
using AionFlex.Linux.Platform.Capture;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.App.ViewModels;

/// <summary>
/// ViewModel do overlay de DPS. Equivale a um recorte do MainViewModel original (snapshot periódico
/// do DpsCalculator → linhas do medidor). Atualiza a cada 500 ms numa thread de fundo e publica na UI.
/// </summary>
public sealed partial class OverlayViewModel : ObservableObject, IDisposable
{
    // Regra 1 (licenciamento intacto): o original mostra 5 linhas no plano gratuito e 10 com a feature
    // paga PartyOverlay (OverlayViewModel.cs:2264, v2.221.2). Enquanto o entitlement não estiver ligado
    // (ADR-004 / B-045), o port aplica o limite do plano gratuito.
    private const int MaxRows = 5;
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    private readonly CombatIngestionService _ingestion;
    private readonly DemoCombatSource _demo;
    private readonly IDpsCalculator _calculator;
    private readonly IDataRepository _repo;
    private readonly ILogger<OverlayViewModel> _logger;
    private readonly IUiDispatcher _ui;
    private readonly CancellationTokenSource _cts = new();
    private int _tick;

    public OverlayViewModel(CombatIngestionService ingestion, DemoCombatSource demo, IDpsCalculator calculator,
        IDataRepository repo, IUiDispatcher ui, ILogger<OverlayViewModel> logger)
    {
        _ingestion = ingestion;
        _demo = demo;
        _calculator = calculator;
        _repo = repo;
        _ui = ui;
        _logger = logger;
    }

    public ObservableCollection<PlayerRowViewModel> Rows { get; } = new();

    [ObservableProperty] private string _targetName = "Aguardando combate…";
    [ObservableProperty] private string _elapsedText = "00:00";
    [ObservableProperty] private string _totalDpsText = "0";
    [ObservableProperty] private string _modeText = "—";
    [ObservableProperty] private bool _isDemo;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private bool _isLocked;
    [ObservableProperty] private bool _hasRows;

    public void Start(bool demo)
    {
        if (demo)
        {
            StartDemo("Modo demonstração (--demo)");
        }
        else
        {
            try
            {
                _ingestion.StartLive();
                IsDemo = false;
                ModeText = "AO VIVO";
                StatusIsError = false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Captura indisponível, usando demo: {Msg}", ex.Message);
                StartDemo("Sem captura: " + ex.Message);
                StatusIsError = true;
            }
        }

        _ = Task.Run(() => RefreshLoop(_cts.Token));
    }

    [RelayCommand]
    private void Reset()
    {
        _ingestion.ResetCombat();
        _calculator.Reset();
        Rows.Clear();
        HasRows = false;
        TargetName = "Aguardando combate…";
        ElapsedText = "00:00";
        TotalDpsText = "0";
    }

    [RelayCommand]
    private void ToggleLock() => IsLocked = !IsLocked;

    private void StartDemo(string reason)
    {
        _demo.Start();
        IsDemo = true;
        ModeText = "DEMO";
        StatusText = reason;
    }

    private async Task RefreshLoop(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            try
            {
                var snap = _calculator.CalculateDps();
                var localId = _repo.GetLocalPlayerEntityId();
                if (_logger.IsEnabled(LogLevel.Debug) && ++_tick % 10 == 0)
                    _logger.LogDebug("[linhas] local={Local} alvo='{Target}' {Rows}", localId, snap.TargetName,
                        string.Join(" | ", snap.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).Take(6)
                            .Select(p => $"{p.PlayerId}:{(string.IsNullOrEmpty(p.Nickname) ? "?" : p.Nickname)}:{p.Job}:{p.TotalDamage}")));
                var status = BuildStatus();
                _ui.Post(() => Apply(snap, localId, status));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Falha ao calcular snapshot");
            }
        }
    }

    private string BuildStatus()
    {
        if (IsDemo) return StatusText;
        var devices = _ingestion.Capture is LinuxPcapCaptureService linux
            ? string.Join(", ", linux.ActiveDeviceNames)
            : _ingestion.Capture.GetType().Name;
        return string.Create(CultureInfo.InvariantCulture,
            $"{devices} · {_ingestion.PayloadCount:N0} pacotes · {_ingestion.EventCount:N0} eventos");
    }

    private void Apply(DpsSnapshot snap, int? localId, string status)
    {
        if (!IsDemo) StatusText = status;

        var players = snap.PlayerStats.Values
            .Where(p => p.TotalDamage > 0)
            .OrderByDescending(p => p.TotalDamage)
            .Take(MaxRows)
            .ToList();

        HasRows = players.Count > 0;
        if (!HasRows) return;

        TargetName = string.IsNullOrWhiteSpace(snap.TargetName) || snap.TargetName == "All Targets" ? "Todos os alvos" : snap.TargetName;
        ElapsedText = NumberFormat.Clock(snap.BattleTimeMs);
        TotalDpsText = NumberFormat.Compact(players.Sum(p => p.Dps));

        var topDamage = Math.Max(1, players[0].TotalDamage);
        while (Rows.Count < players.Count) Rows.Add(new PlayerRowViewModel());
        while (Rows.Count > players.Count) Rows.RemoveAt(Rows.Count - 1);

        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var row = Rows[i];
            row.Rank = i + 1;
            row.Name = string.IsNullOrWhiteSpace(p.Nickname) ? $"#{p.PlayerId}" : p.Nickname;
            row.Job = p.Job.ToString();
            row.DpsText = NumberFormat.Compact(p.Dps);
            row.DamageText = NumberFormat.Compact(p.TotalDamage);
            row.ShareText = p.DamageContribution.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            row.BarFraction = (double)p.TotalDamage / topDamage;
            row.IsLocalPlayer = localId == p.PlayerId;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _demo.Stop();
        _ingestion.StopLive();
    }
}

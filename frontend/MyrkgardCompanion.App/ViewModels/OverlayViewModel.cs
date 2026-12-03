using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.App.Core.Config;
using MyrkgardCompanion.App.Core.Services;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.Application.Common;
using MyrkgardCompanion.Application.DTOs;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>
/// ViewModel do overlay de DPS/cura do Myrkgard Companion.
/// Atualiza a cada 500 ms numa thread de fundo e publica na UI.
/// </summary>
public sealed partial class OverlayViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    private readonly CombatIngestionService _ingestion;
    private readonly DemoCombatSource _demo;
    private readonly IDpsCalculator _calculator;
    private readonly ICombatDataStore _store;
    private readonly OverlaySettingsStore _settings;
    private readonly ILogger<OverlayViewModel> _logger;
    private readonly IUiDispatcher _ui;
    private readonly CancellationTokenSource _cts = new();
    private int _tick;

    private volatile bool _healingView;
    private int _focusIndex = -1;
    private IReadOnlyList<int> _knownTargets = [];

    private readonly BossEncounterService _bossEncounter;
    private readonly EventsService _events;
    private readonly CustomEventsStore _schedule;
    private readonly IKiskTimersClient _timers;
    private readonly CombatSessionManager _sessions;
    private readonly TrainingSessionService _training;
    private readonly PartyService _party;
    private readonly ClipboardService _clipboard;
    private long _copiedUntilMs;
    private double _lastWidth = 360;

    public OverlayViewModel(
        CombatIngestionService ingestion,
        DemoCombatSource demo,
        IDpsCalculator calculator,
        ICombatDataStore store,
        BossEncounterService bossEncounter,
        EventsService events,
        CustomEventsStore schedule,
        IKiskTimersClient timers,
        CombatSessionManager sessions,
        TrainingSessionService training,
        PartyService party,
        ClipboardService clipboard,
        OverlaySettingsStore settings,
        IUiDispatcher ui,
        ILogger<OverlayViewModel> logger)
    {
        _ingestion = ingestion;
        _demo = demo;
        _calculator = calculator;
        _store = store;
        _bossEncounter = bossEncounter;
        _events = events;
        _schedule = schedule;
        _timers = timers;
        _sessions = sessions;
        _training = training;
        _party = party;
        _clipboard = clipboard;
        _settings = settings;
        _ui = ui;
        _logger = logger;

        var s = settings.Load();
        _isLocked = s.Locked;
        _overlayOpacity = s.Opacity;
        _isBossOnly = s.BossOnly;
        _calculator.SetBossOnlyMode(s.BossOnly);
        _calculator.SetMyFightsOnly(s.MeterMyFightsOnly);
        _calculator.SetConfirmedPlayersOnly(s.MeterConfirmedPlayersOnly);
        Appearance = OverlayAppearanceText.Parse(s.OverlayAppearance);
        HideDelaySeconds = s.OverlayHideDelaySeconds;
        RowCap = s.OverlayMaxRows;
        MeterPowerDisplay = s.MeterPowerDisplay;
        ShowRoomInOverlay = s.ShowRoomInOverlay;
        _showPowerColumn = MeterPowerDisplay != "off";
        _isHealingView = _healingView = s.HealingView;
        _totalLabel = s.HealingView ? "HPS" : "DPS";
    }

    public ObservableCollection<PlayerRowViewModel> Rows { get; } = new();
    public ObservableCollection<RoomMemberRowViewModel> RoomMembers { get; } = new();

    /// <summary>Banner de guia de chefe + enrage (Lote 2).</summary>
    public BossBannerViewModel Banner { get; } = new();

    /// <summary>Último snapshot de DANO publicado na UI (o detalhamento por skill se alimenta dele).</summary>
    public DpsSnapshot? LastDamageSnapshot { get; private set; }

    /// <summary>Disparado na thread de UI a cada atualização.</summary>
    public event EventHandler<DpsSnapshot>? SnapshotUpdated;

    /// <summary>A view abre a janela de detalhamento (abrir janela é responsabilidade da view).</summary>
    public event EventHandler<PlayerRowViewModel>? BreakdownRequested;

    /// <summary>A view abre a janela de eventos.</summary>
    public event EventHandler? EventsRequested;

    /// <summary>O App abre o painel principal.</summary>
    public event EventHandler? DashboardRequested;

    /// <summary>Região da agenda: do relógio ao vivo do jogo quando houver, senão a preferência salva.</summary>
    public GameRegion Region =>
        _events.LiveRegion ?? (Enum.TryParse<GameRegion>(_settings.Current.Region, out var r) ? r : GameRegion.LA);

    /// <summary>Quantas linhas cabem na janela agora (ver <see cref="ApplyLayout"/>).</summary>
    [ObservableProperty] private int _maxRows = 10;

    /// <summary>Colunas que somem quando a janela fica estreita, da menos importante para a mais.</summary>
    [ObservableProperty] private bool _showShareColumn = true;
    [ObservableProperty] private bool _showDamageColumn = true;
    [ObservableProperty] private bool _showPowerColumn = true;

    /// <summary>Altura de uma linha mais o espaço entre elas, em unidades de layout.</summary>
    public const double RowPitch = 28;

    /// <summary>
    /// Ajusta o conteúdo ao tamanho atual do overlay: mostra tantas linhas quantas couberem na altura e
    /// esconde as colunas numéricas menos importantes quando a largura aperta. Sem isto, uma janela alta
    /// ficava com um vão vazio embaixo e uma janela estreita espremia o nome contra os números.
    /// </summary>
    public void ApplyLayout(double rowsHeight, double width)
    {
        if (width > 0) _lastWidth = width;
        if (rowsHeight > 0)
        {
            var cabem = Math.Clamp((int)Math.Floor(rowsHeight / RowPitch), 1, 24);
            MaxRows = RowCap > 0 ? Math.Min(cabem, RowCap) : cabem;
        }
        ShowShareColumn = _lastWidth >= 320;
        ShowDamageColumn = _lastWidth >= 260;
        ShowPowerColumn = MeterPowerDisplay != "off" && _lastWidth >= 300;
    }

    [ObservableProperty] private string _targetName = "Aguardando combate…";
    [ObservableProperty] private string _elapsedText = "00:00";
    [ObservableProperty] private string _totalText = "0";
    [ObservableProperty] private string _totalLabel = "DPS";
    [ObservableProperty] private string _modeText = "—";
    [ObservableProperty] private bool _isDemo;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private bool _isLocked;
    [ObservableProperty] private bool _hasRows;
    [ObservableProperty] private bool _showRoomPanel;
    [ObservableProperty] private string _roomTitle = string.Empty;
    [ObservableProperty] private string _roomAverageText = string.Empty;
    [ObservableProperty] private bool _isBossOnly;
    [ObservableProperty] private bool _isHealingView;
    [ObservableProperty] private bool _canCycleTargets;
    [ObservableProperty] private bool _isTargetFocused;
    [ObservableProperty] private double _overlayOpacity = 1.0;

    public bool ShowEmptyState => !HasRows && !ShowRoomPanel;

    partial void OnHasRowsChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));
    partial void OnShowRoomPanelChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));

    /// <summary>
    /// Verdadeiro enquanto o jogo não disse quem é o seu personagem. Os nomes (seu e da party) chegam em
    /// pacotes de login/troca de mapa; subindo o Myrkgard no meio da sessão, eles não vêm e as linhas ficam
    /// com o ID da entidade. O original mostra "⚠ Please relog character" no mesmo caso
    /// (MainViewModel.cs:2644).
    /// </summary>
    [ObservableProperty] private bool _needsIdentity;

    public string TargetModeText => IsBossOnly ? "CHEFE" : "TODOS";

    public void Start(bool demo)
    {
        if (demo)
        {
            _events.SeedDemoClock(Region); // agenda de exemplo no demo (sem jogo não há relógio do servidor)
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

    // ---- comandos --------------------------------------------------------------------------------

    [RelayCommand]
    private void Reset()
    {
        // Salva automaticamente a luta antes de zerar (se teve duração mínima)
        if (!_training.IsRunning)
            _sessions.CommitCurrentFight(IsDemo);

        _ingestion.ResetCombat();
        _calculator.Reset();
        Interlocked.Exchange(ref _focusIndex, -1);
        Rows.Clear();
        HasRows = false;
        TargetName = "Aguardando combate…";
        ElapsedText = "00:00";
        TotalText = "0";
    }

    [RelayCommand]
    private async Task CopySummary()
    {
        var snap = _healingView ? _calculator.CalculateHealing(HealingFightWindow.Unbounded) : (LastDamageSnapshot ?? _calculator.CalculateDps());
        var text = CombatSummaryFormatter.FormatLiveSnapshot(snap, _healingView);
        if (string.IsNullOrWhiteSpace(text)) return;
        await _clipboard.CopyTextAsync(text);
        Interlocked.Exchange(ref _copiedUntilMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 2500);
        StatusText = "Resumo copiado!";
    }

    [RelayCommand]
    private void ToggleLock() => IsLocked = !IsLocked;

    [RelayCommand]
    private void OpenEvents() => EventsRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenDashboard() => DashboardRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ToggleBossOnly() => IsBossOnly = !IsBossOnly;

    /// <summary>Liga/desliga o escopo "só as minhas lutas" no medidor (opção do painel).</summary>
    public void ApplyMyFightsOnly(bool only) => _calculator.SetMyFightsOnly(only);

    /// <summary>Liga/desliga "só jogadores confirmados" no medidor (opção do painel).</summary>
    public void ApplyConfirmedPlayersOnly(bool only) => _calculator.SetConfirmedPlayersOnly(only);

    /// <summary>Troca o modo de apresentação (opção do painel).</summary>
    public void ApplyAppearance(OverlayAppearance appearance) => Appearance = appearance;

    /// <summary>Troca o tempo que o overlay fica à mostra depois do combate (opção do painel).</summary>
    public void ApplyHideDelay(int seconds) => HideDelaySeconds = seconds;

    /// <summary>Troca o teto de linhas do medidor; 0 = quantas couberem (opção do painel).</summary>
    public void ApplyRowCap(int rows) => RowCap = rows;

    /// <summary>Troca o modo de exibição de GS / CP nas linhas do medidor (cp, gs, both, off).</summary>
    public void ApplyPowerDisplay(string mode)
    {
        MeterPowerDisplay = mode;
        ShowPowerColumn = mode != "off" && _lastWidth >= 300;
    }

    /// <summary>Liga/desliga a exibição automática do painel de sala (GS / CP) no overlay.</summary>
    public void ApplyShowRoomInOverlay(bool show) => ShowRoomInOverlay = show;

    [RelayCommand]
    private void ToggleHealing() => IsHealingView = !IsHealingView;

    [RelayCommand]
    private void NextTarget() => CycleTarget(+1);

    [RelayCommand]
    private void PreviousTarget() => CycleTarget(-1);

    /// <summary>Volta ao modo automático (sem alvo fixo).</summary>
    [RelayCommand]
    private void ClearTargetFocus() => Interlocked.Exchange(ref _focusIndex, -1);

    [RelayCommand]
    private void SetOpacity(string percent)
    {
        if (double.TryParse(percent, NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
            OverlayOpacity = Math.Clamp(p / 100.0, 0.3, 1.0);
    }

    [RelayCommand]
    private void OpenBreakdown(PlayerRowViewModel? row)
    {
        if (row is null || IsHealingView) return;
        BreakdownRequested?.Invoke(this, row);
    }

    // Índices: -1 (automático) → 0..n-1 → -1 ... (igual ao ApplyTargetCycle, com a posição "automático" extra)
    private void CycleTarget(int direction)
    {
        var count = _knownTargets.Count;
        if (count == 0) return;
        var current = Volatile.Read(ref _focusIndex);
        var next = current + direction;
        if (next >= count) next = -1;
        else if (next < -1) next = count - 1;
        Interlocked.Exchange(ref _focusIndex, next);
    }

    partial void OnIsBossOnlyChanged(bool value)
    {
        _calculator.SetBossOnlyMode(value);
        Interlocked.Exchange(ref _focusIndex, -1);
        OnPropertyChanged(nameof(TargetModeText));
        _settings.Current.BossOnly = value;
        _settings.Save();
    }

    partial void OnIsHealingViewChanged(bool value)
    {
        _healingView = value;
        TotalLabel = value ? "HPS" : "DPS";
        _settings.Current.HealingView = value;
        _settings.Save();
    }

    partial void OnIsLockedChanged(bool value)
    {
        _settings.Current.Locked = value;
        _settings.Save();
    }

    partial void OnOverlayOpacityChanged(double value)
    {
        _settings.Current.Opacity = value;
        _settings.Save();
    }

    // ---- laço de atualização ---------------------------------------------------------------------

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
                var frame = ComputeFrame();
                var status = BuildStatus();
                if (_logger.IsEnabled(LogLevel.Debug) && ++_tick % 10 == 0)
                    _logger.LogDebug("[linhas] local={Local} alvo='{Target}' {Rows}", frame.LocalId, frame.TargetName,
                        string.Join(" | ", frame.Damage.PlayerStats.Values.OrderByDescending(p => p.TotalDamage).Take(6)
                            .Select(p => $"{p.PlayerId}:{(string.IsNullOrEmpty(p.Nickname) ? "?" : p.Nickname)}:{p.Job}:{p.TotalDamage}")));
                _ui.Post(() => Apply(frame, status));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Falha ao calcular snapshot");
            }
        }
    }

    /// <summary>
    /// Tem algo acontecendo: dano trocado nos últimos segundos, luta de chefe ou aviso de evento na tela.
    /// É o que liga o overlay quando ele está no modo "só quando houver algo" (OverlayOnlyWhenActive).
    /// </summary>
    public bool HasActivity
    {
        get => _hasActivity;
        private set
        {
            if (_hasActivity == value) return;
            _hasActivity = value;
            OnPropertyChanged();
        }
    }

    private bool _hasActivity;
    private long _lastCombatMs;
    private long _lastTotalDamage = -1;

    /// <summary>Modo de apresentação escolhido nas configurações.</summary>
    public OverlayAppearance Appearance { get; set; } = OverlayAppearance.CombatOrAlert;

    /// <summary>Segundos que o overlay continua à mostra depois que o combate para.</summary>
    public int HideDelaySeconds { get; set; } = 12;

    /// <summary>Teto de linhas escolhido pelo usuário; 0 = quantas couberem na altura.</summary>
    public int RowCap { get; set; }

    /// <summary>Modo de exibição de GS / CP nas linhas do medidor (cp, gs, both, off).</summary>
    public string MeterPowerDisplay { get; set; } = "cp";

    /// <summary>Se o painel de sala do Party Finder aparece automaticamente no overlay.</summary>
    public bool ShowRoomInOverlay { get; set; } = true;

    private void UpdateActivity(Frame frame)
    {
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var total = frame.Damage.PlayerStats.Values.Sum(p => p.TotalDamage);
        if (total != _lastTotalDamage)
        {
            _lastTotalDamage = total;
            if (total > 0) _lastCombatMs = nowMs;
        }

        var inCombat = _lastCombatMs > 0 && nowMs - _lastCombatMs < Math.Clamp(HideDelaySeconds, 3, 120) * 1000;
        var inRoom = ShowRoomInOverlay && frame.ActiveRoom is { HasMembers: true };
        // "Preciso saber quem é você" não conta como aviso: senão, nos modos que dependem de aviso, o
        // overlay ficaria preso na tela até a troca de mapa.
        var aviso = inRoom || Banner.RiftVisible || Banner.EventVisible || Banner.HasNow || Banner.EnrageVisible;
        var chefe = frame.Boss.Guide.BossNpcId != 0 || Banner.EnrageVisible;

        var antes = HasActivity;
        HasActivity = Appearance switch
        {
            OverlayAppearance.Always => true,
            OverlayAppearance.Combat => inCombat || inRoom,
            OverlayAppearance.BossCombat => (inCombat && chefe) || inRoom,
            OverlayAppearance.Alert => aviso,
            _ => inCombat || aviso,
        };

        if (HasActivity != antes)
        {
            _logger.LogInformation(
                "Atividade {Estado} (modo={Modo}, combate={Combate}, sala={Sala}, chefe={Chefe}, aviso={Aviso}, linhas={Linhas}, dano={Dano})",
                HasActivity ? "começou" : "parou", Appearance.ToKey(), inCombat, inRoom, chefe, aviso,
                frame.Damage.PlayerStats.Count, total);
        }
    }

    private sealed record Frame(DpsSnapshot Damage, DpsSnapshot? Healing, int? LocalId, string TargetName,
        bool Focused, int TargetCount, BossEncounter Boss, RiftAlert Rift, string? LocalName,
        (string Name, string Kind, string Countdown)? Scheduled, PersonalBestRecord? PersonalBest,
        RosterSnapshot? ActiveRoom);

    private Frame ComputeFrame()
    {
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _training.Tick(nowMs);
        if (!IsDemo && !_training.IsRunning)
            _sessions.TryAutoCommitOnIdle(nowMs, isDemo: false);

        var targets = _calculator.GetKnownTargetIds();
        _knownTargets = targets;
        var focus = Volatile.Read(ref _focusIndex);
        if (focus >= targets.Count)
        {
            focus = -1;
            Interlocked.Exchange(ref _focusIndex, -1);
        }

        DpsSnapshot damage;
        string targetName;
        if (focus >= 0)
        {
            var id = targets[focus];
            damage = _calculator.CalculateDpsForTarget(id);
            targetName = _store.GetMobName(id) ?? (string.IsNullOrWhiteSpace(damage.TargetName) ? $"Alvo #{id}" : damage.TargetName);
        }
        else
        {
            damage = _calculator.CalculateDps();
            targetName = damage.TargetName is null or "" or "All Targets" ? "Todos os alvos" : damage.TargetName;
        }

        DpsSnapshot? healing = null;
        if (_healingView)
        {
            var window = HealingFightWindow.Unbounded;
            if (focus >= 0)
            {
                var id = targets[focus];
                window = HealingFightWindow.For(_calculator.IsBossOnlyMode, id, _calculator.GetTargetFirstDamageTime(id), long.MaxValue);
            }
            healing = _calculator.CalculateHealing(window);
        }

        var activeRoom = _party.GetActiveRoomSnapshot();
        var boss = (ShowRoomInOverlay && activeRoom is { HasMembers: true })
            ? new BossEncounter(BossGuideView.Empty, EnrageTimerView.Hidden)
            : (IsDemo ? _demo.SampleEncounter(nowMs) : _bossEncounter.Evaluate(nowMs));
        var rift = _events.GetRiftAlertOnly(Region, _settings.Current.RiftAlertEnabled, _settings.Current.RiftAlertMinutes);
        var pb = _sessions.ActivePersonalBestBanner(nowMs);
        // Aviso de evento: o mais próximo entre a agenda pública e a agenda do próprio usuário.
        var lead = TimeSpan.FromMinutes(Math.Clamp(_settings.Current.RiftAlertMinutes, 1, 180));
        _timers.RefreshInBackground(Region);
        (string Name, string Kind, TimeSpan In)? soonest = null;

        foreach (var t in _timers.Latest(Region).Upcoming)
        {
            var left = t.At - DateTimeOffset.Now;
            if (left <= TimeSpan.Zero || left > lead) continue;
            if (soonest is null || left < soonest.Value.In) soonest = (t.Name, t.Category, left);
            break; // a lista já vem ordenada
        }
        if (_schedule.NextAlert(DateTime.Now) is { } a && (soonest is null || a.In < soonest.Value.In))
            soonest = (a.Event.Name, a.Event.Kind, a.In);

        (string, string, string)? scheduled = soonest is { } sn ? (sn.Name, sn.Kind, FormatLeft(sn.In)) : null;

        return new Frame(damage, healing, _store.GetLocalPlayerEntityId(), targetName, focus >= 0, targets.Count, boss, rift,
            _store.GetLocalPlayerName(), scheduled, pb, activeRoom);
    }

    private static string FormatLeft(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes:D2}:{t.Seconds:D2}" : $"{t.Seconds}s";
    }

    private string BuildStatus()
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() <= Interlocked.Read(ref _copiedUntilMs))
            return "Resumo copiado!";
        return IsDemo ? StatusText : string.Empty;
    }

    private void Apply(Frame frame, string status)
    {
        if (!IsDemo || status == "Resumo copiado!") StatusText = status;
        NeedsIdentity = !IsDemo && string.IsNullOrEmpty(frame.LocalName);
        Banner.Apply(frame.Boss, frame.Rift, NeedsIdentity, frame.Scheduled, frame.PersonalBest);
        ApplyRoom(frame.ActiveRoom);
        UpdateActivity(frame);
        LastDamageSnapshot = frame.Damage;
        CanCycleTargets = frame.TargetCount > 0;
        IsTargetFocused = frame.Focused;
        SnapshotUpdated?.Invoke(this, frame.Damage);

        List<(PlayerStatistics P, long Amount, double PerSecond)> players;
        if (frame.Healing is { } heal)
        {
            var healSeconds = Math.Max(1, heal.BattleTimeMs > 0 ? heal.BattleTimeMs : frame.Damage.BattleTimeMs) / 1000.0;
            // HealingSnapshotBuilder (Core.Combat) agrega cada cura como SkillRole.Dps: o total fica em TotalDamage.
            players = heal.PlayerStats.Values
                .Select(p => (p, Amount: Math.Max(p.TotalDamage, p.HealAmount)))
                .Where(t => t.Amount > 0)
                .Select(t => (t.p, t.Amount, t.Amount / healSeconds))
                .OrderByDescending(t => t.Item2).Take(MaxRows).ToList();
        }
        else
        {
            players = frame.Damage.PlayerStats.Values.Where(p => p.TotalDamage > 0)
                .Select(p => (p, p.TotalDamage, p.Dps))
                .OrderByDescending(t => t.Item2).Take(MaxRows).ToList();
        }

        TargetName = frame.TargetName;
        HasRows = players.Count > 0;
        if (!HasRows)
        {
            Rows.Clear();
            TotalText = "0";
            return;
        }

        ElapsedText = NumberFormat.Clock(frame.Damage.BattleTimeMs);
        TotalText = NumberFormat.Compact(players.Sum(t => t.PerSecond));

        var total = Math.Max(1, players.Sum(t => t.Amount));
        var top = Math.Max(1, players[0].Amount);
        while (Rows.Count < players.Count) Rows.Add(new PlayerRowViewModel());
        while (Rows.Count > players.Count) Rows.RemoveAt(Rows.Count - 1);

        for (var i = 0; i < players.Count; i++)
        {
            var (p, amount, perSecond) = players[i];
            var row = Rows[i];
            row.PlayerId = p.PlayerId;
            row.Rank = i + 1;
            row.Name = string.IsNullOrWhiteSpace(p.Nickname) ? $"#{p.PlayerId}" : p.Nickname;
            row.Job = p.Job.ToString();
            row.PowerText = ShowPowerColumn ? FormatPowerBadge(p.GearScore, p.CombatPower, MeterPowerDisplay) : string.Empty;
            row.PowerTooltip = FormatPowerTooltip(p.GearScore, p.CombatPower);
            row.DpsText = NumberFormat.Compact(perSecond);
            row.DamageText = NumberFormat.Compact(amount);
            var share = frame.Healing is null ? p.DamageContribution : 100.0 * amount / total;
            row.ShareText = share.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            row.BarFraction = (double)amount / top;
            row.IsLocalPlayer = frame.LocalId == p.PlayerId;
        }
    }

    private void ApplyRoom(RosterSnapshot? room)
    {
        if (!ShowRoomInOverlay || room is null || !room.HasMembers)
        {
            ShowRoomPanel = false;
            if (RoomMembers.Count > 0) RoomMembers.Clear();
            return;
        }

        ShowRoomPanel = true;
        RoomTitle = $"{room.Title} ({room.Members.Count})";
        var avgParts = new List<string>(2);
        if (room.AverageGearScore > 0) avgParts.Add($"GS {room.AverageGearScore}");
        if (room.AverageCombatPower > 0) avgParts.Add($"CP {NumberFormat.Compact(room.AverageCombatPower)}");
        RoomAverageText = string.Join(" · ", avgParts);

        while (RoomMembers.Count < room.Members.Count) RoomMembers.Add(new RoomMemberRowViewModel());
        while (RoomMembers.Count > room.Members.Count) RoomMembers.RemoveAt(RoomMembers.Count - 1);

        for (var i = 0; i < room.Members.Count; i++)
        {
            var m = room.Members[i];
            var row = RoomMembers[i];
            row.Name = m.Nickname;
            row.Job = m.Job.ToString();
            row.LevelText = m.Level > 0 ? $"Nv.{m.Level}" : string.Empty;
            row.GearScoreText = m.GearScore > 0 ? m.GearScore.ToString(CultureInfo.InvariantCulture) : "—";
            row.CombatPowerText = m.CombatPower > 0 ? NumberFormat.Compact(m.CombatPower) : "—";
            row.LegionText = m.Legion ?? string.Empty;
            row.IsLeader = m.IsLeader;
            row.IsReady = m.IsReady;
            row.ShowReady = true;
            row.IsLocalPlayer = m.IsLocalPlayer;
        }
    }

    internal static string FormatPowerBadge(int gs, long cp, string mode) => mode switch
    {
        "off" => string.Empty,
        "gs" => gs > 0 ? $"GS {gs}" : string.Empty,
        "both" => (gs > 0, cp > 0) switch
        {
            (true, true) => $"{gs} · {NumberFormat.Compact(cp)}",
            (true, false) => $"GS {gs}",
            (false, true) => NumberFormat.Compact(cp),
            _ => string.Empty,
        },
        _ => cp > 0 ? NumberFormat.Compact(cp) : (gs > 0 ? $"GS {gs}" : string.Empty),
    };

    internal static string FormatPowerTooltip(int gs, long cp) => (gs > 0, cp > 0) switch
    {
        (true, true) => $"Gear Score: {gs:N0} · Poder de Combate: {cp:N0}",
        (true, false) => $"Gear Score: {gs:N0}",
        (false, true) => $"Poder de Combate: {cp:N0}",
        _ => "Clique para ver o detalhamento por skill",
    };

    public void Dispose()
    {
        _cts.Cancel();
        _demo.Stop();
        _ingestion.StopLive();
    }
}

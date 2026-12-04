using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Pipeline central de ingestão: captura libpcap → fila assíncrona → parser de protocolo → CombatDataStore/HpTracker.
/// </summary>
public sealed class CombatIngestionService : IDisposable
{
    private const int UnknownNpcMin = 1_000_000;
    private const int UnknownNpcMax = 10_000_000;

    private readonly IPacketCaptureService _capture;
    private readonly IPacketParser _parser;
    private readonly ICombatDataStore _store;
    private readonly IMobRepository _mobs;
    private readonly ISkillRepository _skills;
    private readonly HpTrackerService _hp;
    private readonly ILogger<CombatIngestionService> _logger;
    private readonly ConcurrentDictionary<int, int> _entityNpcId = new();
    private readonly Channel<CapturedPayload> _queue =
        Channel.CreateUnbounded<CapturedPayload>(new UnboundedChannelOptions { SingleReader = true });

    private CancellationTokenSource? _cts;
    private long _events;
    private long _payloads;

    public CombatIngestionService(
        IPacketCaptureService capture,
        IPacketParser parser,
        ICombatDataStore store,
        IMobRepository mobs,
        ISkillRepository skills,
        HpTrackerService hp,
        ILogger<CombatIngestionService> logger)
    {
        _capture = capture;
        _parser = parser;
        _store = store;
        _mobs = mobs;
        _skills = skills;
        _hp = hp;
        _logger = logger;

        _parser.DamageEventParsed += (_, e) => Guard("dano", () => Ingest(e));
        _parser.NicknameDiscovered += (_, d) => Guard("nickname", () => OnNickname(d.PlayerId, d.Nickname, d.IsConfirmedPlayer));
        _parser.LocalPlayerDiscovered += (_, d) => Guard("jogador local", () =>
        {
            _store.SetLocalPlayer(d.EntityId, d.Nickname);
            if (d.GearScore > 0 || d.CombatPower > 0)
                _store.SetPlayerPower(d.EntityId, d.GearScore, d.CombatPower, d.Nickname);
            _logger.LogInformation("Jogador local identificado (entidade {Id}, GS {Gs})", d.EntityId, d.GearScore);
        });
        // Trocar de mapa NÃO apaga a identidade: se o MyCharAppear_NT novo se perder, ficaríamos sem
        // saber quem é o jogador, os filtros afrouxariam e as linhas "#1234" voltariam. O id velho é
        // detectado por outro caminho, em DpsCalculatorService.MyTargets.
        _parser.MapEntered += (_, d) => Guard("troca de mapa", () =>
            _logger.LogInformation("Entrou no mapa {MapId}", d.MapId));
        // Grupo e sala: registrados no log porque só passam na formação da sala/party — facilita conferir
        // depois no arquivo de log se chegaram, sem precisar gravar tráfego de rede no momento exato.
        _parser.PartyRosterReceived += (_, d) => Guard("grupo", () =>
        {
            foreach (var m in d.Members)
                _logger.LogInformation("Grupo{Completo}: {Nome} (pcId {PcId}={Job}, nv {Nivel}, GS {Gs}, CP {Cp}, entidade {Id})",
                    d.Complete ? " completo" : "", m.Nickname, m.ClassId, JobClassExtensions.FromPcId(m.ClassId),
                    m.Level, m.GearScore, m.CombatPower, m.EntityId);
        });
        _parser.DungeonRoomUpdated += (_, r) => Guard("sala", () =>
        {
            _logger.LogInformation("Sala #{Id} '{Titulo}' ({Count} membro(s))", r.RoomId, r.Title, r.Members.Count);
            foreach (var m in r.Members)
                _logger.LogInformation("  Sala: {Nome} (pcId {PcId}={Job}, nv {Nivel}, GS {Gs}, CP {Cp}, pronto={Pronto})",
                    m.Nickname, m.ClassId, JobClassExtensions.FromPcId(m.ClassId), m.Level, m.GearScore, m.CombatPower, m.IsReady);
        });
        _parser.DungeonRoomMemberJoined += (_, j) => Guard("entrada na sala", () =>
            _logger.LogInformation("Entrou na sala: {Nome} (pcId {PcId}={Job}, nv {Nivel}, GS {Gs}, CP {Cp})",
                j.Member.Nickname, j.Member.ClassId, JobClassExtensions.FromPcId(j.Member.ClassId),
                j.Member.Level, j.Member.GearScore, j.Member.CombatPower));
        _parser.DungeonRoomLeft += (_, _) => Guard("saída da sala", () =>
            _logger.LogInformation("Saiu da sala"));
        _parser.MobNameDiscovered += (_, d) => Guard("nome de mob", () => _store.SetMobName(d.TargetId, d.Name));
        _parser.NpcTemplateDiscovered += (_, d) => Guard("template de NPC", () => OnNpcTemplate(d.EntityId, d.TemplateCode));
        _parser.SummonDetected += (_, d) => Guard("invocação", () => _store.RegisterSummon(d.SummonId, d.SummonerId));
        _parser.SummonAppeared += (_, d) => Guard("vida de invocação", () =>
        {
            _store.RegisterSummon(d.EntityId, d.OwnerId);
            if (d.NpcId > 0) OnNpcTemplate(d.EntityId, d.NpcId);
        });
        _parser.NpcAppeared += (_, d) => Guard("vida de NPC", () =>
        {
            _hp.ResetEntity(d.EntityId);
            if (d.NpcId > 0) OnNpcTemplate(d.EntityId, d.NpcId);
        });
        _parser.EntityRemoved += (_, d) => Guard("remoção de entidade", () =>
        {
            _hp.ResetEntity(d.EntityId);
            _parser.ResetEntityLife(d.EntityId);
        });
        _parser.HpUpdateEventParsed += (_, e) => Guard("HP", () => _hp.ProcessHpUpdate(e));
        _parser.ServerClockDiscovered += (_, e) => Guard("relógio servidor", () =>
            _store.SetServerClock(e.Region, e.Offset, e.TimestampMs));
    }

    public long EventCount => Interlocked.Read(ref _events);
    public long PayloadCount => Interlocked.Read(ref _payloads);
    public bool IsCapturing => _capture.IsRunning;
    public IPacketCaptureService Capture => _capture;

    public event EventHandler<DamageEvent>? EventIngested;

    public void StartLive()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _capture.PayloadCaptured += OnPayload;

        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var p in _queue.Reader.ReadAllAsync(ct))
                {
                    try { _parser.ProcessPayload(p); }
                    catch (Exception ex) { _logger.LogTrace(ex, "Erro ao processar payload de {Device}", p.DeviceName); }
                }
            }
            catch (OperationCanceledException) { }
        }, ct);

        try
        {
            _capture.Start();
        }
        catch
        {
            StopLive();
            throw;
        }
    }

    public void StopLive()
    {
        _capture.PayloadCaptured -= OnPayload;
        try { _capture.Stop(); } catch (Exception ex) { _logger.LogTrace(ex, "Erro ao parar captura"); }
        _cts?.Cancel();
        _cts = null;
    }

    private long _ultimoDanoMs;

    public void Ingest(DamageEvent e)
    {
        Interlocked.Increment(ref _events);

        // Primeiro dano depois de uma pausa: marca no log o começo do combate *antes* de qualquer
        // filtro do medidor. Com isso dá para separar "não chegou dano" de "chegou e foi filtrado"
        // quando alguém pergunta por que o overlay não apareceu.
        var agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (agora - Interlocked.Exchange(ref _ultimoDanoMs, agora) > 15_000)
        {
            _logger.LogInformation("Dano chegando: ator {Ator} → alvo {Alvo} ({Dano}); jogador local={Local}",
                e.ActorId, e.TargetId, e.Damage, _store.GetLocalPlayerEntityId()?.ToString() ?? "desconhecido");
        }

        if (_entityNpcId.TryGetValue(e.TargetId, out var npcId) && _store.GetMobName(e.TargetId) is null)
        {
            var mobName = _mobs.GetMobName(npcId);
            if (mobName is not null) _store.SetMobName(e.TargetId, mobName);
        }

        if (e.IsHeal || _skills.IsDirectHealSkill(e.SkillCode))
        {
            _store.AppendHealEvent(e);
        }
        else
        {
            _store.AppendDamageEvent(e);
        }

        EventIngested?.Invoke(this, e);
    }

    public void ResetCombat()
    {
        _store.FlushDamageData();
        Interlocked.Exchange(ref _events, 0);
    }

    private void OnNickname(int playerId, string nickname, bool confirmed)
    {
        _store.SetNickname(playerId, nickname, confirmed);
        if (confirmed && _entityNpcId.TryRemove(playerId, out _))
            _store.RemoveMobName(playerId);
    }

    private void OnNpcTemplate(int entityId, int templateCode)
    {
        var mobName = _mobs.GetMobName(templateCode);
        if (mobName is not null)
        {
            _entityNpcId[entityId] = templateCode;
            _store.SetEntityNpcId(entityId, templateCode);
            _store.SetMobName(entityId, mobName);
        }
        else if (templateCode is >= UnknownNpcMin and <= UnknownNpcMax)
        {
            _entityNpcId[entityId] = templateCode;
            _store.SetEntityNpcId(entityId, templateCode);
            _store.SetMobName(entityId, $"NPC #{templateCode}");
        }
    }

    private void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { _logger.LogError(ex, "Erro ao tratar evento de {What}", what); }
    }

    private void OnPayload(object? sender, CapturedPayload p)
    {
        Interlocked.Increment(ref _payloads);
        _queue.Writer.TryWrite(p);
    }

    public void Dispose() => StopLive();
}

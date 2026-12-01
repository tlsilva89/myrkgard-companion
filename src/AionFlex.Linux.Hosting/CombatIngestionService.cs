using System.Collections.Concurrent;
using System.Threading.Channels;
using AionFlex.Application.Data;
using AionFlex.Application.HpTracking;
using AionFlex.Core.Combat;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>
/// Liga captura → parser → DataRepository. No app original esse papel é do MainViewModel (camada de UI):
/// o parser só EMITE eventos; quem grava dano, nomes, invocações e identidade de NPC no repositório
/// (de onde o DpsCalculator lê) são os handlers do MainViewModel. Portados aqui (referências v2.221.2):
///
///   DamageEventParsed      → MainViewModel.cs:3397  OnDamageEventParsed     (núcleo: Append*, nome de mob)
///   NicknameDiscovered     → MainViewModel.cs:4185  OnNicknameDiscovered    (nome de jogador)
///   MobNameDiscovered      → OnMobNameDiscovered                            (nome de mob)
///   NpcTemplateDiscovered  → OnNpcTemplateDiscovered                        (NpcId → nome; faz o DpsCalculator
///                                                                             filtrar NPCs das linhas)
///   SummonDetected         → OnSummonDetected                               (invocação → dono)
///   SummonAppeared/NpcAppeared/EntityRemoved → EntityLifeRebaser            (vida de entidades reaproveitadas)
///   HpUpdateEventParsed    → OnHpUpdateEventParsed  (HpTracker)
///
/// Ainda NÃO portado (backlog B-014): filtros BossOnly/instância, sessão de treino, boss labels/links,
/// troca de personagem, servidor do jogador local, timers de boss/enrage, buffs, stagger, defesa.
/// </summary>
public sealed class CombatIngestionService : IDisposable
{
    private const int UnknownNpcMin = 1_000_000;
    private const int UnknownNpcMax = 10_000_000;

    private readonly IPacketCaptureService _capture;
    private readonly IPacketParser _parser;
    private readonly IDataRepository _repo;
    private readonly IMobRepository _mobs;
    private readonly HpTracker _hp;
    private readonly EntityLifeRebaser _lifeRebaser;
    private readonly ILogger<CombatIngestionService> _logger;
    private readonly ConcurrentDictionary<int, int> _entityNpcId = new();
    private readonly Channel<CapturedPayload> _queue =
        Channel.CreateUnbounded<CapturedPayload>(new UnboundedChannelOptions { SingleReader = true });
    private CancellationTokenSource? _cts;
    private long _events;
    private long _payloads;

    public CombatIngestionService(IPacketCaptureService capture, IPacketParser parser, IDataRepository repo,
        IMobRepository mobs, HpTracker hp, EntityLifeRebaser lifeRebaser, ILogger<CombatIngestionService> logger)
    {
        _capture = capture;
        _parser = parser;
        _repo = repo;
        _mobs = mobs;
        _hp = hp;
        _logger = logger;
        _lifeRebaser = lifeRebaser; // compartilhado via DI com o BossEncounterService

        _parser.DamageEventParsed += (_, e) => Guard("dano", () => Ingest(e));
        _parser.NicknameDiscovered += (_, d) => Guard("nickname", () => OnNickname(d.PlayerId, d.Nickname, d.IsConfirmedPlayer));
        _parser.LocalPlayerDiscovered += (_, d) => Guard("jogador local", () =>
            _logger.LogInformation("Jogador local identificado (entidade {Id})", d.EntityId));
        _parser.MobNameDiscovered += (_, d) => Guard("nome de mob", () => _repo.SetMobName(d.TargetId, d.Name));
        _parser.NpcTemplateDiscovered += (_, d) => Guard("template de NPC", () => OnNpcTemplate(d.EntityId, d.TemplateCode));
        _parser.SummonDetected += (_, d) => Guard("invocação", () => _repo.RegisterSummon(d.SummonId, d.SummonerId));
        _parser.SummonAppeared += (_, d) => Guard("vida de invocação", () => _lifeRebaser.OnSummonAppeared(d.EntityId, d.OwnerId, d.NpcId, d.TimestampMs));
        _parser.NpcAppeared += (_, d) => Guard("vida de NPC", () => _lifeRebaser.OnNpcAppeared(d.EntityId, d.NpcId, d.TimestampMs, d.FromDispatch));
        _parser.EntityRemoved += (_, d) => Guard("remoção de entidade", () => _lifeRebaser.OnEntityRemoved(d.EntityId, d.Reason, d.TimestampMs));
        _parser.HpUpdateEventParsed += (_, e) => Guard("HP", () => _hp.ProcessHpUpdate(e));
    }

    public long EventCount => Interlocked.Read(ref _events);
    public long PayloadCount => Interlocked.Read(ref _payloads);
    public bool IsCapturing => _capture.IsRunning;
    public IPacketCaptureService Capture => _capture;

    /// <summary>Disparado para cada evento de dano aceito (thread do parser ou do gerador demo).</summary>
    public event EventHandler<DamageEvent>? EventIngested;

    /// <summary>Inicia a captura ao vivo. Lança se não houver interface/permissão.</summary>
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

    /// <summary>Núcleo do OnDamageEventParsed original: nome do alvo via NpcId + gravação do evento.</summary>
    public void Ingest(DamageEvent e)
    {
        Interlocked.Increment(ref _events);

        // MainViewModel.cs:3419-3427 — nome do alvo a partir do NpcId conhecido
        if (_entityNpcId.TryGetValue(e.TargetId, out var npcId) && _repo.GetMobName(e.TargetId) is null)
        {
            var mobName = _mobs.GetMobName(npcId);
            if (mobName is not null) _repo.SetMobName(e.TargetId, mobName);
        }

        _repo.AppendDamageEvent(e);
        if (HealingPolicy.IsCountedDirectHeal(e))
            _repo.AppendHealEvent(e);
        EventIngested?.Invoke(this, e);
    }

    /// <summary>Equivalente ao "reset" do medidor (mantém nomes e identidades já aprendidos).</summary>
    public void ResetCombat()
    {
        _repo.FlushDamageData();
        Interlocked.Exchange(ref _events, 0);
    }

    private void OnNickname(int playerId, string nickname, bool confirmed)
    {
        _repo.SetNickname(playerId, nickname, confirmed);
        // Se a entidade havia sido rotulada como mob por engano, o original revoga o rótulo (:4192-4196).
        if (confirmed && _entityNpcId.TryRemove(playerId, out _))
            _repo.RemoveMobName(playerId);
    }

    // MainViewModel.OnNpcTemplateDiscovered (parte de identificação; o vínculo boss/invocação fica no B-014)
    private void OnNpcTemplate(int entityId, int templateCode)
    {
        _repo.SetEntityZKey(entityId, templateCode);
        var mobName = _mobs.GetMobName(templateCode);
        if (mobName is not null)
        {
            _entityNpcId[entityId] = templateCode;
            _repo.SetEntityNpcId(entityId, templateCode);
            _repo.SetMobName(entityId, mobName);
        }
        else if (templateCode is >= UnknownNpcMin and <= UnknownNpcMax)
        {
            // NPC fora do mobs.json: registrado como NPC desconhecido para o DpsCalculator filtrá-lo.
            _entityNpcId[entityId] = templateCode;
            _repo.SetEntityNpcId(entityId, templateCode);
            _repo.SetMobName(entityId, $"NPC #{templateCode}");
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

using System.Threading.Channels;
using AionFlex.Core.Combat;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>
/// Liga captura → parser → DataRepository, papel que no app original fica no MainViewModel
/// (MainViewModel.cs:2857 assinatura, :2936-2990 fila/consumo, :3397-3460 OnDamageEventParsed).
///
/// Versão mínima: grava todo evento (AppendDamageEvent / AppendHealEvent). Os filtros do original
/// (BossOnly fora de instância, sessão de treino, boss labels, nomes de mob) ainda não foram
/// portados — backlog B-014.
/// </summary>
public sealed class CombatIngestionService : IDisposable
{
    private readonly IPacketCaptureService _capture;
    private readonly IPacketParser _parser;
    private readonly IDataRepository _repo;
    private readonly ILogger<CombatIngestionService> _logger;
    private readonly Channel<CapturedPayload> _queue =
        Channel.CreateUnbounded<CapturedPayload>(new UnboundedChannelOptions { SingleReader = true });
    private CancellationTokenSource? _cts;
    private Task? _consumer;
    private long _events;
    private long _payloads;

    public CombatIngestionService(IPacketCaptureService capture, IPacketParser parser, IDataRepository repo,
        ILogger<CombatIngestionService> logger)
    {
        _capture = capture;
        _parser = parser;
        _repo = repo;
        _logger = logger;
        _parser.DamageEventParsed += (_, e) => Ingest(e);
    }

    public long EventCount => Interlocked.Read(ref _events);
    public long PayloadCount => Interlocked.Read(ref _payloads);
    public bool IsCapturing => _capture.IsRunning;
    public IPacketCaptureService Capture => _capture;

    /// <summary>Disparado para cada evento aceito (thread do parser ou do gerador demo).</summary>
    public event EventHandler<DamageEvent>? EventIngested;

    /// <summary>Inicia a captura ao vivo. Lança se não houver interface/permissão.</summary>
    public void StartLive()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _capture.PayloadCaptured += OnPayload;
        _consumer = Task.Run(async () =>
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

    /// <summary>Mesmo caminho do handler original: grava o evento para o DpsCalculator.</summary>
    public void Ingest(DamageEvent e)
    {
        Interlocked.Increment(ref _events);
        _repo.AppendDamageEvent(e);
        if (HealingPolicy.IsCountedDirectHeal(e))
            _repo.AppendHealEvent(e);
        EventIngested?.Invoke(this, e);
    }

    /// <summary>Equivalente ao "reset" do medidor.</summary>
    public void ResetCombat()
    {
        _repo.FlushDamageData();
        Interlocked.Exchange(ref _events, 0);
    }

    private void OnPayload(object? sender, CapturedPayload p)
    {
        Interlocked.Increment(ref _payloads);
        _queue.Writer.TryWrite(p);
    }

    public void Dispose() => StopLive();
}

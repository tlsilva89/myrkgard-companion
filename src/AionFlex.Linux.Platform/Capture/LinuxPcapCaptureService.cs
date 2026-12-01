using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using System.Threading.Channels;
using AionFlex.Core.Interfaces;
using AionFlex.Core.Models;
using AionFlex.Core.Network;
using Microsoft.Extensions.Logging;
using PacketDotNet;
using SharpPcap;
using SharpPcap.LibPcap;

namespace AionFlex.Linux.Platform.Capture;

/// <summary>
/// Substituto Linux do NpcapCaptureService original (mesmo contrato IPacketCaptureService e
/// mesma semântica de entrega — ver .claude/achados/05-captura-e-protocolo.md):
///  * filtro BPF idêntico ao original;
///  * payloads cliente→servidor descartados quando o SYN é observado;
///  * deduplicação/retransmissão por (srcPort,dstPort) + número de sequência TCP;
///  * entrega serializada num único consumidor.
/// Diferença: seleção de interfaces adequada ao Linux (sem pseudo-devices any/dbus/bluetooth/nf*),
/// configurável por AIONFLEX_CAPTURE_IFACES=eno1,lo.
/// </summary>
public sealed class LinuxPcapCaptureService : IPacketCaptureService
{
    public const string InterfacesEnvVar = "AIONFLEX_CAPTURE_IFACES";

    private const string PhysicalFilter = "tcp and not port 443 and not port 80 and not port 53 and not port 22";
    private const string LoopbackFilter = "tcp";
    private const int ReadTimeoutMs = 10;
    private const int KernelBufferBytes = 64 * 1024 * 1024;
    private const int SnaplenBytes = 262144;

    private static readonly string[] ExcludedPrefixes =
    [
        "any", "bluetooth", "dbus", "nflog", "nfqueue", "usbmon", "docker", "br-", "veth", "virbr", "vnet",
    ];

    private static readonly LinkLayers[] SupportedLinkLayers =
    [
        LinkLayers.Ethernet, LinkLayers.Null, LinkLayers.Loop, LinkLayers.Raw, LinkLayers.LinuxSll,
    ];

    private readonly ILogger<LinuxPcapCaptureService> _logger;
    private readonly GameLatencyEstimator? _latency;
    private readonly object _lock = new();
    private readonly List<LibPcapLiveDevice> _active = new();
    private readonly ConcurrentDictionary<(ushort, ushort), uint> _nextSeq = new();
    private readonly ConcurrentDictionary<(ushort, ushort), bool> _clientToServer = new();
    private Channel<CapturedPayload> _channel = NewChannel();
    private CancellationTokenSource? _cts;

    private long _received, _retransmissions, _gaps, _gapBytes, _queueDropped;

    public LinuxPcapCaptureService(ILogger<LinuxPcapCaptureService> logger, GameLatencyEstimator? latency = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _latency = latency;
    }

    public bool IsRunning { get; private set; }
    public long TcpRetransmissions => Interlocked.Read(ref _retransmissions);
    public long TcpGaps => Interlocked.Read(ref _gaps);
    public long TcpGapBytes => Interlocked.Read(ref _gapBytes);
    public long QueueDropped => Interlocked.Read(ref _queueDropped);
    public IReadOnlyList<string> ActiveDeviceNames { get { lock (_lock) return _active.Select(d => d.Name).ToList(); } }

    public event EventHandler<CapturedPayload>? PayloadCaptured;

    public void Start()
    {
        lock (_lock)
        {
            if (IsRunning) return;
            _channel = NewChannel();
            _cts = new CancellationTokenSource();

            var devices = SelectDevices(LibPcapLiveDeviceList.Instance, Environment.GetEnvironmentVariable(InterfacesEnvVar), _logger);
            if (devices.Count == 0)
                throw new InvalidOperationException("Nenhuma interface de captura elegível encontrada (ver AIONFLEX_CAPTURE_IFACES).");

            var failures = new List<string>();
            foreach (var d in devices)
            {
                try { Open(d); }
                catch (Exception ex)
                {
                    failures.Add($"{d.Name}: {ex.Message}");
                    _logger.LogError("Falha ao abrir {Device}: {Msg}", d.Name, ex.Message);
                }
            }

            if (_active.Count == 0)
            {
                var permissionHint = failures.Any(f => f.Contains("Permission", StringComparison.OrdinalIgnoreCase))
                    ? " Sem permissão: conceda CAP_NET_RAW+CAP_NET_ADMIN ao executável (tools/linux/grant-capture.sh)."
                    : string.Empty;
                throw new InvalidOperationException("Nenhuma interface pôde ser aberta." + permissionHint);
            }

            IsRunning = true;
            var token = _cts.Token;
            Task.Factory.StartNew(() => ConsumerLoop(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            _logger.LogInformation("Captura libpcap ativa em {Count} interface(s): {Names}", _active.Count, string.Join(", ", _active.Select(a => a.Name)));
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (!IsRunning) return;
            _logger.LogInformation("Parando captura (recebidos={Rx}, retrans={Re}, gaps={Gaps}, gapBytes={GapBytes}, descartados={Drop})",
                Interlocked.Read(ref _received), TcpRetransmissions, TcpGaps, TcpGapBytes, QueueDropped);
            _cts?.Cancel();
            foreach (var d in _active)
            {
                try { d.StopCapture(); d.Close(); }
                catch (Exception ex) { _logger.LogTrace(ex, "Erro ao fechar {Device}", d.Name); }
            }
            _active.Clear();
            _channel.Writer.TryComplete();
            IsRunning = false;
        }
    }

    public (long Received, long Dropped) GetCaptureStatistics()
    {
        long rx = 0, drop = 0;
        lock (_lock)
        {
            foreach (var d in _active)
            {
                try { var s = d.Statistics; rx += s.ReceivedPackets; drop += s.DroppedPackets; }
                catch { /* estatística indisponível */ }
            }
        }
        return (rx, drop);
    }

    public void Dispose() => Stop();

    /// <summary>Política de seleção de interfaces (pública para testes).</summary>
    public static List<LibPcapLiveDevice> SelectDevices(IEnumerable<LibPcapLiveDevice> all, string? explicitList, ILogger? logger = null)
    {
        var list = all.ToList();
        if (!string.IsNullOrWhiteSpace(explicitList))
        {
            var wanted = explicitList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
            var chosen = list.Where(d => wanted.Contains(d.Name)).ToList();
            foreach (var missing in wanted.Except(chosen.Select(c => c.Name)))
                logger?.LogWarning("Interface pedida em {Env} não existe: {Name}", InterfacesEnvVar, missing);
            return chosen;
        }

        var up = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown)
            .Select(n => n.Name)
            .ToHashSet(StringComparer.Ordinal);

        return list.Where(d =>
                !ExcludedPrefixes.Any(p => d.Name.StartsWith(p, StringComparison.Ordinal)) &&
                (d.Loopback || up.Contains(d.Name)))
            .ToList();
    }

    private void Open(LibPcapLiveDevice device)
    {
        device.Open(new DeviceConfiguration
        {
            Mode = DeviceModes.MaxResponsiveness,
            ReadTimeout = ReadTimeoutMs,
            BufferSize = KernelBufferBytes,
            // Default do SharpPcap = 65536: segmentos GRO/TSO no loopback passam disso, o payload
            // vem truncado e o dedupe por seq registra um falso GAP (visto ao vivo: 65483 bytes).
            Snaplen = SnaplenBytes,
        });

        if (!SupportedLinkLayers.Contains(device.LinkType))
        {
            device.Close();
            throw new NotSupportedException($"link-layer {device.LinkType} não suportado");
        }

        device.Filter = device.Loopback ? LoopbackFilter : PhysicalFilter;
        var label = device.Name;
        device.OnPacketArrival += (_, cap) =>
        {
            try { OnPacket(cap, label); }
            catch (Exception ex) { _logger.LogTrace(ex, "Erro processando pacote em {Device}", label); }
        };
        device.StartCapture();
        _active.Add(device);
        _logger.LogInformation("Capturando em {Device} (loopback={Loopback}, link={Link})", label, device.Loopback, device.LinkType);
    }

    private void OnPacket(PacketCapture cap, string device)
    {
        var raw = cap.GetPacket();
        var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
        var tcp = packet.Extract<TcpPacket>();
        if (tcp is null) return;

        ushort src = tcp.SourcePort, dst = tcp.DestinationPort;
        if (_latency is not null) ObserveLatency(raw, packet, tcp, src, dst, device);

        if (tcp.Synchronize && !tcp.Acknowledgment)
            _clientToServer.TryAdd((src, dst), true);

        var payload = tcp.PayloadData;
        if (payload is null || payload.Length == 0 || _clientToServer.ContainsKey((src, dst))) return;

        Interlocked.Increment(ref _received);
        if (!AcceptSequence((src, dst), tcp.SequenceNumber, payload.Length)) return;

        if (!_channel.Writer.TryWrite(new CapturedPayload(src, dst, payload, device)))
            Interlocked.Increment(ref _queueDropped);
    }

    /// <summary>Mesma regra do original: descarta retransmissões/duplicatas, contabiliza gaps.</summary>
    private bool AcceptSequence((ushort, ushort) key, uint seq, int len)
    {
        var end = seq + (uint)len;
        while (true)
        {
            if (!_nextSeq.TryGetValue(key, out var expected))
            {
                if (_nextSeq.TryAdd(key, end)) return true;
                continue;
            }

            var delta = (int)(seq - expected);
            if (delta < 0 && (int)(end - expected) <= 0)
            {
                Interlocked.Increment(ref _retransmissions);
                return false;
            }
            if (delta > 0)
            {
                Interlocked.Increment(ref _gaps);
                Interlocked.Add(ref _gapBytes, delta);
                _logger.LogWarning("TCP GAP: {Src}->{Dst} perdeu {Bytes} bytes (seq={Seq}, esperado={Exp})", key.Item1, key.Item2, delta, seq, expected);
            }
            if (_nextSeq.TryUpdate(key, end, expected)) return true;
        }
    }

    private void ObserveLatency(RawCapture raw, Packet packet, TcpPacket tcp, ushort src, ushort dst, string device)
    {
        try
        {
            var ip = packet.Extract<IPPacket>();
            if (ip is null) return;
            var ms = (raw.Timeval.Date - DateTime.UnixEpoch).TotalMilliseconds;
            _latency!.Observe(device, ip.SourceAddress, src, ip.DestinationAddress, dst, tcp.SequenceNumber,
                tcp.AcknowledgmentNumber, tcp.Acknowledgment, tcp.PayloadData ?? [], ms, Environment.TickCount64);
        }
        catch (Exception ex) { _logger.LogTrace(ex, "Falha na observação de latência"); }
    }

    private async Task ConsumerLoop(CancellationToken ct)
    {
        try
        {
            await foreach (var item in _channel.Reader.ReadAllAsync(ct))
            {
                try { PayloadCaptured?.Invoke(this, item); }
                catch (Exception ex) { _logger.LogError(ex, "Erro no assinante de payload"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static Channel<CapturedPayload> NewChannel() =>
        Channel.CreateUnbounded<CapturedPayload>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
}

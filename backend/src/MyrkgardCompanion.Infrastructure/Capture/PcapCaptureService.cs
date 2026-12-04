using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using MyrkgardCompanion.Domain.Interfaces;
using MyrkgardCompanion.Domain.ValueObjects;
using PacketDotNet;
using SharpPcap;
using SharpPcap.LibPcap;

namespace MyrkgardCompanion.Infrastructure.Capture;

/// <summary>
/// Captura passiva de pacotes TCP via libpcap (Linux) ou Npcap (Windows), com SharpPcap + PacketDotNet.
/// Filtra pseudo-devices no Linux, usa snaplen 256 KB (evita truncamento GRO/TSO no loopback),
/// descarta fluxos cliente→servidor após observar SYN e deduplica retransmissões por sequência TCP.
/// </summary>
public sealed class PcapCaptureService : IPacketCaptureService
{
    public const string InterfacesEnvVar = "MYRKGARD_CAPTURE_IFACES";

    /// <summary>Prefixo dos devices do Npcap: <c>\Device\NPF_{GUID}</c> (o GUID é o <c>NetworkInterface.Id</c>).</summary>
    private const string NpcapDevicePrefix = @"\Device\NPF_";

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

    private readonly ILogger<PcapCaptureService> _logger;
    private readonly GameLatencyEstimator? _latency;
    private readonly object _lock = new();
    private readonly List<LibPcapLiveDevice> _active = new();
    private readonly ConcurrentDictionary<(ushort, ushort), uint> _nextSeq = new();
    private readonly ConcurrentDictionary<(ushort, ushort), bool> _clientToServer = new();
    private Channel<CapturedPayload> _channel = NewChannel();
    private CancellationTokenSource? _cts;

    private long _received, _retransmissions, _gaps, _gapBytes, _queueDropped;

    public PcapCaptureService(ILogger<PcapCaptureService> logger, GameLatencyEstimator? latency = null)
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

            var devices = SelectDevices(ListDevices(), Environment.GetEnvironmentVariable(InterfacesEnvVar), _logger);
            if (devices.Count == 0)
                throw new InvalidOperationException($"Nenhuma interface de captura elegível encontrada (ver {InterfacesEnvVar}).");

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
                var permissionHint = failures.Any(f =>
                        f.Contains("Permission", StringComparison.OrdinalIgnoreCase) ||
                        f.Contains("denied", StringComparison.OrdinalIgnoreCase))
                    ? " " + PermissionHint
                    : string.Empty;
                throw new InvalidOperationException("Nenhuma interface pôde ser aberta." + permissionHint);
            }

            IsRunning = true;
            var token = _cts.Token;
            Task.Factory.StartNew(() => ConsumerLoop(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            _logger.LogInformation("Captura libpcap ativa em {Count} interface(s): {Names}",
                _active.Count, string.Join(", ", _active.Select(a => a.Name)));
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
                catch { }
            }
        }
        return (rx, drop);
    }

    public void Dispose() => Stop();

    /// <summary>
    /// Lista os devices de captura. Falha com mensagem clara quando a libpcap (Linux) ou o Npcap
    /// (Windows) não está instalado, em vez de um DllNotFoundException genérico.
    /// </summary>
    public static IReadOnlyList<LibPcapLiveDevice> ListDevices()
    {
        try
        {
            return LibPcapLiveDeviceList.Instance.ToList();
        }
        catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or BadImageFormatException)
        {
            throw new InvalidOperationException(MissingLibraryHint, ex);
        }
    }

    public static string MissingLibraryHint => OperatingSystem.IsWindows()
        ? "Npcap não encontrado. Instale o Npcap (https://npcap.com) para habilitar a captura."
        : "libpcap não encontrada. Instale o pacote libpcap da sua distribuição.";

    public static string PermissionHint => OperatingSystem.IsWindows()
        ? "Sem permissão: reinstale o Npcap sem a opção \"Restrict Npcap driver's access to Administrators only\" ou execute como administrador."
        : "Sem permissão: conceda CAP_NET_RAW+CAP_NET_ADMIN ao launcher (packaging/setup-caps.sh).";

    public static List<LibPcapLiveDevice> SelectDevices(IEnumerable<LibPcapLiveDevice> all, string? explicitList, ILogger? logger = null)
    {
        var list = all.ToList();
        var active = ActiveInterfaces();

        if (!string.IsNullOrWhiteSpace(explicitList))
        {
            var wanted = explicitList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var chosen = new List<LibPcapLiveDevice>();
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in list)
            {
                var hit = DeviceAliases(d.Name, active).FirstOrDefault(wanted.Contains);
                if (hit is null) continue;
                chosen.Add(d);
                matched.Add(hit);
            }
            foreach (var missing in wanted.Except(matched, StringComparer.OrdinalIgnoreCase))
                logger?.LogWarning("Interface pedida em {Env} não existe: {Name}", InterfacesEnvVar, missing);
            return chosen;
        }

        var keys = active.SelectMany(a => new[] { a.Name, a.Id }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return list.Where(d => IsEligible(d.Name, d.Loopback, keys)).ToList();
    }

    /// <summary>
    /// Decide se um device entra na captura automática. <paramref name="activeKeys"/> traz o nome e o ID
    /// das interfaces ativas do sistema: no Linux o device pcap tem o nome da interface (<c>enp5s0</c>);
    /// no Windows ele é <c>\Device\NPF_{GUID}</c> e só o GUID (<c>NetworkInterface.Id</c>) bate.
    /// </summary>
    public static bool IsEligible(string deviceName, bool loopback, IReadOnlySet<string> activeKeys)
    {
        if (ExcludedPrefixes.Any(p => deviceName.StartsWith(p, StringComparison.Ordinal))) return false;
        if (loopback) return true;
        if (activeKeys.Contains(deviceName)) return true;
        return NpcapInterfaceId(deviceName) is { } id && activeKeys.Contains(id);
    }

    /// <summary><c>\Device\NPF_{GUID}</c> → <c>{GUID}</c>. Null para nomes que não são do Npcap.</summary>
    public static string? NpcapInterfaceId(string deviceName) =>
        deviceName.StartsWith(NpcapDevicePrefix, StringComparison.OrdinalIgnoreCase) && deviceName.Length > NpcapDevicePrefix.Length
            ? deviceName[NpcapDevicePrefix.Length..]
            : null;

    /// <summary>Nomes aceitos em <see cref="InterfacesEnvVar"/>: o nome do device, o GUID e o nome amigável ("Ethernet").</summary>
    private static IEnumerable<string> DeviceAliases(string deviceName, IReadOnlyList<(string Name, string Id)> active)
    {
        yield return deviceName;
        if (NpcapInterfaceId(deviceName) is not { } id) yield break;
        yield return id;
        foreach (var a in active)
            if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase))
                yield return a.Name;
    }

    private static List<(string Name, string Id)> ActiveInterfaces() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown)
            .Select(n => (n.Name, n.Id))
            .ToList();

    private void Open(LibPcapLiveDevice device)
    {
        device.Open(new DeviceConfiguration
        {
            Mode = DeviceModes.MaxResponsiveness,
            ReadTimeout = ReadTimeoutMs,
            BufferSize = KernelBufferBytes,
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
                _logger.LogWarning("TCP GAP: {Src}->{Dst} perdeu {Bytes} bytes (seq={Seq}, esperado={Exp})",
                    key.Item1, key.Item2, delta, seq, expected);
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
            _latency!.Observe(device, ip.SourceAddress, src, ip.DestinationAddress, dst,
                tcp.SequenceNumber, tcp.AcknowledgmentNumber, tcp.Acknowledgment, tcp.PayloadData ?? [], ms);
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

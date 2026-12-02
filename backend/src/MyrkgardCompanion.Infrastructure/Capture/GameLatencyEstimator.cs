using System.Collections.Concurrent;
using System.Net;

namespace MyrkgardCompanion.Infrastructure.Capture;

/// <summary>Estimador passivo de latência (RTT) observando pares SEQ/ACK no tráfego TCP.</summary>
public sealed class GameLatencyEstimator
{
    private readonly ConcurrentDictionary<(ushort ClientPort, ushort ServerPort, uint ExpectedAck), double> _pending = new();
    private double _smoothedRttMs;

    public double CurrentRttMs => Volatile.Read(ref _smoothedRttMs);

    public void Observe(
        string device,
        IPAddress srcIp,
        ushort srcPort,
        IPAddress dstIp,
        ushort dstPort,
        uint seq,
        uint ack,
        bool isAck,
        byte[] payload,
        double timestampMs)
    {
        if (payload.Length > 0 && dstPort == 13328)
        {
            var expectedAck = seq + (uint)payload.Length;
            if (_pending.Count > 2048) _pending.Clear();
            _pending[(srcPort, dstPort, expectedAck)] = timestampMs;
        }
        else if (isAck && srcPort == 13328 && _pending.TryRemove((dstPort, srcPort, ack), out var sentMs))
        {
            var rtt = timestampMs - sentMs;
            if (rtt is > 0 and < 5000)
            {
                var prev = Volatile.Read(ref _smoothedRttMs);
                var next = prev <= 0 ? rtt : prev * 0.8 + rtt * 0.2;
                Volatile.Write(ref _smoothedRttMs, next);
            }
        }
    }
}

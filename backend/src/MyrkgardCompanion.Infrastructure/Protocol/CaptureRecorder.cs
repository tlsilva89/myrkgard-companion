using System.Buffers.Binary;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>
/// Gravador e reprodutor de capturas no formato leve `.mcap` (magic + versão + payloads TCP carimbados).
/// Permite gravar uma sessão real no AION 2 e reproduzi-la offline em testes sem precisar de sudo nem do jogo aberto.
/// </summary>
public sealed class CaptureRecorder : IDisposable
{
    private static readonly byte[] Magic = "MCAP"u8.ToArray();
    private const ushort FormatVersion = 1;

    private readonly BinaryWriter _writer;
    private readonly object _lock = new();
    private long _count;

    public CaptureRecorder(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        _writer = new BinaryWriter(File.Create(filePath));
        _writer.Write(Magic);
        _writer.Write(FormatVersion);
    }

    public long RecordedCount => Interlocked.Read(ref _count);

    public void Write(CapturedPayload payload, long? timestampMs = null)
    {
        var ts = timestampMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_lock)
        {
            _writer.Write(ts);
            _writer.Write(payload.SourcePort);
            _writer.Write(payload.DestinationPort);
            _writer.Write(payload.Payload.Length);
            _writer.Write(payload.Payload);
        }
        Interlocked.Increment(ref _count);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _writer.Flush();
            _writer.Dispose();
        }
    }

    /// <summary>Lê todos os payloads gravados em um arquivo `.mcap`.</summary>
    public static IEnumerable<(long TimestampMs, CapturedPayload Payload)> ReadAll(string filePath, string deviceLabel = "replay")
    {
        using var fs = File.OpenRead(filePath);
        using var br = new BinaryReader(fs);

        var magic = br.ReadBytes(4);
        if (magic.Length != 4 || !magic.AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Arquivo .mcap inválido (magic ausente).");

        var version = br.ReadUInt16();
        if (version != FormatVersion)
            throw new InvalidDataException($"Versão .mcap não suportada: {version}.");

        while (fs.Position + 16 <= fs.Length)
        {
            var ts = br.ReadInt64();
            var src = br.ReadUInt16();
            var dst = br.ReadUInt16();
            var len = br.ReadInt32();
            if (len < 0 || fs.Position + len > fs.Length) break;
            var data = br.ReadBytes(len);
            yield return (ts, new CapturedPayload(src, dst, data, deviceLabel));
        }
    }
}

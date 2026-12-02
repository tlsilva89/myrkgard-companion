using K4os.Compression.LZ4;

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>
/// Remontador de fluxo TCP em quadros delimitados por comprimento varint (7 bits),
/// com suporte a descompressão LZ4 e proteção contra crescimento ilimitado de buffer.
/// </summary>
public sealed class GameStreamReassembler
{
    private const int MaxFrameBytes = 1024 * 1024;       // 1 MiB por quadro
    private const int MaxBufferBytes = 4 * 1024 * 1024;  // 4 MiB de janela acumulada

    private byte[] _buffer = new byte[64 * 1024];
    private int _head;
    private int _tail;

    public int BufferedBytes => _tail - _head;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return;

        if (BufferedBytes + data.Length > MaxBufferBytes)
        {
            // Descarte defensivo se o stream perdeu sincronismo
            _head = 0;
            _tail = 0;
        }

        EnsureCapacity(data.Length);
        data.CopyTo(_buffer.AsSpan(_tail));
        _tail += data.Length;
    }

    /// <summary>Extrai todos os quadros completos presentes no buffer atual.</summary>
    public List<byte[]> DrainFrames()
    {
        var frames = new List<byte[]>();

        while (_head < _tail)
        {
            var span = _buffer.AsSpan(_head, _tail - _head);
            var offset = 0;
            if (!VarintReader.TryReadUInt32(span, ref offset, out var length))
                break;

            if (length == 0 || length > MaxFrameBytes)
            {
                // Byte fora de sincronismo: avança 1 byte para ressincronizar
                _head++;
                continue;
            }

            if (offset + (int)length > span.Length)
                break; // aguarda próximos segmentos TCP

            var frame = span.Slice(offset, (int)length).ToArray();
            _head += offset + (int)length;
            frames.Add(frame);
        }

        Compact();
        return frames;
    }

    /// <summary>Descomprime um bloco LZ4 conhecendo o tamanho original esperado.</summary>
    public static bool TryDecompressLz4(ReadOnlySpan<byte> compressed, int uncompressedLength, out byte[] output)
    {
        if (uncompressedLength <= 0 || uncompressedLength > MaxFrameBytes)
        {
            output = Array.Empty<byte>();
            return false;
        }

        var buffer = new byte[uncompressedLength];
        try
        {
            var written = LZ4Codec.Decode(compressed, buffer);
            if (written == uncompressedLength)
            {
                output = buffer;
                return true;
            }
        }
        catch
        {
            // bloco não é LZ4 válido
        }

        output = Array.Empty<byte>();
        return false;
    }

    public void Reset()
    {
        _head = 0;
        _tail = 0;
    }

    private void EnsureCapacity(int additional)
    {
        if (_tail + additional <= _buffer.Length) return;
        Compact();
        if (_tail + additional <= _buffer.Length) return;

        var nextSize = Math.Max(_buffer.Length * 2, _tail + additional);
        Array.Resize(ref _buffer, nextSize);
    }

    private void Compact()
    {
        if (_head == 0) return;
        var remaining = _tail - _head;
        if (remaining > 0)
            Buffer.BlockCopy(_buffer, _head, _buffer, 0, remaining);
        _head = 0;
        _tail = remaining;
    }
}

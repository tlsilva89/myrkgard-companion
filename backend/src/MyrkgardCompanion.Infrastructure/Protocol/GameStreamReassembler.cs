using System.Buffers.Binary;
using K4os.Compression.LZ4;

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>
/// Remontador do fluxo TCP do AION 2 (porta 13328):
///  1. Extrai quadros varint (totalLen inclui o próprio varint; os 3 últimos bytes sobrepõem o delimitador seguinte).
///  2. Detecta e descomprime blocos LZ4 delimitados por [varint frameLen][0xFF 0xFF][uint32 LE dsz][lz4...].
/// </summary>
public sealed class GameStreamReassembler
{
    private const int MinPacketBytes = 3;
    private const int MaxPacketBytes = 65536;   // o app oficial usa o mesmo teto de 64 KB por quadro
    private const int MaxDecompressedBytes = 1_000_000;
    private const int MaxCompressedBytes = 65_536;
    private const int MaxBufferBytes = 512 * 1024;

    private static ReadOnlySpan<byte> Lz4Magic => [0xFF, 0xFF];

    private byte[] _buffer = new byte[64 * 1024];
    private int _head;
    private int _tail;

    public int BufferedBytes => _tail - _head;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return;

        if (BufferedBytes + data.Length > MaxBufferBytes)
        {
            _head = 0;
            _tail = 0;
        }

        EnsureCapacity(data.Length);
        data.CopyTo(_buffer.AsSpan(_tail));
        _tail += data.Length;
    }

    /// <summary>Extrai todos os quadros AION 2 completos disponíveis no buffer atual (incluindo blocos LZ4 descomprimidos).</summary>
    public List<byte[]> DrainFrames()
    {
        var frames = new List<byte[]>();

        while (BufferedBytes >= MinPacketBytes)
        {
            var span = _buffer.AsSpan(_head, BufferedBytes);
            var varLen = 0;
            if (!VarintReader.TryReadUInt32(span, ref varLen, out var totalLen))
                break;

            // Caso 1: bloco comprimido LZ4: [varint frameLen][0xFF][0xFF][uint32 LE dsz][compressed...]
            if (varLen + 6 <= span.Length
                && span[varLen] == 0xFF && span[varLen + 1] == 0xFF
                && totalLen > 10 && totalLen <= MaxCompressedBytes + 16)
            {
                var dsz = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(varLen + 2, 4));
                if (dsz > 0 && dsz <= MaxDecompressedBytes)
                {
                    if (TryConsumeLz4Block(span, varLen, (int)totalLen, dsz, frames, out var consumed, out var needMoreBytes))
                    {
                        _head += consumed;
                        continue;
                    }
                    if (needMoreBytes)
                        break;
                }
            }

            // Caso 2: quadro AION 2 padrão [varint totalLen][opLo][opHi][body...]
            // O campo de tamanho ocupa 4 bytes no fio, mesmo quando o varint usa menos: o que sobra é
            // preenchimento, e `totalLen` o conta. Então o tamanho real do quadro é
            // totalLen - (4 - bytes do varint) — com varint de 1 byte dá o "-3" de antes, mas com 2 ou 3
            // bytes (a maioria dos quadros) a conta antiga cortava 1 ou 2 bytes a mais e o fluxo saía do
            // lugar, gerando registros com opcodes inexistentes e engolindo pacotes legítimos.
            var padding = 4 - varLen;
            if (padding < 0 || totalLen < (uint)padding || totalLen > MaxPacketBytes)
            {
                _head++;
                continue;
            }

            var actualLen = (int)totalLen - padding;
            if (actualLen < varLen + 2)      // não cabe nem o varint e os 2 bytes de opcode
            {
                _head++;
                continue;
            }

            if (span.Length < actualLen)
                break; // aguarda próximos segmentos TCP

            frames.Add(span[..actualLen].ToArray());
            _head += actualLen;
        }

        Compact();
        return frames;
    }

    private static bool TryConsumeLz4Block(
        ReadOnlySpan<byte> span,
        int varLen,
        int totalLen,
        int dsz,
        List<byte[]> frames,
        out int consumed,
        out bool needMoreBytes)
    {
        consumed = 0;
        needMoreBytes = false;

        // Candidatos de tamanho comprimido conforme variação do cabeçalho varint:
        //  1) wire real AION 2: compLen = totalLen - varLen - 8 (para varLen=2 dá totalLen-10; funciona também para blocos grandes com varLen=3)
        //  2) actualLen = totalLen - 3 → compLen = totalLen - varLen - 9
        //  3) legado compLen = totalLen - 10
        //  4) sem sobreposição +3 → compLen = totalLen - varLen - 6
        Span<int> raw = [totalLen - varLen - 8, totalLen - varLen - 9, totalLen - 10, totalLen - varLen - 6];
        Span<int> candidates = stackalloc int[4];
        var candidateCount = 0;

        foreach (var c in raw)
        {
            if (c <= 0 || dsz > c * 255) continue;
            var dup = false;
            for (var k = 0; k < candidateCount; k++)
                if (candidates[k] == c) { dup = true; break; }
            if (!dup) candidates[candidateCount++] = c;
        }

        for (var i = 0; i < candidateCount; i++)
        {
            var compLen = candidates[i];
            var needed = varLen + 6 + compLen;
            if (span.Length < needed)
            {
                needMoreBytes = true;
                continue;
            }

            if (TryDecompressLz4(span.Slice(varLen + 6, compLen), dsz, out var plain))
            {
                ExtractRecordsFromBuffer(plain, frames);
                consumed = needed;
                needMoreBytes = false;
                return true;
            }
        }

        return false;
    }

    /// <summary>Extrai sub-registros varint de um bloco descomprimido LZ4.</summary>
    public static void ExtractRecordsFromBuffer(ReadOnlySpan<byte> buffer, List<byte[]> target)
    {
        var pos = 0;
        var count = 0;
        while (pos + MinPacketBytes <= buffer.Length && count < 4096)
        {
            var offset = pos;
            if (!VarintReader.TryReadUInt32(buffer, ref offset, out var len))
                break;

            var padding = 4 - (offset - pos);
            var actualLen = (int)len - padding;
            if (padding < 0 || len < (uint)padding || len > MaxPacketBytes
                || actualLen < offset - pos + 2 || pos + actualLen > buffer.Length)
            {
                pos++;
                continue;
            }

            target.Add(buffer.Slice(pos, actualLen).ToArray());
            count++;
            pos += actualLen;
        }
    }

    public static bool TryDecompressLz4(ReadOnlySpan<byte> compressed, int uncompressedLength, out byte[] output)
    {
        if (uncompressedLength <= 0 || uncompressedLength > MaxDecompressedBytes)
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

namespace MyrkgardCompanion.Infrastructure.Protocol;

/// <summary>Leitor/escritor de inteiros varint de 7 bits (LEB128 sem sinal) sobre spans de bytes.</summary>
public static class VarintReader
{
    public static bool TryReadUInt32(ReadOnlySpan<byte> buffer, ref int offset, out uint value)
    {
        value = 0;
        var shift = 0;
        var pos = offset;

        while (pos < buffer.Length)
        {
            var b = buffer[pos++];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                offset = pos;
                return true;
            }
            shift += 7;
            if (shift >= 35) return false; // varint inválido/corrompido
        }

        return false; // incompleto
    }

    public static bool TryReadInt32(ReadOnlySpan<byte> buffer, ref int offset, out int value)
    {
        if (TryReadUInt32(buffer, ref offset, out var raw))
        {
            value = unchecked((int)raw);
            return true;
        }
        value = 0;
        return false;
    }

    public static int WriteUInt32(Span<byte> destination, uint value)
    {
        var i = 0;
        while (value >= 0x80)
        {
            destination[i++] = (byte)((value & 0x7F) | 0x80);
            value >>= 7;
        }
        destination[i++] = (byte)value;
        return i;
    }
}

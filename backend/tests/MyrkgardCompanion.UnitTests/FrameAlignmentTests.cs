using MyrkgardCompanion.Infrastructure.Protocol;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Alinhamento dos quadros. O campo de tamanho ocupa 4 bytes no fio mesmo quando o varint usa menos, e
/// o que sobra é preenchimento contado no valor: o quadro mede <c>tamanho − (4 − bytes do varint)</c>.
/// A conta antiga subtraía 3 sempre; em quadro com varint de 2 bytes isso cortava um byte a mais, o
/// fluxo saía do lugar e os pacotes seguintes viravam lixo (medido: ~46% a mais de eventos de combate
/// numa captura real depois da correção). Ver achados/05.
/// </summary>
public sealed class FrameAlignmentTests
{
    /// <summary>Monta um quadro como o do jogo: [varint tamanho][opcode BE][corpo].</summary>
    private static byte[] Frame(ushort opcode, int bodyLength)
    {
        var inner = 2 + bodyLength;                       // opcode + corpo
        Span<byte> varBuf = stackalloc byte[5];
        int varLen = 1, written;
        while (true)
        {
            written = VarintReader.WriteUInt32(varBuf, (uint)(varLen + inner + (4 - varLen)));
            if (written == varLen) break;
            varLen = written;
        }

        var frame = new byte[varLen + inner];
        varBuf[..varLen].CopyTo(frame);
        frame[varLen] = (byte)(opcode >> 8);
        frame[varLen + 1] = (byte)opcode;
        for (var i = 0; i < bodyLength; i++) frame[varLen + 2 + i] = (byte)(i & 0xFF);
        return frame;
    }

    [Theory]
    [InlineData(10)]    // varint de 1 byte
    [InlineData(200)]   // varint de 2 bytes — o caso que estava quebrado
    [InlineData(20000)] // varint de 3 bytes
    public void QuadrosSeguidos_SaemInteirosESemDeslocamento(int bodyLength)
    {
        var a = Frame(0x1C37, bodyLength);
        var b = Frame(0x0438, 24);

        var reassembler = new GameStreamReassembler();
        reassembler.Append(a);
        reassembler.Append(b);
        var frames = reassembler.DrainFrames();

        // Se o primeiro quadro for medido errado, o segundo começa no lugar errado e vira lixo.
        Assert.Equal(2, frames.Count);
        Assert.Equal(a, frames[0]);
        Assert.Equal(b, frames[1]);
    }

    [Fact]
    public void TamanhoMenorQueOProprioCabecalho_EDescartado()
    {
        var reassembler = new GameStreamReassembler();
        reassembler.Append([0x02, 0x00, 0x00, 0x00]);     // tamanho 2: não cabe nem varint + opcode

        Assert.Empty(reassembler.DrainFrames());
    }
}

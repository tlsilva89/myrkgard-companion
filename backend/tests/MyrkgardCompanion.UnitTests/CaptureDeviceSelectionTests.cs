using MyrkgardCompanion.Infrastructure.Capture;
using Xunit;

namespace MyrkgardCompanion.UnitTests;

/// <summary>
/// Seleção automática de interfaces de captura no Linux (libpcap) e no Windows (Npcap).
/// No Windows o device pcap se chama <c>\Device\NPF_{GUID}</c> e a interface do sistema "Ethernet";
/// só o GUID (NetworkInterface.Id) liga os dois.
/// </summary>
public sealed class CaptureDeviceSelectionTests
{
    private const string WifiGuid = "{5796FDB4-A13B-4976-BD09-6270DA3F5ADD}";

    private static HashSet<string> Keys(params string[] keys) => new(keys, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Linux_InterfaceAtivaPeloNome_EhSelecionada() =>
        Assert.True(PcapCaptureService.IsEligible("enp5s0", loopback: false, Keys("enp5s0", "enp5s0")));

    [Fact]
    public void Linux_InterfaceInativa_NaoEhSelecionada() =>
        Assert.False(PcapCaptureService.IsEligible("wlan0", loopback: false, Keys("enp5s0")));

    [Theory]
    [InlineData("any")]
    [InlineData("docker0")]
    [InlineData("veth12ab")]
    [InlineData("bluetooth-monitor")]
    public void Linux_PseudoDevices_SaoExcluidos(string device) =>
        Assert.False(PcapCaptureService.IsEligible(device, loopback: false, Keys(device)));

    [Fact]
    public void Loopback_SempreEhSelecionado()
    {
        Assert.True(PcapCaptureService.IsEligible("lo", loopback: true, Keys()));
        Assert.True(PcapCaptureService.IsEligible(@"\Device\NPF_Loopback", loopback: true, Keys()));
    }

    [Fact]
    public void Windows_DeviceNpcap_CasaPeloGuidDaInterfaceAtiva() =>
        Assert.True(PcapCaptureService.IsEligible(@"\Device\NPF_" + WifiGuid, loopback: false, Keys("Wi-Fi", WifiGuid)));

    [Fact]
    public void Windows_GuidEmCaixaDiferente_AindaCasa() =>
        Assert.True(PcapCaptureService.IsEligible(@"\Device\NPF_" + WifiGuid, loopback: false, Keys("Wi-Fi", WifiGuid.ToLowerInvariant())));

    [Fact]
    public void Windows_DeviceDeInterfaceInativa_NaoEhSelecionado() =>
        Assert.False(PcapCaptureService.IsEligible(@"\Device\NPF_{E0F8AE72-D7CF-4A63-A971-BDDB9669240E}", loopback: false,
            Keys("Wi-Fi", WifiGuid)));

    [Theory]
    [InlineData(@"\Device\NPF_{ABC}", "{ABC}")]
    [InlineData(@"\Device\NPF_Loopback", "Loopback")]
    [InlineData("enp5s0", null)]
    [InlineData(@"\Device\NPF_", null)]
    public void NpcapInterfaceId_ExtraiOGuid(string device, string? expected) =>
        Assert.Equal(expected, PcapCaptureService.NpcapInterfaceId(device));
}

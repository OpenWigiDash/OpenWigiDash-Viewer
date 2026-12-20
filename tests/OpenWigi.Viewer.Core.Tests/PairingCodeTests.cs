using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpenWigi.Viewer.Tests;

public sealed class PairingCodeTests
{
    [Theory]
    [InlineData("482913", "482913")]
    [InlineData(" 482 913 ", "482913")]
    [InlineData("482-913", "482913")]
    [InlineData("48291", null)]
    [InlineData("4829130", null)]
    [InlineData("http://192.168.0.10:47800/?t=abc", null)]
    [InlineData("", null)]
    public void Le_os_6_digitos(string text, string? code)
    {
        Assert.Equal(code, PairingCode.Normalize(text));
    }

    [Fact]
    public void Le_a_resposta_da_busca()
    {
        var from = IPAddress.Parse("192.168.0.10");
        Assert.Equal(new PairingCode.FoundPc("PC-DO-VICTOR", from, 47800),
            PairingCode.ParseAnswer("OWD1|PC-DO-VICTOR|47800"u8, from));
        Assert.Null(PairingCode.ParseAnswer("OWD2|PC|47800"u8, from));
        Assert.Null(PairingCode.ParseAnswer("OWD1|PC|abc"u8, from));
    }

    [Fact]
    public async Task Acha_o_PC_que_responde_no_loopback()
    {
        UdpClient server;
        try
        {
            server = new UdpClient(new IPEndPoint(IPAddress.Loopback, PairingCode.DiscoveryPort));
        }
        catch (SocketException)
        {
            return; // A porta já está em uso nesta máquina (um OpenWigiDash de verdade): não dá para fingir o PC.
        }
        using var _ = server;
        var answering = Task.Run(async () =>
        {
            var question = await server.ReceiveAsync();
            Assert.Equal("OWD?", Encoding.ASCII.GetString(question.Buffer));
            await server.SendAsync("OWD1|PC-TESTE|47801"u8.ToArray(), question.RemoteEndPoint);
        });

        var found = await PairingCode.DiscoverAsync(TimeSpan.FromSeconds(1));
        await answering;
        Assert.Contains(found, pc => pc.Name == "PC-TESTE" && pc.Port == 47801);
    }
}

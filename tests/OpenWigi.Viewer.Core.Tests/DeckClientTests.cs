using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;

namespace OpenWigi.Viewer.Tests;

public sealed class DeckClientTests
{
    [Theory]
    [InlineData("http://192.168.0.15:47800/?t=abc", "192.168.0.15:47800", "abc")]
    [InlineData("192.168.0.15:47800/?t=abc", "192.168.0.15:47800", "abc")]
    [InlineData("  http://pc-de-casa:47800/?x=1&t=a%2Bb  ", "pc-de-casa:47800", "a+b")]
    public void Le_o_link_de_pareamento(string text, string authority, string token)
    {
        var link = DeckLink.Parse(text);

        Assert.NotNull(link);
        Assert.Equal(authority, link.Authority);
        Assert.Equal(token, link.Token);
        Assert.Equal($"ws://{authority}/ws?t={Uri.EscapeDataString(token)}&w=800&h=480", link.SocketUri(800, 480).ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://192.168.0.15:47800/")]
    [InlineData("ftp://pc/?t=abc")]
    public void Recusa_o_que_nao_e_link(string? text) => Assert.Null(DeckLink.Parse(text));

    [Fact]
    public void Converte_rgb565_como_a_pagina()
    {
        byte[] source = [0xFF, 0xFF, 0x00, 0xF8, 0xE0, 0x07, 0x1F, 0x00];
        var bgra = new byte[16];

        Rgb565.ToBgra(source, bgra);

        Assert.Equal([255, 255, 255, 255, 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255], bgra);
    }

    [Fact]
    public async Task Faixa_fora_do_quadro_nao_vale()
    {
        await using var client = new DeckClient(DeckLink.Parse("http://pc/?t=x")!, 100, 100);

        Assert.False(client.Apply(Band(top: 2, rows: 2, width: 4, height: 3)));
        Assert.True(client.Apply(Band(top: 1, rows: 2, width: 4, height: 3)));
        Assert.True(client.HasFrame);
    }

    [Fact]
    public async Task Recebe_a_imagem_e_manda_o_toque()
    {
        await using var server = await FakeDeckServer.StartAsync();
        await using var client = new DeckClient(DeckLink.Parse($"http://127.0.0.1:{server.Port}/?t=codigo")!, 320, 200);
        var frame = new TaskCompletionSource();
        client.FrameChanged += () => frame.TrySetResult();
        client.Start();

        var socket = await server.AcceptAsync();
        Assert.Equal("/ws?t=codigo&w=320&h=200", server.Target);
        await socket.SendAsync(Band(0, 2, 4, 2), WebSocketMessageType.Binary, true, CancellationToken.None);
        await frame.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(DeckState.Live, client.State);

        await client.TouchAsync(true, 3, 1);
        var buffer = new byte[64];
        var received = await socket.ReceiveAsync(buffer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("d 3 1", Encoding.ASCII.GetString(buffer, 0, received.Count));
    }

    [Fact]
    public async Task Aberto_em_outro_lugar_para_de_reconectar()
    {
        await using var server = await FakeDeckServer.StartAsync();
        await using var client = new DeckClient(DeckLink.Parse($"http://127.0.0.1:{server.Port}/?t=codigo")!, 320, 200);
        var taken = new TaskCompletionSource();
        client.StateChanged += () => { if (client.State == DeckState.Taken) taken.TrySetResult(); };
        client.Start();

        var socket = await server.AcceptAsync();
        await socket.CloseOutputAsync((WebSocketCloseStatus)DeckClient.ReplacedStatus, "Aberto em outra aba ou aparelho", CancellationToken.None);

        await taken.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(1500);
        Assert.Equal(DeckState.Taken, client.State);
        Assert.Equal(1, server.Accepted);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 8)]
    [InlineData(9, 10)]
    public void Espera_mais_a_cada_tentativa(int tries, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), DeckClient.RetryDelay(tries));

    private static byte[] Band(int top, int rows, int width, int height)
    {
        var message = new byte[8 + rows * width * 2];
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(0), (ushort)top);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(2), (ushort)rows);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(6), (ushort)height);
        return message;
    }

    /// <summary>O lado do PC, mínimo: aceita o WebSocket como o Manager (TcpListener e o aperto de mão na mão).</summary>
    private sealed class FakeDeckServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<IDisposable> _open = [];

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public string? Target { get; private set; }
        public int Accepted { get; private set; }

        public static Task<FakeDeckServer> StartAsync()
        {
            var server = new FakeDeckServer();
            server._listener.Start();
            return Task.FromResult(server);
        }

        public async Task<WebSocket> AcceptAsync()
        {
            var client = await _listener.AcceptTcpClientAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            _open.Add(client);
            Accepted++;
            var stream = client.GetStream();
            var head = new StringBuilder();
            var one = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(one) == 1)
                head.Append((char)one[0]);
            var lines = head.ToString().Split("\r\n");
            Target = lines[0].Split(' ')[1];
            var key = lines.First(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))[18..].Trim();
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
            var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
            _open.Add(socket);
            return socket;
        }

        public ValueTask DisposeAsync()
        {
            foreach (var item in _open)
                item.Dispose();
            _listener.Stop();
            _listener.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

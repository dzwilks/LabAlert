using System.Net;
using System.Net.Sockets;
using System.Text;
using LabAlert;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace LabAlert.Api.Tests;

[TestFixture]
public class MllpListenerTests
{
    private const byte Vt = 0x0b;
    private const byte Fs = 0x1c;
    private const byte Cr = 0x0d;

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static MllpListener CreateListener(string? address, int port)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Mllp:Port"] = port.ToString()
        };
        if (address is not null)
            settings["Mllp:Address"] = address;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        return new MllpListener(config, new ResultStore(config), NullLogger<MllpListener>.Instance);
    }

    private static byte[] Frame(string hl7) =>
        [Vt, .. Encoding.UTF8.GetBytes(hl7), Fs, Cr];

    private static async Task<string> ReadMllpFrameAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[4096];
        using var payload = new MemoryStream();
        var state = 0;

        while (true)
        {
            var count = await stream.ReadAsync(buffer, ct);
            if (count == 0)
                throw new EndOfStreamException("Connection closed before completing MLLP frame.");

            for (var i = 0; i < count; i++)
            {
                var b = buffer[i];
                if (state == 0)
                {
                    Assert.That(b, Is.EqualTo(Vt));
                    state = 1;
                }
                else if (state == 1)
                {
                    if (b == Fs) state = 2;
                    else payload.WriteByte(b);
                }
                else
                {
                    Assert.That(b, Is.EqualTo(Cr));
                    return Encoding.UTF8.GetString(payload.ToArray());
                }
            }
        }
    }

    private static async Task<TcpClient> ConnectToListenerAsync(int port, MllpListener listener, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (listener.ExecuteTask is { IsFaulted: true } faulted)
                await faulted;

            var client = new TcpClient();
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(TimeSpan.FromMilliseconds(500));
            try
            {
                await client.ConnectAsync(IPAddress.Loopback, port, attemptCts.Token);
                return client;
            }
            catch (SocketException)
            {
                client.Dispose();
                await Task.Delay(25, ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                client.Dispose();
                await Task.Delay(25, ct);
            }
        }
    }

    [Test]
    public void StartAsync_InvalidAddress_ThrowsFormatException()
    {
        using var listener = CreateListener("not-an-ip", GetFreeTcpPort());

        Assert.ThrowsAsync<FormatException>(async () =>
        {
            await listener.StartAsync(CancellationToken.None);
            if (listener.ExecuteTask is not null)
                await listener.ExecuteTask;
        });
    }

    [Test]
    public async Task ValidMsh_WhenStoreSaveFails_ReturnsMllpFramedAeAckWithSwappedHeader()
    {
        var port = GetFreeTcpPort();
        using var listener = CreateListener("127.0.0.1", port);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await listener.StartAsync(cts.Token);
        try
        {
            using var client = await ConnectToListenerAsync(port, listener, cts.Token);
            await using var stream = client.GetStream();

            var hl7 = @"MSH|^~\&|LAB_APP|LAB_FAC|EMR_APP|EMR_FAC|20261129120000||ORU^R01|CTRL123|P|2.5" + "\r" +
                      "PID|1||P1||Doe^Jane\r" +
                      "OBR|1||ORD1|PANEL\r" +
                      "OBX|1|NM|WBC||14.5|10*3/uL|4.5-11.0|H|||F\r";

            await stream.WriteAsync(Frame(hl7), cts.Token);
            var ack = await ReadMllpFrameAsync(stream, cts.Token);
            var segments = ack.Split('\r', StringSplitOptions.RemoveEmptyEntries);

            Assert.That(segments, Has.Length.EqualTo(2));
            var msh = segments[0].Split('|');
            var msa = segments[1].Split('|');

            Assert.Multiple(() =>
            {
                Assert.That(msh[2], Is.EqualTo("EMR_APP"));
                Assert.That(msh[3], Is.EqualTo("EMR_FAC"));
                Assert.That(msh[4], Is.EqualTo("LAB_APP"));
                Assert.That(msh[5], Is.EqualTo("LAB_FAC"));
                Assert.That(msh[8], Is.EqualTo("ACK^R01^ACK"));
                Assert.That(msh[10], Is.EqualTo("P"));
                Assert.That(msh[11], Is.EqualTo("2.5"));
                Assert.That(msa, Is.EqualTo(new[] { "MSA", "AE", "CTRL123" }));
            });
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task MultipleFramesOnSingleConnection_ReturnsAckForEachFrame()
    {
        var port = GetFreeTcpPort();
        using var listener = CreateListener("127.0.0.1", port);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await listener.StartAsync(cts.Token);
        try
        {
            using var client = await ConnectToListenerAsync(port, listener, cts.Token);
            await using var stream = client.GetStream();

            var frame1 = Frame(@"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|ID1|P|2.5" + "\r");
            var frame2 = Frame(@"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120001||ORU^R01|ID2|P|2.5" + "\r");

            await stream.WriteAsync(frame1, cts.Token);
            var ack1 = await ReadMllpFrameAsync(stream, cts.Token);

            await stream.WriteAsync(frame2, cts.Token);
            var ack2 = await ReadMllpFrameAsync(stream, cts.Token);

            Assert.Multiple(() =>
            {
                Assert.That(ack1, Does.Contain("MSA|AE|ID1\r"));
                Assert.That(ack2, Does.Contain("MSA|AE|ID2\r"));
            });
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task MalformedStartByte_ClosesConnectionWithoutAck()
    {
        var port = GetFreeTcpPort();
        using var listener = CreateListener("127.0.0.1", port);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await listener.StartAsync(cts.Token);
        try
        {
            using var client = await ConnectToListenerAsync(port, listener, cts.Token);
            await using var stream = client.GetStream();

            var invalidBytes = Encoding.UTF8.GetBytes(@"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|ID1|P|2.5" + "\r");
            await stream.WriteAsync(invalidBytes, cts.Token);

            var buffer = new byte[64];
            var bytesRead = await stream.ReadAsync(buffer, cts.Token);
            Assert.That(bytesRead, Is.EqualTo(0));
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task InvalidFrameTerminator_ClosesConnectionWithoutAck()
    {
        var port = GetFreeTcpPort();
        using var listener = CreateListener("127.0.0.1", port);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await listener.StartAsync(cts.Token);
        try
        {
            using var client = await ConnectToListenerAsync(port, listener, cts.Token);
            await using var stream = client.GetStream();

            byte[] invalidTerminator = [Vt, .. Encoding.UTF8.GetBytes(@"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|ID1|P|2.5"), Fs, (byte)'\n'];
            await stream.WriteAsync(invalidTerminator, cts.Token);

            var buffer = new byte[64];
            var bytesRead = await stream.ReadAsync(buffer, cts.Token);
            Assert.That(bytesRead, Is.EqualTo(0));
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task MissingMshHeader_ClosesConnectionWithoutAck()
    {
        var port = GetFreeTcpPort();
        using var listener = CreateListener("127.0.0.1", port);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await listener.StartAsync(cts.Token);
        try
        {
            using var client = await ConnectToListenerAsync(port, listener, cts.Token);
            await using var stream = client.GetStream();

            await stream.WriteAsync(Frame("PID|1||P1||Doe^Jane\r"), cts.Token);

            var buffer = new byte[64];
            var bytesRead = await stream.ReadAsync(buffer, cts.Token);
            Assert.That(bytesRead, Is.EqualTo(0));
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }
}

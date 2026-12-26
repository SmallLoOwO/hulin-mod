using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HulinLab;

// A separate two-player protocol. Never open a game connection or load a game assembly.
public static class Room
{
    public static void Configure() => SandboxMode.Configure(["local.hulin.lan@1", "local.hulin.synthetic@1"]);

    public static IPAddress LocalAddress(string value)
    {
        if (IPAddress.TryParse(value, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork &&
            ip.ToString() == value) {
            var a = ip.GetAddressBytes();
            if (ip.Equals(IPAddress.Loopback) || a[0] == 10 ||
                (a[0] == 172 && a[1] is >= 16 and <= 31) || (a[0] == 192 && a[1] == 168))
                return ip;
        }
        throw new ArgumentException("Use 127.0.0.1 or a private IPv4 address.");
    }

    // Limit the entire frame, including a peer sending one byte at a time.
    public static async Task<string> Read(NetworkStream stream)
    {
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(SandboxMode.WelcomeTimeout));
        var buffer = new byte[160];
        for (int i = 0; i < buffer.Length; i++) {
            if (await stream.ReadAsync(buffer, i, 1, timer.Token) == 0)
                throw new EndOfStreamException();
            if (buffer[i] == '\n' && i > 0) return Encoding.ASCII.GetString(buffer, 0, i);
            if (buffer[i] is < 32 or > 126) break;
        }
        throw new InvalidDataException("INVALID FRAME");
    }

    public static async Task Send(NetworkStream stream, string message)
    {
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(SandboxMode.WelcomeTimeout));
        var bytes = Encoding.ASCII.GetBytes(message + "\n");
        await stream.WriteAsync(bytes, 0, bytes.Length, timer.Token);
    }

    static async Task Expect(NetworkStream stream, string expected)
    {
        if (await Read(stream) != expected) throw new InvalidDataException("UNEXPECTED MESSAGE");
    }

    public static async Task Host(TcpClient client, string vote, string move, ProgressStore progress, Action<string> report = null)
    {
        report ??= Console.WriteLine;
        var stream = client.GetStream();
        if (await Read(stream) != "HELLO " + SandboxMode.Marker) {
            await Send(stream, "REJECT");
            throw new InvalidDataException("REJECT HELLO");
        }
        var id = Guid.NewGuid().ToString("N");
        var settlement = new Settlement(progress, id);
        await Send(stream, $"WELCOME {SandboxMode.Marker} {id}");
        await Expect(stream, $"READY {id}");
        await Send(stream, $"START {id} P2");

        // Both players must choose the harder route. Only P2 submits actions over this socket.
        string peerVote = await Read(stream);
        if (peerVote != $"VOTE {id} 1 P2 left" && peerVote != $"VOTE {id} 1 P2 right")
            throw new InvalidDataException("INVALID VOTE");
        string route = vote == "right" && peerVote == $"VOTE {id} 1 P2 right" ? "right" : "left";
        string path = $"PATH {id} 1 {route}";
        await Send(stream, path);
        report(path);

        string peerMove = await Read(stream);
        int damage = move == "strike" ? 1 : 0;
        if (peerMove == $"ACT {id} 2 P2 strike") damage++;
        else if (peerMove != $"ACT {id} 2 P2 guard") throw new InvalidDataException("INVALID ACTION");
        bool clear = damage >= (route == "left" ? 1 : 2);
        string result = $"RESULT {id} 2 " + (clear ? "clear" : "loss");
        await Send(stream, result);
        await Expect(stream, $"ACK {id} 2");
        await Send(stream, $"END {id} 2");
        settlement.Apply(id, clear);
        report(result);
    }

    public static async Task Join(TcpClient client, string vote, string move, ProgressStore progress, Action<string> report = null)
    {
        report ??= Console.WriteLine;
        var stream = client.GetStream();
        await Send(stream, "HELLO " + SandboxMode.Marker);
        var welcome = (await Read(stream)).Split(' ');
        if (welcome.Length != 3 || welcome[0] != "WELCOME" ||
            SandboxMode.CheckWelcome(welcome[1]) != null || !Guid.TryParseExact(welcome[2], "N", out _))
            throw new InvalidDataException("REJECT WELCOME");
        string id = welcome[2];
        var settlement = new Settlement(progress, id);
        await Send(stream, $"READY {id}");
        await Expect(stream, $"START {id} P2");
        await Send(stream, $"VOTE {id} 1 P2 {vote}");
        var path = await Read(stream);
        if (path != $"PATH {id} 1 left" && path != $"PATH {id} 1 right")
            throw new InvalidDataException("INVALID PATH");
        report(path);
        await Send(stream, $"ACT {id} 2 P2 {move}");
        var result = await Read(stream);
        bool clear = result == $"RESULT {id} 2 clear";
        if (!clear && result != $"RESULT {id} 2 loss") throw new InvalidDataException("INVALID RESULT");
        await Send(stream, $"ACK {id} 2");
        await Expect(stream, $"END {id} 2");
        settlement.Apply(id, clear);
        report(result);
    }
}

public sealed class Settlement(ProgressStore progress, string room)
{
    bool applied;
    public bool Apply(string id, bool clear)
    {
        if (id != room || applied) return false;
        progress.Record(13, clear);
        applied = true;
        return true;
    }
}

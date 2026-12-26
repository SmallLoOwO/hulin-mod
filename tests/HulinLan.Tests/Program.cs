using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using HulinLab;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

GuestProtocol.Run();
Room.Configure();
var marker = SandboxMode.Marker;
var other = "HULIN-SANDBOX/1/" + SandboxMode.Hash(["other@1"]);
foreach (var s in new[] { "0.0.0.0", "::1", "localhost", "127.1", "203.0.113.1", "172.32.0.1" }) {
    try { Room.LocalAddress(s); throw new Exception("Address accepted"); }
    catch (ArgumentException) { }
}
foreach (var s in new[] { "10.0.0.1", "172.16.0.1", "192.168.0.1" }) Room.LocalAddress(s);
var store = new ProgressStore();
var once = new Settlement(store, "current");
Check(!once.Apply("old", true) && once.Apply("current", true) && !once.Apply("current", true)
    && store.Current.ClearedRuns == 1 && store.FileName == null, "Duplicate clear");
Console.WriteLine("PASS: private IPv4 filter, volatile progress and per-room deduplication");

async Task<string> Play(int port, string vote, string move, string route, string result)
{
    using var host = new Peer("host", port, "right", "strike");
    int bound = await host.Port();
    using var guest = new Peer("join", bound, vote, move);
    var g = await guest.Finish();
    var h = await host.Finish();
    Check(h == g, "Divergent state");
    var id = h.Split(' ')[1];
    Check(Guid.TryParseExact(id, "N", out _), "Invalid room ID");
    string expected = $"PATH {id} 1 {route}\nRESULT {id} 2 {result}\nDONE floor=13 clears=" +
        (result == "clear" ? "1" : "0");
    Check(h == expected, "Unexpected transcript: " + h);
    Console.WriteLine("PASS: host == guest, " + h.Replace(id, "<room>").Replace("\n", " | "));
    return id;
}

var first = await Play(0, "left", "guard", "left", "clear");
foreach (var (hello, error) in new[] {
    ("ordinary", "REJECT HELLO"), ("HELLO " + other, "REJECT HELLO"),
    ("HELLO " + marker.Replace("/1/", "/2/"), "REJECT HELLO"),
    (new string('x', 160), "INVALID FRAME"), ("bad\rdata", "INVALID FRAME")
}) {
    using var host = new Peer("host", 0);
    using var client = new TcpClient();
    await client.ConnectAsync(IPAddress.Loopback, await host.Port());
    var stream = client.GetStream();
    await Room.Send(stream, hello);
    if (error == "REJECT HELLO") Check(await Room.Read(stream) == "REJECT", "Expected refusal");
    Check(await host.Finish(error) == "", "State before HELLO");
}
Console.WriteLine("PASS: host rejects ordinary peers, module or protocol mismatch, oversize and malformed messages");

foreach (var welcome in new[] { "ordinary", $"WELCOME {other} {first}", null }) {
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var guest = new Peer("join", ((IPEndPoint)listener.LocalEndpoint).Port);
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
    using var client = await listener.AcceptTcpClientAsync(limit.Token);
    var stream = client.GetStream();
    Check(await Room.Read(stream) == "HELLO " + marker, "Missing greeting");
    if (welcome != null) await Room.Send(stream, welcome);
    Check(await guest.Finish(welcome == null ? "TIMEOUT" : "REJECT WELCOME") == "", "State before WELCOME");
    Check(await stream.ReadAsync(new byte[1], limit.Token) == 0, "Guest sent data before verification");
}
Console.WriteLine("PASS: guest rejects ordinary, incompatible and silent hosts without sending game state");

int reopen = 0;
foreach (var fault in new[] { "wrong-ready", "stale", "role", "duplicate", "disconnect" }) {
    using var host = new Peer("host", 0);
    reopen = await host.Port();
    using var client = new TcpClient();
    await client.ConnectAsync(IPAddress.Loopback, reopen);
    var stream = client.GetStream();
    await Room.Send(stream, "HELLO " + marker);
    string id = (await Room.Read(stream)).Split(' ')[2];
    if (fault == "wrong-ready") {
        await Room.Send(stream, $"READY {first}");
        Check(await host.Finish("UNEXPECTED MESSAGE") == "", "State before READY");
        continue;
    }
    await Room.Send(stream, $"READY {id}");
    Check(await Room.Read(stream) == $"START {id} P2", "No START");
    if (fault == "disconnect") {
        client.Close();
        await host.Finish("Stopped: EndOfStreamException");
    } else if (fault == "duplicate") {
        await Room.Send(stream, $"VOTE {id} 1 P2 left");
        Check(await Room.Read(stream) == $"PATH {id} 1 left", "No PATH");
        await Room.Send(stream, $"VOTE {id} 1 P2 left");
        await host.Finish("INVALID ACTION");
    } else {
        await Room.Send(stream, fault == "role" ? $"VOTE {id} 1 P1 left" : $"VOTE {first} 1 P2 left");
        await host.Finish("INVALID VOTE");
    }
}
Check(first != await Play(reopen, "right", "guard", "right", "loss"), "Room reused");
Console.WriteLine("PASS: bad READY, stale room, wrong role, replayed vote, disconnect and same-port restart");

sealed class Peer : IDisposable
{
    readonly Process process;
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(12);

    public Peer(string role, int port, string vote = "left", string move = "strike")
    {
        process = Process.Start(new ProcessStartInfo("dotnet") {
            ArgumentList = { typeof(Room).Assembly.Location, role, "127.0.0.1", port.ToString(), vote, move },
            RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true
        });
    }

    public async Task<int> Port()
    {
        string line = await process.StandardOutput.ReadLineAsync().WaitAsync(Limit);
        if (line == null || !line.StartsWith("LISTEN "))
            throw new Exception("No listener: " + await process.StandardError.ReadToEndAsync().WaitAsync(Limit));
        return int.Parse(line.Split(' ')[1]);
    }

    public async Task<string> Finish(string error = "")
    {
        await process.WaitForExitAsync().WaitAsync(Limit);
        string output = process.StandardOutput.ReadToEnd().Trim().ReplaceLineEndings("\n");
        string actual = process.StandardError.ReadToEnd().Trim();
        if (actual != error || process.ExitCode != (error == "" ? 0 : 1) ||
            (error != "" && output.Contains("DONE")))
            throw new Exception($"Expected '{error}', received '{actual}' and '{output}'");
        return output;
    }

    public void Dispose()
    {
        if (!process.HasExited) process.Kill();
        process.Dispose();
    }
}

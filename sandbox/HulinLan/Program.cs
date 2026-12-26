using System.Net;
using System.Net.Sockets;
using HulinLab;

if (args.Length < 1 || args.Length > 6 || args[0] is not ("host" or "join")) {
    Console.Error.WriteLine("HulinLan host|join [IPv4] [port] [left|right] [strike|guard] [slot]");
    return 2;
}

try {
    bool host = args[0] == "host";
    var ip = Room.LocalAddress(args.ElementAtOrDefault(1) ?? "127.0.0.1");
    if (!ushort.TryParse(args.ElementAtOrDefault(2) ?? "17777", out var port) || (!host && port == 0))
        throw new ArgumentException("Invalid port.");
    var vote = args.ElementAtOrDefault(3) ?? "left";
    var move = args.ElementAtOrDefault(4) ?? "strike";
    if (vote is not ("left" or "right") || move is not ("strike" or "guard"))
        throw new ArgumentException("Invalid vote or move.");
    var progress = new ProgressStore(args.ElementAtOrDefault(5));
    Room.Configure();
    if (host) {
        using var listener = new TcpListener(ip, port);
        listener.Start(1);
        Console.WriteLine($"LISTEN {((IPEndPoint)listener.LocalEndpoint).Port}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var client = await listener.AcceptTcpClientAsync(timeout.Token);
        listener.Stop();
        var peer = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
        if (IPAddress.IsLoopback(ip) != IPAddress.IsLoopback(Room.LocalAddress(peer.ToString())))
            throw new InvalidDataException("Unexpected peer.");
        await Room.Host(client, vote, move, progress);
    } else {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(SandboxMode.WelcomeTimeout));
        await client.ConnectAsync(ip, port, timeout.Token);
        await Room.Join(client, vote, move, progress);
    }
    Console.WriteLine($"DONE floor={progress.Current.LastFloor} clears={progress.Current.ClearedRuns}");
    return 0;
} catch (OperationCanceledException) {
    Console.Error.WriteLine("TIMEOUT");
} catch (InvalidDataException e) {
    Console.Error.WriteLine(e.Message);
} catch (Exception e) {
    // Do not log peer addresses, progress paths or remote input.
    Console.Error.WriteLine("Stopped: " + e.GetType().Name);
}
return 1;

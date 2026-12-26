using HulinLab;

static class GuestProtocol
{
    static void Expect(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
    }

    public static void Run()
    {
        try { throw new Exception(@"C:\Users\secret\file 192.0.2.1"); }
        catch (Exception ex) {
            var safe = DiagnosticText.Error(ex);
            Expect(safe.Contains("GuestProtocol.Run") && !safe.Contains("secret") && !safe.Contains("192."), "Stack privacy");
        }
        foreach (var value in new[] { "plugin.192.0.2.1", "id.123456789", "a/b", "x\nname" })
            Expect(DiagnosticText.Symbol(value) == "unknown", "Metadata privacy");
        string file = Path.GetTempFileName();
        try {
            const string squad = "local.hulin.playground";
            var choices = new ModuleChoices(file);
            var stale = new ModuleChoices(file);
            choices.Toggle(squad);
            Expect(new ModuleChoices(file).Off(squad), "Persist opt-out");
            try { stale.Toggle(squad); throw new Exception("Stale write"); } catch (IOException) {}
            foreach (string id in new[] { "local.hulin.guard", "local.hulin.core", "local.hulin.guestmenu",
                "local.hulin.sandbox.progress", "other.test", "local.hulin.x\nx" }) {
                try { choices.Toggle(id); throw new Exception("Unsafe opt-out"); } catch (ArgumentException) {}
            }
            choices.Toggle(squad);
            Expect(!new ModuleChoices(file).Off(squad), "Opt-in");
            File.WriteAllText(file, "local.hulin.guard");
            try { _ = new ModuleChoices(file); throw new Exception("Invalid setting"); } catch (InvalidDataException) {}
            Console.WriteLine("PASS: module settings, protected IDs, persistence and stale writes");
        } finally { File.Delete(file); }
        static string Manifest(byte b, string rule) => RoomList.Encode(["module@1.0:" + RoomGate.Fingerprint([RoomGate.Digest(new MemoryStream([b])), "rule=" + rule])]);
        var marker = Manifest(1, "A");
        Expect(marker != Manifest(2, "A") && marker != Manifest(1, "B"), "DLL bytes and settings");
        Expect(RoomGate.Fingerprint(["A","B"]) == RoomGate.Fingerprint(["B","A"]), "Manifest ordering");
        string[] parts = ["V","\n","","\n","3","\n","test-map"];
        string row = "local.hulin.test@1.0:" + new string('A', 64);
        var more = marker + "," + row;
        Expect(RoomList.Compare(marker, more, out _).Contains("多出 local.hulin.test"), "Extra");
        Expect(RoomList.Compare(more, marker, out _).Contains("缺少 local.hulin.test"), "Missing");
        Expect(RoomList.Compare(marker, marker.Replace("@1.", "@2."), out _).Contains("版本不同"), "Version");
        Expect(RoomList.Compare(marker, Manifest(2,"A"), out _).Contains("設定不同"), "Content");
        foreach (var invalid in new[] {more + "," + row, more + "+!", more.Replace("local.hulin","third") + "+",
            more.Replace(".test@",".core@") + "+", more + new string('A',900)})
            Expect(RoomList.Compare(marker, invalid, out _) == SandboxMode.MismatchReason, "Invalid list");
        int active = 1;
        var optional = RoomGate.Join(more + "+", id => { active--; return () => active++; });
        Expect(RoomGate.Approve(8, marker, optional.Payload(parts), out var server) == null, "Optional");
        optional.Connect(0);
        var reply = optional.Receive(0, server.Connect(0), 1);
        Expect(active == 0 && !optional.CanExchange, "Suspend before ack");
        optional.Receive(0, server.Receive(8, reply, 2), 3);
        Expect(optional.CanExchange, "Optional exchange");
        optional.Close(); optional.Close();
        Expect(active == 1, "Restore once");
        var failed = RoomGate.Join(more + "+," + row.Replace(".test@", ".fail@") + "+", id => {
            if (id.EndsWith(".fail")) throw new InvalidOperationException();
            active--; return () => active++;
        });
        RoomGate.Approve(8, marker, failed.Payload(parts), out server);
        failed.Connect(0);
        Expect(failed.Receive(0,server.Connect(0),1) == null && failed.Expired(1) && active == 1, "Rollback");
        var client = RoomGate.Join(marker);
        var payload = client.Payload(parts);
        Expect(payload.StartsWith("V\n\n1\n\n") && !payload.Contains("test-map"), "Minimal payload");
        var fullSuite = RoomList.Encode([
            "local.hulin.core@0.2.1:0123456789ABCDEF",
            "local.hulin.sandbox.progress@0.5.1:0123456789ABCDEF",
            "local.hulin.guestmenu@0.2.6:0123456789ABCDEF",
            "local.hulin.guard@0.2.6:0123456789ABCDEF",
            "local.hulin.playground@0.6.1:0123456789ABCDEF",
            "local.hulin.party@0.1.2:0123456789ABCDEF+",
            "local.hulin.training@0.1.2:0123456789ABCDEF+",
            "local.hulin.items@0.1.2:0123456789ABCDEF+",
            "local.hulin.damage@0.1.2:0123456789ABCDEF+",
            "local.hulin.balance@0.1.2:0123456789ABCDEF+",
            "local.hulin.truehints@0.1.2:0123456789ABCDEF+",
            "HulinProgress@1.0:0123456789ABCDEF"
        ]);
        // Refresh StartJoining retains the four original fields, without the v3 manifest.
        var refresh = string.Join("\n", parts[0], "", "1", "");
        Expect(RoomGate.Approve(8,fullSuite,refresh,out var guest) == SandboxMode.NotSandboxReason &&
            guest == null, "Refresh four-field join must fail closed");
        Console.WriteLine("PASS: four-field Refresh guest rejected before game data");
        var fullPayload = RoomGate.Join(fullSuite).Payload(parts);
        Expect(RoomGate.Approve(8, fullSuite, fullPayload, out _) == null, "Full 12-module suite fits in join payload");
        parts[2] = "signed";
        bool rejected = false;
        try { client.Payload(parts); } catch (InvalidOperationException) { rejected = true; }
        Expect(rejected, "Client cloud tag");
        parts[2] = "";
        foreach (string invalid in new[] { null, "", "V\n\n1\n", payload + "\n", payload.Replace("\n\n1", "\ntag\n1"),
            payload.Replace("\n1\n","\n2\n"), payload[..^1], payload.Replace(marker,Manifest(1,"B")) })
            Expect(RoomGate.Approve(8,marker,invalid,out var bad) != null && bad == null, "Invalid join");

        Expect(RoomGate.Approve(8, marker, payload, out var host) == null, "Approval");
        Expect(host.TestCode == client.TestCode && host.TestCode.Length == 8, "Matching report code");
        var welcome = host.Connect(1);
        client.Connect(1);
        Expect(client.Receive(2, welcome, 2) == null && !client.CanExchange, "Wrong sender");
        var ack = client.Receive(0, welcome, 2);
        Expect(!client.CanExchange && !host.CanExchange, "No early data");
        Expect(host.Receive(9, ack, 2) == null && !host.CanExchange, "Cross-client ack");
        var ready = host.Receive(8, ack, 3);
        Expect(host.CanExchange && !client.CanExchange, "Host verified ack");
        client.Receive(0, ready, 3);
        Expect(client.CanExchange && client.Receive(0,ready,4) == null && !client.Expired(100), "Release once");
        host.Close();
        client.Close();
        Expect(!host.CanExchange && !client.CanExchange && client.Receive(0,ready,4) == null, "Disconnect");

        var next = RoomGate.Join(marker);
        next.Connect(0);
        next.Receive(0, welcome, 1);
        Expect(next.Expired(1) && !next.CanExchange, "Stale welcome");
        next = RoomGate.Join(marker);
        next.Connect(0);
        Expect(!next.Expired(4.99) && next.Expired(5) && next.Error == SandboxMode.NoWelcomeReason, "No mod response");
        next = RoomGate.Join(marker);
        RoomGate.Approve(8, marker, next.Payload(parts), out host);
        welcome = host.Connect(0);
        ack = next.Receive(0,welcome,0);
        ready = host.Receive(8,ack,0);
        next.Receive(0,ready,0);
        Expect(!next.CanExchange, "Received welcome before local callback");
        next.Connect(1);
        Expect(next.CanExchange, "Early welcome recovered");
        RoomGate.Approve(8, marker, next.Payload(parts), out host);
        host.Connect(0);
        Expect(host.Receive(8,ack,5) == null && !host.CanExchange && host.Expired(5), "Late ack");
        var badRestore = RoomGate.Join(more + "+", id => () => throw new InvalidOperationException());
        RoomGate.Approve(8, marker, badRestore.Payload(parts), out server);
        badRestore.Connect(0);
        badRestore.Receive(0, server.Connect(0), 1);
        Expect(badRestore.Expired(5) && RoomGate.RestoreFailed, "Failed resume requires restart");
        Console.WriteLine("PASS: guest v3 compatibility, guest-only payload, mutual confirmation, sender, timeout, cleanup and reconnect");
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HulinLab
{
    // Pure protocol state, one instance per connection. Compatibility, not peer authentication.
    internal sealed class RoomGate
    {
        enum Step { Welcome, Ack, Ready, Open, Closed }
        Step step;
        readonly string token;
        readonly string manifest;
        string agreed;
        readonly Func<string, Action> suspend;
        readonly Stack<Action> resume = new Stack<Action>();
        public static bool RestoreFailed { get; private set; }
        readonly ulong peer;
        double deadline = double.PositiveInfinity;
        bool connected;
        public bool Open => step == Step.Open;
        public string TestCode => token.Substring(token.Length - 8);
        public bool FirstDataSeen { get; set; }
        public string Error { get; private set; }

        public static string Fingerprint(IEnumerable<string> entries)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, Encoding.UTF8, true);
            foreach (string item in entries.OrderBy(s => s, StringComparer.Ordinal)) writer.Write(item);
            writer.Flush();
            bytes.Position = 0;
            return Digest(bytes);
        }

        public static string Digest(Stream stream)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        RoomGate(ulong peer, string token, Step first, string manifest, Func<string, Action> suspend = null)
        {
            this.peer = peer;
            this.token = token;
            this.manifest = manifest;
            if (peer != 0) agreed = token + "/" + Fingerprint(new[] { manifest });
            this.suspend = suspend;
            step = first;
        }

        public static RoomGate Join(string marker, Func<string, Action> suspend = null) =>
            new RoomGate(0, Guid.NewGuid().ToString("N"), Step.Welcome, marker, suspend);

        public string Payload(string[] parts)
        {
            if (peer != 0 || parts.Length != 7 || string.IsNullOrEmpty(parts[0]) ||
                parts[0].IndexOfAny(new[] {'\r','\n','\0'}) >= 0 || !string.IsNullOrEmpty(parts[2]))
                throw new InvalidOperationException("Expected a guest join");
            // Only advertise the first guest level. No local unlock map or identity.
            var payload = parts[0] + "\n\n1\n\n" + manifest + "/" + token;
            if (Encoding.UTF8.GetByteCount(payload) > 1024) throw new InvalidOperationException();
            return payload;
        }

        public static string Approve(ulong peer, string marker, string payload, out RoomGate gate)
        {
            gate = null;
            if (payload != null && payload.Length > 1024) return SandboxMode.MismatchReason;
            var lines = (payload ?? "").Split('\n');
            if (peer == 0 || string.IsNullOrEmpty(marker) || lines.Length != 5 || lines[0].Length == 0 ||
                lines[1] != "" || lines[2] != "1" || lines[3] != "" ||
                payload.IndexOfAny(new[] { '\r', '\0' }) >= 0) return SandboxMode.NotSandboxReason;
            var split = lines[4].LastIndexOf('/');
            if (split <= 0 || !Guid.TryParseExact(lines[4].Substring(split + 1), "N", out var nonce))
                return SandboxMode.NotSandboxReason;
            var reason = RoomList.Compare(marker, lines[4].Substring(0, split), out _);
            if (reason != null) return reason;
            gate = new RoomGate(peer, nonce.ToString("N"), Step.Ack, marker);
            return null;
        }

        public string Connect(double now)
        {
            if (connected || step == Step.Closed) return null;
            connected = true;
            deadline = now + SandboxMode.WelcomeTimeout;
            return peer == 0 ? null : "welcome/" + token + "/" + manifest;
        }

        public string Receive(ulong sender, string message, double now)
        {
            if (sender != peer || Open || step == Step.Closed || Expired(now)) return null;
            // An early welcome may arrive before the local connection callback.
            var prefix = "welcome/" + token + "/";
            if (step == Step.Welcome && message != null && message.StartsWith(prefix, StringComparison.Ordinal)) {
                var remote = message.Substring(prefix.Length);
                var reason = RoomList.Compare(remote, manifest, out var pauses);
                if (reason != null) { Close(reason); return null; }
                try {
                    foreach (var id in pauses) resume.Push(suspend(id) ?? throw new InvalidOperationException());
                } catch {
                    Close("無法暫停多出的模組，請移除後重開遊戲。");
                    return null;
                }
                agreed = token + "/" + Fingerprint(new[] { remote });
                step = Step.Ready;
                return "ack/" + agreed;
            }
            if (step == Step.Ack && connected && message == "ack/" + agreed) {
                step = Step.Open;
                return "ready/" + agreed;
            }
            if (step == Step.Ready && message == "ready/" + agreed) {
                step = Step.Open;
                return null;
            }
            Close(SandboxMode.MismatchReason);
            return null;
        }

        public bool Expired(double now)
        {
            if (!Open && step != Step.Closed && now >= deadline) Close(SandboxMode.NoWelcomeReason);
            return step == Step.Closed;
        }

        public bool CanExchange => connected && Open;
        internal static void Restore(Action action)
        {
            try { action(); }
            catch { RestoreFailed = true; }
        }

        public void Close(string reason = null)
        {
            step = Step.Closed;
            Error = reason;
            while (resume.Count != 0) Restore(resume.Pop());
            if (RestoreFailed) Error = "模組還原失敗，請重開遊戲。";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HulinLab
{
    // Offline guest LAN mode: the handshake marker. Kept free of game and BepInEx types so it can be
    // tested on its own, the same way as HulinProgress.
    public static class SandboxMode
    {
        public const string ModulePrefix = "local.hulin.";
        public const string WelcomeMessage = "hulin.sandbox.welcome";
        public const float WelcomeTimeout = 5f;

        public const string NotSandboxReason = "這個房間是離線沙盒房間，只接受同樣以離線沙盒模式啟動的訪客。";
        public const string MismatchReason = "雙方的沙盒模組不一致，不能加入。請確認兩邊安裝了相同版本的 Hulin 模組。";
        public const string NoWelcomeReason = "這個房間不是離線沙盒房間。請確認房主也以離線沙盒模式啟動。";

        const string Protocol = "HULIN-SANDBOX/1/";
        static string marker = Protocol + Hash(null);

        // True once the sandbox plugin has put the mode on for this start. Integration plugins
        // check it before they touch the game.
        public static bool Active => active;
        static bool active;

        // This compares the supplied module manifests. It does not authenticate either peer.
        public static string Marker => marker;

        public static void Configure(IEnumerable<string> modules)
        {
            marker = Protocol + Hash(modules);
            active = true;
        }

        public static string Hash(IEnumerable<string> modules)
        {
            var text = string.Join("\n", (modules ?? Enumerable.Empty<string>()).OrderBy(m => m, StringComparer.Ordinal));
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
            var hex = new StringBuilder(16);
            for (int i = 0; i < 8; i++) hex.Append(bytes[i].ToString("x2"));
            return hex.ToString();
        }

        // The game joins "version\ntag\nunlock\nmap" into one payload. The marker rides along as a
        // fifth line that the game's own approval code never reads.
        public static string BuildPayload(string[] parts) => string.Concat(parts) + "\n" + marker;

        // The refusal reason for a joiner's payload, or null to let the game's own approval continue.
        public static string CheckPayload(string payload)
        {
            var lines = (payload ?? "").Split('\n');
            if (lines.Length != 5 || lines[0].Length == 0 || lines[1].Length != 0 ||
                payload.IndexOfAny(new[] { '\r', '\0' }) >= 0) return NotSandboxReason;
            return CheckMarker(lines[4]);
        }

        // The refusal reason for a host's welcome, or null when the room matches.
        public static string CheckWelcome(string welcome) => CheckMarker(welcome);

        static string CheckMarker(string theirs)
        {
            if (theirs == null || !theirs.StartsWith(Protocol, StringComparison.Ordinal)) return NotSandboxReason;
            return theirs == marker ? null : MismatchReason;
        }
    }
}

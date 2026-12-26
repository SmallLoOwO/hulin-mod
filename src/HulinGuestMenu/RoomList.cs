using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HulinLab
{
    internal static class RoomList
    {
        public const string Prefix = "HULIN-SANDBOX/3/";
        // Keep the approval payload under 1 KiB, including the game header and nonce.
        const int Limit = 900;
        static readonly Regex format = new Regex(
            @"\A([a-zA-Z0-9_.-]{1,80})@([0-9.]{1,24}):([A-F0-9]{16}|[A-F0-9]{64})(\+?)\z");

        public static bool Optional(string id) => id.StartsWith("local.hulin.", StringComparison.Ordinal)
            && id != "local.hulin.core" && id != "local.hulin.sandbox.progress"
            && id != "local.hulin.guard" && id != "local.hulin.guestmenu";

        public static string Encode(IEnumerable<string> entries)
        {
            var value = Prefix + string.Join(",", entries.OrderBy(x => x, StringComparer.Ordinal));
            if (Parse(value) == null) throw new InvalidOperationException("Invalid or oversized module list");
            return value;
        }

        static Dictionary<string, Match> Parse(string value)
        {
            if (value == null || value.Length > Limit || !value.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            var result = new Dictionary<string, Match>(StringComparer.Ordinal);
            foreach (var row in value.Substring(Prefix.Length).Split(',')) {
                var match = format.Match(row);
                var id = match.Groups[1].Value;
                if (!match.Success || !Version.TryParse(match.Groups[2].Value, out _) ||
                    (row.EndsWith("+", StringComparison.Ordinal) && !Optional(id)) || result.ContainsKey(id)) return null;
                result.Add(id, match);
            }
            return result;
        }

        public static string Compare(string host, string guest, out List<string> pauses)
        {
            pauses = new List<string>();
            var required = Parse(host);
            var actual = Parse(guest);
            if (required == null || actual == null) return SandboxMode.MismatchReason;
            var issues = new List<string>();
            foreach (var item in required) {
                var id = item.Key;
                if (!actual.TryGetValue(id, out var found)) issues.Add("缺少 " + id);
                else if (item.Value.Groups[2].Value != found.Groups[2].Value)
                    issues.Add($"版本不同 {id}（房主 {item.Value.Groups[2].Value}，你 {found.Groups[2].Value}）");
                else if (item.Value.Value != found.Value) issues.Add("檔案或設定不同 " + id);
            }
            foreach (var item in actual) {
                if (required.ContainsKey(item.Key)) continue;
                if (item.Value.Groups[4].Length != 0) pauses.Add(item.Key);
                else issues.Add("多出 " + item.Key);
            }
            if (issues.Count == 0) return null;
            string reason = "請依房主清單調整模組後重開遊戲。";
            foreach (var issue in issues) {
                if (reason.Length + issue.Length > 290) return reason + "…";
                reason += "\n" + issue;
            }
            return reason;
        }
    }
}

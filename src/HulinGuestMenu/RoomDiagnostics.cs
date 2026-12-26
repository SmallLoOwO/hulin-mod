using System;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace HulinLab
{
    internal static class RoomDiagnostics
    {
        static void Log(string text) => GuestMenu.TraceRoom("DIAG " + text);

        internal static void Start(string hash)
        {
            Application.logMessageReceived += Observe;
            try {
                Log("mode=sandbox build=27624637 sha256=" + hash);
                foreach (var plugin in Chainloader.PluginInfos.Values)
                    Log("plugin=" + DiagnosticText.Symbol(plugin.Metadata.GUID) + " version=" + plugin.Metadata.Version
                        + (ModuleManager.Active(plugin.Metadata.GUID) ? " enabled" : " off"));
                foreach (var method in Harmony.GetAllPatchedMethods().ToArray()) {
                    var info = Harmony.GetPatchInfo(method);
                    if (info == null) continue;
                    var owners = info.Owners.Distinct().ToArray();
                    if (!owners.Contains(GuestPatches.Owner) && !owners.Contains(LanPatches.Owner)) continue;
                    var name = DiagnosticText.Symbol(method.DeclaringType?.FullName) + "." + DiagnosticText.Symbol(method.Name);
                    Log((owners.Length > 1 ? "shared " : "patched ") + name + " owners="
                        + string.Join(",", owners.Select(DiagnosticText.Symbol)));
                }
            } catch (Exception error) { Log("inventory failed " + DiagnosticText.Error(error)); }
        }

        internal static void Stop() => Application.logMessageReceived -= Observe;

        // Unity includes source paths and user-controlled text. Extract method names only.
        static void Observe(string ignored, string stack, LogType kind)
        {
            if (kind != LogType.Exception || string.IsNullOrEmpty(stack)) return;
            foreach (string line in stack.Split('\n')) {
                var match = Regex.Match(line, @"^\s*([A-Za-z_][\w.+<>:\x60-]*)\s*\(");
                if (!match.Success) { Log("frame=unknown"); continue; }
                var name = DiagnosticText.Symbol(match.Groups[1].Value.Replace(':', '.'));
                var source = name.StartsWith("HulinLab.", StringComparison.Ordinal) ? "hulin" :
                    name.StartsWith("Backrooms.", StringComparison.Ordinal) ? "game" :
                    name.StartsWith("Unity.Netcode.", StringComparison.Ordinal) ? "network" :
                    name.StartsWith("UnityEngine.", StringComparison.Ordinal) ? "engine" : "other";
                Log("frame=" + source + " " + name);
            }
        }

        internal static string Disconnect(bool open, string reason)
        {
            if (open) return "SESSION_DISCONNECT";
            if (string.IsNullOrEmpty(reason) || reason.StartsWith("[Disconnect Event]", StringComparison.Ordinal))
                return "TRANSPORT_UNCONFIRMED";
            if (reason == SandboxMode.NotSandboxReason || reason == SandboxMode.MismatchReason ||
                reason.StartsWith("請依房主清單", StringComparison.Ordinal)) return "MODULE_REJECT";
            if (reason == SandboxMode.NoWelcomeReason) return "HANDSHAKE_TIMEOUT";
            return "GAME_OR_REMOTE_REJECT";
        }
    }
}

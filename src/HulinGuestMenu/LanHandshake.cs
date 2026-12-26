using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Backrooms;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace HulinLab
{
    [HarmonyPatch]
    internal static class LanHandshake
    {
        const string Message = "hulin.sandbox.handshake.v3";
        static readonly Dictionary<ulong, RoomGate> peers = new Dictionary<ulong, RoomGate>();
        static readonly MethodInfo connected = AccessTools.Method(typeof(BackroomsGame), "OnClientConnected");
        static BackroomsGame owner;
        static CustomMessagingManager messages;
        static ulong? releasing;
        static int generation;
        static readonly HashSet<ulong> released = new HashSet<ulong>();
        internal static string Marker { get; private set; }

        [HarmonyPatch(typeof(BackroomsGame), "StartHosting"), HarmonyPrefix]
        static bool Host(BackroomsGame __instance) => Begin(__instance, true);

        [HarmonyPatch(typeof(BackroomsGame), "StartJoining"), HarmonyPrefix]
        static bool Join(BackroomsGame __instance) => Begin(__instance, false);

        static bool Begin(BackroomsGame game, bool host)
        {
            Reset();
            try {
                if (!GuestMenu.IsolationReady || !GuestPatches.IsIsolated(game) ||
                    !string.IsNullOrEmpty(game.CloudTag)) throw new InvalidOperationException();
                if (RoomGate.RestoreFailed) throw new InvalidOperationException();
                Marker = RoomManifest.Current();
                owner = game;
                GuestMenu.TraceRoom(host ? "HOST" : "JOIN");
                if (!host) peers.Add(0, RoomGate.Join(Marker, RoomManifest.Suspend));
                return true;
            } catch (Exception) {
                GuestMenu.TraceRoom("BLOCKED");
                GameAccess.Ui(game)?.ShowMenu("請確認離線訪客及模組清單（上限 900 字元），若模組還原失敗請重開遊戲。", isError: true);
                return false;
            }
        }

        internal static string BuildPayload(string[] parts) => peers[0].Payload(parts);

        internal static void Approve(ulong client, RoomGate gate)
        {
            Remove(client);
            peers.Add(client, gate);
        }

        [HarmonyPatch(typeof(BackroomsGame), "RegisterHandlers"), HarmonyPostfix]
        static void Register(BackroomsGame __instance)
        {
            if (__instance != owner) return;
            var session = generation;
            var current = messages = GameAccess.Net(owner).CustomMessagingManager;
            current.RegisterNamedMessageHandler(Message, (sender, reader) => {
                if (session != generation || current != messages || !peers.TryGetValue(sender, out var gate)) return;
                try {
                    if (reader.Length > 2048) throw new InvalidOperationException();
                    reader.ReadValueSafe(out string body);
                    Send(sender, gate.Receive(sender, body, Time.realtimeSinceStartup));
                    Release(sender, gate);
                } catch (Exception e) {
                    GuestMenu.TraceRoom("HANDSHAKE_ERROR " + DiagnosticText.Error(e));
                    gate.Close(SandboxMode.MismatchReason);
                }
            });
        }

        static void Send(ulong target, string body)
        {
            if (body == null) return;
            using var writer = new FastBufferWriter(2048, Allocator.Temp);
            writer.WriteValueSafe(body);
            messages.SendNamedMessage(Message, target, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        // Keep the original EnterSession, SendSheet and QueueAvatarsFor together and run once.
        [HarmonyPatch(typeof(BackroomsGame), "OnClientConnected"), HarmonyPrefix]
        static bool Connected(BackroomsGame __instance, ulong clientId)
        {
            if (__instance != owner || !GameAccess.InSession(__instance)) return false;
            var net = GameAccess.Net(owner);
            if (net.IsServer && clientId == 0) return true;
            if (!net.IsServer && clientId != net.LocalClientId) return false;
            var peer = net.IsServer ? clientId : 0;
            if (releasing == peer) return true;
            if (!peers.TryGetValue(peer, out var gate)) {
                if (net.IsServer) net.DisconnectClient(clientId, SandboxMode.NotSandboxReason);
                return false;
            }
            try {
                Send(peer, gate.Connect(Time.realtimeSinceStartup));
                Release(peer, gate);
            } catch (Exception e) {
                    GuestMenu.TraceRoom("HANDSHAKE_ERROR " + DiagnosticText.Error(e));
                    gate.Close(SandboxMode.MismatchReason);
                }
            return false;
        }

        static void Release(ulong peer, RoomGate gate)
        {
            if (!gate.CanExchange || !released.Add(peer)) return;
            var net = GameAccess.Net(owner);
            GuestMenu.TraceRoom((net.IsServer ? "HOST_READY " : "JOIN_READY ") + gate.TestCode);
            releasing = peer;
            try { connected.Invoke(owner, new object[] { net.IsServer ? peer : net.LocalClientId }); }
            finally { releasing = null; }
        }

        internal static bool Allowed(BackroomsGame game, ulong peer) =>
            game == owner && released.Contains(peer) && peers.TryGetValue(peer, out var gate) && gate.CanExchange;

        internal static bool Receive(BackroomsGame game, ulong peer, string name)
        {
            if (!Allowed(game, peer)) return false;
            var gate = peers[peer];
            if (!gate.FirstDataSeen && (name == "OnSheet" || name == "OnState")) {
                gate.FirstDataSeen = true;
                GuestMenu.TraceRoom((name == "OnSheet" ? "SHEET_RX " : "STATE_RX ") + gate.TestCode);
            }
            return true;
        }

        [HarmonyPatch(typeof(BackroomsGame), "NetSend", new[] { typeof(string), typeof(ulong),
            typeof(FastBufferWriter), typeof(NetworkDelivery) }), HarmonyPrefix]
        static bool SendOne(BackroomsGame __instance, ulong target) => Allowed(__instance, target);

        [HarmonyPatch(typeof(BackroomsGame), "NetSend", new[] { typeof(string), typeof(IReadOnlyList<ulong>),
            typeof(FastBufferWriter), typeof(NetworkDelivery) }), HarmonyPrefix]
        static bool SendMany(BackroomsGame __instance, ref IReadOnlyList<ulong> targets)
        {
            if (targets.Any(id => !Allowed(__instance, id)))
                targets = targets.Where(id => Allowed(__instance, id)).ToArray();
            return targets.Count > 0;
        }

        [HarmonyPatch(typeof(BackroomsGame), "Update"), HarmonyPostfix]
        static void Tick(BackroomsGame __instance)
        {
            if (__instance != owner || !GameAccess.InSession(owner) || peers.Count == 0) return;
            foreach (var pair in peers) {
                if (!pair.Value.Expired(Time.realtimeSinceStartup)) continue;
                var reason = pair.Value.Error ?? SandboxMode.NoWelcomeReason;
                GuestMenu.TraceRoom((reason == SandboxMode.NoWelcomeReason ? "TIMEOUT " : "REJECT ") + pair.Value.TestCode);
                Remove(pair.Key);
                if (pair.Key == 0) {
                    __instance.Leave();
                    GameAccess.Ui(__instance)?.ShowMenu(reason, isError: true);
                } else GameAccess.Net(__instance).DisconnectClient(pair.Key, reason);
                return;
            }
        }

        [HarmonyPatch(typeof(BackroomsGame), "OnClientDisconnected"), HarmonyPrefix]
        static void Disconnect(BackroomsGame __instance, ulong clientId)
        {
            if (__instance != owner) return;
            var net = GameAccess.Net(owner);
            if (net.IsServer) GuestMenu.TraceRoom(released.Contains(clientId) ? "SESSION_DISCONNECT" : "PEER_DISCONNECT");
            else if (clientId == net.LocalClientId || clientId == 0)
                GuestMenu.TraceRoom(RoomDiagnostics.Disconnect(released.Contains(0), net.DisconnectReason));
            if (net.IsServer) Remove(clientId);
            else if (clientId == net.LocalClientId || clientId == 0) Reset();
        }

        static void Remove(ulong peer)
        {
            if (peers.TryGetValue(peer, out var gate)) gate.Close();
            peers.Remove(peer);
            released.Remove(peer);
        }

        [HarmonyPatch(typeof(BackroomsGame), "StopNet"), HarmonyPrefix]
        static void Stop(BackroomsGame __instance) { if (__instance == owner) Reset(); }

        [HarmonyPatch(typeof(BackroomsGame), "OnDestroy"), HarmonyPrefix]
        static void Destroy(BackroomsGame __instance) { if (__instance == owner) Reset(); }

        static void Reset()
        {
            if (owner) GuestMenu.TraceRoom("STOP");
            generation++;
            foreach (var gate in peers.Values) gate.Close();
            peers.Clear();
            released.Clear();
            owner = null;
            releasing = null;
            Marker = null;
            var old = messages;
            messages = null;
            old?.UnregisterNamedMessageHandler(Message);
        }
    }

    [HarmonyPatch]
    internal static class LanReceive
    {
        // All named game handlers registered by this build, including resync and avatar slots.
        [HarmonyTargetMethods]
        static IEnumerable<MethodBase> Targets()
        {
            foreach (var name in new[] { "OnPing", "OnSheet", "OnChoose", "OnCombat", "OnItem", "OnCommand",
                "OnAvatar", "OnAvatarSlot", "OnResync", "OnState", "OnAvatars", "OnAvatarSlots" })
                yield return AccessTools.Method(typeof(BackroomsGame), name, new[] { typeof(ulong), typeof(FastBufferReader) })
                    ?? throw new MissingMethodException(name);
        }

        [HarmonyPrefix]
        static bool CheckSender(BackroomsGame __instance, ulong __0, MethodBase __originalMethod) =>
            LanHandshake.Receive(__instance, __0, __originalMethod.Name);
    }
}

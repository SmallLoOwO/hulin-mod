using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Backrooms;
using HarmonyLib;
using Unity.Netcode;

namespace HulinLab
{
    // Lets two sandbox guests meet over IP. The game already has IP hosting and joining; the guest
    // checks are all that stands in the way, and each one is a single branch.
    [HarmonyPatch]
    internal static class LanPatches
    {
        public const string Owner = "local.hulin.lan";

        // The join payload gets the marker as a fifth line, which the game's approval code never reads.
        // Concat(string[]) and BuildPayload(string[]) both take one array and return one string.
        [HarmonyPatch(typeof(BackroomsGame), "StartJoining")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> MarkPayload(IEnumerable<CodeInstruction> instructions) =>
            ReplaceCall(instructions, GameAccess.ConcatArray, new CodeInstruction(OpCodes.Call, GameAccess.BuildPayload));

        // get_Guest is an instance call: it takes `this` off the stack and puts a bool back. A bare
        // constant would leave `this` behind and produce invalid IL, so the instance is popped first.
        [HarmonyPatch(typeof(BackroomsGame), nameof(BackroomsGame.Join))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> GuestJoins(IEnumerable<CodeInstruction> instructions) => NotGuest(instructions);

        // A signed-in account or a different module set is refused with a reason. Everyone else goes
        // on to the game's own version and seat checks.
        [HarmonyPatch(typeof(BackroomsGame), "ApproveConnection")]
        [HarmonyPrefix]
        static bool SandboxHostOnly(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response, out RoomGate __state)
        {
            __state = null;
            if (request.ClientNetworkId == 0) return true;
            var payload = request.Payload == null || request.Payload.Length == 0 ? null : Encoding.UTF8.GetString(request.Payload);
            var reason = RoomGate.Approve(request.ClientNetworkId, LanHandshake.Marker, payload, out __state);
            if (reason == null) return true;
            GuestMenu.TraceRoom(reason == SandboxMode.NotSandboxReason ? "NOT_GUEST" : "MISMATCH");
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Approved = false;
            response.Reason = reason;
            return false;
        }

        [HarmonyPatch(typeof(BackroomsGame), "ApproveConnection")]
        [HarmonyPostfix]
        static void Approved(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response, RoomGate __state)
        {
            if (__state != null && response.Approved && !response.Pending)
                LanHandshake.Approve(request.ClientNetworkId, __state);
            else if (__state != null && !response.Pending) GuestMenu.TraceRoom("GAME_REJECT");
        }

        [HarmonyPatch(typeof(BackroomsGame), "ApproveConnection")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> GuestHosts(IEnumerable<CodeInstruction> instructions) => NotGuest(instructions);

        // The menu greys out the IP panel button for guests. The panel and its buttons have no guest
        // check of their own.
        [HarmonyPatch(typeof(GameUI), nameof(GameUI.ShowMenu))]
        [HarmonyPostfix]
        static void ShowIpLink(GameUI __instance)
        {
            var button = GameAccess.IpLinkButton(__instance);
            if (button != null) UIKit.Style(button, interactable: true);
        }

        static IEnumerable<CodeInstruction> NotGuest(IEnumerable<CodeInstruction> instructions) =>
            ReplaceCall(instructions, GameAccess.GuestGetter, new CodeInstruction(OpCodes.Pop), new CodeInstruction(OpCodes.Ldc_I4_0));

        // Swaps the first call to `from` for the given instructions. Throws when there is none, so
        // the patch set is rejected as a whole instead of leaving a guest check in place.
        static IEnumerable<CodeInstruction> ReplaceCall(IEnumerable<CodeInstruction> instructions, MethodInfo from, params CodeInstruction[] with)
        {
            var found = false;
            foreach (var instruction in instructions) {
                if (!found && instruction.Calls(from)) {
                    found = true;
                    with[0].MoveLabelsFrom(instruction);
                    with[0].MoveBlocksFrom(instruction);
                    foreach (var code in with) yield return code;
                } else {
                    yield return instruction;
                }
            }
            if (!found) throw new MissingMethodException(from.DeclaringType.FullName, from.Name);
        }
    }
}

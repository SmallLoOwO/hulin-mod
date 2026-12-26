using System;
using System.Reflection;
using Backrooms;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine.UI;

namespace HulinLab
{
    // Private game members, resolved once. Field names are not part of the signature check, so
    // Validate() touches every one of them at startup while a failure can still stop the mode.
    internal static class GameAccess
    {
        internal static readonly MethodInfo GuestGetter = AccessTools.PropertyGetter(typeof(BackroomsGame), nameof(BackroomsGame.Guest));
        internal static readonly MethodInfo ConcatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
        internal static readonly MethodInfo BuildPayload = AccessTools.Method(typeof(LanHandshake), nameof(LanHandshake.BuildPayload));
        internal static readonly AccessTools.FieldRef<BackroomsGame, NetworkManager> Net = AccessTools.FieldRefAccess<BackroomsGame, NetworkManager>("net");
        internal static readonly AccessTools.FieldRef<BackroomsGame, GameUI> Ui = AccessTools.FieldRefAccess<BackroomsGame, GameUI>("ui");
        internal static readonly AccessTools.FieldRef<BackroomsGame, bool> InSession = AccessTools.FieldRefAccess<BackroomsGame, bool>("inSession");
        internal static readonly AccessTools.FieldRef<GameUI, Button> IpLinkButton = AccessTools.FieldRefAccess<GameUI, Button>("ipLinkButton");
        internal static readonly AccessTools.FieldRef<GameUI, UnityEngine.GameObject> MenuRoot = AccessTools.FieldRefAccess<GameUI, UnityEngine.GameObject>("menuRoot");
        internal static readonly AccessTools.FieldRef<GameUI, InputField> NameInput = AccessTools.FieldRefAccess<GameUI, InputField>("nameInput");
        internal static readonly MethodInfo ProfileChanged = AccessTools.Method(typeof(GameUI), "OnProfileChanged");

        internal static void Validate()
        {
            _ = GuestGetter; _ = ConcatArray; _ = BuildPayload;
            _ = Net; _ = Ui; _ = InSession; _ = IpLinkButton;
            _ = NameInput; _ = ProfileChanged; _ = MenuRoot;
        }
    }
}

using System;
using Backrooms;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace HulinLab
{
    internal static partial class GuestPatches
    {
        static LocalIdentity identity;
        static Profile owner;

        static bool CanEdit(BackroomsGame game) =>
            game && GuestMenu.IsolationReady && SandboxMode.Active && UsedMemoryProfile &&
            CloudSkipped && game == StartedGuest && IsIsolated(game) && !GameAccess.InSession(game);

        static bool Editing(BackroomsGame game) =>
            CanEdit(game) && identity != null && ReferenceEquals(owner, game.Profile);

        static void OpenIdentity(BackroomsGame game)
        {
            if (identity != null && ReferenceEquals(owner, game.Profile)) return;
            owner = game.Profile;
            var ui = GameAccess.Ui(game);
            try {
                var sandbox = (Plugin)Chainloader.PluginInfos["local.hulin.sandbox.progress"].Instance;
                identity = LocalIdentity.Open(sandbox.Session?.FileName);
            } catch (Exception) {
                identity = LocalIdentity.Open(null);
                ui.ShowToastPublic("無法讀取沙盒個人資料。這次只在記憶體中更換，不覆寫原檔。");
            }
            if (!game.AvatarLocked) owner.avatar = identity.Avatar;
            RefreshIdentity(ui);
        }

        static void RefreshIdentity(GameUI ui)
        {
            GameAccess.NameInput(ui).SetTextWithoutNotify(identity.Name);
            GameAccess.ProfileChanged.Invoke(ui, null);
        }

        // Both the placeholder and an empty edit otherwise use the device's default name.
        [HarmonyPatch(typeof(GameUI), "get_DefaultName")]
        [HarmonyPrefix]
        static bool DefaultGuestName(ref string __result)
        {
            __result = LocalIdentity.DefaultName;
            return false;
        }

        // The pinned build's EndEdit callback writes PlayerPrefs independently of SaveMenuPrefs.
        [HarmonyPatch(typeof(GameUI), "<BuildMenu>b__8553_0")]
        [HarmonyPrefix]
        static bool EditName(GameUI __instance)
        {
            var game = StartedGuest;
            var input = GameAccess.NameInput(__instance);
            if (Editing(game) && GameAccess.Ui(game) == __instance) {
                try { identity.Update(input.text, identity.Avatar); }
                catch (Exception) { __instance.ShowToastPublic("沙盒暱稱變更失敗，已保留原名。"); }
                RefreshIdentity(__instance);
            } else input.SetTextWithoutNotify(identity?.Name ?? LocalIdentity.DefaultName);
            return false;
        }

        // Preserve the built-in picker, encoding and avatar restrictions. Recheck when the
        // asynchronous picker returns, since a connection may have begun in the meantime.
        [HarmonyPatch(typeof(BackroomsGame), nameof(BackroomsGame.PrepareAvatarPick))]
        [HarmonyPrefix]
        static bool PickOffline(BackroomsGame __instance) => Editing(__instance);

        [HarmonyPatch(typeof(BackroomsGame), "UseSlot")]
        [HarmonyPrefix]
        static bool ApplyOffline(BackroomsGame __instance) => Editing(__instance);

        [HarmonyPatch(typeof(BackroomsGame), nameof(BackroomsGame.ClearAvatarSlot))]
        [HarmonyPrefix]
        static bool ClearOffline(BackroomsGame __instance) => Editing(__instance);

        [HarmonyPatch(typeof(BackroomsGame), "UseSlot")]
        [HarmonyPostfix]
        static void AfterPick(BackroomsGame __instance, int __0) => SaveAvatar(__instance, __0);

        [HarmonyPatch(typeof(BackroomsGame), nameof(BackroomsGame.ClearAvatarSlot))]
        [HarmonyPostfix]
        static void AfterClear(BackroomsGame __instance, int __0) => SaveAvatar(__instance, __0);

        static void SaveAvatar(BackroomsGame game, int slot)
        {
            if (slot != 0 || !Editing(game) || game.AvatarLocked) return;
            try { identity.Update(identity.Name, owner.avatar ?? ""); }
            catch (Exception) {
                owner.avatar = identity.Avatar;
                GameAccess.Ui(game).ShowToastPublic("沙盒頭貼變更失敗，已保留原頭貼。");
            }
        }

        // Local appearance must not be automatically sent to a peer during a connection.
        [HarmonyPatch(typeof(BackroomsGame), "OwnAvatarBytes")]
        [HarmonyPrefix]
        static bool LocalAvatar(BackroomsGame __instance) => !GameAccess.InSession(__instance);

        [HarmonyPatch(typeof(BackroomsGame), "OwnSlotBytes")]
        [HarmonyPrefix]
        static bool LocalSlots(BackroomsGame __instance) => !GameAccess.InSession(__instance);
    }
}

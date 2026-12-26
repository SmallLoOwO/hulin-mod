using System;
using Backrooms;
using HarmonyLib;

namespace HulinLab
{
    // Keeps a sandbox session away from the main account. The game's own guest mode already stores
    // nothing and sends nothing; these patches close the remaining places where it still touches
    // the main account, and make the guest mode start on its own.
    [HarmonyPatch]
    internal static partial class GuestPatches
    {
        public const string Owner = "local.hulin.guest";
        internal static bool UsedMemoryProfile { get; private set; }
        internal static BackroomsGame StartedGuest { get; private set; }
        internal static bool CloudSkipped { get; private set; }

        internal static bool IsIsolated(BackroomsGame game) =>
            game.Guest && Profile.ReadOnly && !game.CloudRequired && !game.CloudReady && CloudApi.Offline;

        // Observe the condition at the game's own early return, without replacing BeginCloud.
        [HarmonyPatch(typeof(BackroomsGame), "BeginCloud")]
        [HarmonyPrefix]
        static void ObserveCloud(BackroomsGame __instance)
        {
            CloudSkipped = IsIsolated(__instance);
            StartedGuest = __instance;
            if (CanEdit(__instance)) OpenIdentity(__instance);
        }

        // Awake calls Load before StartGuest. Never give it the device profile, even briefly.
        [HarmonyPatch(typeof(Profile), nameof(Profile.Load))]
        [HarmonyPrefix]
        static bool MemoryProfile(ref Profile __result)
        {
            __result = Profile.Guest(null);
            UsedMemoryProfile = true;
            return false;
        }

        [HarmonyPatch(typeof(GameUI), "SavedNameText")]
        [HarmonyPrefix]
        static bool GuestName(ref string __result)
        {
            __result = identity?.Name ?? LocalIdentity.DefaultName;
            return false;
        }

        [HarmonyPatch(typeof(GameUI), "SaveMenuPrefs")]
        [HarmonyPrefix]
        static bool KeepMenuPrefs() => false;

        // The author's own offline switch, hard-coded off in the release build. Every cloud call then
        // answers "offline" without a request.
        [HarmonyPatch(typeof(CloudApi), nameof(CloudApi.Offline), MethodType.Getter)]
        [HarmonyPostfix]
        static void CloudOffline(ref bool __result) => __result = true;

        // The same moment the game reads -guest, before any sign-in could start.
        [HarmonyPatch(typeof(BackroomsGame), "ParseCommandLine")]
        [HarmonyPrefix]
        static void ForceGuest(BackroomsGame __instance)
        {
            if (!__instance.Guest) __instance.StartGuest();
        }

        // Do not inherit the device avatar when the game constructs another guest profile,
        // and seed authorized sandbox level, shards, general characters, perks and custom-gear unlocks in memory.
        [HarmonyPatch(typeof(Profile), nameof(Profile.Guest))]
        [HarmonyPostfix]
        static void NoAvatar(ref Profile __result)
        {
            __result.avatar = "";
            SeedSandboxLoadout(__result);
        }

        internal const int SandboxTargetLevel = 30;
        internal const int SandboxInitialShards = 99999;

        static void SeedSandboxLoadout(Profile profile)
        {
            if (profile == null) return;
            int targetLevel = Math.Max(SandboxTargetLevel, AccountLevel.OtherCharacterLevel);
            if (MetaShop.Perks != null) {
                foreach (var perk in MetaShop.Perks) {
                    if (perk == null || string.IsNullOrEmpty(perk.id)) continue;
                    if (perk.level > targetLevel) targetLevel = perk.level;
                    if (!profile.perks.Contains(perk.id)) profile.perks.Add(perk.id);
                }
            }
            if (MetaShop.Supplies != null) {
                foreach (var supply in MetaShop.Supplies)
                    if (supply != null && supply.level > targetLevel) targetLevel = supply.level;
            }
            var cgRows = CustomGear.UnlockRows;
            if (cgRows != null) {
                foreach (var row in cgRows) {
                    if (row == null || string.IsNullOrEmpty(row.key)) continue;
                    if (row.level > targetLevel) targetLevel = row.level;
                    if (!profile.cgUnlocks.Contains(row.key)) profile.cgUnlocks.Add(row.key);
                }
            }
            int xp = 0;
            for (int lvl = 1; lvl < targetLevel; lvl++)
                xp = checked(xp + AccountLevel.NeedFor(lvl));
            profile.xp = xp;
            profile.shards = SandboxInitialShards;

            // Only unlock listed, authorized non-ownerOnly, non-limited base-game characters.
            foreach (var ch in GameContent.ListedHere) {
                if (ch == null || string.IsNullOrEmpty(ch.id) || ch.ownerOnly || ch.limited) continue;
                if (!profile.unlockedCharacters.Contains(ch.id))
                    profile.unlockedCharacters.Add(ch.id);
            }
            profile.Normalize();
        }

        // LevelCleared unlocks Steam achievements before checking Guest, and LevelsSignedIn later
        // imports unlocked Steam achievements into the main cloud account. Block all achievement unlocks in sandbox.
        [HarmonyPatch(typeof(SteamLayer), nameof(SteamLayer.Unlock))]
        [HarmonyPrefix]
        static bool NoSandboxAchievements() => false;

        // Tutorial tips mark themselves seen in the PlayerPrefs the main account shares. Keep the mark
        // in memory only.
        [HarmonyPatch(typeof(GameUI), nameof(GameUI.TuMarkSeen))]
        [HarmonyPrefix]
        static bool NoTutorialMarks(string[] names)
        {
            foreach (var field in new[] { "tuSeenAsked", "tuSeenCache" }) {
                var seen = (System.Collections.Generic.HashSet<string>)AccessTools.Field(typeof(GameUI), field).GetValue(null);
                foreach (var name in names ?? new string[0])
                    if (!string.IsNullOrEmpty(name)) seen.Add(name);
            }
            return false;
        }

        // The tutorial reward queues itself on this device for the next sign-in to claim.
        [HarmonyPatch(typeof(BackroomsGame), "TtRwSetPending")]
        [HarmonyPrefix]
        static bool NoQueuedReward() => false;

        // Ending a session deletes the crash save, with no guest check. That file belongs to the
        // main account.
        [HarmonyPatch(typeof(BackroomsGame), "DeleteCrashSave")]
        [HarmonyPrefix]
        static bool KeepCrashSave() => false;

        // Leaving guest mode makes the main profile writable again and begins the cloud sign-in.
        [HarmonyPatch(typeof(BackroomsGame), nameof(BackroomsGame.LeaveGuest))]
        [HarmonyPrefix]
        static bool StayGuest(BackroomsGame __instance)
        {
            if (!__instance.Guest) return true;
            GameAccess.Ui(__instance)?.ShowMenu(
                "離線沙盒模式中無法直接切換正式帳號。請點左上角「MOD」開啟模組框架選單並停用模組，關閉後重新啟動遊戲。",
                isError: true);
            return false;
        }
    }
}

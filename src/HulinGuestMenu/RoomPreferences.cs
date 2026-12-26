using System;
using System.Collections.Generic;
using System.Reflection;
using Backrooms;
using HarmonyLib;

namespace HulinLab
{
    internal static partial class GuestPatches
    {
        static string roomTitle = "";
        static bool roomPublic;

        // Replace only the two reads in this panel. SaveMenuPrefs is separately suppressed.
        [HarmonyPatch(typeof(GameUI), "BuildIpPanel")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> UseIpDefaults(IEnumerable<CodeInstruction> instructions)
        {
            var count = 0;
            foreach (var code in instructions) {
                if (code.operand is MethodInfo method && method.DeclaringType?.FullName == "UnityEngine.PlayerPrefs") {
                    if (!method.IsStatic || method.Name != "GetString" || method.GetParameters().Length != 2 ||
                        method.ReturnType != typeof(string)) throw new InvalidOperationException("Unexpected IP preference call");
                    code.operand = AccessTools.Method(typeof(GuestPatches), nameof(DefaultValue));
                    count++;
                }
                yield return code;
            }
            if (count != 2) throw new InvalidOperationException("Expected IP and port defaults");
        }

        static string DefaultValue(string key, string fallback) => fallback;

        [HarmonyPatch(typeof(BackroomsGame), "get_RoomPublic"), HarmonyPrefix]
        static bool ReadPublic(ref bool __result) { __result = roomPublic; return false; }

        [HarmonyPatch(typeof(BackroomsGame), "set_RoomPublic"), HarmonyPrefix]
        static bool WritePublic(bool value) { roomPublic = value; return false; }

        [HarmonyPatch(typeof(BackroomsGame), "get_RoomTitle"), HarmonyPrefix]
        static bool ReadTitle(ref string __result) { __result = roomTitle; return false; }

        [HarmonyPatch(typeof(BackroomsGame), "set_RoomTitle"), HarmonyPrefix]
        static bool WriteTitle(string value) { roomTitle = BackroomsGame.CleanRoomTitle(value); return false; }
    }
}

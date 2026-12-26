using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Backrooms;
using UnityEngine;

namespace HulinLab
{
    // Restrict interception to audited tutorial call sites. Never edit global PlayerPrefs methods.
    [HarmonyPatch]
    internal static class TutorialMemory
    {
        static readonly Dictionary<string, int> values = new Dictionary<string, int>(StringComparer.Ordinal) {
            // Skip the initial invitation without claiming completion or rewards.
            ["backrooms.tt.asked"] = 1,
            ["backrooms.tutorial_off"] = 1
        };
        static readonly Dictionary<string, int> counts = new Dictionary<string, int> {
            { "TtBegin", 2 }, { "TtAnswer", 2 }, { "TtMenuTick", 2 },
            { "TuSeen", 1 }, { "TuResetAll", 2 }, { "get_TuOff", 1 }, { "get_TuForced", 1 },
            { "TuSetOff", 3 }, { "<TuBuildRows>b__8205_1", 2 },
            { "TtExit", 2 }, { "get_TtRwPending", 1 }
        };

        [HarmonyTargetMethods]
        static IEnumerable<MethodBase> Targets()
        {
            foreach (var name in counts.Keys) {
                var type = name == "TtExit" || name == "get_TtRwPending" ? typeof(BackroomsGame) : typeof(GameUI);
                yield return AccessTools.Method(type, name) ?? throw new MissingMethodException(name);
            }
        }

        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            int changed = 0;
            foreach (var op in instructions) {
                if (op.operand is MethodInfo call && call.DeclaringType == typeof(PlayerPrefs)) {
                    var args = Array.ConvertAll(call.GetParameters(), p => p.ParameterType);
                    var replacement = typeof(TutorialMemory).GetMethod(call.Name,
                        BindingFlags.Static | BindingFlags.NonPublic, null, args, null);
                    if (replacement == null || replacement.ReturnType != call.ReturnType)
                        throw new MissingMethodException(call.Name);
                    op.operand = replacement;
                    changed++;
                }
                yield return op;
            }
            if (changed != counts[original.Name]) throw new MissingMethodException(original.Name);
        }

        static void SetInt(string key, int value) => values[key] = value;
        static int GetInt(string key, int fallback) => values.TryGetValue(key, out int value) ? value : fallback;
        static void DeleteKey(string key) => values.Remove(key);
        static void Save() { }
    }
}

using System;
using BepInEx.Logging;
using HarmonyLib;

namespace HulinLab
{
    // A second lock behind the game's own offline switch: while the sandbox runs, nothing but a plain,
    // anonymous download may leave through Unity's web requests. Anything else is pointed at a closed
    // local port, so the game sees an ordinary connection failure. Reached by name, not by reference.
    internal static class NetTripwire
    {
        const string Dead = "http://127.0.0.1:1/blocked";
        internal static int Blocked { get; private set; }
        static ManualLogSource log;

        internal static void Install(Harmony harmony, ManualLogSource logger)
        {
            log = logger;
            var send = AccessTools.Method("UnityEngine.Networking.UnityWebRequest:SendWebRequest");
            if (send == null) throw new MissingMethodException("UnityWebRequest.SendWebRequest");
            harmony.Patch(send, prefix: new HarmonyMethod(typeof(NetTripwire), nameof(Check)));
        }

        static void Check(object __instance)
        {
            var request = Traverse.Create(__instance);
            var method = request.Property("method").GetValue<string>();
            var signed = !string.IsNullOrEmpty(request.Method("GetRequestHeader", "Authorization").GetValue<string>());
            if (!signed && (method == "GET" || method == "HEAD")) return;
            request.Property("url").SetValue(Dead);
            Blocked++;
            log.LogWarning("P4 BLOCKED_UPLOAD " + (method == "POST" ? "POST" : "other") + (signed ? " signed" : ""));
        }
    }
}

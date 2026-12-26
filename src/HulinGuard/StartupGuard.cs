using System;
using BepInEx;
using BepInEx.Bootstrap;

namespace HulinLab
{
    // Remain loadable even if the integration or one of its dependencies cannot load.
    [BepInProcess("BackroomsRPG.exe")]
    [BepInDependency(Guest, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInPlugin("local.hulin.guard", "Hulin Startup Guard", "0.2.6")]
    public sealed class StartupGuard : BaseUnityPlugin
    {
        const string Guest = "local.hulin.guestmenu";

        void Awake()
        {
            var ready = false;
            try {
                if (ModeChoice.Read(ModeChoice.FilePath) != ModeChoice.Mode.Sandbox &&
                    Array.IndexOf(Environment.GetCommandLineArgs(), "--hulin-sandbox") < 0) {
                    ready = true;
                    return;
                }
                ready = Chainloader.PluginInfos.TryGetValue(Guest, out var plugin)
                    && plugin.Metadata.Version.Equals(Info.Metadata.Version)
                    && plugin.Instance != null
                    && plugin.Instance.GetType().GetProperty("IsolationReady")?.GetValue(null) is true;
            } finally {
                if (!ready) {
                    // Environment.Exit can block during Mono startup. Only end this sandbox process.
                    const string error = "Sandbox startup cancelled before profile load. Check game build and guest plugins.";
                    try { UnityEngine.Debug.LogError(error); }
                    finally { System.Diagnostics.Process.GetCurrentProcess().Kill(); }
                }
            }
            Logger.LogInfo("Sandbox startup guard ready.");
        }
    }
}

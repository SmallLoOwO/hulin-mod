using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;

namespace HulinLab
{
    [BepInProcess(GameApi.Process)]
    [BepInDependency(GameApi.Id, "0.2.0")]
    [BepInPlugin("local.hulin.sandbox.progress", "Hulin Sandbox", "0.5.1")]
    public sealed class Plugin : BaseUnityPlugin
    {
        const string LaunchSwitch = "--hulin-sandbox";
        const string SlotPrefix = "--hulin-slot=";

        public ProgressStore Session { get; private set; }

        // Nothing happens without the switch, so a normal start keeps the game's own behaviour.
        // This plugin holds the mode state only. It has no reference to the game assembly, so it
        // loads in the offline test fixture as well; the game patches live in the integration plugin.
        private void Awake()
        {
            if (!GameApi.Ready) {
                Logger.LogError("Sandbox inactive. Hulin Core is not ready.");
                return;
            }
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, LaunchSwitch) < 0 &&
                ModeChoice.Read(ModeChoice.FilePath) != ModeChoice.Mode.Sandbox) return;
            var assembly = Path.Combine(Paths.ManagedPath, "Assembly-CSharp.dll");
            bool steam;
            try {
                var company = Application.companyName;
                var product = Application.productName;
                if (StartupCheck.IsTestIdentity(company, product)) {
                    // The offline test host. Requesting its storage path is safe here and nowhere else.
                    if (!StartupCheck.IsOfflineHost(assembly, company, product, Application.persistentDataPath)) {
                        Logger.LogError("Sandbox inactive. Requires a separate offline host. Game startup remains unchanged.");
                        return;
                    }
                    steam = false;
                } else if (StartupCheck.IsSteamIdentity(company, product)) {
                    steam = true;
                } else {
                    Logger.LogError("Sandbox inactive. Unknown game identity. Game startup remains unchanged.");
                    return;
                }
            } catch (Exception error) {
                Logger.LogError("Sandbox inactive. Startup check failed: " + error.GetType().Name);
                return;
            }
            try {
                Session = OpenProgress(args, steam);
                Logger.LogInfo(Session.FileName == null ? "Sandbox ready: memory." : "Sandbox ready: selected slot.");
            } catch (Exception error) {
                Logger.LogWarning("Sandbox progress disabled: " + error.GetType().Name);
            }
            Mark();
            Logger.LogInfo(steam
                ? "Sandbox mode on. The game integration plugin applies the rest."
                : "Sandbox ready.");
        }

        // Plugins that depend on this one load after its Awake, so take the list again once all are in.
        private void Start() { if (SandboxMode.Active) Mark(); }

        // Both ends of a room must carry the same marker.
        private static void Mark() => SandboxMode.Configure(Chainloader.PluginInfos.Values
            .Where(p => p.Metadata.GUID.StartsWith(SandboxMode.ModulePrefix, StringComparison.Ordinal))
            .Select(p => p.Metadata.GUID + "@" + p.Metadata.Version));

        private void OnDestroy() => Session = null;

        // A player keeps one slot across restarts and mod updates. Automated runs (they carry a
        // ticket) and the offline test host stay in memory unless they name a slot.
        static ProgressStore OpenProgress(string[] args, bool steam)
        {
            var slots = Array.FindAll(args, arg => arg.StartsWith(SlotPrefix, StringComparison.Ordinal));
            if (slots.Length > 1) throw new ArgumentException("Use at most one " + SlotPrefix);
            if (slots.Length == 1) return new ProgressStore(slots[0].Substring(SlotPrefix.Length));
            var test = Array.Exists(args, arg => arg.StartsWith("--hulin-test=", StringComparison.Ordinal));
            return new ProgressStore(steam && !test ? "default" : null);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace HulinLab
{
    internal static class ModuleManager
    {
        internal const string Squad = "local.hulin.playground";
        const string SquadVersion = "0.6.1";
        static ModuleChoices choices;
        static readonly HashSet<string> inactive = new HashSet<string>(StringComparer.Ordinal);
        static readonly List<Action> restore = new List<Action>();
        internal static bool Failed { get; private set; }
        internal static bool Active(string id) => !inactive.Contains(id);
        internal static bool Next(string id) => choices == null ? Active(id) : !choices.Off(id);
        internal static bool Probe(string id) => id == "local.hulin.loadprobe" || id == "local.tests.hulin.live";
        internal static PluginInfo[] Plugins => Chainloader.PluginInfos.Values
            .Where(p => !Probe(p.Metadata.GUID)).OrderBy(p => p.Metadata.GUID, StringComparer.Ordinal).ToArray();

        internal static void Begin()
        {
            try {
                var args = Environment.GetCommandLineArgs();
                var ticket = args.SingleOrDefault(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"\A--hulin-test=[a-f0-9]{32}\z"));
                string file = ticket == null ? "HulinModules.txt" : "HulinModules-" + ticket.Substring("--hulin-test=".Length) + ".txt";
                choices = new ModuleChoices(Path.Combine(Paths.ConfigPath, file));
                if (!choices.Off(Squad)) return;
                AppDomain.CurrentDomain.AssemblyLoad += Loaded;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) CheckSquad(assembly);
            } catch (Exception e) { Fail(e); }
        }

        // The legacy season registers global game data in Awake. Only skip that
        // specific implementation before registration, never attempt to undo it.
        static void Loaded(object sender, AssemblyLoadEventArgs args)
        {
            try { CheckSquad(args.LoadedAssembly); }
            catch (Exception e) { Fail(e); }
        }

        static void CheckSquad(Assembly assembly)
        {
            if (assembly.GetName().Name != "HulinPlayground") return;
            var type = assembly.GetType("HulinLab.Playground.PlaygroundPlugin", true);
            var meta = type.GetCustomAttribute<BepInPlugin>();
            if (meta?.GUID != Squad || meta.Version.ToString() != SquadVersion) return;
            AppDomain.CurrentDomain.AssemblyLoad -= Loaded;
            var awake = AccessTools.DeclaredMethod(type, "Awake", Type.EmptyTypes) ?? throw new MissingMethodException();
            new Harmony("local.hulin.modules").Patch(awake, prefix: new HarmonyMethod(typeof(ModuleManager), nameof(SkipSquad)));
        }

        static bool SkipSquad()
        {
            inactive.Add(Squad);
            GuestMenu.TraceRoom("MODULE_OFF playground");
            return false;
        }

        internal static void Fail(Exception e)
        {
            Failed = true;
            GuestMenu.TraceRoom("MODULE_ERROR " + DiagnosticText.Error(e));
        }

        internal static bool CanManage(PluginInfo plugin) => plugin.Instance && RoomList.Optional(plugin.Metadata.GUID)
            && (plugin.Metadata.GUID == Squad ? plugin.Metadata.Version.ToString() == SquadVersion
                : plugin.Instance is IRoomOptionalModule);

        internal static void Apply()
        {
            AppDomain.CurrentDomain.AssemblyLoad -= Loaded;
            if (Failed) return;
            try {
                foreach (var p in Plugins) {
                    string id = p.Metadata.GUID;
                    if (id == Squad && Active(id) != HulinModes.Entries.Any(m => m.Id == Squad))
                        throw new InvalidOperationException("Season registration mismatch");
                    if (!choices.Off(id)) continue;
                    if (!CanManage(p)) throw new InvalidOperationException("Unsupported module");
                    if (id != Squad) {
                        restore.Add(RoomManifest.Suspend(id));
                        inactive.Add(id);
                    }
                    if (Active(id)) throw new InvalidOperationException("Module still active");
                }
            } catch (Exception e) { Fail(e); }
        }

        internal static void Stop()
        {
            AppDomain.CurrentDomain.AssemblyLoad -= Loaded;
            for (int i = restore.Count - 1; i >= 0; i--) RoomGate.Restore(restore[i]);
            restore.Clear();
        }

        internal static string Check(PluginInfo p, Func<string, bool> enabled)
        {
            foreach (var d in p.Dependencies) {
                if ((d.Flags & BepInDependency.DependencyFlags.HardDependency) == 0) continue;
                if (!Chainloader.PluginInfos.TryGetValue(d.DependencyGUID, out var target) || !target.Instance ||
                    !enabled(d.DependencyGUID) || (d.MinimumVersion != null && target.Metadata.Version < d.MinimumVersion))
                    return "需要 " + d.DependencyGUID + " " + d.MinimumVersion;
            }
            foreach (var conflict in p.Incompatibilities)
                if (Chainloader.PluginInfos.ContainsKey(conflict.IncompatibilityGUID) && enabled(conflict.IncompatibilityGUID))
                    return "衝突 " + conflict.IncompatibilityGUID;
            return "";
        }

        internal static void ValidateRoom()
        {
            if (Failed || RoomGate.RestoreFailed) throw new InvalidOperationException();
            foreach (var p in Plugins)
                if (Active(p.Metadata.GUID) && Check(p, Active) != "") throw new InvalidOperationException();
        }

        internal static string Toggle(PluginInfo plugin)
        {
            if (choices == null || !CanManage(plugin)) return "無法變更此模組。";
            string id = plugin.Metadata.GUID;
            bool Proposed(string key) => key == id ? !Next(key) : Next(key);
            foreach (var p in Plugins) {
                if (!Proposed(p.Metadata.GUID)) continue;
                var reason = Check(p, Proposed);
                if (reason != "") return p.Metadata.Name + " " + reason;
            }
            try { choices.Toggle(id); }
            catch (Exception) { return "無法儲存，請檢查設定檔是否被更改或唯讀。"; }
            return Active(id) == Next(id) ? "已取消變更。" : "已儲存。請結束遊戲，再從 Steam 啟動。";
        }
    }
}

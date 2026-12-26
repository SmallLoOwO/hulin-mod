using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Bootstrap;

namespace HulinLab
{
    internal static class RoomManifest
    {
        // Snapshot at host/join time, when the chainloader has finished loading all plugins.
        public static string Current() => RoomList.Encode(Entries());

        public static Action Suspend(string id)
        {
            if (!RoomList.Optional(id) || !(Chainloader.PluginInfos[id].Instance is IRoomOptionalModule plugin))
                throw new InvalidOperationException();
            try { plugin.SuspendForRoom(); }
            catch {
                RoomGate.Restore(plugin.ResumeAfterRoom);
                throw;
            }
            return plugin.ResumeAfterRoom;
        }

        static IEnumerable<string> Entries()
        {
            ModuleManager.ValidateRoom();
            foreach (var plugin in ModuleManager.Plugins) {
                string id = plugin.Metadata.GUID;
                if (!ModuleManager.Active(id)) continue;
                if (!plugin.Instance) throw new InvalidOperationException("Inactive plugin");
                using var file = File.OpenRead(plugin.Location);
                var inputs = new List<string> { RoomGate.Digest(file) };
                if (id.StartsWith(SandboxMode.ModulePrefix, StringComparison.Ordinal)) {
                    var config = plugin.Instance.Config;
                    foreach (var key in config.Keys)
                        inputs.Add(string.Join("\0", key.Section, key.Key, config[key].GetSerializedValue()));
                }
                var optional = RoomList.Optional(id) && plugin.Instance is IRoomOptionalModule &&
                    !Array.Exists(ModuleManager.Plugins, other => ModuleManager.Active(other.Metadata.GUID)
                        && ModuleManager.Check(other, key => key != id && ModuleManager.Active(key)) != "");
                yield return id + "@" + plugin.Metadata.Version + ":" + RoomGate.Fingerprint(inputs).Substring(0, 16) + (optional ? "+" : "");
            }
            using var progress = File.OpenRead(typeof(ProgressStore).Assembly.Location);
            yield return "HulinProgress@1.0:" + RoomGate.Digest(progress).Substring(0, 16);
        }
    }
}

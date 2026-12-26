using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

[assembly: AssemblyMetadata("Hulin.OfflineHost", "synthetic-v1")]

namespace Backrooms
{
    public sealed class BackroomsGame : MonoBehaviour
    {
        static bool booted;
        static object session;
        static readonly List<string> modules = new() { "local.hulin.fixture@1", "local.hulin.synthetic@1" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Bootstrap()
        {
            try { LoadPlugins(); }
            catch (Exception error) {
                Debug.LogException(error);
                Application.Quit(42);
            }
        }

        static void LoadPlugins()
        {
            var path = Application.persistentDataPath;
            bool isolated = Application.companyName == "HulinLabTestsX" &&
                Application.productName == "HulinFixture" &&
                Path.GetFileName(path) == "HulinFixture" &&
                Path.GetFileName(Path.GetDirectoryName(path)) == "HulinLabTestsX";
            if (!isolated) {
                Debug.LogError("FIXTURE unexpected storage identity");
                Application.Quit(41);
                return;
            }
            Debug.Log("FIXTURE isolated bootstrap Unity " + Application.unityVersion);
            var root = Path.GetDirectoryName(Application.dataPath);
            // Managed bootstrap doesn't install the native preloader's dependency resolver.
            var progress = Path.Combine(root, "BepInEx/plugins/HulinSandbox/HulinProgress.dll");
            if (File.Exists(progress)) Assembly.LoadFrom(progress);
            var loader = Assembly.LoadFrom(Path.Combine(root, "BepInEx/core/BepInEx.dll"));
            var paths = loader.GetType("BepInEx.Paths", true);
            paths.GetMethod("SetExecutablePath", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(null, new object[] { Path.Combine(root, "BackroomsRPG.exe"), null, null, null });
            var chain = loader.GetType("BepInEx.Bootstrap.Chainloader", true);
            chain.GetMethod("Initialize").Invoke(null, new object[] {
                Path.Combine(root, "BackroomsRPG.exe"), false, null
            });
            chain.GetMethod("Start").Invoke(null, null);
            // Short-lived batch players may exit before the disk listener's first timer tick.
            var listeners = loader.GetType("BepInEx.Logging.Logger", true).GetProperty("Listeners");
            foreach (var listener in (System.Collections.IEnumerable)listeners.GetValue(null)) {
                if (listener.GetType().FullName != "BepInEx.Logging.DiskLogListener") continue;
                var writer = listener.GetType().GetProperty("LogWriter",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                ((TextWriter)writer.GetValue(listener)).Flush();
            }
            var plugins = (System.Collections.IDictionary)chain.GetProperty("PluginInfos").GetValue(null);
            foreach (System.Collections.DictionaryEntry entry in plugins) {
                var name = (string)entry.Key;
                if (!name.StartsWith("local.hulin.", StringComparison.Ordinal)) continue;
                var info = entry.Value;
                var metadata = info.GetType().GetProperty("Metadata").GetValue(info);
                if (info.GetType().GetProperty("Instance").GetValue(info) == null)
                    throw new InvalidOperationException("Missing plugin instance: " + name);
                modules.Add(name + "@" + metadata.GetType().GetProperty("Version").GetValue(metadata));
            }
            var sandbox = plugins["local.hulin.sandbox.progress"];
            if (sandbox != null) {
                var plugin = sandbox.GetType().GetProperty("Instance").GetValue(sandbox);
                if (plugin == null) throw new InvalidOperationException("Missing sandbox instance");
                session = plugin.GetType().GetProperty("Session").GetValue(plugin);
            }
            Debug.Log("FIXTURE managed Chainloader returned");
            booted = true;
        }

        void Awake()
        {
            if (!booted) {
                Debug.LogError("FIXTURE loader did not run before Awake");
                Application.Quit(43);
                return;
            }
            Debug.Log("FIXTURE isolated Awake Unity " + Application.unityVersion);
            Debug.Log(session == null ? "FIXTURE session absent" : "FIXTURE session attached");
        }

        async void Start()
        {
            if (!booted) return;
            Debug.Log("FIXTURE scene started");
            try {
                var args = Environment.GetCommandLineArgs();
                var role = args.SingleOrDefault(s => s.StartsWith("--fixture-peer=", StringComparison.Ordinal));
                if (role != null) {
                    if (session == null) throw new InvalidOperationException("No sandbox session");
                    await RunPeer(role.Substring("--fixture-peer=".Length), session);
                }
                Application.Quit(0);
            } catch (Exception error) {
                Debug.LogException(error);
                Application.Quit(44);
            }
        }

        // Keep references to the optional plugin's progress library out of the loader-only path.
        static async Task RunPeer(string role, object state)
        {
            var progress = (HulinLab.ProgressStore)state;
            if (progress.FileName != null || progress.Current.LastFloor != 0 || progress.Current.ClearedRuns != 0)
                throw new InvalidOperationException("Expected a fresh, in-memory session");
            HulinLab.SandboxMode.Configure(modules);
            Debug.Log("FIXTURE modules " + string.Join(", ", modules.OrderBy(name => name, StringComparer.Ordinal)));
            void Report(string line) => Debug.Log("FIXTURE " + line);
            if (role == "host") {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start(1);
                try {
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    Report("LISTEN " + port);
                    using var client = await listener.AcceptTcpClientAsync();
                    await HulinLab.Room.Host(client, "right", "strike", progress, Report);
                } finally { listener.Stop(); }
            } else {
                using var client = new TcpClient(AddressFamily.InterNetwork);
                await client.ConnectAsync(IPAddress.Loopback, ushort.Parse(role));
                await HulinLab.Room.Join(client, "right", "strike", progress, Report);
            }
            Report($"DONE floor={progress.Current.LastFloor} clears={progress.Current.ClearedRuns}");
        }
    }

    // Signature-only stand-ins for the Core contract. No game implementation.
    public sealed class GameUI
    {
        public void BuildPlaygroundButtons(RectTransform rect) { }
    }
    public sealed class GameServer
    {
        public sealed class Choice { }
        public sealed class PgNode { }
        public void PgBeginRun() { }
        public bool PgPath(Choice c) => false;
        public void PgStartFight(PgNode node, bool elite) { }
        public void PgStartBoss() { }
        public void PgCombatEnd(bool cleared) { }
    }
}

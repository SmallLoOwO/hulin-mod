#requires -Version 7
# Read-only inventory of the installed game: assemblies, native plugins, and what the game code calls.
# Reads metadata and IL with Mono.Cecil. It does not decompile to source, write to the game folder,
# or launch anything. Run again after every Steam update and compare with the previous output.
param([string]$OutFile = '')
$ErrorActionPreference = 'Stop'
$gameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Hulin Backrooms RPG'
$managed = Join-Path $gameDir 'BackroomsRPG_Data\Managed'
$plugins = Join-Path $gameDir 'BackroomsRPG_Data\Plugins'
$root = Split-Path $PSScriptRoot
if (!$OutFile) {
    $hash = (Get-FileHash (Join-Path $managed 'Assembly-CSharp.dll')).Hash.Substring(0, 8)
    $OutFile = Join-Path $root ".tools/live/scan-$hash.txt"
}
New-Item -ItemType Directory -Path (Split-Path $OutFile) -Force | Out-Null

$cecil = Join-Path $gameDir 'BepInEx\core\Mono.Cecil.dll'
Add-Type -Path $cecil
$code = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class HulinScan {
    public class Counter : Dictionary<string, int> {
        public void Hit(string k, int n = 1) { int c; TryGetValue(k, out c); this[k] = c + n; }
        public string Top(int max) {
            if (Count == 0) return "    (none)";
            var rows = this.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(max)
                .Select(p => "    " + p.Value.ToString().PadLeft(5) + "  " + p.Key);
            string s = string.Join("\n", rows);
            if (Count > max) s += "\n    ... " + (Count - max) + " more";
            return s;
        }
        public string Names() { return Count == 0 ? "    (none)" : "    " + string.Join(", ", Keys.OrderBy(k => k, StringComparer.Ordinal)); }
    }

    static List<TypeDefinition> All(ModuleDefinition m) {
        var l = new List<TypeDefinition>();
        Action<IEnumerable<TypeDefinition>> rec = null;
        rec = ts => { foreach (var t in ts) { l.Add(t); rec(t.NestedTypes); } };
        rec(m.Types);
        return l;
    }
    // "<BeginCloud>d__12::MoveNext" inside a nested type reads better as "BeginCloud(async)".
    static string Owner(MethodDefinition m) {
        string s = m.DeclaringType.FullName;
        int cut = s.IndexOf("/<", StringComparison.Ordinal);
        if (cut >= 0) { string name = s.Substring(cut + 2); int end = name.IndexOf(">d__", StringComparison.Ordinal); return s.Substring(0, cut) + "::" + (end > 0 ? name.Substring(0, end) : name) + "(async)"; }
        return s + "::" + m.Name;
    }
    static string Member(MethodReference mr) { return mr.DeclaringType.FullName + "::" + mr.Name; }
    static string PrevString(IList<Instruction> ins, int i, int back) {
        for (int j = i - 1; j >= 0 && j >= i - back; j--) if (ins[j].OpCode == OpCodes.Ldstr) return (string)ins[j].Operand;
        return null;
    }
    static void Head(StringWriter o, string title) { o.WriteLine(); o.WriteLine("== " + title + " =="); }

    static readonly string[][] Categories = {
        new[]{ "Steamworks", "^Steamworks\\." },
        new[]{ "Netcode and transport", "^(Unity\\.Netcode\\.|Unity\\.Transport\\.)" },
        new[]{ "HTTP and sockets", "^(UnityEngine\\.Networking\\.|System\\.Net\\.)" },
        new[]{ "Files and folders", "^System\\.IO\\.(File|Directory|Path)::" },
        new[]{ "PlayerPrefs, persistent path, JSON", "^(UnityEngine\\.PlayerPrefs::|UnityEngine\\.Application::get_persistentDataPath|UnityEngine\\.JsonUtility::|Newtonsoft\\.Json\\.)" },
        new[]{ "Log capture", "consoleLogPath|logMessageReceived|LogCallback|StackTrace::" },
        new[]{ "Process, shell, diagnostics", "(^System\\.Diagnostics\\.|^System\\.ComponentModel\\.Win32Exception|^UnityEngine\\.Application::(Quit|OpenURL)|^System\\.Environment::(Exit|FailFast))" },
        new[]{ "Identity and environment", "(^System\\.Environment::|^UnityEngine\\.SystemInfo::|^UnityEngine\\.Application::(get_identifier|get_version|get_buildGuid|get_productName|get_companyName|get_cloudProjectId|get_genuine|get_genuineCheckAvailable|get_installingPlayModeBuilder|get_platform|get_temporaryCachePath|get_dataPath|get_streamingAssetsPath|get_consoleLogPath)|^UnityEngine\\.Application::get_)"} ,
        new[]{ "Reflection and emit", "^System\\.Reflection\\.|^System\\.Runtime\\.CompilerServices\\.RuntimeHelpers|^System\\.Type::|^System\\.Activator::|^System\\.Delegate::" },
        new[]{ "Cryptography and encoding", "^System\\.Security\\.Cryptography\\.|^System\\.Convert::(FromBase64String|ToBase64String)|^System\\.Security\\.SecureString" },
        new[]{ "Clock", "^System\\.DateTime::(get_Now|get_UtcNow|get_Today|get_Date)|^System\\.DateTimeOffset::|^System\\.TimeZoneInfo::|^UnityEngine\\.Time::" },
        new[]{ "Threading and tasks", "^System\\.Threading\\.(Thread|Mutex|SemaphoreSlim|Interlocked|Monitor|CancellationTokenSource)::|^System\\.Threading\\.Tasks\\.Task::(Run|Delay|Wait|WaitAll)" },
        new[]{ "Analytics, crash reporting, services", "Analytics|CrashReport|Unity\\.Services|UnityEngine\\.Purchasing|Advertisements" },
        new[]{ "Asset bundles and resources", "^UnityEngine\\.AssetBundle|^UnityEngine\\.Resources::|^UnityEngine\\.AddressableAssets" },
    };

    public static void Run(string managed, string plugins, string outPath) {
        var sb = new StringBuilder();
        var o = new StringWriter(sb);
        var asmPath = Path.Combine(managed, "Assembly-CSharp.dll");
        var asm = AssemblyDefinition.ReadAssembly(asmPath);
        var mod = asm.MainModule;
        o.WriteLine("Inventory of " + asmPath);
        o.WriteLine("Assembly-CSharp " + asm.Name.Version + ", " + new FileInfo(asmPath).Length + " bytes, written " + File.GetLastWriteTime(asmPath).ToString("yyyy-MM-dd HH:mm:ss"));

        Head(o, "A. Managed assemblies in the player");
        var bcl = new List<string>(); var engine = new List<string>(); var packages = new List<string>(); var own = new List<string>();
        foreach (var f in Directory.GetFiles(managed, "*.dll").OrderBy(Path.GetFileName)) {
            string n, v; long size = new FileInfo(f).Length;
            try { var a = AssemblyDefinition.ReadAssembly(f); n = a.Name.Name; v = a.Name.Version.ToString(); } catch { continue; }
            string line = n + " " + v + " (" + size + " bytes)";
            bool isBcl = n.StartsWith("System") || n == "netstandard" || n == "mscorlib" || n.StartsWith("Mono.");
            bool isEngineModule = n.StartsWith("UnityEngine.");
            bool isPackage = n.StartsWith("Unity.Netcode") || n.StartsWith("Unity.Transport") || n.StartsWith("Unity.Mathematics") || n.StartsWith("Unity.Collections") || n.StartsWith("Unity.Burst") || n.StartsWith("Unity.Jobs") || n.StartsWith("Unity.Entities") || n.StartsWith("Unity.Allocator") || n.StartsWith("Unity.Burst");
            if (isBcl) bcl.Add(n); else if (n == "Assembly-CSharp" || n.StartsWith("Backrooms")) own.Add(line); else if (isPackage) packages.Add(line); else if (isEngineModule || n.StartsWith("Unity.")) engine.Add(isEngineModule ? n.Substring(12) : line); else packages.Add(line + "  [third-party]");
        }
        o.WriteLine("Base class libraries (" + bcl.Count + "): " + string.Join(", ", bcl));
        o.WriteLine("Game's own assemblies: " + string.Join("; ", own));
        o.WriteLine("Unity packages and third-party (" + packages.Count + "):"); foreach (var p in packages) o.WriteLine("    " + p);
        o.WriteLine("UnityEngine modules (" + engine.Count + "): " + string.Join(", ", engine));
        o.WriteLine("Assemblies referenced directly by Assembly-CSharp: " + string.Join(", ", mod.AssemblyReferences.Select(r => r.Name).OrderBy(x => x, StringComparer.Ordinal)));

        Head(o, "B. Native plugins");
        if (Directory.Exists(plugins)) foreach (var f in Directory.GetFiles(plugins).OrderBy(Path.GetFileName)) o.WriteLine("    " + Path.GetFileName(f) + " (" + new FileInfo(f).Length + " bytes)");
        else o.WriteLine("    (no Plugins folder)");

        var types = All(mod);
        var methods = new List<MethodDefinition>();
        foreach (var t in types) { foreach (var m in t.Methods) methods.Add(m); foreach (var p in t.Properties) { if (p.GetMethod != null) methods.Add(p.GetMethod); if (p.SetMethod != null) methods.Add(p.SetMethod); } }

        Head(o, "C. Shape of Assembly-CSharp");
        var ns = new Counter(); foreach (var t in types) ns.Hit(t.IsNested ? "(nested in " + (t.DeclaringType.Namespace == "" ? "-" : t.DeclaringType.Namespace) + ")" : (t.Namespace == "" ? "-" : t.Namespace));
        o.WriteLine("Types: " + types.Count + ". Methods and property accessors: " + methods.Count + ". With a body: " + methods.Count(m => m.HasBody));
        o.WriteLine("Types by namespace:"); o.WriteLine(ns.Top(30));
        o.WriteLine("Largest types by method count:"); var byType = new Counter(); foreach (var m in methods) if (m.HasBody) byType.Hit(m.DeclaringType.FullName); o.WriteLine(byType.Top(18));
        int asyncCount = types.Count(t => Regex.IsMatch(t.Name, "^<.+>d__\\d+$"));
        o.WriteLine("Compiler-generated async state machines: " + asyncCount);

        var cat = new Dictionary<string, Counter>(); var catOwners = new Dictionary<string, Counter>();
        var catRx = new List<KeyValuePair<Regex, string>>();
        foreach (var c in Categories) { cat[c[0]] = new Counter(); catOwners[c[0]] = new Counter(); catRx.Add(new KeyValuePair<Regex, string>(new Regex(c[1]), c[0])); }
        var steamMethods = new Counter(); var debugLogs = new Counter();
        var ppKeys = new Counter(); var namedMessages = new Counter(); var endpoints = new Counter(); var files = new Counter(); var switches = new Counter(); var urls = new Counter();
        var netcodeRpcs = new Counter(); var behaviours = new List<string>(); var holyRefs = new Counter();
        var strings = new Counter();
        var pinvoke = new Counter();
        // What a loader check or a mod detector would reach for. Absence here is not proof of absence.
        var watch = new Counter(); var watchTokens = new Counter();
        var watchRx = new Regex("(^System\\.AppDomain::(GetAssemblies|get_Assemblies)|^System\\.Reflection\\.(Assembly|Module)::|^System\\.Diagnostics\\.(Process::(get_Modules|get_ProcessName|GetProcesses|GetProcessesByName|Start)|FileVersionInfo::|ProcessModule::)|^System\\.IO\\.Directory::(GetFiles|GetDirectories|EnumerateFiles)|^UnityEngine\\.Application::get_consoleLogPath|^System\\.Environment::(GetEnvironmentVariables?|get_MachineName|get_UserDomainName|get_OSVersion|get_CurrentDirectory|get_SystemDirectory|get_CmdLineArgs|get_ProcessorCount|get_Version))");
        string[] tokens = { "BepInEx", "doorstop", "winhttp", "Harmony", "MonoMod", "UnityPlayer", "BackroomsRPG_Data", ".dll" };
        foreach (var t in types) {
            if (t.BaseType != null && t.BaseType.FullName == "Unity.Netcode.NetworkBehaviour") behaviours.Add(t.FullName);
            foreach (var m in t.Methods) {
                if (m.IsPInvokeImpl && m.PInvokeInfo != null) pinvoke.Hit(m.PInvokeInfo.Module.Name + "::" + m.PInvokeInfo.EntryPoint);
                if (m.Name.EndsWith("ServerRpc") || m.Name.EndsWith("ClientRpc")) netcodeRpcs.Hit(t.FullName + "::" + m.Name);
                if (!m.HasBody) continue;
                var ins = m.Body.Instructions;
                for (int i = 0; i < ins.Count; i++) {
                    var instr = ins[i];
                    var mr = instr.Operand as MethodReference;
                    if (mr != null && mr.DeclaringType != null) {
                        string member = Member(mr); string owner = Owner(m);
                        if (mr.DeclaringType.FullName.StartsWith("Backrooms.Holy") || mr.DeclaringType.Scope.Name == "Backrooms.Holy") holyRefs.Hit(member);
                        if (mr.DeclaringType.FullName.StartsWith("Steamworks.")) steamMethods.Hit(member);
                        if (watchRx.IsMatch(member)) watch.Hit(member);
                        if (member.StartsWith("UnityEngine.Debug::")) debugLogs.Hit(member);
                        foreach (var kv in catRx) if (kv.Key.IsMatch(member)) { cat[kv.Value].Hit(member); catOwners[kv.Value].Hit(owner); break; }
                        if (member.StartsWith("UnityEngine.PlayerPrefs::")) { var k = PrevString(ins, i, 10); if (k != null) ppKeys.Hit(k); }
                        if (member.Contains("RegisterNamedMessageHandler")) { var k = PrevString(ins, i, 6); if (k != null) namedMessages.Hit(k); }
                    }
                    if (instr.OpCode == OpCodes.Ldstr) {
                        var s = (string)instr.Operand; strings.Hit(s);
                        foreach (var tk in tokens) if (s.Contains(tk)) watchTokens.Hit(tk + "  e.g. " + (s.Length > 90 ? s.Substring(0, 90) : s) + "  @ " + Owner(m));
                        if (Regex.IsMatch(s, "^(/|https?://)")) { if (s.StartsWith("http")) urls.Hit(s); else endpoints.Hit(s); }
                        else if (Regex.IsMatch(s, "\\.(json|bak|tmp|log|txt|dat|bytes|cfg|vdf|csv|brx|brx1|png|jpg|mp3|ogg|wav|ttf|otf|bundle)$", RegexOptions.IgnoreCase)) files.Hit(s);
                        else if (Regex.IsMatch(s, "^-[a-z][a-z0-9-]{1,24}$")) switches.Hit(s);
                    }
                }
            }
        }

        Head(o, "D. What the game code calls, by category");
        foreach (var c in Categories) {
            string name = c[0]; var k = cat[name];
            if (k.Count == 0) { o.WriteLine(name + ": no call sites"); continue; }
            o.WriteLine(name + ": " + k.Values.Sum() + " call sites, " + k.Count + " distinct members");
            o.WriteLine(k.Top(name == "Steamworks" ? 70 : 22));
            bool showOwners = name == "HTTP and sockets" || name == "Log capture" || name == "Cryptography and encoding" || name == "Analytics, crash reporting, services" || name == "Process, shell, diagnostics" || name == "Threading and tasks" || name == "Files and folders" || name == "PlayerPrefs, persistent path, JSON" || name == "Identity and environment";
            if (showOwners) { o.WriteLine("  from:"); o.WriteLine("    " + string.Join(", ", catOwners[name].Keys.OrderBy(x => x, StringComparer.Ordinal).Take(60))); }
        }
        o.WriteLine("Debug logging: " + debugLogs.Values.Sum() + " calls"); o.WriteLine(debugLogs.Top(6));

        Head(o, "E. Netcode");
        o.WriteLine("NetworkBehaviour subclasses (" + behaviours.Count + "): " + string.Join(", ", behaviours));
        o.WriteLine("Rpc methods (" + netcodeRpcs.Count + "):"); o.WriteLine(netcodeRpcs.Top(40));
        o.WriteLine("Named message handlers registered: " + string.Join(", ", namedMessages.Keys.OrderBy(x => x, StringComparer.Ordinal)));

        Head(o, "F. String literals");
        o.WriteLine("Distinct strings: " + strings.Count);
        o.WriteLine("Endpoint paths:"); o.WriteLine(endpoints.Top(70));
        o.WriteLine("URLs:"); o.WriteLine(urls.Top(30));
        o.WriteLine("File names and extensions:"); o.WriteLine(files.Top(60));
        o.WriteLine("Launch switches (dash words):"); o.WriteLine(switches.Top(70));
        o.WriteLine("PlayerPrefs keys:"); o.WriteLine(ppKeys.Top(80));

        Head(o, "I. Lookups a loader check or mod detector would use");
        o.WriteLine("Members:"); o.WriteLine(watch.Top(40));
        o.WriteLine("String literals naming loaders, the player or DLL files (" + watchTokens.Values.Sum() + " sites):"); o.WriteLine(watchTokens.Top(40));
        o.WriteLine("Native functions imported by the game's managed code (" + pinvoke.Count + "):"); o.WriteLine(pinvoke.Top(60));

        Head(o, "G. Backrooms.Holy as seen from Assembly-CSharp");
        o.WriteLine(holyRefs.Top(40));
        var holyPath = Path.Combine(managed, "Backrooms.Holy.dll");
        if (File.Exists(holyPath)) {
            var holy = AssemblyDefinition.ReadAssembly(holyPath).MainModule;
            var ht = All(holy);
            o.WriteLine("Backrooms.Holy: " + ht.Count + " types; references " + string.Join(", ", holy.AssemblyReferences.Select(r => r.Name).OrderBy(x => x, StringComparer.Ordinal)));
            var publicNames = ht.SelectMany(t => t.Methods.Where(m => m.IsPublic || m.IsAssembly).Select(m => t.FullName + "::" + m.Name)).OrderBy(x => x, StringComparer.Ordinal).Take(80).ToList();
            o.WriteLine("Types: " + string.Join(", ", ht.Select(t => t.FullName).Take(60)));
            o.WriteLine("Non-private methods (" + publicNames.Count + " shown):"); foreach (var n in publicNames) o.WriteLine("    " + n);
        }
        var dataPath = Path.Combine(managed, "Backrooms.Data.dll");
        if (File.Exists(dataPath)) {
            var data = AssemblyDefinition.ReadAssembly(dataPath).MainModule; var dt = All(data);
            Head(o, "H. Backrooms.Data");
            var dns = new Counter(); foreach (var t in dt) dns.Hit(t.Namespace); o.WriteLine("Types by namespace:"); o.WriteLine(dns.Top(12));
            o.WriteLine("Types and field counts: " + string.Join(", ", dt.Select(t => t.Name + "(" + t.Fields.Count + ")").OrderBy(x => x, StringComparer.Ordinal).Take(140)));
        }
        File.WriteAllText(outPath, sb.ToString());
    }
}
'@
# Naming references explicitly replaces PowerShell's default set, so add it back.
$refs = @($cecil) + @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -TypeDefinition $code -ReferencedAssemblies $refs
[HulinScan]::Run($managed, $plugins, $OutFile)
"written: $OutFile ($((Get-Item $OutFile).Length) bytes)"

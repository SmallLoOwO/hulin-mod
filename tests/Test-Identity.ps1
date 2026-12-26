#requires -Version 7
$ErrorActionPreference='Stop'
# Compile just the sidecar store without loading Unity or opening any real slots.
$src=Get-Content "$PSScriptRoot/../src/HulinGuestMenu/LocalIdentity.cs" -Raw
$tests=@'
namespace HulinLab {
    public static class IdentityTests {
        public static void Run(string folder) {
            string a = Path.Combine(folder, "slot-a.json");
            string b = Path.Combine(folder, "slot-b.json");
            var memory = LocalIdentity.Open(null);
            memory.Update(" 測試 ", "");
            if (memory.Name != "測試" || LocalIdentity.Open(null).Name != "訪客" ||
                Directory.GetFiles(folder).Length != 0) throw new Exception("Memory mode");
            File.WriteAllText(a, "progress-marker");
            var user = LocalIdentity.Open(a);
            string jpeg = Convert.ToBase64String(new byte[] {255,216,1,2,255,217});
            user.Update("甲", jpeg);
            var read = LocalIdentity.Open(a);
            if (read.Name != "甲" || read.Avatar != jpeg || File.ReadAllText(a) != "progress-marker")
                throw new Exception("Sidecar readback");
            var other = LocalIdentity.Open(b);
            other.Update("乙", "");
            read.Update(" ", "");
            if (LocalIdentity.Open(a).Name != "訪客" || LocalIdentity.Open(a).Avatar != "" ||
                LocalIdentity.Open(b).Name != "乙") throw new Exception("Clearing and isolation");
            try { other.Update("丙", "invalid"); throw new Exception("Accepted invalid data"); }
            catch (FormatException) {}
            if (LocalIdentity.Open(b).Name != "乙") throw new Exception("Changed after invalid edit");
            string bad = Path.ChangeExtension(b, ".identity.json");
            File.WriteAllText(bad, "{broken");
            bool rejected = false;
            try { LocalIdentity.Open(b); } catch { rejected = true; }
            if (!rejected || File.ReadAllText(bad) != "{broken") throw new Exception("Corruption handling");
        }
    }
}
'@
Add-Type -TypeDefinition ($src + [Environment]::NewLine + $tests)
$work=Join-Path $PSScriptRoot "../.tools/identity-test-$([guid]::NewGuid().ToString('N'))"
$dir=New-Item -ItemType Directory -Path $work
try {
    [HulinLab.IdentityTests]::Run($dir.FullName)
    'PASS: memory reset, isolated identity files, avatar round-trip, clearing, progress preservation, invalid and corrupt data'
} finally {
    foreach($name in 'slot-a.json','slot-a.identity.json','slot-b.identity.json'){
        $path=Join-Path $dir.FullName $name
        if(Test-Path -LiteralPath $path){ Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($dir.FullName)
}

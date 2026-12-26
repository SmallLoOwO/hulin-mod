using System;
using System.IO;
using BepInEx;

namespace HulinLab
{
    // Compiled into each plugin so StartupGuard still enforces fail-closed isolation
    // even if HulinCore or HulinGuestMenu is missing or fails to load.
    internal static class ModeChoice
    {
        internal enum Mode { Unmanaged, Original, Sandbox }
        internal static string FilePath => Path.Combine(Paths.ConfigPath, "HulinMode.txt");

        internal static Mode Read(string path)
        {
            string text;
            try { text = File.ReadAllText(path).Trim(); }
            catch (FileNotFoundException) { return Mode.Unmanaged; }
            catch (DirectoryNotFoundException) { return Mode.Unmanaged; }
            if (text == "SANDBOX") return Mode.Sandbox;
            if (text == "ORIGINAL") return Mode.Original;
            throw new InvalidDataException("Invalid HulinMode.txt");
        }

        internal static void Change(string path, Mode current)
        {
            if (current == Mode.Unmanaged || Read(path) != current ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unexpected mode file");
            string next = current == Mode.Sandbox ? "ORIGINAL" : "SANDBOX";
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var writer = new StreamWriter(new FileStream(temp, FileMode.CreateNew, FileAccess.Write)))
                    writer.WriteLine(next);
                File.Replace(temp, path, null);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}

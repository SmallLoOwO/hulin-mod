// Private test host only. No installed player executable is launched.
using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class Launcher
{
    [DllImport("UnityPlayer.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int UnityMain(IntPtr instance, IntPtr previous, string commandLine, int show);
    [STAThread]
    static int Main(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string info = Path.Combine(root, "BackroomsRPG_Data", "app.info");
        if (!File.Exists(info) || File.ReadAllText(info) != "HulinLabTestsX\nHulinFixture" ||
            Array.IndexOf(args, "-batchmode") < 0 || Array.IndexOf(args, "-nographics") < 0) return 40;
        string line = Environment.CommandLine;
        int end = line.StartsWith("\"") ? line.IndexOf('"', 1) : line.IndexOf(' ');
        return UnityMain(Marshal.GetHINSTANCE(typeof(Launcher).Module), IntPtr.Zero, line.Substring(end + 1), 0);
    }
}

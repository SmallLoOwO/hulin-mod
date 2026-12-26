using BepInEx;

[BepInPlugin("local.hulin.loadprobe", "Hulin Load Probe", "0.1.0")]
public sealed class Plugin : BaseUnityPlugin
{
    private void Awake()
    {
        Logger.LogInfo($"LoadProbe ready. Harmony {typeof(HarmonyLib.Harmony).Assembly.GetName().Version}");
    }
}

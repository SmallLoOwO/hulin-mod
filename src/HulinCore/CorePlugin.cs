using System;
using System.IO;
using BepInEx;

namespace HulinLab
{
    [BepInProcess(GameApi.Process)]
    [BepInPlugin(GameApi.Id, "Hulin Core", GameApi.Version)]
    public sealed class CorePlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            GameApi.Ready = false;
            try {
                var missing = GameApi.Check(Path.Combine(Paths.ManagedPath, "Assembly-CSharp.dll"));
                if (missing.Length != 0) {
                    Logger.LogError("Game API unavailable: " + string.Join(", ", missing));
                    return;
                }
                GameApi.Ready = true;
                Logger.LogInfo("Hulin Core ready. Game API checked.");
            } catch (Exception ex) {
                Logger.LogError("Game API check failed: " + DiagnosticText.Error(ex));
            }
        }

        private void OnDestroy()
        {
            GameApi.Ready = false;
            HulinModes.Clear();
        }
    }
}

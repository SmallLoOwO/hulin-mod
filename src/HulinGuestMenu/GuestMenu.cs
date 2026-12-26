using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Backrooms;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace HulinLab
{
    // Two modes, picked by the launch options, and both refuse any game build other than this one.
    // --hulin-sandbox : Awake receives a fresh in-memory profile. StartGuest runs before BeginCloud.
    // -guest alone    : the game's own guest mode. The IP panel opens for looking only; nothing connects.
    [BepInProcess(GameApi.Process)]
    [BepInDependency(GameApi.Id, "0.2.1")]
    [BepInDependency("local.hulin.sandbox.progress", "0.5.1")]
    [BepInPlugin("local.hulin.guestmenu", "Hulin Guest", "0.2.6")]
    public sealed partial class GuestMenu : BaseUnityPlugin
    {
        // Any game update needs a new look at the patch targets before this changes.
        const string Supported = "EBD4E0C04E5BD811849BE6BEEDCB1813DA0357F345136B4788E329D2160D249E";
        const string DataHash = "97B08E4909440CBFB920CF479F135095519CD77FF3121F1DFC7322F991AD7B35";
        const string HolyHash = "117DDEB14B56695AB91D10888B6547B44775B5691ADF3E7963AE1C198DAB5E95";
        const string SandboxSwitch = "--hulin-sandbox";
        static readonly string[] GuestTargets = SandboxSignatures.Guest.Concat(new[] {
            "System.Void Backrooms.BackroomsGame::TtRwSetPending(System.Boolean)",
            "System.Void Backrooms.GameUI::TuMarkSeen(System.String[])",
            "Backrooms.Profile Backrooms.Profile::Load()",
            "System.Void Backrooms.BackroomsGame::BeginCloud()",
            "System.Void Backrooms.GameUI::BuildIpPanel(UnityEngine.Transform)",
            "System.Boolean Backrooms.BackroomsGame::get_RoomPublic()",
            "System.Void Backrooms.BackroomsGame::set_RoomPublic(System.Boolean)",
            "System.String Backrooms.BackroomsGame::get_RoomTitle()",
            "System.Void Backrooms.BackroomsGame::set_RoomTitle(System.String)",
            "System.String Backrooms.GameUI::SavedNameText()",
            "System.String Backrooms.GameUI::get_DefaultName()",
            "System.Void Backrooms.GameUI::<BuildMenu>b__8553_0(System.String)",
            "System.Void Backrooms.GameUI::OnProfileChanged()",
            "System.Boolean Backrooms.BackroomsGame::PrepareAvatarPick(System.Int32)",
            "System.Void Backrooms.BackroomsGame::UseSlot(System.Int32,System.Byte[])",
            "System.Void Backrooms.BackroomsGame::ClearAvatarSlot(System.Int32)",
            "System.Byte[] Backrooms.BackroomsGame::OwnAvatarBytes()",
            "System.Byte[] Backrooms.BackroomsGame::OwnSlotBytes(System.Int32)",
            "System.Void Backrooms.GameUI::SaveMenuPrefs()",
            "System.Void Backrooms.SteamLayer::Unlock(System.Collections.Generic.IEnumerable`1<System.String>)"
        }).ToArray();
        static GuestMenu integration;
        internal static void TraceRoom(string code) => integration?.Logger.LogInfo("P4 " + code);

        public static bool IsolationReady { get; private set; }
        public static BackroomsGame SandboxGame => IsolationReady ? GuestPatches.StartedGuest : null;
        public static void ReportModuleFailure(Exception error) => ModuleManager.Fail(error);
        public static bool IsRoomPeer(BackroomsGame game, ulong peer) =>
            IsSandboxIsolated(game) && LanHandshake.Allowed(game, peer);
        public static bool IsSandboxIsolated(BackroomsGame game) =>
            IsolationReady && game && GuestPatches.IsIsolated(game);
        public static bool IsolatedMenuReady {
            get {
                var instance = GuestPatches.StartedGuest;
                if (!instance || !instance.UiReady || !GuestPatches.UsedMemoryProfile ||
                    !GuestPatches.CloudSkipped || !GuestPatches.IsIsolated(instance)) return false;
                var button = GameAccess.IpLinkButton(GameAccess.Ui(instance));
                return button && button.gameObject.activeInHierarchy && button.interactable;
            }
        }

        // Panel-only mode.
        BackroomsGame game;
        GameUI ui;
        Button link;
        GameObject panel;
        Button[] actions;
        bool[] previous;
        Text note;
        string previousNote;
        bool active, opened, reported;

        void Awake()
        {
            enabled = false;
            if (!GameApi.Ready) return;
            var args = Environment.GetCommandLineArgs();
            try {
                if (!MatchesGameBuild()) {
                    Logger.LogWarning("Unsupported game build. Guest mode unchanged.");
                    return;
                }
                selected = ModeChoice.Read(ModeChoice.FilePath);
                if (selected == ModeChoice.Mode.Sandbox || Array.IndexOf(args, SandboxSwitch) >= 0) {
                    EnableSandbox();
                    if (IsolationReady) {
                        integration = this;
                        ModuleManager.Begin();
                        enabled = true;
                    }
                } else if (selected == ModeChoice.Mode.Original) {
                    Logger.LogInfo("Original account mode. Menu only, no sandbox patches.");
                    enabled = true;
                } else if (Array.IndexOf(args, "-guest") >= 0) {
                    Logger.LogInfo("Guest menu waiting for native guest mode.");
                    enabled = true;
                }
            } catch (Exception e) {
                Logger.LogError("Guest mode preflight failed: " + DiagnosticText.Error(e));
            }
        }

        bool MatchesGameBuild() => Matches("Assembly-CSharp.dll", Supported)
            && Matches("Backrooms.Data.dll", DataHash) && Matches("Backrooms.Holy.dll", HolyHash);

        static bool Matches(string file, string expected)
        {
            using var dll = File.OpenRead(Path.Combine(Paths.ManagedPath, file));
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(dll)).Replace("-", "") == expected;
        }

        void EnableSandbox()
        {
            if (!SandboxMode.Active) {
                Logger.LogError("Sandbox requested, but the sandbox plugin is not active. Game unchanged.");
                return;
            }
            var assembly = Path.Combine(Paths.ManagedPath, "Assembly-CSharp.dll");
            GameAccess.Validate();
            // ReadOnly stops saves. The Load prefix separately prevents reading the device profile.
            Profile.ReadOnly = true;
            Logger.LogInfo("Profile made read-only ahead of the game's own load.");
            // Guest isolation comes first. Without it the sandbox would run on the main account.
            if (!Apply(assembly, GuestTargets, GuestPatches.Owner, typeof(GuestPatches), "guest")) return;
            // Never expose a room without the sandbox connection checks.
            IsolationReady = Apply(assembly, SandboxSignatures.Lan, LanPatches.Owner, typeof(LanPatches), "LAN");
        }

        bool Apply(string assembly, string[] signatures, string owner, Type patches, string part)
        {
            try {
                var missing = GameApi.Check(assembly, signatures);
                if (missing.Length != 0) {
                    foreach (var target in missing) Logger.LogError("P4 DIAG missing " + part + " " + target);
                    throw new MissingMethodException();
                }
                var harmony = new Harmony(owner);
                try {
                    harmony.PatchAll(patches);
                    if (patches == typeof(GuestPatches)) {
                        harmony.PatchAll(typeof(TutorialMemory));
                        NetTripwire.Install(harmony, Logger);
                    }
                    if (patches == typeof(LanPatches)) {
                        harmony.PatchAll(typeof(LanHandshake));
                        harmony.PatchAll(typeof(LanReceive));
                    }
                } catch {
                    Harmony.UnpatchID(owner);
                    throw;
                }
                Logger.LogInfo("Sandbox " + part + " ready.");
                return true;
            } catch (Exception error) {
                Logger.LogError("Sandbox " + part + " disabled: " + DiagnosticText.Error(error));
                return false;
            }
        }

        // ---- Panel-only mode below: no network or sign-in calls. ----

        static T Field<T>(object owner, string name) where T : class =>
            owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(owner) as T
                ?? throw new MissingFieldException(name);

        void Bind()
        {
            ui = Field<GameUI>(game, "ui");
            link = Field<Button>(ui, "ipLinkButton");
            panel = Field<GameObject>(ui, "ipPanel");
            var buttons = panel.GetComponentsInChildren<Button>(true);
            if (link.name != "IpLink" || panel.name != "IpPanel" || buttons.Length != 3 ||
                buttons.Count(b => b.name == "Close") != 1 ||
                buttons.Count(b => b.name == "Join") != 1 ||
                buttons.Count(b => b.name == "HostIp") != 1)
                throw new InvalidOperationException("Unexpected IP menu");
            actions = buttons.Where(b => b.name != "Close").ToArray();
            previous = actions.Select(b => b.interactable).ToArray();
            note = panel.GetComponentsInChildren<Text>(true).Single(t => t.name == "Note");
            previousNote = note.text;
        }

        void Start()
        {
            if (IsolationReady) {
                ModuleManager.Apply();
                RoomDiagnostics.Start(Supported);
            }
        }

        void OnDestroy()
        {
            if (IsolationReady) {
                ModuleManager.Stop();
                RoomDiagnostics.Stop();
            }
            DestroyOverlay();
        }

        void LateUpdate()
        {
            if (selected != ModeChoice.Mode.Unmanaged || IsolationReady) {
                try { UpdateSwitch(); }
                catch (Exception ex) {
                    if (IsolationReady) Logger.LogError("Mod overlay failed: " + DiagnosticText.Error(ex));
                    DestroyOverlay();
                    if (!IsolationReady) {
                        enabled = false;
                        return;
                    }
                }
                if (!IsolationReady) return;
            }
            if (IsolationReady) {
                if (reported || !IsolatedMenuReady) return;
                reported = true;
                TraceRoom("MENU");
                GameAccess.Ui(GuestPatches.StartedGuest)?.ShowToastPublic("模組沙盒 0.2.6｜已確認離線訪客，角色與天賦已於記憶體解鎖");
                return;
            }
            try {
                if (!game) {
                    Restore();
                    game = UnityEngine.Object.FindAnyObjectByType<BackroomsGame>();
                }
                if (!game || !game.Guest || !game.UiReady) {
                    Restore();
                    return;
                }
                if (ui == null || !link || !panel) {
                    Restore();
                    Bind();
                }
                if (!link.gameObject.activeInHierarchy) return;
                if (!active) {
                    active = true;
                    note.text = "單人訪客測試｜可查看 IP 直連面板。開房與加入已停用，不會送出連線。";
                }
                foreach (var button in actions)
                    if (button.interactable) UIKit.Style(button, false, false);
                if (!link.interactable) {
                    UIKit.Style(link, true, false);
                    Logger.LogInfo("Native guest active. IP panel link enabled, host and join disabled.");
                }
                if (opened != panel.activeInHierarchy) {
                    opened = panel.activeInHierarchy;
                    Logger.LogInfo(opened ? "Guest IP panel opened." : "Guest IP panel closed.");
                }
            } catch (Exception e) {
                Logger.LogError("Guest menu disabled: " + DiagnosticText.Error(e));
                enabled = false;
            }
        }

        void OnDisable()
        {
            HideOverlay();
            Restore();
        }



        void Restore()
        {
            if (active) {
                active = false;
                if (opened && panel) panel.SetActive(false);
                if (link && game && game.Guest) UIKit.Style(link, false, false);
                if (note) note.text = previousNote;
                for (int i = 0; i < actions.Length; i++)
                    if (actions[i]) UIKit.Style(actions[i], previous[i], false);
            }
            ui = null;
            opened = false;
        }
    }
}

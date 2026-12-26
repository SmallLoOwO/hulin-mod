using System;
using System.Linq;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace HulinLab
{
    public sealed partial class GuestMenu
    {
        const int Rows = 5;
        readonly GameObject[] strips = new GameObject[Rows];
        readonly Text[] names = new Text[Rows], details = new Text[Rows], states = new Text[Rows], moduleActions = new Text[Rows];
        readonly Button[] toggles = new Button[Rows];
        PluginInfo[] listed;
        int page;
        Button prev, next;
        Text counter, feedback;

        static Text ModuleText(Transform parent, Font font, string name, int size, Color color,
            float x, float y, float width, float height)
        {
            var text = CreateText(parent, name, font, size, TextAnchor.MiddleLeft, color);
            text.supportRichText = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 12;
            text.resizeTextMaxSize = size;
            PlaceTopLeft((RectTransform)text.transform, x, -y, width, height);
            return text;
        }

        void BuildModuleList(Transform window, Font font)
        {
            var edge = new Color(.38f,.35f,.29f);
            var tint = new Color(.19f,.18f,.16f);
            var subtle = new Color(.76f,.75f,.71f);
            for (int i = 0; i < Rows; i++) {
                int row = i;
                var box = strips[i] = CreateBox(window, "ModuleRow" + i,
                    new Color(.135f,.135f,.15f), new Color(.25f,.24f,.22f), false);
                PlaceTopLeft((RectTransform)box.transform, 28, -94 - 70*i, 784, 64);
                names[i] = ModuleText(box.transform, font, "Name", 18, Color.white, 16, 5, 430, 28);
                details[i] = ModuleText(box.transform, font, "Dependencies", 14, subtle, 16, 31, 475, 29);
                states[i] = ModuleText(box.transform, font, "State", 16, subtle, 505, 4, 125, 56);
                toggles[i] = CreateButton(box.transform, "ModuleToggle", font, 15, tint, edge,
                    () => ToggleModule(row), out moduleActions[i]);
                PlaceTopLeft((RectTransform)toggles[i].transform, 640, -12, 128, 40);
            }
            feedback = ModuleText(window, font, "ModuleFeedback", 16, new Color(.97f,.8f,.5f), 28, 445, 554, 60);
            counter = ModuleText(window, font, "Page", 16, subtle, 659, 455, 80, 40);
            counter.alignment = TextAnchor.MiddleCenter;
            prev = CreateButton(window, "ModulesPrevious", font, 16, tint, edge, () => ShowModules(page-1), out var back);
            next = CreateButton(window, "ModulesNext", font, 16, tint, edge, () => ShowModules(page+1), out var forward);
            back.text = "上頁";
            forward.text = "下頁";
            PlaceTopLeft((RectTransform)prev.transform, 586, -455, 72, 40);
            PlaceTopLeft((RectTransform)next.transform, 740, -455, 72, 40);
        }

        void ShowModules(int requested, string notice = null)
        {
            ResetArmed();
            listed = ModuleManager.Plugins.OrderByDescending(ModuleManager.CanManage).ToArray();
            int pages = Math.Max(1, (listed.Length + Rows - 1) / Rows);
            page = Math.Max(0, Math.Min(requested, pages-1));
            prev.interactable = page > 0;
            next.interactable = page+1 < pages;
            counter.text = $"{page+1} / {pages}";
            int pending = listed.Count(p => ModuleManager.Active(p.Metadata.GUID) != ModuleManager.Next(p.Metadata.GUID));
            statusText.text = $"離線訪客沙盒    ｜    已啟用 {listed.Count(p => ModuleManager.Active(p.Metadata.GUID))} / {listed.Length} 個外掛    ｜    重開後變更 {pending} 項";
            feedback.text = notice ?? (ModuleManager.Failed || RoomGate.RestoreFailed
                ? "模組未正確套用，已阻止連線。請檢查 HulinModules.txt 並重開。"
                : "選配模組可個別切換。房間會暫停多出的相容模組，離房後還原。");
            for (int i = 0; i < Rows; i++) {
                int index = page * Rows + i;
                strips[i].SetActive(index < listed.Length);
                if (index >= listed.Length) continue;
                var p = listed[index];
                string id = p.Metadata.GUID;
                bool managed = ModuleManager.CanManage(p);
                bool active = ModuleManager.Active(id), planned = ModuleManager.Next(id);
                bool own = id.StartsWith(SandboxMode.ModulePrefix, StringComparison.Ordinal);
                string title = id == ModuleManager.Squad ? "真正的海咪咪小隊" : p.Metadata.Name;
                names[i].text = title + "    v" + p.Metadata.Version;
                var issue = ModuleManager.Check(p, ModuleManager.Next);
                var deps = p.Dependencies.Where(d => (d.Flags & BepInDependency.DependencyFlags.HardDependency) != 0)
                    .Select(d => d.DependencyGUID.Replace("local.hulin.", "") + (d.MinimumVersion == null ? "" : " ≥ " + d.MinimumVersion));
                details[i].text = issue != "" ? issue : !own ? id + "  ·  須與房主一致" :
                    deps.Any() ? "需要 " + string.Join("、", deps) : id;
                states[i].text = !p.Instance ? "載入失敗" : (active ? "已啟用" : "已停用")
                    + (active == planned ? "" : planned ? "\n重開後啟用" : "\n重開後停用");
                states[i].color = active != planned || issue != "" ? new Color(1,.76f,.42f) :
                    active ? new Color(.57f,.88f,.72f) : new Color(.76f,.75f,.71f);
                toggles[i].interactable = managed;
                moduleActions[i].text = !managed ? (own && !RoomList.Optional(id) ? "必要元件" : "僅供檢視")
                    : active != planned ? "取消變更" : active ? "停用" : "啟用";
            }
            RefreshOverlayTexts();
        }

        void ToggleModule(int row)
        {
            int index = page * Rows + row;
            if (quitting || !IsolationReady || !panelRoot.activeInHierarchy || !ShouldShowOverlay(out _) ||
                !GuestPatches.IsIsolated(game) || index >= listed.Length || !toggles[row].interactable) return;
            ShowModules(page, ModuleManager.Toggle(listed[index]));
        }
    }
}

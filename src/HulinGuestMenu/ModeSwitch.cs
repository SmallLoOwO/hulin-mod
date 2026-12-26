using System;
using Backrooms;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HulinLab
{
    public sealed partial class GuestMenu
    {
        ModeChoice.Mode selected;
        GameObject overlayRoot;
        GameObject panelRoot;
        GameObject cornerTipBox;
        Button cornerButton;
        Text cornerLabel;
        Text cornerTipText;
        Button disableButton;
        Text disableLabel;
        Text statusText;
        Text disableNoteText;
        bool cornerHovered;
        float armedAt = -1f;
        bool quitting;

        bool ShouldShowOverlay(out GameObject menu)
        {
            menu = null;
            if (selected == ModeChoice.Mode.Unmanaged && !IsolationReady) return false;
            if (!game) game = UnityEngine.Object.FindAnyObjectByType<BackroomsGame>();
            if (!game || !game.UiReady || GameAccess.InSession(game) || game.InRoom) return false;
            var currentUi = GameAccess.Ui(game);
            if (currentUi == null) return false;
            menu = GameAccess.MenuRoot(currentUi);
            return menu && menu.activeInHierarchy;
        }

        // Uses a standalone ScreenSpaceOverlay Canvas outside GameUI so original account sessions
        // never mutate native UI trees, never touch UIKit static lists, and disable all raycasts in-game.
        void UpdateSwitch()
        {
            if (!ShouldShowOverlay(out var menu)) {
                HideOverlay();
                return;
            }
            if (!overlayRoot) BuildOverlay(ResolveFont(menu));
            if (!overlayRoot.activeSelf) overlayRoot.SetActive(true);
            if (armedAt >= 0 && Time.realtimeSinceStartup - armedAt >= 6f) ResetArmed();
            RefreshOverlayTexts();
        }

        static Font ResolveFont(GameObject menu)
        {
            var sample = menu ? menu.GetComponentInChildren<Text>(true) : null;
            if (sample && sample.font) return sample.font;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void BuildOverlay(Font font)
        {
            overlayRoot = new GameObject("HulinModOverlay");
            DontDestroyOnLoad(overlayRoot);
            var canvas = overlayRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = overlayRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            overlayRoot.AddComponent<GraphicRaycaster>();

            // Top-left corner button (same position in both enabled and disabled states, clear of left character art).
            cornerButton = CreateButton(overlayRoot.transform, "HulinCornerButton", font, 15,
                new Color(0.08f, 0.08f, 0.07f, 0.92f),
                IsolationReady ? new Color(0.83f, 0.68f, 0.35f, 0.9f) : new Color(0.68f, 0.27f, 0.22f, 0.9f),
                OnCornerClick, out cornerLabel);
            PlaceTopLeft((RectTransform)cornerButton.transform, 16f, -16f, 68f, 48f);
            AttachHover(cornerButton.gameObject);

            cornerTipBox = CreateBox(overlayRoot.transform, "HulinCornerTip",
                new Color(0.05f, 0.05f, 0.05f, 0.94f), new Color(0.45f, 0.42f, 0.35f, 0.75f), false);
            PlaceTopLeft((RectTransform)cornerTipBox.transform, 94f, -18f, 430f, 44f);
            cornerTipText = CreateText(cornerTipBox.transform, "TipText", font, 15, TextAnchor.MiddleLeft,
                new Color(0.93f, 0.91f, 0.86f, 1f));
            Stretch((RectTransform)cornerTipText.transform, 12f, 6f, -12f, -6f);
            cornerTipBox.SetActive(false);

            if (IsolationReady) BuildModPanel(overlayRoot.transform, font);
            if (IsolationReady) Logger.LogInfo("Independent mod overlay ready.");
        }

        void BuildModPanel(Transform parent, Font font)
        {
            panelRoot = new GameObject("HulinModPanel", typeof(RectTransform));
            panelRoot.transform.SetParent(parent, false);
            Stretch((RectTransform)panelRoot.transform, 0f, 0f, 0f, 0f);
            var backdrop = panelRoot.AddComponent<Image>();
            backdrop.color = new Color(0f, 0f, 0f, 0.58f);
            backdrop.raycastTarget = true;
            var backdropBtn = panelRoot.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(CloseModPanel);

            var window = CreateBox(panelRoot.transform, "HulinModWindow",
                new Color(0.10f, 0.10f, 0.11f, 0.97f), new Color(0.72f, 0.65f, 0.46f, 0.85f), true);
            var winRt = (RectTransform)window.transform;
            winRt.anchorMin = winRt.anchorMax = winRt.pivot = new Vector2(0.5f, 0.5f);
            winRt.anchoredPosition = Vector2.zero;
            winRt.sizeDelta = new Vector2(840f, 660f);

            var header = CreateBox(window.transform, "Header",
                new Color(0.16f, 0.16f, 0.18f, 1f), new Color(0.45f, 0.42f, 0.35f, 0.5f), false);
            var headerRt = (RectTransform)header.transform;
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = Vector2.zero;
            headerRt.sizeDelta = new Vector2(0f, 46f);

            var title = CreateText(header.transform, "Title", font, 20, TextAnchor.MiddleCenter, Color.white);
            title.text = "模組管理";
            Stretch((RectTransform)title.transform, 48f, 0f, -48f, 0f);

            var closeTop = CreateButton(header.transform, "HulinCloseTop", font, 16,
                new Color(0.18f, 0.18f, 0.20f, 1f), new Color(0.65f, 0.65f, 0.68f, 0.8f),
                CloseModPanel, out var closeTopLabel);
            closeTopLabel.text = "✕";
            var closeTopRt = (RectTransform)closeTop.transform;
            closeTopRt.anchorMin = closeTopRt.anchorMax = closeTopRt.pivot = new Vector2(1f, 0.5f);
            closeTopRt.anchoredPosition = new Vector2(-10f, 0f);
            closeTopRt.sizeDelta = new Vector2(30f, 30f);

            statusText = CreateText(window.transform, "HulinStatusText", font, 15, TextAnchor.UpperLeft,
                new Color(0.88f, 0.87f, 0.83f, 1f));
            statusText.lineSpacing = 1.25f;
            var statusRt = (RectTransform)statusText.transform;
            PlaceTopLeft(statusRt, 28f, -56f, 784f, 30f);
            BuildModuleList(window.transform, font);

            disableButton = CreateButton(window.transform, "HulinDisableButton", font, 16,
                new Color(0.22f, 0.15f, 0.13f, 1f), new Color(0.80f, 0.56f, 0.36f, 0.9f),
                ChangeMode, out disableLabel);
            PlaceTopLeft((RectTransform)disableButton.transform, 28f, -596f, 220f, 42f);
            disableButton.interactable = selected == ModeChoice.Mode.Sandbox;

            var noteBox = CreateBox(window.transform, "DisableNoteBox",
                new Color(0.05f, 0.05f, 0.06f, 0.92f), new Color(0.32f, 0.32f, 0.34f, 0.6f), false);
            PlaceTopLeft((RectTransform)noteBox.transform, 28f, -518f, 784f, 60f);
            disableNoteText = CreateText(noteBox.transform, "DisableNote", font, 14, TextAnchor.MiddleLeft,
                new Color(0.82f, 0.82f, 0.80f, 1f));
            disableNoteText.lineSpacing = 1.2f;
            Stretch((RectTransform)disableNoteText.transform, 12f, 6f, -12f, -6f);

            var closeBottom = CreateButton(window.transform, "HulinCloseBottom", font, 16,
                new Color(0.14f, 0.14f, 0.16f, 1f), new Color(0.62f, 0.62f, 0.65f, 0.8f),
                CloseModPanel, out var closeBottomLabel);
            closeBottomLabel.text = "返回主選單";
            var closeBotRt = (RectTransform)closeBottom.transform;
            closeBotRt.anchorMin = closeBotRt.anchorMax = closeBotRt.pivot = new Vector2(0.5f, 0f);
            closeBotRt.anchoredPosition = new Vector2(280f, 22f);
            closeBotRt.sizeDelta = new Vector2(220f, 42f);

            panelRoot.SetActive(false);
        }

        void AttachHover(GameObject target)
        {
            var trigger = target.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { cornerHovered = true; RefreshOverlayTexts(); });
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { cornerHovered = false; RefreshOverlayTexts(); });
            trigger.triggers.Add(exit);
        }

        void OnCornerClick()
        {
            if (quitting) return;
            if (IsolationReady) {
                if (!panelRoot) return;
                bool open = !panelRoot.activeSelf;
                panelRoot.SetActive(open);
                if (open) ShowModules(0);
                else ResetArmed();
                RefreshOverlayTexts();
                return;
            }
            ChangeMode();
        }

        void CloseModPanel()
        {
            if (panelRoot) panelRoot.SetActive(false);
            ResetArmed();
            RefreshOverlayTexts();
        }

        void ResetArmed() => armedAt = -1f;

        void RefreshOverlayTexts()
        {
            if (!overlayRoot) return;
            bool armed = armedAt >= 0;
            if (IsolationReady) {
                cornerLabel.text = "MOD\nON";
                bool panelOpen = panelRoot && panelRoot.activeSelf;
                cornerTipText.text = panelOpen ? "關閉模組框架選單" : "開啟模組框架選單";
                cornerTipBox.SetActive(cornerHovered && !panelOpen);
                if (disableLabel) {
                    disableLabel.text = selected != ModeChoice.Mode.Sandbox
                        ? "停用模組（無狀態檔）"
                        : (armed ? "確認停用並關閉遊戲" : "停用模組框架");
                }
                if (disableNoteText) {
                    disableNoteText.text = selected != ModeChoice.Mode.Sandbox
                        ? "本次由開發用命令列參數開啟沙盒，未啟用 HulinMode.txt 狀態切換。"
                        : "這會關閉遊戲並寫入原版狀態。\n下次從 Steam 啟動將進入原版帳號流程；可透過左上角「MOD」按鈕重新啟用模組。";
                }
            } else {
                cornerLabel.text = armed ? "確認\n開啟" : "MOD\nOFF";
                cornerTipText.text = armed
                    ? "再按一次寫入設定並關閉遊戲（下次由 Steam 啟動即進入模組沙盒）"
                    : "啟用模組框架（這會關閉遊戲，下次從 Steam 啟動生效）";
                cornerTipBox.SetActive(cornerHovered || armed);
            }
        }

        void ChangeMode()
        {
            if (quitting || selected == ModeChoice.Mode.Unmanaged || !ShouldShowOverlay(out _) ||
                (IsolationReady && !GuestPatches.IsIsolated(game))) return;
            float now = Time.realtimeSinceStartup;
            if (armedAt < 0 || now - armedAt >= 6f) {
                armedAt = now;
                RefreshOverlayTexts();
                return;
            }
            if (now - armedAt < 0.4f) return;
            armedAt = -1f;
            try {
                ModeChoice.Change(ModeChoice.FilePath, selected);
            } catch (Exception) {
                if (IsolationReady && disableNoteText)
                    disableNoteText.text = "無法寫入 HulinMode.txt，已取消切換。";
                RefreshOverlayTexts();
                return;
            }
            quitting = true;
            if (cornerButton) cornerButton.interactable = false;
            if (disableButton) disableButton.interactable = false;
            // Never emit Unity logs during an original-account session after Start().
            if (IsolationReady) {
                Logger.LogInfo("P4 OFF_REQUEST");
                foreach (var listener in BepInEx.Logging.Logger.Listeners)
                    if (listener is BepInEx.Logging.DiskLogListener disk) disk.LogWriter?.Flush();
            }
            Application.Quit();
        }

        void HideOverlay()
        {
            cornerHovered = false;
            ResetArmed();
            if (panelRoot && panelRoot.activeSelf) panelRoot.SetActive(false);
            if (overlayRoot && overlayRoot.activeSelf) overlayRoot.SetActive(false);
        }

        void DestroyOverlay()
        {
            cornerHovered = false;
            ResetArmed();
            if (overlayRoot) {
                Destroy(overlayRoot);
                overlayRoot = null;
                panelRoot = null;
                cornerButton = null;
                disableButton = null;
            }
        }

        static GameObject CreateBox(Transform parent, string name, Color fill, Color border, bool blockRaycasts)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = fill;
            img.raycastTarget = blockRaycasts;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = border;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return go;
        }

        static Button CreateButton(Transform parent, string name, Font font, int fontSize,
            Color fill, Color border, UnityEngine.Events.UnityAction onClick, out Text label)
        {
            var go = CreateBox(parent, name, fill, border, true);
            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.15f, 1.08f, 1f);
            colors.pressedColor = new Color(0.82f, 0.80f, 0.76f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            btn.colors = colors;
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(onClick);
            label = CreateText(go.transform, "Label", font, fontSize, TextAnchor.MiddleCenter,
                new Color(0.96f, 0.93f, 0.85f, 1f));
            label.fontStyle = FontStyle.Bold;
            Stretch((RectTransform)label.transform, 4f, 2f, -4f, -2f);
            return btn;
        }

        static Text CreateText(Transform parent, string name, Font font, int size, TextAnchor align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = color;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        static void PlaceTopLeft(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
        }

        static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }
    }
}

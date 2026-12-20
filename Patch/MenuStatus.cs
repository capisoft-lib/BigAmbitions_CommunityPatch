using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Localizor;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CommunityPatch
{
    // Attach to the menu only. Native save availability and tooltip logic retain ownership
    // of Button.interactable. No click is queued and no menu action is replayed.
    public sealed class MenuStatus : MonoBehaviour
    {
        readonly List<CanvasGroup> controls = new List<CanvasGroup>();
        TextMeshProUGUI status;
        Image backdrop;
        float nextPoll;
        float since;
        bool waiting;

        void Start()
        {
            var menu = GetComponent<MainMenuController>();
            Add(Control<Button>(menu, "continueButton"));
            Add(Control<Button>(menu, "loadGameButton"));
            foreach (var button in menu.GetComponentsInChildren<Button>(true))
            {
                // In 3682 this button toggles the new game panel directly (GameObject.SetActive).
                if (button.name == "StartNewGameButton") { Add(button); continue; }
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    if (button.onClick.GetPersistentTarget(i) == menu &&
                        button.onClick.GetPersistentMethodName(i) == "NewGame") Add(button);
            }
            var version = Control<TextMeshProUGUI>(menu, "versioning");
            var canvas = version.GetComponentInParent<Canvas>(true).rootCanvas;
            var box = new GameObject("CommunityPatch.LoadStatus", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(canvas.transform, false);
            backdrop = box.GetComponent<Image>();
            backdrop.raycastTarget = false;
            box.SetActive(false);
            var rect = backdrop.rectTransform;
            rect.anchorMin = new Vector2(.24f, .917f);
            rect.anchorMax = new Vector2(.76f, .975f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            status = new GameObject("Message", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            status.transform.SetParent(rect, false);
            status.rectTransform.anchorMin = Vector2.zero;
            status.rectTransform.anchorMax = Vector2.one;
            status.rectTransform.offsetMin = new Vector2(10, 2);
            status.rectTransform.offsetMax = new Vector2(-10, -2);
            status.font = version.font;
            status.color = Color.white;
            status.richText = false;
            status.raycastTarget = false;
            status.enableAutoSizing = true;
            status.fontSizeMin = 14;
            status.fontSizeMax = 24;
            status.alignment = TextAlignmentOptions.Center;
            Refresh();
        }

        static T Control<T>(MainMenuController owner, string name) where T : Component =>
            (T)typeof(MainMenuController).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);

        void Add(Button button)
        {
            if (!button || button.GetComponent<CanvasGroup>() != null) return;
            controls.Add(button.gameObject.AddComponent<CanvasGroup>());
        }

        void Update()
        {
            if (status == null || Time.unscaledTime < nextPoll) return;
            Refresh();
        }

        void Refresh()
        {
            nextPoll = Time.unscaledTime + .15f;
            var state = GameGuard.Inspect(out var problem);
            bool ready = state == GateState.Ready;
            foreach (var group in controls)
                if (group && group.interactable != ready) group.interactable = ready;
            if (backdrop.gameObject.activeSelf == ready) backdrop.gameObject.SetActive(!ready);
            if (ready) { waiting = false; return; }
            if (!waiting) { since = Time.unscaledTime; waiting = true; }
            var fr = LocalizorManager.LoadedLocale?.StartsWith("fr", StringComparison.OrdinalIgnoreCase) == true;
            var failed = state == GateState.Failed;
            backdrop.color = failed ? new Color(.46f,.11f,.07f,.97f) : new Color(.045f,.16f,.21f,.95f);
            if (failed)
            {
                var label = string.IsNullOrEmpty(problem) ? "?" : problem;
                if (Path.IsPathRooted(label)) label = Path.GetFileName(label);
                label = label.Replace('\n',' ').Replace('\r',' ');
                if (label.Length > 42) label = label.Substring(0,39) + "…";
                status.text = fr ? "Échec du chargement de " + label + ". Vérifiez vos mods."
                    : "Could not load " + label + ". Check your mods.";
            }
            else if (Time.unscaledTime - since >= 60)
                status.text = fr ? "Mods en attente. Vérifiez Steam et vos mods."
                    : "Still waiting for mods. Check Steam and your mods.";
            else status.text = fr ? "Chargement des mods…" : "Loading mods…";
        }

        void OnDestroy()
        {
            if (backdrop) Destroy(backdrop.gameObject);
            foreach (var group in controls) if (group) Destroy(group);
        }
    }
}

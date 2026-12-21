using System;
using System.Collections.Generic;
using System.Reflection;
using Localizor;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CommunityPatch
{
    // Attach to StartView so the game retains ownership of its other windows.
    public sealed class MenuStatus : MonoBehaviour
    {
        const float Top = 167, RowHeight = 38;
        const int Capacity = 10;
        static readonly Color Green = RGB(0x9adb69), Blue = RGB(0x88ceff), Soft = RGB(0xbcc7d0),
            Red = RGB(0xff998b), Ink = RGB(0x202c34);
        readonly List<CanvasGroup> controls = new List<CanvasGroup>();
        readonly Line[] lines = new Line[Capacity];
        readonly DependencyAdvisor dependencies = new DependencyAdvisor(new SteamWorkshop());
        RectTransform view, window, layout, track, thumb, viewport, left, news;
        TextMeshProUGUI title, step, note, switchText;
        Meter steam, activation;
        ModScroll scroll;
        TMP_Text typeface;
        float nextPoll, since;
        bool waiting, workshop, failed, finished;
        LoadProgress progress;
        int offset, visible;
        float manualUntil;
        string error;
        WindowText words;
        Button proceed, switchList, resume, nativeContinue;
        DependencyButton enableAll, reloadMods;
        TextMeshProUGUI enableAllText, reloadText;
        TMP_Text nativeCaption;
        TextMeshProUGUI resumeText;
        Image primarySkin, secondarySkin;
        RectTransform tooltip;
        TextMeshProUGUI tooltipText;
        Line hovered;
        Vector2 layoutSize;
        List<LoadProgress.Row> Rows => workshop ? progress.WorkshopRows : progress.Rows;
        int Suggestions => !workshop && (finished || failed) ? dependencies.Rows.Count : 0;
        int DisplayCount => Suggestions + Rows.Count;
        TextMeshProUGUI proceedText;
        string displayedFailure;

        sealed class Line
        {
            internal Image background, accent;
            internal TextMeshProUGUI name, state, disabled;
            internal ModGlyph icon;
            internal DependencyButton action, link;
            internal TextMeshProUGUI caption, detail, linkCaption;
        }

        sealed class Meter
        {
            internal TextMeshProUGUI label, count, percent;
            internal Image bar;
        }

        static Color RGB(int value) => new Color32((byte)(value>>16),(byte)(value>>8),(byte)value,255);

        void Start()
        {
            var menu = GetComponent<MainMenuController>();
            nativeContinue = Control<Button>(menu,"continueButton");
            var load = Control<Button>(menu,"loadGameButton");
            Add(nativeContinue);
            Add(load);
            nativeCaption = nativeContinue.GetComponentInChildren<TMP_Text>(true);
            primarySkin = nativeContinue.targetGraphic as Image;
            secondarySkin = load.targetGraphic as Image;
            foreach (var button in menu.GetComponentsInChildren<Button>(true))
            {
                if (button.name == "StartNewGameButton") { Add(button); continue; }
                for (int i=0;i<button.onClick.GetPersistentEventCount();i++)
                    if (button.onClick.GetPersistentTarget(i) == menu && button.onClick.GetPersistentMethodName(i) == "NewGame")
                        Add(button);
            }
            var version = Control<TextMeshProUGUI>(menu,"versioning");
            var canvas = version.GetComponentInParent<Canvas>(true).rootCanvas;
            view = canvas.transform.Find("StartView") as RectTransform ?? (RectTransform)canvas.transform;
            left = view.Find("LeftPanel") as RectTransform;
            news = view.Find("NewsAndUpdates") as RectTransform;
            var headerFont = news?.Find("Headline/Text (TMP)")?.GetComponent<TMP_Text>();
            var bodyFont = news?.Find("Posts/PostDescription")?.GetComponent<TMP_Text>();
            typeface = bodyFont ? bodyFont : version;
            window = Rect(view,"CommunityPatch.LoadStatus");
            var newGame = view.Find("NewGame");
            if (newGame) window.SetSiblingIndex(newGame.GetSiblingIndex());
            window.gameObject.SetActive(false);

            // Reuse live sliced sprites, materials, offsets and fonts. Do not copy
            // NewsAndUpdates itself or its networking and localization behaviours.
            Skin("Background",RGB(0x3c454f));
            Skin("Headline",RGB(0xbac5cd));
            layout = Rect(window,"Content");
            title = Label(layout,"Title",13,Ink,TextAlignmentOptions.MidlineLeft,true,headerFont);
            step = Label(layout,"Step",12,Ink,TextAlignmentOptions.MidlineRight,true,headerFont);
            steam = MakeMeter("Workshop",43);
            activation = MakeMeter("Activation",101);
            viewport = Box(layout,"Mods",Color.clear,true).rectTransform;
            scroll = viewport.gameObject.AddComponent<ModScroll>();
            scroll.Move = Scroll;
            for (int i=0;i<lines.Length;i++)
            {
                var row = lines[i] = new Line();
                row.background = Box(viewport,"Row"+i,Color.clear);
                var rect = row.background.rectTransform;
                var hover = rect.gameObject.AddComponent<DependencyHover>();
                hover.Changed = inside =>
                {
                    if (inside) hovered = row;
                    else if (hovered == row) hovered = null;
                    ShowDetails();
                };
                Place(rect,0,i*RowHeight,0,RowHeight-1);
                row.accent = Box(rect,"Current",RGB(0x54acec));
                Fixed(row.accent.rectTransform,0,0,3,RowHeight-1);
                var glyph = Rect(rect,"Icon");
                Fixed(glyph,12,10,17,17);
                glyph.pivot = new Vector2(.5f,.5f);
                glyph.anchoredPosition = new Vector2(20.5f,-18.5f);
                row.icon = glyph.gameObject.AddComponent<ModGlyph>();
                row.icon.raycastTarget = false;
                row.name = Label(rect,"Name",15,Color.white,TextAlignmentOptions.MidlineLeft);
                row.disabled = Label(rect,"Disabled",12,Soft,TextAlignmentOptions.MidlineRight);
                Place(row.disabled.rectTransform,0,0,127,RowHeight-1,86);
                row.state = Label(rect,"State",13,Soft,TextAlignmentOptions.MidlineRight);
                Place(row.name.rectTransform,41,0,128,RowHeight-1);
                Place(row.state.rectTransform,0,0,13,RowHeight-1,110);
                row.detail = Label(rect,"RequiredBy",12,Soft,TextAlignmentOptions.MidlineLeft);
                row.action = (DependencyButton)ActionButton("Resolve",secondarySkin,RGB(0x536d82),out row.caption,rect);
                Place(row.caption.rectTransform,5,0,5,29);
                row.action.onClick.AddListener(() => Resolve(row.action));
                row.link = (DependencyButton)ActionButton("WorkshopLink",secondarySkin,RGB(0x4a5b6a),out row.linkCaption,rect);
                Place(row.linkCaption.rectTransform,4,0,20,29);
                // Draw the external-link arrow without relying on glyphs in the current locale's font.
                var arrow = Rect(row.link.transform,"Arrow");
                Place(arrow,0,10,8,9,9);
                Fixed(Box(arrow,"Top",Color.white).rectTransform,1,0,8,2);
                Fixed(Box(arrow,"Right",Color.white).rectTransform,7,0,2,8);
                var stem = Box(arrow,"Stem",Color.white).rectTransform;
                Fixed(stem,0,7.5f,11,2);
                stem.localRotation = Quaternion.Euler(0,0,45);
                row.link.onClick.AddListener(() => OpenWorkshop(row.link));
            }
            track = Box(viewport,"ScrollTrack",RGB(0x2a343e)).rectTransform;
            thumb = Box(track,"Thumb",RGB(0x93a4b0)).rectTransform;
            note = Label(layout,"Notice",14,Soft,TextAlignmentOptions.MidlineLeft);
#pragma warning disable CS0618
            note.enableWordWrapping = true;
#pragma warning restore CS0618
            proceed = ActionButton("ContinueAnyway",secondarySkin,RGB(0x536d82),out proceedText);
            proceed.onClick.AddListener(() => {
                if (finished) { window.gameObject.SetActive(false); return; }
                if (!failed || displayedFailure == null) return;
                GameGuard.Accept(displayedFailure);
                Refresh();
            });
            switchList = ActionButton("SwitchList",secondarySkin,RGB(0x4a5b6a),out switchText);
            switchList.onClick.AddListener(() => {
                if (!finished) return;
                workshop = !workshop;
                offset = 0;
                Render(false);
            });
            resume = ActionButton("Continue",primarySkin,RGB(0x78b74c),out resumeText);
            resume.onClick.AddListener(Resume);
            enableAll = (DependencyButton)ActionButton("EnableAll",primarySkin,RGB(0x78b74c),out enableAllText,layout);
            enableAll.onClick.AddListener(() => Resolve(enableAll));
            reloadMods = (DependencyButton)ActionButton("ReloadMods",primarySkin,RGB(0x78b74c),out reloadText,layout);
            reloadMods.onClick.AddListener(() => Resolve(reloadMods));
            tooltip = Box(layout,"DependencyDetails",RGB(0x1d2b37)).rectTransform;
            tooltipText = Label(tooltip,"Details",14,Color.white,TextAlignmentOptions.MidlineLeft);
#pragma warning disable CS0618
            tooltipText.enableWordWrapping = true;
#pragma warning restore CS0618
            tooltip.gameObject.SetActive(false);
            Refresh();
        }

        Button ActionButton(string name,Image skin,Color fallback,out TextMeshProUGUI caption,Transform parent=null)
        {
            var surface = Box(parent ? parent : layout,name,fallback,true);
            ApplySkin(surface,skin,fallback);
            Button button = parent ? surface.gameObject.AddComponent<DependencyButton>() : surface.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.navigation = new Navigation {mode=Navigation.Mode.None};
            caption = Label(surface.rectTransform,"Action",14,Color.white,TextAlignmentOptions.Midline,true);
#pragma warning disable CS0618
            caption.enableWordWrapping = true;
#pragma warning restore CS0618
            Place(caption.rectTransform,7,0,7,38);
            return button;
        }

        // Use the live menu's sliced artwork without cloning its event handlers or tooltip.
        static void ApplySkin(Image surface,Image skin,Color fallback)
        {
            bool native = skin && skin.sprite;
            surface.sprite = native ? skin.sprite : null;
            surface.type = native ? skin.type : Image.Type.Simple;
            surface.material = native ? skin.material : null;
            surface.color = native ? skin.color : fallback;
        }

        static void MatchCorners(Button button,Image skin)
        {
            if (!skin || !skin.sprite) return;
            // The panel has its own UI scale. Keep the sliced corners the same size on screen.
            var surface = button.image;
            float sourceScale = Mathf.Abs(skin.rectTransform.lossyScale.x);
            if (sourceScale > 0)
                surface.pixelsPerUnitMultiplier = skin.pixelsPerUnitMultiplier *
                    Mathf.Abs(surface.rectTransform.lossyScale.x) / sourceScale;
        }

        string ResumeCaption()
        {
            if (!finished || !nativeContinue || !nativeContinue.isActiveAndEnabled ||
                !nativeContinue.IsInteractable() || !nativeCaption) return null;
            var text = nativeCaption.text;
            return string.IsNullOrWhiteSpace(text) || text == "menu_continue" ? null : text;
        }

        void Resume()
        {
            if (!resume.isActiveAndEnabled || !finished) return;
            // A reload or a change of save can happen between the last draw and this click.
            if (GameGuard.Inspect(out _) != GateState.Ready || ResumeCaption() != resumeText.text)
            {
                Refresh();
                return;
            }
            window.gameObject.SetActive(false);
            // The game owns last-save selection and any compatibility confirmation.
            nativeContinue.onClick.Invoke();
        }

        Meter MakeMeter(string key,float y)
        {
            var m = new Meter();
            var root = Rect(layout,key);
            Place(root,0,y,0,54);
            m.label = Label(root,"Phase",16,Color.white,TextAlignmentOptions.MidlineLeft,true);
            m.count = Label(root,"Count",15,Soft,TextAlignmentOptions.MidlineRight);
            m.percent = Label(root,"Percent",19,Green,TextAlignmentOptions.MidlineRight,true);
            Place(m.label.rectTransform,21,0,165,32);
            Place(m.count.rectTransform,0,0,99,32,85);
            Place(m.percent.rectTransform,0,0,21,32,72);
            var rail = Box(root,"Progress",RGB(0x242e37));
            Place(rail.rectTransform,21,35,21,10);
            m.bar = Box(rail.rectTransform,"Completed",Green);
            var shine = Box(m.bar.rectTransform,"Highlight",new Color(1,1,1,.21f));
            Place(shine.rectTransform,0,0,0,2);
            return m;
        }

        void SetMeter(Meter m,string caption,int done,int total,bool selected,bool bad)
        {
            m.label.text = caption;
            m.label.color = bad ? Red : selected ? Color.white : Soft;
            m.count.text = total>0 ? done + " / " + total : "";
            m.percent.text = total>0 ? words.Percent(100*done/total) : "—";
            m.percent.color = total==0 ? Soft : bad ? Red : Green;
            m.bar.color = bad ? RGB(0xe37c6c) : RGB(0x8bc954);
            var fill = m.bar.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(total>0 ? (float)done/total : 0,1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }

        void Skin(string name,Color fallback)
        {
            var original = news?.Find(name)?.GetComponent<Image>();
            var image = Box(window,name,fallback);
            var rect = image.rectTransform;
            if (original)
            {
                image.sprite = original.sprite;
                image.type = original.type;
                image.color = original.color;
                image.material = original.material;
                image.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
                var src = original.rectTransform;
                rect.anchorMin = src.anchorMin;
                rect.anchorMax = src.anchorMax;
                rect.pivot = src.pivot;
                rect.sizeDelta = src.sizeDelta;
                rect.anchoredPosition = src.anchoredPosition;
            }
            else if (name == "Background")
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var shadow = image.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(0,-3);
            }
            else Place(rect,0,0,0,36);
        }

        static T Control<T>(MainMenuController owner,string name) where T : Component =>
            (T)typeof(MainMenuController).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);

        void Add(Button button)
        {
            if (button && !button.GetComponent<CanvasGroup>()) controls.Add(button.gameObject.AddComponent<CanvasGroup>());
        }

        static RectTransform Rect(Transform parent,string name)
        {
            var rect = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rect.SetParent(parent,false);
            return rect;
        }

        static Image Box(Transform parent,string name,Color color,bool raycast=false)
        {
            var image = Rect(parent,name).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        TextMeshProUGUI Label(Transform parent,string name,float size,Color color,TextAlignmentOptions alignment,
            bool bold=false,TMP_Text template=null)
        {
            var label = Rect(parent,name).gameObject.AddComponent<TextMeshProUGUI>();
            var face = template ? template : typeface;
            label.font = face.font;
            if (face.fontSharedMaterial) label.fontSharedMaterial = face.fontSharedMaterial;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.fontSize = size;
            label.color = color;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.raycastTarget = false;
            label.alignment = alignment;
            // TextMesh Pro 3 (Editor probe) and the player's newer API share this property.
#pragma warning disable CS0618
            label.enableWordWrapping = false;
#pragma warning restore CS0618
            if (name != "Name")
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = Mathf.Min(11,size);
                label.fontSizeMax = size;
            }
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        static void Place(RectTransform r,float l,float top,float right,float height,float width=0)
        {
            r.anchorMin = width == 0 ? Vector2.up : Vector2.one;
            r.anchorMax = Vector2.one;
            r.pivot = Vector2.up;
            r.offsetMin = new Vector2(width == 0 ? l : -right-width,-top-height);
            r.offsetMax = new Vector2(-right,-top);
        }

        static void Fixed(RectTransform r,float x,float y,float width,float height)
        {
            r.anchorMin = r.anchorMax = r.pivot = Vector2.up;
            r.anchoredPosition = new Vector2(x,-y);
            r.sizeDelta = new Vector2(width,height);
        }

        void Update()
        {
            if (window && Time.unscaledTime >= nextPoll) Refresh();
        }

        void OpenWorkshop(DependencyButton button)
        {
            var row = button.Row;
            if (!button.isActiveAndEnabled || Suggestions == 0 || row == null ||
                row.Action != DependencyAction.Subscribe || !dependencies.Rows.Contains(row)) return;
            SteamWorkshop.OpenItem(row.Id);
        }

        void Reload(ReloadPlan plan)
        {
            since = Time.unscaledTime;
            manualUntil = offset = 0;
            hovered = null;
            GameGuard.Reload(dependencies,plan);
        }

        void Resolve(DependencyButton button)
        {
            if (!button.isActiveAndEnabled || Suggestions == 0 || GameGuard.Reloading) return;
            var state = GameGuard.Inspect(out _);
            if ((finished && state == GateState.Ready) || (failed && state == GateState.Failed &&
                displayedFailure == GameGuard.FailureKey))
            {
                if (button == enableAll || button == reloadMods)
                {
                    var plan = button == reloadMods
                        ? dependencies.ReloadEnabled(button.Batch,Time.unscaledTime)
                        : dependencies.EnableAll(button.Batch,Time.unscaledTime);
                    if (plan != null) Reload(plan);
                }
                else dependencies.Choose(button.Row,button.Choice,Time.unscaledTime);
            }
            Refresh();
            if (window.gameObject.activeSelf && finished) Render(false);
        }

        bool PollDependencies()
        {
            if (Application.isEditor || GameGuard.Reloading || progress == null ||
                (progress.Workshop && progress.WorkshopRows.Count == 0)) return false;
            return dependencies.Poll(progress.Generation,Time.unscaledTime);
        }

        void Refresh()
        {
            var state = GameGuard.Inspect(out var problem);
            bool ready = state == GateState.Ready || state == GateState.Acknowledged;
            nextPoll = Time.unscaledTime + (GameGuard.Reloading ? 0f : ready ? .2f : workshop ? .05f : .016f);
            foreach (var group in controls)
                if (group && group.interactable != ready) group.interactable = ready;
            if (state == GateState.Acknowledged)
            {
                waiting = failed = finished = false;
                displayedFailure = null;
                window.gameObject.SetActive(false);
                return;
            }
            var locale = WindowText.For(LocalizorManager.LoadedLocale);
            if (finished && ready && !window.gameObject.activeSelf) return;
            if (!finished || !ready) progress = GameGuard.Snapshot(problem);
            bool updated = PollDependencies();
            if (!GameGuard.Reloading && (ready || state == GateState.Failed))
            {
                var plan = dependencies.EnableDownloaded(Time.unscaledTime);
                if (plan != null)
                {
                    Reload(plan);
                    Refresh();
                    return;
                }
            }
            if (finished && ready)
            {
                if (updated || locale != words || layoutSize != view.rect.size ||
                    (ResumeCaption() ?? "") != resumeText.text)
                {
                    words = locale;
                    Render(false);
                }
                return;
            }
            if (!waiting) since = Time.unscaledTime;
            waiting = !ready;
            finished = ready;
            words = locale;
            failed = state == GateState.Failed;
            displayedFailure = failed ? GameGuard.FailureKey : null;
            var activeWorkshop = !failed && !ready && progress.Workshop;
            bool phaseChanged = workshop != activeWorkshop;
            if (phaseChanged || (failed && error == null) || ready)
            {
                manualUntil = 0;
                offset = 0;
            }
            workshop = activeWorkshop;
            error = failed ? LoadProgress.Clean(problem) : null;
            window.gameObject.SetActive(true);
            if (phaseChanged || ready)
                Debug.Log("[CommunityPatch] Workshop " + progress.Checked + "/" + progress.WorkshopRows.Count +
                    " · Activation " + (workshop ? "pending" : progress.Completed + "/" + progress.Rows.Count) +
                    (news ? " · StartView" : " · fallback"));
            Render(!ready && !failed && Time.unscaledTime - since >= 60);
        }

        void Render(bool slow)
        {
            int total = DisplayCount;
            visible = Math.Min(Capacity,total);
            if (!finished && !failed && Time.unscaledTime >= manualUntil)
            {
                int index = progress.Focus >= 0 ? progress.Focus : total-1;
                offset = Math.Max(0,index-visible/2);
            }
            offset = Mathf.Clamp(offset,0,total-visible);
            string captionForSave = ResumeCaption();
            resumeText.text = captionForSave ?? "";
            resume.gameObject.SetActive(captionForSave != null);
            var batch = Suggestions>0 ? dependencies.EnableCandidates(enableAll.Batch) : null;
            if (batch != null && batch.Length>0 && (batch != enableAll.Batch || enableAll.Locale != words))
                enableAllText.text = string.Format(words.Dependencies.EnableAll,batch.Length);
            enableAll.Batch = batch;
            enableAll.Locale = words;
            enableAll.gameObject.SetActive(batch != null && batch.Length>0);
            var pendingReload = Suggestions>0 ? dependencies.ReloadCandidates(reloadMods.Batch) : null;
            reloadMods.Batch = pendingReload;
            reloadText.text = words.Dependencies.Reload;
            reloadMods.gameObject.SetActive(pendingReload != null && pendingReload.Length>0);
            Layout(slow || failed);
            title.text = Suggestions>0 ? words.Dependencies.Heading.ToUpperInvariant() :
                finished ? words.Ready.ToUpperInvariant() : words.Title;
            step.text = failed ? words.Failed : finished ? (Suggestions>0 ? "" : words.Complete)
                : words.Step + (workshop || total == 0 ? " 1 / 2" : " 2 / 2");
            bool pending = !finished && !failed && (workshop || total==0);
            SetMeter(steam,progress.WorkshopRows.Count==0 && pending ? words.Search : words.Workshop,
                progress.Checked,progress.WorkshopRows.Count,workshop,false);
            string caption = failed ? words.Error + " · " +
                (progress.Focus>=0 ? progress.Rows[progress.Focus].Name : error) : words.Activation;
            SetMeter(activation,caption,pending ? 0 : progress.Completed,pending ? 0 : progress.Rows.Count,
                !pending && !workshop,failed);
            note.gameObject.SetActive(slow || failed);
            note.text = failed ? words.Warning : words.Slow;
            proceed.gameObject.SetActive(finished || displayedFailure != null);
            proceedText.text = finished ? words.Close : words.Continue;
            switchList.gameObject.SetActive(finished && progress.WorkshopRows.Count>0);
            switchText.text = workshop ? words.LoadedMods : words.Subscriptions;
            DrawRows();
        }

        void Layout(bool showNote)
        {
            layoutSize = view.rect.size;
            float scale = Mathf.Max(.1f,view.rect.height/768f);
            float l = left ? left.rect.width : 0;
            float r = news ? -news.offsetMin.x : 0;
            float free = (view.rect.width-l-r)/scale;
            float width = Mathf.Clamp(free-60,370,628);
            if (free < 430) scale *= Mathf.Max(.4f,(free-22)/width);
            bool bulk = enableAll.gameObject.activeSelf;
            bool reload = reloadMods.gameObject.activeSelf;
            bool stack = failed && bulk && reload && width < 540;
            float height = Top+visible*RowHeight+14 + (failed ? (stack ? 143 : 95) :
                finished ? (bulk || reload ? 103 : 55) : showNote ? 45 : 0);
            window.sizeDelta = new Vector2(width,height)*scale;
            window.anchoredPosition = new Vector2((l-r)*.5f,0);
            layout.sizeDelta = new Vector2(width,height);
            layout.localScale = new Vector3(scale,scale,1);
            var head = (RectTransform)window.Find("Headline");
            head.sizeDelta = new Vector2(head.sizeDelta.x,36*scale);
            Place(title.rectTransform,17,0,102,36);
            Place(step.rectTransform,0,0,17,36,95);
            Place(viewport,17,Top,17,visible*RowHeight);
            Place(note.rectTransform,21,height-(failed ? (stack ? 155 : 107) : 55),21,43);
            float y = height-56;
            bool triple = failed && bulk && reload && !stack;
            float gap = triple ? 9 : Mathf.Lerp(8,16,Mathf.InverseLerp(370,628,width));
            float available = width-42-2*gap;
            float closeWidth = resume.gameObject.activeSelf ? available*.19f : 105;
            float listWidth = resume.gameObject.activeSelf ? available*.41f : Mathf.Min(238,width-159);
            float pairWidth = Mathf.Min(235,(width-42-gap)*.5f);
            float proceedWidth = finished ? closeWidth : triple ? available*.31f : bulk || reload ? pairWidth : 235;
            Place((RectTransform)proceed.transform,0,y,21,38,proceedWidth);
            float reloadWidth = triple ? available*.29f : pairWidth;
            float reloadRight = finished ? 21 : 21+gap+proceedWidth;
            if (reload)
            {
                Place((RectTransform)reloadMods.transform,0,finished ? y-48 : y,reloadRight,38,reloadWidth);
                MatchCorners(reloadMods,primarySkin);
            }
            if (bulk)
            {
                // Narrow failures keep Reload and Continue on the bottom row.
                // The ready report keeps its original navigation row intact.
                float right = reload && !stack ? reloadRight+reloadWidth+gap : finished || stack ? 21 : reloadRight;
                float buttonWidth = triple ? available*.40f : stack ? width-42 :
                    finished && !reload ? Mathf.Min(284,width-42) : pairWidth;
                Place((RectTransform)enableAll.transform,0,finished || stack ? y-48 : y,right,38,buttonWidth);
                var skin = reload ? secondarySkin : primarySkin;
                ApplySkin(enableAll.image,skin,reload ? RGB(0x536d82) : RGB(0x78b74c));
                MatchCorners(enableAll,skin);
            }
            Fixed((RectTransform)switchList.transform,21,y,listWidth,38);
            Place((RectTransform)resume.transform,21+listWidth+gap,y,21+closeWidth+gap,38);
            MatchCorners(proceed,secondarySkin);
            MatchCorners(switchList,secondarySkin);
            MatchCorners(resume,primarySkin);
            bool overflow = DisplayCount>visible;
            scroll.enabled = overflow;
            viewport.GetComponent<Image>().raycastTarget = overflow;
            track.gameObject.SetActive(overflow);
            if (overflow) Place(track,0,0,0,visible*RowHeight-1,4);
            foreach (var line in lines)
            {
                var rect = line.background.rectTransform;
                rect.offsetMax = new Vector2(overflow ? -12 : 0,rect.offsetMax.y);
            }
        }

        void Scroll(int amount)
        {
            if (progress == null) return;
            manualUntil = Time.unscaledTime+4f;
            offset = Mathf.Clamp(offset+amount,0,DisplayCount-visible);
            DrawRows();
        }

        void ShowDetails()
        {
            if (!tooltip) return;
            var row = hovered?.action.Row;
            if (row == null || row.Id == 0 || !hovered.background.gameObject.activeInHierarchy)
            {
                tooltip.gameObject.SetActive(false);
                return;
            }
            string text = row.Title + "  ·  #" + row.Id + "\n" +
                string.Format(words.Dependencies.RequiredBy,row.Parents);
            if (tooltip.gameObject.activeSelf && tooltipText.text == text && tooltip.sizeDelta.x == layout.sizeDelta.x-42 &&
                Mathf.Approximately(tooltip.offsetMin.y,hovered.background.rectTransform.offsetMax.y-Top+4)) return;
            tooltip.gameObject.SetActive(true);
            tooltipText.text = text;
            float width = layout.sizeDelta.x-42;
            float height = Mathf.Clamp(Mathf.Ceil(tooltipText.GetPreferredValues(text,width-24,1000).y)+18,74,144);
            float bottom = Top-hovered.background.rectTransform.offsetMax.y-4;
            Fixed(tooltip,21,bottom-height,width,height);
            Place(tooltipText.rectTransform,12,6,12,height-12);
        }

        void DrawDependency(Line line,DependencyAdvisor.Row row)
        {
            var t = words.Dependencies;
            var choice = row.Action;
            bool bad = row.Error || choice == DependencyAction.Unavailable || choice == DependencyAction.Retry;
            bool done = choice == DependencyAction.Restart || choice == DependencyAction.PendingReload;
            bool busy = choice == DependencyAction.Checking || choice == DependencyAction.Downloading;
            var color = bad ? Red : done ? Green : Blue;
            line.background.color = bad ? RGB(0x633f43) : RGB(0x324f65);
            line.accent.gameObject.SetActive(true);
            line.accent.color = color;
            line.icon.Show(bad ? ModState.Failed : done ? ModState.Done : busy ? ModState.Working : ModState.Pending,color);
            line.name.color = Color.white;
            line.name.fontStyle = FontStyles.Bold;
            line.name.text = row.Id == 0 ? t.Heading : row.Title;
            line.detail.text = row.Id == 0 ? (bad ? t.Incomplete : "Steam Workshop")
                : (row.Error ? words.Error + " · " : "") + string.Format(t.RequiredBy,row.Parents);
            line.detail.color = bad ? Red : Soft;
            line.disabled.text = "";
            bool showLink = choice == DependencyAction.Subscribe && row.Id != 0;
            bool compact = layout.sizeDelta.x < 510;
            float w = showLink ? (compact ? 104 : 168) : Mathf.Clamp(layout.sizeDelta.x*.27f,112,164);
            float linkWidth = compact ? 66 : 134;
            float inset = w+15 + (showLink ? linkWidth+6 : 0);
            Place(line.name.rectTransform,38,1,inset,19);
            Place(line.detail.rectTransform,38,19,inset,16);
            line.link.gameObject.SetActive(showLink);
            line.link.Row = showLink ? row : null;
            if (showLink)
            {
                line.link.Choice = choice;
                line.linkCaption.text = compact ? "Steam" : t.ViewOnSteam;
                Place((RectTransform)line.link.transform,0,4,w+12,29,linkWidth);
                MatchCorners(line.link,secondarySkin);
            }
            Place(line.state.rectTransform,0,0,9,RowHeight-1,w);
            Place((RectTransform)line.action.transform,0,4,6,29,w);
            bool clickable = choice == DependencyAction.Subscribe || choice == DependencyAction.Enable ||
                choice == DependencyAction.Download || choice == DependencyAction.Retry;
            line.action.Row = row;
            line.action.Choice = choice;
            line.action.gameObject.SetActive(clickable);
            line.state.color = color;
            line.state.text = clickable ? "" : choice == DependencyAction.Downloading ?
                t.Downloading + (row.Percent >= 0 ? " " + words.Percent(row.Percent) : "") :
                choice == DependencyAction.PendingReload ? t.Enabled : done ? t.Restart : bad ? t.Unavailable : words.Checking;
            if (!clickable) return;
            line.caption.text = choice == DependencyAction.Subscribe ? t.Subscribe :
                choice == DependencyAction.Enable ? t.Enable : choice == DependencyAction.Download ? t.Download : t.Retry;
            MatchCorners(line.action,secondarySkin);
        }

        void DrawRows()
        {
            int total = DisplayCount;
            if (total > visible)
            {
                var height = visible*RowHeight-1;
                float size = Mathf.Max(24,height*visible/total);
                Place(thumb,0,(height-size)*offset/(total-visible),0,size);
            }
            for (int i=0;i<lines.Length;i++)
            {
                var line = lines[i];
                line.background.gameObject.SetActive(i<visible);
                if (i>=visible) continue;
                int index = i+offset;
                line.background.raycastTarget = index<Suggestions;
                line.detail.gameObject.SetActive(index<Suggestions);
                if (index<Suggestions)
                {
                    DrawDependency(line,dependencies.Rows[index]);
                    continue;
                }
                line.action.gameObject.SetActive(false);
                line.action.Row = null;
                line.link.gameObject.SetActive(false);
                line.link.Row = null;
                Place(line.state.rectTransform,0,0,13,RowHeight-1,110);
                var item = Rows[index-Suggestions];
                bool current = item.State == ModState.Working;
                bool done = item.State == ModState.Done;
                bool bad = item.State == ModState.Failed;
                var color = current ? Blue : done ? Green : bad ? Red : Soft;
                line.background.color = bad ? RGB(0x633f43) : current ? RGB(0x355975)
                    : i%2 == 0 ? new Color(0,0,0,.105f) : Color.clear;
                line.accent.gameObject.SetActive(current || bad);
                line.accent.color = color;
                line.icon.Show(item.State,color);
                line.name.text = item.Name;
                line.disabled.text = item.Disabled ? words.Disabled : "";
                Place(line.name.rectTransform,41,0,item.Disabled ? 223 : 128,RowHeight-1);
                line.name.color = done || current || bad ? Color.white : Soft;
                line.name.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                line.state.color = color;
                line.state.text = bad ? words.Error
                    : current ? (workshop ? words.Checking : words.Loading)
                    : done ? (workshop ? words.Checked : words.Loaded)
                    : words.Queued;
            }
            ShowDetails();
        }

        void OnDestroy()
        {
            if (window) Destroy(window.gameObject);
            foreach (var group in controls) if (group) Destroy(group);
        }
    }

    public sealed class DependencyHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action<bool> Changed;
        public void OnPointerEnter(PointerEventData e) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData e) => Changed?.Invoke(false);
    }

    // Visible rows are recycled on scroll. A press must still refer to the
    // very same mod and action on release, even if a download just finished.
    public sealed class DependencyButton : Button
    {
        internal DependencyAdvisor.Row Row;
        internal DependencyAction Choice;
        internal DependencyAdvisor.Row[] Batch;
        internal WindowText Locale;
        DependencyAdvisor.Row[] pressedBatch;
        DependencyAdvisor.Row pressed;
        DependencyAction action;
        public override void OnPointerDown(PointerEventData e)
        {
            pressed = Row;
            pressedBatch = Batch;
            action = Choice;
            base.OnPointerDown(e);
        }
        public override void OnPointerClick(PointerEventData e)
        {
            if ((pressed != null && pressed == Row && action == Choice) ||
                (pressedBatch != null && pressedBatch == Batch)) base.OnPointerClick(e);
            pressed = null;
            pressedBatch = null;
        }
    }

    public sealed class ModScroll : MonoBehaviour, IScrollHandler, IDragHandler
    {
        internal Action<int> Move;
        float drag;
        public void OnScroll(PointerEventData e)
        {
            if (e.scrollDelta.y != 0) Move?.Invoke(e.scrollDelta.y>0 ? -3 : 3);
        }
        public void OnDrag(PointerEventData e)
        {
            drag += e.delta.y;
            if (Mathf.Abs(drag)<16) return;
            Move?.Invoke((int)(drag/16));
            drag %= 16;
        }
    }

    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
    public sealed class ModGlyph : MaskableGraphic
    {
        ModState state;
        internal void Show(ModState value,Color tint)
        {
            color = tint;
            if (state == value) return;
            state = value;
            rectTransform.localRotation = Quaternion.identity;
            SetVerticesDirty();
        }
        void Update()
        {
            if (state == ModState.Working) rectTransform.localRotation =
                Quaternion.Euler(0,0,-Time.unscaledTime*210);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2 origin = rectTransform.rect.center;
            void Stroke(Vector2 a,Vector2 b,float width)
            {
                int first = mesh.currentVertCount;
                var n = Vector2.Perpendicular((b-a).normalized)*(width*.5f);
                mesh.AddVert(origin+a-n,color,Vector2.zero);
                mesh.AddVert(origin+a+n,color,Vector2.zero);
                mesh.AddVert(origin+b+n,color,Vector2.zero);
                mesh.AddVert(origin+b-n,color,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2);
                mesh.AddTriangle(first,first+2,first+3);
            }
            if (state == ModState.Done)
            {
                Stroke(new Vector2(-6,0),new Vector2(-1,-5),2.6f);
                Stroke(new Vector2(-2,-5),new Vector2(6,5),2.6f);
            }
            else if (state == ModState.Failed)
            {
                Stroke(new Vector2(-5,-5),new Vector2(5,5),2.5f);
                Stroke(new Vector2(-5,5),new Vector2(5,-5),2.5f);
            }
            else
            {
                bool spin = state == ModState.Working;
                Vector2 Circle(int i) => new Vector2(Mathf.Cos(i*Mathf.PI/16),Mathf.Sin(i*Mathf.PI/16))*(spin ? 6.7f : 4.1f);
                for (int i=0;i<(spin ? 24 : 32);i++) Stroke(Circle(i),Circle(i+1),spin ? 2.4f : 1.4f);
            }
        }
    }
}

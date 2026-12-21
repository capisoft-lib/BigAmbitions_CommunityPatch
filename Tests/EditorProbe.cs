using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEngine.UI;
using TMPro;
using System.Threading.Tasks;

// Editor-only fixture copied to an empty temporary project. No Steam client or player profile.
public static class CommunityPatchProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static string Arg(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        return args[Array.IndexOf(args,key)+1];
    }
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception("CP-PROBE FAIL " + name);
        Debug.Log("CP-PROBE OK " + name);
    }

    static FieldInfo open;
    static Action accept, cancel;
    static string title;

    static void Present<T>(T header, T body, string yes, string no, Action ok, Action later, bool negative)
    {
        title = (string)typeof(T).GetField("Key").GetValue(header);
        Check(yes == title.Replace("_title","_yes") && no == "cp_later" && !negative
            && (string)typeof(T).GetField("Key").GetValue(body)==title.Replace("_title","_body"),
            "native dialog labels " + title);
        open.SetValue(null,true);
        accept = () => { open.SetValue(null,false); ok(); };
        cancel = () => { open.SetValue(null,false); later(); };
    }

    static MethodInfo CheckSetup(string folder, string data)
    {
        var domain = AppDomain.CurrentDomain;
        var asm = Assembly.LoadFrom(Path.Combine(folder,"CommunityPatchSetup.dll"));
        var setup = Activator.CreateInstance(asm.GetType("CommunityPatch.SetupMod",true));
        var onLoad = setup.GetType().GetMethod("OnLoadAsync");
        var api = onLoad.GetParameters()[0].ParameterType;
        var context = Activator.CreateInstance(api,new object[]{folder,folder,null});
        var options = api.Assembly.GetType("BigAmbitions.Mods.OptionsService",true);
        var entries = (System.Collections.IDictionary)options.GetProperty("RegisteredEntries").GetValue(null);
        var work = (Task)onLoad.Invoke(setup,new object[]{context});
        Check(work.Status==TaskStatus.RanToCompletion,"setup does not wait on loader");
        Check(!entries.Contains(folder),"no real installer in Editor");
        var game = Path.Combine(data,"steamapps","common","TestGame");
        var gameData = Path.Combine(game,"Big Ambitions_Data");
        Directory.CreateDirectory(Path.Combine(gameData,"Managed"));
        foreach (var marker in new[]{"Big Ambitions.exe","UnityPlayer.dll","Big Ambitions_Data/Managed/BigAmbitions.dll"})
            File.WriteAllText(Path.Combine(game,marker),"fixture");
        var file = Path.Combine(data,"CommunityPatch","registration.txt");
        var native = Path.Combine(game,"winhttp.dll");
        var plugin = Path.Combine(game,"CommunityPatch.Bridge.dll");
        var hud = Assembly.Load("BigAmbitions").GetType("HudConfirm",true);
        open = hud.GetField("isOpen",Static);
        var show = hud.GetField("onShow",Static);
        var present = typeof(CommunityPatchProbe).GetMethod("Present",Static).MakeGenericMethod(show.FieldType.GetGenericArguments()[0]);
        var initialize = setup.GetType().GetMethod("Initialize",Instance);
        initialize.Invoke(setup,new object[]{context,data,gameData});
        string Status() => (string)setup.GetType().GetField("current",Instance).GetValue(setup);
        bool Offer() => (bool)setup.GetType().GetMethod("Offer",Instance).Invoke(setup,null);
        void Click(int index)
        {
            var group = entries[folder];
            var list = (System.Collections.IList)group.GetType().GetProperty("Options").GetValue(group);
            var action = (Action)list[index].GetType().GetProperty("OnClick").GetValue(list[index]);
            action();
        }
        Check(Status()=="absent" && !Offer() && !File.Exists(file) && !File.Exists(native),"no implicit consent without UI");
        Click(1);
        Check(Status()=="confirm" && !File.Exists(native),"options fallback requires separate confirmation");
        Click(2);
        Check(Status()=="absent" && !File.Exists(file),"cancel fallback");
        show.SetValue(null,Delegate.CreateDelegate(show.FieldType,present));
        Check(Offer() && title=="cp_install_title" && !File.Exists(native),"first launch offers Doorstop");
        cancel();
        accept();
        Check(!File.Exists(file) && !File.Exists(native),"decline and stale callback write nothing");
        Click(1);
        accept();
        Check(title=="cp_restart_title" && Status()=="pending" && File.Exists(plugin) && File.Exists(native)
            && File.ReadAllLines(file)[1]==folder, "real SDK action installs and asks for restart");
        cancel();
        Check(domain.GetData("Capisoft.CommunityPatch.Status")==null,"no immediate activation");
        show.SetValue(null,null);
        var bridge = Assembly.LoadFrom(plugin);
        var entry = bridge.GetType("Doorstop.Entrypoint",true);
        entry.GetMethod("Start",Static).Invoke(null,null);
        var activate = entry.GetMethod("Activate",Static);
        var config = Path.Combine(game,"doorstop_config.ini");
        Click(1);
        Check(!File.Exists(file) && File.ReadAllText(config).Contains("\nenabled=false"),"setup disable");
        activate.Invoke(null,new object[]{"StartupScene",data,game});
        Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="inactive","no patch without opt-in");
        Click(1);
        Check(File.Exists(file) && File.ReadAllLines(file)[1]==folder,"setup enable from real SDK button");
        var empty = Path.Combine(data,"Removed");
        var old = Path.Combine(empty,"ModsLocal","CommunityPatchSetup");
        Directory.CreateDirectory(Path.Combine(empty,"CommunityPatch"));
        File.WriteAllText(Path.Combine(empty,"CommunityPatch","registration.txt"),old+"\n"+old);
        activate.Invoke(null,new object[]{"StartupScene",empty,game});
        Check(File.ReadAllText(config).Contains("\nenabled=false") &&
            (string)domain.GetData("Capisoft.CommunityPatch.Status")=="inactive","no remaining mod disables Doorstop");
        initialize.Invoke(setup,new object[]{context,data,gameData});
        Check(Status()=="inactive","SDK recognizes disabled Doorstop");
        Click(1);
        Check(File.ReadAllText(config).Contains("\nenabled=true") && Status()=="pending","explicit restart reactivation");
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(setup,null);
        Check(!entries.Contains(folder),"setup options removed");
        string path = Path.Combine(folder,"Signed","CommunityPatch.dll");
        byte[] bytes = File.ReadAllBytes(path);
        try
        {
            bytes[100] ^= 16;
            File.WriteAllBytes(path,bytes);
            activate.Invoke(null,new object[]{"StartupScene",data,game});
            Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="rejected"
                && File.ReadAllText(config).Contains("\nenabled=false")
                && !domain.GetAssemblies().Any(a=>a.GetName().Name=="CommunityPatch" ||
                    a.GetName().Name=="CommunityPatch.Harmony"),"reject corruption before loading both DLLs");
        }
        finally { bytes[100] ^= 16; File.WriteAllBytes(path,bytes); }
        initialize.Invoke(setup,new object[]{context,data,gameData});
        Click(1);
        Check(Status()=="pending" && File.ReadAllText(config).Contains("\nenabled=true"),
            "recovered local package reactivates by choice");
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(setup,null);
        var item = (ulong)asm.GetType("CommunityPatch.ReleaseKey",true).GetField("WorkshopId",Static).GetValue(null);
        var id = item == 0 ? "999" : item.ToString();
        var workshop = Path.Combine(data,"steamapps","workshop","content","1331550",id);
        foreach (var original in Directory.GetFiles(folder,"*",SearchOption.AllDirectories))
        {
            var copy = Path.Combine(workshop,original.Substring(folder.Length+1));
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(original,copy);
        }
        File.WriteAllText(Path.Combine(data,"steam_mod_manifest.txt"),id+"\n");
        var published = Activator.CreateInstance(api,new object[]{workshop,id,null});
        var companion = Activator.CreateInstance(setup.GetType());
        initialize.Invoke(companion,new object[]{published,data,gameData});
        initialize.Invoke(setup,new object[]{context,data,gameData});
        Check(entries.Contains(id) && !entries.Contains(folder),"only Workshop shows SDK options with two copies");
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(companion,null);
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(setup,null);
        File.WriteAllText(Path.Combine(data,"steam_mod_manifest.txt"),"");
        initialize.Invoke(setup,new object[]{context,data,gameData});
        Check(entries.Contains(folder) && !entries.Contains(id),"SDK options return to local when Workshop disabled");
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(setup,null);
        File.WriteAllText(Path.Combine(data,"steam_mod_manifest.txt"),id+"\n");
        return activate;
    }

    static void CheckMenu(Type guard, MethodInfo[] actions, MethodInfo[] jobs)
    {
        var root = new GameObject("Test menu", typeof(RectTransform),typeof(Canvas));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        var camera = new GameObject("UI Camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.26f,.37f,.43f);
        canvas.worldCamera = camera;
        canvas.planeDistance = 1;
        var target = new RenderTexture(1280,720,24);
        camera.targetTexture = target;
        canvas.scaleFactor = 1;
        var view = new GameObject("StartView",typeof(RectTransform)).GetComponent<RectTransform>();
        view.SetParent(root.transform,false);
        view.sizeDelta = new Vector2(target.width,target.height);
        var menu = root.AddComponent(actions.Last().DeclaringType);
        Button MakeButton(string label,string field) {
            var go = new GameObject(label,typeof(RectTransform),typeof(Button));
            go.transform.SetParent(root.transform,false);
            var button = go.GetComponent<Button>();
            if (field != null) menu.GetType().GetField(field,Instance).SetValue(menu,button);
            return button;
        }
        var next = MakeButton("ContinueButton","continueButton");
        var load = MakeButton("LoadGameButton","loadGameButton");
        var fresh = MakeButton("StartNewGameButton",null);
        var options = MakeButton("ModsButton",null);
        next.interactable = false;
        var version = new GameObject("Version",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        version.transform.SetParent(root.transform,false);
        version.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        Check(version.font!=null,"TMP fixture font");
        menu.GetType().GetField("versioning",Instance).SetValue(menu,version);
        // Model the menu's nested target graphics using an Editor-only sliced sprite.
        var skin = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        Check(skin && skin.border.sqrMagnitude>0,"sliced test skin");
        void Skin(Button button,Color color) {
            ((RectTransform)button.transform).anchoredPosition = new Vector2(-2000,0);
            var container = new GameObject("Container",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            container.transform.SetParent(button.transform,false);
            container.sprite = skin;
            container.type = Image.Type.Sliced;
            container.color = color;
            container.pixelsPerUnitMultiplier = 1.5f;
            button.targetGraphic = container;
        }
        Skin(next,new Color(.48f,.73f,.29f));
        Skin(load,new Color(.35f,.44f,.51f));
        var saveLabel = new GameObject("Text (TMP)",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        saveLabel.transform.SetParent(next.image.transform,false);
        saveLabel.font = version.font;
        saveLabel.text = "Continuer (Capitaine)";
        int resumes = 0;
        next.onClick.AddListener(() => resumes++);
        var loader = new GameObject("Fixture loader").AddComponent(jobs[0].DeclaringType);
        var session = loader.GetType().GetField("PlaySessionId",Static);
        session.SetValue(null,77);
        guard.GetField("loader",Static).SetValue(null,loader);
        var presenter = root.AddComponent(guard.Assembly.GetType("CommunityPatch.MenuStatus"));
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"fr");
        var refresh = presenter.GetType().GetMethod("Refresh",Instance);
        presenter.GetType().GetMethod("Start",Instance).Invoke(presenter,null);
        var panel = (RectTransform)presenter.GetType().GetField("window",Instance).GetValue(presenter);
        var message = panel.Find("Content/Activation/Phase").GetComponent<TextMeshProUGUI>();
        Check(!next.IsInteractable() && !load.IsInteractable() && !fresh.IsInteractable() && options.IsInteractable(),
            "only launch buttons disabled");
        Check(message.gameObject.activeInHierarchy,"waiting message");
        void Capture(string name)
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var saved = RenderTexture.active;
            RenderTexture.active=target;
            var strip=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            strip.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            strip.Apply();
            File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,name+".png"),strip.EncodeToPNG());
            RenderTexture.active=saved;
            UnityEngine.Object.DestroyImmediate(strip);
        }
        Capture("waiting");
        var records = new[]{"Alfa Romeo Giulia Quadrifoglio (2016)","Nissan Skyline GT-R R34 (2002)",
            "Nissan GT-R R35 Nismo","BMW X6 M (2010)","Mitsubishi Lancer Evolution X (2015)",
            "Fishing Mod","Vord Pocus 2006 ZX4","Porsche Cayenne Turbo GT 2024","BMW X6 M Competition (G06)",
            "Caterham Superlight R500","Opel Combo E (2018)","Lamborghini Urus","Helicopter","Camera Tools",
            "DeLorean","SpawnACar","Community Patch","UFO","Apache","Charging Stations"};
        var phase = new TaskCompletionSource<bool>();
        var pending = new TaskCompletionSource<bool>();
        guard.GetMethod("Begin",Static).Invoke(null,null);
        guard.GetMethod("Discover",Static).Invoke(null,new object[]{phase.Task});
        var subscribed = guard.GetMethod("Subscriptions",Static);
        var taskType = subscribed.GetParameters()[0].ParameterType;
        var listType = taskType.GetGenericArguments()[0];
        var itemType = listType.GetGenericArguments()[0];
        var list = (System.Collections.IList)Activator.CreateInstance(listType);
        var enabled = (System.Collections.Generic.HashSet<ulong>)jobs[1].DeclaringType.Assembly
            .GetType("BigAmbitions.ModsInternal.ModManifest").GetField("ModIds",Static).GetValue(null);
        for (int i=0;i<records.Length;i++)
        {
            if (i != 7) enabled.Add((ulong)i+1);
            var item = Activator.CreateInstance(itemType);
            var key = itemType.GetField("_id",Instance);
            var id = Activator.CreateInstance(key.FieldType);
            key.FieldType.GetField("Value",Instance).SetValue(id,(ulong)i+1);
            key.SetValue(item,id);
            itemType.GetProperty("Title",Instance).SetValue(item,records[i]);
            list.Add(item);
            if (i<=8) guard.GetMethod("Check",Static).Invoke(null,new object[]{(ulong)i+1,i==8?pending.Task:Task.CompletedTask});
        }
        var task = typeof(Task).GetMethod("FromResult",Static).MakeGenericMethod(listType).Invoke(null,new object[]{list});
        subscribed.Invoke(null,new object[]{task});
        refresh.Invoke(presenter,null);
        var proportion = (RectTransform)panel.Find("Content/Workshop/Progress/Completed");
        string Text(string label) => panel.Find("Content/"+label).GetComponent<TMP_Text>().text;
        Check(Text("Workshop/Percent")=="40 %" && Text("Workshop/Count")=="8 / 20" && Mathf.Approximately(proportion.anchorMax.x,.4f),
            "Steam count, percentage and bar agree");
        Check(Text("Mods/Row4/Disabled")=="Désactivé" && Text("Mods/Row5/Disabled")=="" &&
            Text("Activation/Count")=="","inactive subscription flagged separately before activation");
        Check(Text("Mods/Row5/Name")==records[8] && Text("Mods/Row5/State")=="Vérification…","current Workshop item follows progress");
        var icon = (RectTransform)panel.Find("Content/Mods/Row5/Icon");
        var center = icon.TransformPoint(icon.rect.center);
        icon.localRotation=Quaternion.Euler(0,0,133);
        Check(Vector3.Distance(center,icon.TransformPoint(icon.rect.center))<.001f,"spinner stays centered during rotation");
        icon.localRotation=Quaternion.identity;
        var proceed = panel.Find("Content/ContinueAnyway").GetComponent<Button>();
        var resume = panel.Find("Content/Continue").GetComponent<Button>();
        resume.onClick.Invoke();
        Check(!resume.gameObject.activeSelf && resumes==0,"no shortcut during Workshop discovery");
        Check(!proceed.gameObject.activeSelf && !load.IsInteractable(),"no override while loading");
        Capture("workshop");
        presenter.GetType().GetMethod("Scroll",Instance).Invoke(presenter,new object[]{500});
        Check(Text("Mods/Row9/Name")==records.Last(),"scrolling reaches last mod");
        pending.SetResult(true);
        for (int i=9;i<records.Length;i++)
            guard.GetMethod("Check",Static).Invoke(null,new object[]{(ulong)i+1,Task.CompletedTask});
        phase.SetResult(true);
        var registry = jobs[1].DeclaringType;
        var known = (System.Collections.IDictionary)registry.GetProperty("Entries",Static).GetValue(null);
        var loaded = (System.Collections.IDictionary)jobs.Last().DeclaringType.GetField("ActiveEntriesByScope",Static).GetValue(null);
        var scope = Enum.Parse(known.GetType().GetGenericArguments()[0],"Initialization");
        System.Collections.IList MakeList(System.Collections.IDictionary targetDict)
        {
            var values = (System.Collections.IList)Activator.CreateInstance(targetDict.GetType().GetGenericArguments()[1]);
            targetDict[scope]=values;
            return values;
        }
        var planned = MakeList(known);
        var actual = MakeList(loaded);
        var setupType = AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="CommunityPatchSetup").GetType("CommunityPatch.SetupMod");
        var loadTask = new TaskCompletionSource<bool>();
        for (int i=0;i<records.Length;i++)
        {
            var entry = Activator.CreateInstance(planned.GetType().GetGenericArguments()[0]);
            entry.GetType().GetProperty("ModId").SetValue(entry,i.ToString());
            entry.GetType().GetProperty("ModDisplayName").SetValue(entry,records[i]);
            entry.GetType().GetProperty("EntryType").SetValue(entry,setupType);
            planned.Add(entry);
            if (i<12)
            {
                var active = Activator.CreateInstance(actual.GetType().GetGenericArguments()[0]);
                active.GetType().GetProperty("ModId").SetValue(active,i.ToString());
                active.GetType().GetProperty("Instance").SetValue(active,Activator.CreateInstance(setupType));
                actual.Add(active);
            }
            if (i==12) guard.GetMethod("Load",Static).Invoke(null,new object[]{scope,entry,loadTask.Task});
        }
        refresh.Invoke(presenter,null);
        Check(Text("Activation/Percent")=="60 %" && Text("Activation/Count")=="12 / 20" && Text("Mods/Row5/State")=="Chargement…",
            "activation count switches to discovered startup mods");
        Check(Text("Workshop/Count")=="20 / 20" && Text("Workshop/Percent")=="100 %" &&
            Mathf.Approximately(proportion.anchorMax.x,1f),"first meter stays complete during activation");
        Capture("activation");
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"en");
        refresh.Invoke(presenter,null);
        Check(Text("Activation/Percent")=="60%" && Text("Mods/Row5/State")=="Loading…","English progress labels");
        Capture("activation-en");
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"fr");
        loadTask.SetResult(true);
        for (int i=actual.Count;i<planned.Count;i++)
        {
            var active = Activator.CreateInstance(actual.GetType().GetGenericArguments()[0]);
            active.GetType().GetProperty("ModId").SetValue(active,i.ToString());
            active.GetType().GetProperty("Instance").SetValue(active,Activator.CreateInstance(setupType));
            actual.Add(active);
        }
        loader.GetType().GetField("_initializedPlaySessionId",Instance).SetValue(loader,77);
        refresh.Invoke(presenter,null);
        refresh.Invoke(presenter,null);
        Check(!next.IsInteractable() && load.IsInteractable() && fresh.IsInteractable() && message.gameObject.activeInHierarchy
            && Text("ContinueAnyway/Action")=="Fermer" && Text("Activation/Percent")=="100 %",
            "report stays visible and preserves native Continue restrictions");
        var switcher = panel.Find("Content/SwitchList").GetComponent<Button>();
        Check(!resume.gameObject.activeSelf,"no shortcut without an available save");
        next.interactable = true;
        refresh.Invoke(presenter,null);
        Check(resume.gameObject.activeInHierarchy && Text("Continue/Action")=="Continuer (Capitaine)",
            "shortcut adopts the native localized character caption");
        Check(new[]{proceed,resume,switcher}.All(b=>b.image.sprite==skin && b.image.type==Image.Type.Sliced &&
            Mathf.Approximately(b.image.pixelsPerUnitMultiplier/b.transform.lossyScale.x,
                next.image.pixelsPerUnitMultiplier/next.image.transform.lossyScale.x)) &&
            resume.image.color==next.image.color && switcher.image.color==load.image.color,
            "all buttons inherit the correct native surfaces and corner scale");
        void CheckRow(string size)
        {
            Canvas.ForceUpdateCanvases();
            float Edge(Button b,bool right) {
                var rect = (RectTransform)b.transform;
                return rect.TransformPoint(new Vector3(right ? rect.rect.xMax : rect.rect.xMin,0,0)).x;
            }
            Check(Edge(switcher,true)<Edge(resume,false) && Edge(resume,true)<Edge(proceed,false) &&
                Edge(switcher,false)>view.TransformPoint(view.rect.min).x &&
                Edge(proceed,true)<view.TransformPoint(view.rect.max).x &&
                new[]{switcher,resume,proceed}.All(b=>!b.GetComponentInChildren<TMP_Text>().isTextTruncated),
                "all three buttons fit "+size);
        }
        Capture("complete");
        CheckRow("French");
        saveLabel.text = "Continue (Capitaine)";
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"en");
        refresh.Invoke(presenter,null);
        Check(Text("Continue/Action")==saveLabel.text && Text("ContinueAnyway/Action")=="Close","native caption follows language changes");
        Capture("complete-en");
        var advisor = presenter.GetType().GetField("dependencies",Instance).GetValue(presenter);
        var offers = (System.Collections.IList)advisor.GetType().GetField("Rows",Instance).GetValue(advisor);
        var offerType = offers.GetType().GetGenericArguments()[0];
        var actionType = guard.Assembly.GetType("CommunityPatch.DependencyAction");
        void Offer(ulong id,string name,string parent,string action)
        {
            offers.Add(offerType.GetConstructors(Instance).Single().Invoke(new object[]{
                id,name,parent,Enum.Parse(actionType,action)}));
        }
        void DrawReport() => presenter.GetType().GetMethod("Render",Instance).Invoke(presenter,new object[]{false});
        Offer(90,"LIB BA Electric Car","MG MG4 XPower, Tesla Model 3, Rimac Nevera R","Subscribe");
        Offer(91,"LIB BA Unified UI","LIB BA Electric Car, Wear a Helmet","Enable");
        DrawReport();
        var resolve = panel.Find("Content/Mods/Row0/Resolve").GetComponent<Button>();
        var link = panel.Find("Content/Mods/Row0/WorkshopLink").GetComponent<Button>();
        bool LinkFits()
        {
            var a = (RectTransform)link.transform;
            var b = (RectTransform)resolve.transform;
            var name = (RectTransform)panel.Find("Content/Mods/Row0/Name");
            return link.gameObject.activeInHierarchy && a.TransformPoint(a.rect.max).x < b.TransformPoint(b.rect.min).x &&
                name.TransformPoint(name.rect.max).x < a.TransformPoint(a.rect.min).x &&
                !link.GetComponentInChildren<TMP_Text>().isTextTruncated;
        }
        var enableAll = panel.Find("Content/EnableAll").GetComponent<Button>();
        var reload = panel.Find("Content/ReloadMods").GetComponent<Button>();
        Check(!reload.gameObject.activeSelf,"no reload before individual activation");
        Check(enableAll.gameObject.activeInHierarchy && Text("EnableAll/Action")=="Enable all dependencies (1)" &&
            enableAll.image.sprite==skin && enableAll.image.type==Image.Type.Sliced,
            "ready report counts only installed, disabled dependencies using the native button");
        Check(Text("Mods/Row0/Resolve/Action")=="Subscribe & enable" && Text("Mods/Row1/Resolve/Action")=="Enable" &&
            Text("Mods/Row1/RequiredBy").Contains("Wear a Helmet") && resolve.image.sprite==skin &&
            resolve.image.type==Image.Type.Sliced,"item-specific Workshop actions and parent mods use native buttons");
        Check(Text("Activation/Count")=="20 / 20" && Text("Workshop/Count")=="20 / 20" &&
            Text("Mods/Row2/Name")==records[0],"dependency rows do not inflate either progress bar");
        Capture("dependencies-en");
        Check(LinkFits() && Text("Mods/Row0/WorkshopLink/Action")=="View on Steam" &&
            !panel.Find("Content/Mods/Row1/WorkshopLink").gameObject.activeSelf && link.image.sprite==skin,
            "a missing subscription alone offers the native Steam link beside Subscribe");
        switcher.onClick.Invoke();
        Check(!link.gameObject.activeSelf && !resolve.gameObject.activeSelf && !enableAll.gameObject.activeSelf && Text("Mods/Row0/Name")==records[0] &&
            !panel.Find("Content/Mods/Row0/RequiredBy").gameObject.activeSelf,"honest subscription review with no recycled actions");
        switcher.onClick.Invoke();
        Check(resolve.gameObject.activeInHierarchy,"returning to report restores dependency actions");
        var narrow = new RenderTexture(380,720,24);
        var wide = target;
        camera.targetTexture = target = narrow;
        view.sizeDelta = new Vector2(narrow.width,narrow.height);
        Canvas.ForceUpdateCanvases();
        refresh.Invoke(presenter,null);
        Capture("dependencies-narrow");
        Check(LinkFits() && Text("Mods/Row0/WorkshopLink/Action")=="Steam","compact link fits beside Subscribe");
        Check(!enableAll.GetComponentInChildren<TMP_Text>().isTextTruncated &&
            enableAll.transform.position.y>resume.transform.position.y,"bulk button fits above narrow ready controls");
        Check(!resolve.GetComponentInChildren<TMP_Text>().isTextTruncated,"dependency action fits narrow layout");
        Offer(92,"LIB BA Player Location","Speedometer","PendingReload");
        DrawReport();
        Capture("reload-narrow-en");
        bool Fits(Button button) => button.gameObject.activeInHierarchy &&
            !button.GetComponentInChildren<TMP_Text>().isTextTruncated;
        bool Before(Button a,Button b)
        {
            var x = (RectTransform)a.transform;
            var y = (RectTransform)b.transform;
            return x.TransformPoint(x.rect.max).x < y.TransformPoint(y.rect.min).x;
        }
        Check(Fits(reload) && Fits(enableAll) && Text("ReloadMods/Action")=="Reload mods" &&
            Text("Mods/Row2/State")=="Enabled" && reload.image.sprite==skin && Before(enableAll,reload) &&
            reload.transform.position.y>resume.transform.position.y,"reload and bulk fit above ready controls");
        switcher.onClick.Invoke();
        Check(!reload.gameObject.activeSelf,"subscription view hides manual reload");
        switcher.onClick.Invoke();
        Check(reload.gameObject.activeInHierarchy,"manual reload restored on return to the report");
        var hover = panel.Find("Content/Mods/Row0").GetComponent<UnityEngine.EventSystems.IPointerEnterHandler>();
        hover.OnPointerEnter(null);
        Capture("dependencies-hover");
        var hint = panel.Find("Content/DependencyDetails/Details").GetComponent<TMP_Text>();
        Check(hint.gameObject.activeInHierarchy && hint.text.Contains("Rimac Nevera R") &&
            hint.text.Contains("#90") && !hint.isTextTruncated && !hint.raycastTarget,
            "narrow view reveals full dependency, Steam ID and parent names on hover");
        ((UnityEngine.EventSystems.IPointerExitHandler)hover).OnPointerExit(null);
        Check(!hint.gameObject.activeInHierarchy,"hover details close on exit");
        offers.Clear();
        DrawReport();
        Capture("narrow");
        CheckRow("narrow English");
        camera.targetTexture = target = wide;
        view.sizeDelta = new Vector2(wide.width,wide.height);
        narrow.Release();
        Canvas.ForceUpdateCanvases();
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"fr");
        saveLabel.text = "Continuer (Camille)";
        resume.onClick.Invoke();
        Check(resumes==0 && panel.gameObject.activeSelf && Text("Continue/Action")==saveLabel.text,
            "a stale click refreshes the changed character instead of loading");
        next.interactable = false;
        resume.onClick.Invoke();
        Check(resumes==0 && !resume.gameObject.activeSelf && panel.gameObject.activeSelf,
            "native button disabled before click cancels the shortcut");
        next.interactable = true;
        refresh.Invoke(presenter,null);
        switcher.onClick.Invoke();
        Check(Text("Mods/Row7/Disabled")=="Désactivé" && Text("Mods/Row7/State")=="Vérifié","review subscriptions after completion");
        Capture("subscriptions");
        switcher.onClick.Invoke();
        Check(Text("Mods/Row7/State")=="Chargé" && Text("Mods/Row7/Disabled")=="","review activated mods after completion");
        resume.onClick.Invoke();
        resume.onClick.Invoke();
        Check(resumes==1 && !panel.gameObject.activeSelf,"one native Continue invocation closes the report");
        refresh.Invoke(presenter,null);
        Check(!panel.gameObject.activeSelf && load.IsInteractable(),"dismissed report stays closed");
        planned.Clear();
        actual.Clear();
        var allow = guard.GetMethod("Allow",Static);
        Check((bool)allow.Invoke(null,null),"ready permits actions");
        // Verify the next play session without opening a character or a save.
        session.SetValue(null,78);
        refresh.Invoke(presenter,null);
        Check(!(bool)allow.Invoke(null,null) && !load.IsInteractable(),"new session relocks");
        loader.GetType().GetField("_initializedPlaySessionId",Instance).SetValue(loader,78);
        Check((bool)allow.Invoke(null,null),"second session releases");
        refresh.Invoke(presenter,null);
        Check(resume.gameObject.activeInHierarchy,"shortcut available in second session");
        var slow = new TaskCompletionSource<bool>();
        guard.GetMethod("Observe",Static).Invoke(null,new object[]{slow.Task});
        resume.onClick.Invoke();
        Check(resumes==1 && !resume.gameObject.activeSelf,"new work blocks a click between refreshes");
        Check(!(bool)allow.Invoke(null,null),"click rechecked before next draw");
        slow.SetResult(true);
        Check((bool)allow.Invoke(null,null),"actions available after reload");
        refresh.Invoke(presenter,null);
        proceed.onClick.Invoke();
        refresh.Invoke(presenter,null);
        Check(!panel.gameObject.activeSelf && resumes==1,"close button dismisses without loading");
        var failures = (System.Collections.IDictionary)jobs.Last().DeclaringType.GetProperty("FailedModMessages").GetValue(null);
        failures["Broken Mod"]="simulated";
        refresh.Invoke(presenter,null);
        Check(!fresh.IsInteractable() && message.text.Contains("Broken Mod"),"failed mod is named");
        resume.onClick.Invoke();
        Check(!resume.gameObject.activeSelf && resumes==1,"errors never offer a save shortcut");
        next.interactable = false;
        Capture("failed");
        Check(!enableAll.gameObject.activeSelf,"no bulk action for unrelated failures");
        Offer(90,"LIB BA Electric Car","[EV-Car] MG MG4 XPower, [EV-Car] Tesla Model 3","Subscribe");
        Offer(91,"LIB BA Unified UI","LIB BA Electric Car","Enable");
        refresh.Invoke(presenter,null);
        Capture("dependencies-fr");
        Check(LinkFits() && Text("Mods/Row0/WorkshopLink/Action")=="Voir sur Steam","localized French Workshop link fits");
        Check(Text("Mods/Row0/Resolve/Action")=="S’abonner et activer" && Text("Mods/Row1/Resolve/Action")=="Activer" &&
            Text("Mods/Row1/RequiredBy")=="Requis par LIB BA Electric Car" && Text("Mods/Row2/Name")=="Broken Mod" &&
            !load.IsInteractable(),"French fixes shown before failed mods without bypassing the guard");
        Offer(92,"LIB BA Player Location","Speedometer","Enable");
        refresh.Invoke(presenter,null);
        Capture("enable-all-fr");
        bool ButtonsFit()
        {
            var a = (RectTransform)enableAll.transform;
            var b = (RectTransform)proceed.transform;
            return a.TransformPoint(a.rect.max).x < b.TransformPoint(b.rect.min).x &&
                Mathf.Approximately(a.position.y,b.position.y) &&
                !enableAll.GetComponentInChildren<TMP_Text>().isTextTruncated &&
                !proceed.GetComponentInChildren<TMP_Text>().isTextTruncated;
        }
        Check(enableAll.gameObject.activeInHierarchy && Text("EnableAll/Action")=="Activer les dépendances (2)" &&
            ButtonsFit(),"bulk button for two dependencies fits left of Continue anyway");
        var fullSize = view.sizeDelta;
        view.sizeDelta = new Vector2(380,720);
        Canvas.ForceUpdateCanvases();
        refresh.Invoke(presenter,null);
        Canvas.ForceUpdateCanvases();
        Check(ButtonsFit(),"two failure actions fit a narrow report");
        offers.Clear();
        Offer(90,"LIB BA Electric Car","Tesla Model 3","PendingReload");
        Offer(91,"LIB BA Unified UI","Speedometer","Enable");
        refresh.Invoke(presenter,null);
        Canvas.ForceUpdateCanvases();
        Check(Fits(reload) && Fits(enableAll) && Fits(proceed) && Before(reload,proceed) &&
            enableAll.transform.position.y>reload.transform.position.y,
            "narrow failure stacks bulk above manual reload and continue");
        view.sizeDelta = fullSize;
        Canvas.ForceUpdateCanvases();
        refresh.Invoke(presenter,null);
        Capture("reload-mixed-fr");
        Check(Fits(reload) && Fits(enableAll) && Fits(proceed) && Before(enableAll,reload) && Before(reload,proceed) &&
            Text("Mods/Row0/State")=="Activée" && Text("ReloadMods/Action")=="Recharger les mods" &&
            reload.image.color==next.targetGraphic.color && enableAll.image.color==load.targetGraphic.color,
            "mixed selection has three distinct localized actions");
        offers.RemoveAt(1);
        refresh.Invoke(presenter,null);
        Capture("reload-fr");
        Check(Fits(reload) && !enableAll.gameObject.activeSelf && Before(reload,proceed) && !load.IsInteractable(),
            "one pending activation substitutes reload without unlocking the save");
        offers.Clear();
        Offer(90,"LIB BA Electric Car","Tesla Model 3","Downloading");
        Offer(91,"LIB BA Unified UI","LIB BA Electric Car","Restart");
        refresh.Invoke(presenter,null);
        Check(!resolve.gameObject.activeSelf && !enableAll.gameObject.activeSelf && !reload.gameObject.activeSelf &&
            Text("Mods/Row0/State")=="Téléchargement…" &&
            Text("Mods/Row1/State")=="Relancer le jeu","no action while downloading or after enabling");
        offerType.GetField("Percent",Instance).SetValue(offers[0],42);
        refresh.Invoke(presenter,null);
        Capture("download-fr");
        Check(!link.gameObject.activeSelf && Text("Mods/Row0/State")=="Téléchargement… 42 %" &&
            !panel.Find("Content/Mods/Row0/State").GetComponent<TMP_Text>().isTextTruncated,
            "an active download replaces the link with the localized Steam percentage");
        offers.Clear();
        refresh.Invoke(presenter,null);
        Check(proceed.gameObject.activeInHierarchy && Text("ContinueAnyway/Action")=="Continuer malgré tout","localized choice after failure");
        failures["Another Mod"]="later error";
        proceed.onClick.Invoke();
        Check(!(bool)allow.Invoke(null,null) && !load.IsInteractable(),"stale decision cannot skip an unseen error");
        proceed.onClick.Invoke();
        Check((bool)allow.Invoke(null,null) && load.IsInteractable() && fresh.IsInteractable() &&
            !next.IsInteractable() && !panel.gameObject.activeSelf,"explicit override preserves native availability");
        failures["Third Mod"]="new error";
        refresh.Invoke(presenter,null);
        Check(!(bool)allow.Invoke(null,null) && proceed.gameObject.activeInHierarchy,"new error relocks after override");
        failures.Clear();
        refresh.Invoke(presenter,null);
        Check(fresh.IsInteractable(),"recovered after mod removal");
        camera.targetTexture=null;
        target.Release();
    }

    public static void Run()
    {
        string managed = Arg("-cpManaged");
        string data = Directory.GetParent(Application.dataPath).FullName;
        string folder = Path.Combine(data,"ModsLocal","CommunityPatchSetup");
        ResolveEventHandler find = (sender,a) => {
            var name = new AssemblyName(a.Name).Name;
            if (name.StartsWith("Unity") || name.StartsWith("System") || name=="mscorlib") return null;
            string file = Path.Combine(managed,name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        var domain = AppDomain.CurrentDomain;
        domain.AssemblyResolve += find;
        try
        {
            var activate = CheckSetup(folder,data);
            activate.Invoke(null,new object[]{"StartupScene",data,Path.Combine(data,"steamapps","common","TestGame")});
            Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="active","signed package in Unity");
            var patch = domain.GetAssemblies().Single(a=>a.GetName().Name=="CommunityPatch");
            var guard = patch.GetType("CommunityPatch.GameGuard",true);
            var harmony = domain.GetAssemblies().Single(a=>a.GetName().Name=="CommunityPatch.Harmony")
                .GetType("HarmonyLib.Harmony",true);
            guard.GetMethod("Install",Static).Invoke(null,new object[]{"StartupScene"});
            var actions = (MethodInfo[])guard.GetMethod("Actions",Static).Invoke(null,null);
            var jobs = (MethodInfo[])guard.GetMethod("Jobs",Static).Invoke(null,null);
            var monitors = (MethodInfo[])guard.GetMethod("ProgressTargets",Static).Invoke(null,null);
            foreach (var target in actions.Concat(jobs).Concat(monitors))
            {
                var info = harmony.GetMethod("GetPatchInfo",Static).Invoke(null,new object[]{target});
                var owners = (System.Collections.IEnumerable)info.GetType().GetProperty("Owners").GetValue(info);
                Check(owners.Cast<string>().Count(s=>s=="capisoft.bigambitions.communitypatch.start")==1,
                    "hook " + target.Name);
            }
            var control = guard.GetMethod("Allow",Static);
            Check(!(bool)control.Invoke(null,null),"blocked without loader");
            foreach (var action in actions)
            {
                // Inert instances with no data. Vanilla code would throw immediately if entered.
                var obj = FormatterServices.GetUninitializedObject(action.DeclaringType);
                action.Invoke(obj,new object[action.GetParameters().Length]);
                Check(true,"blocked call " + action.Name);
            }
            CheckMenu(guard,actions,jobs);
            Debug.Log("CP-PROBE PASS");
        }
        catch (Exception ex) { Debug.LogException(ex.GetBaseException()); throw; }
        finally { domain.AssemblyResolve -= find; }
    }
}

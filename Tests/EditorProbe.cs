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

    static void CheckSetup(string folder, string data, MethodInfo activate)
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
        setup.GetType().GetField("profile",Instance).SetValue(setup,data);
        void Click(int index)
        {
            var group = entries[folder];
            var list = (System.Collections.IList)group.GetType().GetProperty("Options").GetValue(group);
            var action = (Action)list[index].GetType().GetProperty("OnClick").GetValue(list[index]);
            action();
        }
        string file = Path.Combine(data,"CommunityPatch","registration.txt");
        Click(2);
        Check(!File.Exists(file),"setup disable");
        activate.Invoke(null,new object[]{"StartupScene",data});
        Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="inactive","no patch without opt-in");
        Click(1);
        Check(File.Exists(file) && File.ReadAllLines(file)[1]==folder,"setup enable from real SDK button");
        setup.GetType().GetMethod("OnUnloadAsync").Invoke(setup,null);
        Check(!entries.Contains(folder),"setup options removed");
        string path = Path.Combine(folder,"Signed","CommunityPatch.dll");
        byte[] bytes = File.ReadAllBytes(path);
        try
        {
            bytes[100] ^= 16;
            File.WriteAllBytes(path,bytes);
            activate.Invoke(null,new object[]{"StartupScene",data});
            Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="rejected"
                && !domain.GetAssemblies().Any(a=>a.GetName().Name=="CommunityPatch" ||
                    a.GetName().Name=="CommunityPatch.Harmony"),"reject corruption before loading both DLLs");
        }
        finally { bytes[100] ^= 16; File.WriteAllBytes(path,bytes); }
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
        var loader = new GameObject("Fixture loader").AddComponent(jobs[0].DeclaringType);
        var session = loader.GetType().GetField("PlaySessionId",Static);
        session.SetValue(null,77);
        guard.GetField("loader",Static).SetValue(null,loader);
        var presenter = root.AddComponent(guard.Assembly.GetType("CommunityPatch.MenuStatus"));
        Assembly.Load("HGPlugins").GetType("Localizor.LocalizorManager").GetField("LoadedLocaleValue",Static).SetValue(null,"fr");
        var refresh = presenter.GetType().GetMethod("Refresh",Instance);
        presenter.GetType().GetMethod("Start",Instance).Invoke(presenter,null);
        var message = (TextMeshProUGUI)presenter.GetType().GetField("status",Instance).GetValue(presenter);
        Check(!next.IsInteractable() && !load.IsInteractable() && !fresh.IsInteractable() && options.IsInteractable(),
            "only launch buttons disabled");
        Check(message.gameObject.activeInHierarchy,"waiting message");
        void Capture(string name)
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var saved = RenderTexture.active;
            RenderTexture.active=target;
            var strip=new Texture2D(1280,100,TextureFormat.RGB24,false);
            strip.ReadPixels(new Rect(0,620,1280,100),0,0);
            strip.Apply();
            File.WriteAllBytes(Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,name+".png"),strip.EncodeToPNG());
            RenderTexture.active=saved;
            UnityEngine.Object.DestroyImmediate(strip);
        }
        Capture("waiting");
        loader.GetType().GetField("_initializedPlaySessionId",Instance).SetValue(loader,77);
        refresh.Invoke(presenter,null);
        Check(!next.IsInteractable() && load.IsInteractable() && fresh.IsInteractable() && !message.gameObject.activeInHierarchy,
            "ready preserves native Continue restrictions");
        var allow = guard.GetMethod("Allow",Static);
        Check((bool)allow.Invoke(null,null),"ready permits actions");
        // Verify the next play session without opening a character or a save.
        session.SetValue(null,78);
        refresh.Invoke(presenter,null);
        Check(!(bool)allow.Invoke(null,null) && !load.IsInteractable(),"new session relocks");
        loader.GetType().GetField("_initializedPlaySessionId",Instance).SetValue(loader,78);
        Check((bool)allow.Invoke(null,null),"second session releases");
        var slow = new TaskCompletionSource<bool>();
        guard.GetMethod("Observe",Static).Invoke(null,new object[]{slow.Task});
        Check(!(bool)allow.Invoke(null,null),"click rechecked before next draw");
        slow.SetResult(true);
        Check((bool)allow.Invoke(null,null),"actions available after reload");
        var failures = (System.Collections.IDictionary)jobs.Last().DeclaringType.GetProperty("FailedModMessages").GetValue(null);
        failures["Broken Mod"]="simulated";
        refresh.Invoke(presenter,null);
        Check(!fresh.IsInteractable() && message.text.Contains("Broken Mod"),"failed mod is named");
        Capture("failed");
        failures.Clear();
        refresh.Invoke(presenter,null);
        Check(fresh.IsInteractable(),"recovered after mod removal");
        camera.targetTexture=null;
        target.Release();
    }

    public static void Run()
    {
        string managed = Arg("-cpManaged");
        string output = Arg("-cpOutput");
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
            var bridge = Assembly.LoadFrom(Path.Combine(output,"Doorstop","CommunityPatch.Bridge.dll"));
            var entry = bridge.GetType("Doorstop.Entrypoint",true);
            entry.GetMethod("Start",Static).Invoke(null,null);
            var activate = entry.GetMethod("Activate",Static);
            CheckSetup(folder,data,activate);
            activate.Invoke(null,new object[]{"StartupScene",data});
            Check((string)domain.GetData("Capisoft.CommunityPatch.Status")=="active","signed package in Unity");
            var patch = domain.GetAssemblies().Single(a=>a.GetName().Name=="CommunityPatch");
            var guard = patch.GetType("CommunityPatch.GameGuard",true);
            var harmony = domain.GetAssemblies().Single(a=>a.GetName().Name=="CommunityPatch.Harmony")
                .GetType("HarmonyLib.Harmony",true);
            guard.GetMethod("Install",Static).Invoke(null,new object[]{"StartupScene"});
            var actions = (MethodInfo[])guard.GetMethod("Actions",Static).Invoke(null,null);
            var jobs = (MethodInfo[])guard.GetMethod("Jobs",Static).Invoke(null,null);
            foreach (var target in actions.Concat(jobs))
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

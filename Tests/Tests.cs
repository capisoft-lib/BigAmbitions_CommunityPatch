using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading.Tasks;
using BigAmbitions;
using BigAmbitions.ModsInternal;
using BAModAPI;
using CommunityPatch;
using Steamworks.Ugc;

internal static class Tests
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        checks++;
        Console.WriteLine("OK " + name);
    }

    sealed class Sample : IModBigAmbitions
    {
        public string[] RelativeAssetBundlePaths => Array.Empty<string>();
        public Task OnLoadAsync(ModContext c) => Task.CompletedTask;
        public Task OnUnloadAsync() => Task.CompletedTask;
    }

    static void TestReadiness()
    {
        // Only this standalone process's in-memory dictionaries. Never open a save.
        var active = (Dictionary<ModActivationScope, List<ActiveModEntry>>)typeof(ModLifecycleLoader)
            .GetField("ActiveEntriesByScope", Hidden).GetValue(null);
        var expected = (Dictionary<ModActivationScope,List<DiscoveredModEntry>>)ModDiscoveryRegistry.Entries;
        var init = ModActivationScope.Initialization;
        var menu = ModActivationScope.MainMenu;
        var loader = (HGModLoader)FormatterServices.GetUninitializedObject(typeof(HGModLoader));
        var finished = typeof(HGModLoader).GetField("_initializedPlaySessionId",BindingFlags.NonPublic|BindingFlags.Instance);
        var running = typeof(HGModLoader).GetField("_initializingPlaySessionId",BindingFlags.NonPublic|BindingFlags.Instance);
        var session = typeof(HGModLoader).GetField("PlaySessionId",Hidden);
        session.SetValue(null, 42);
        var gate = new Readiness();
        var discovery = new TaskCompletionSource<bool>();
        var checking = new TaskCompletionSource<bool>();
        gate.Progress.Begin();
        gate.Progress.Discover(discovery.Task);
        Check(gate.Snapshot(null).Rows.Count==0,"no estimated total before subscription query");
        gate.Progress.Subscriptions(Task.FromResult(new List<Item>{new Item(33UL),new Item(55UL),new Item(77UL)}));
        var enabled = (HashSet<ulong>)typeof(ModManifest).GetField("ModIds",Hidden).GetValue(null);
        enabled.Add(33UL);
        gate.Progress.Check(33,Task.CompletedTask);
        gate.Progress.Check(55,checking.Task);
        var list = gate.Snapshot(null);
        Check(!list.Rows[0].Disabled && list.Rows[1].Disabled,"Steam membership is independent of check progress");
        Check(list.Workshop && list.Percent==33 && list.Completed==1 && list.Rows.Count==3 &&
            list.Focus==1 && list.Rows[1].State==ModState.Working,"Steam checks count only completed operations");
        checking.SetResult(true);
        Check(gate.Snapshot(null).Percent==66 && list.Rows[2].State==ModState.Pending,"pending Steam item remains queued");
        enabled.Add(55UL);
        gate.Progress.Begin(reload:true);
        var initial = gate.Snapshot(null);
        Check(initial.Workshop && initial.Checked==0 && initial.Rows.Count==3 &&
            initial.Rows.All(row=>row.State==ModState.Pending) && !initial.Rows[1].Disabled,
            "click resets the Workshop bar and updates membership before any network callback");
        gate.Progress.Discover(discovery.Task);
        gate.Progress.Subscriptions(Task.FromResult(new List<Item>{new Item(33UL),new Item(55UL),new Item(77UL)}));
        gate.Progress.Check(33,Task.CompletedTask);
        gate.Progress.Check(55,Task.CompletedTask);
        Check(gate.Snapshot(null).Percent==66,"incremental scan reports actual progress instead of the previous result");
        discovery.SetResult(true);
        gate.Progress.EndReload();
        Check(gate.Inspect(null)==GateState.Waiting,"no loader");
        Check(gate.Inspect(loader)==GateState.Waiting,"before Steam");
        expected[ModActivationScope.City] = new List<DiscoveredModEntry> { new DiscoveredModEntry { ModId="city" } };
        running.SetValue(loader,42);
        finished.SetValue(loader,42);
        Check(gate.Inspect(loader)==GateState.Waiting,"still initializing");
        running.SetValue(loader,-1);
        Check(gate.Inspect(loader)==GateState.Ready,"no startup mods, City deferred");
        Check(gate.Snapshot(null).Rows.Count==0 && !list.Workshop,"activation skips City");
        Check(list.WorkshopRows.Count==3 && list.Checked==2,"retain Workshop counts without guessing remaining checks");
        session.SetValue(null,43);
        Check(gate.Inspect(loader)==GateState.Waiting,"previous session insufficient");
        running.SetValue(loader,43);
        expected[init] = new List<DiscoveredModEntry> {
            new DiscoveredModEntry {ModId="A", EntryType=typeof(Sample)},
            new DiscoveredModEntry {ModId="A", EntryType=typeof(SetupMod)}
        };
        active[init] = new List<ActiveModEntry>{new ActiveModEntry {ModId="A",Instance=new Sample()}};
        Check(gate.Inspect(loader)==GateState.Waiting,"one success not enough");
        Check(gate.Snapshot(null).Rows.Count==1 && list.Completed==0,"multiple classes count once, after last success");
        running.SetValue(loader,-1);
        finished.SetValue(loader,43);
        Check(gate.Inspect(loader)==GateState.Failed && gate.Problem=="A","missing entry despite same mod ID");
        active[init].Add(new ActiveModEntry{ModId="A",Instance=new SetupMod()});
        Check(gate.Inspect(loader)==GateState.Ready,"no MainMenu entries");
        expected[menu] = new List<DiscoveredModEntry> {new DiscoveredModEntry {ModId="B",EntryType=typeof(Sample)}};
        var a = new TaskCompletionSource<bool>();
        var b = new TaskCompletionSource<bool>();
        gate.Track(a.Task); gate.Track(b.Task);
        gate.Progress.Load(menu,expected[menu][0],b.Task);
        Check(gate.Snapshot(null).Percent==50 && list.Rows[1].State==ModState.Working,"in-flight activation by real ID");
        Check(gate.Inspect(loader)==GateState.Waiting,"discovery and scope changes pending");
        active[menu] = new List<ActiveModEntry> {new ActiveModEntry {ModId="B",Instance=new Sample()}};
        b.SetResult(true);
        Check(gate.Inspect(loader)==GateState.Waiting,"overlapping work");
        a.SetResult(true);
        Check(gate.Inspect(loader)==GateState.Ready,"all expected entries active");
        Check(gate.Snapshot(null).Percent==100 && list.Completed==2,"all required components active");
        var failures = (Dictionary<string,string>)ModLifecycleLoader.FailedModMessages;
        failures["X"] = "load failure";
        Check(gate.Snapshot("X").Percent==66 && list.Rows[list.Focus].State==ModState.Failed,"failed mod excluded from completed count");
        Check(gate.Inspect(loader)==GateState.Failed,"lifecycle failure");
        var firstFailure=gate.FailureKey;
        Check(gate.Accept(firstFailure) && gate.Inspect(loader)==GateState.Acknowledged,"opt in for visible errors only");
        failures["second"]="new fault";
        Check(gate.Inspect(loader)==GateState.Failed && !gate.Accept(firstFailure),"a new fault requires a fresh decision");
        var retry=new TaskCompletionSource<bool>();
        var warning=gate.FailureKey;
        gate.Track(retry.Task);
        Check(!gate.Accept(warning) && gate.Inspect(loader)==GateState.Waiting,"no bypass while a job is pending");
        retry.SetResult(true);
        Check(gate.Inspect(loader)==GateState.Failed && !gate.Accept(warning),"a new batch revokes earlier decisions");
        Check(gate.Accept(gate.FailureKey),"explicit approval after new batch");
        session.SetValue(null,44);
        finished.SetValue(loader,44);
        Check(gate.Inspect(loader)==GateState.Failed,"approval does not carry over to another play session");
        failures.Clear();
        var missing = (Dictionary<string,string>)ModDiscoveryRegistry.FailedModReasons;
        missing["Y"]="not found";
        Check(gate.Inspect(loader)==GateState.Failed,"discovery failure");
        missing.Clear();
        Check(gate.Inspect(loader)==GateState.Ready,"recovery after removing failing mod");
        gate.Track(Task.FromException(new InvalidOperationException()));
        Check(gate.Inspect(loader)==GateState.Failed,"startup task fault never unlocks");
        var cancelled = new Readiness();
        var job = new TaskCompletionSource<bool>();
        job.SetCanceled();
        cancelled.Track(job.Task);
        Check(cancelled.Inspect(loader)==GateState.Failed,"cancellation never unlocks");
    }

    static void TestPackage(string source, string data)
    {
        var local = Path.Combine(data,"ModsLocal","CommunityPatchSetup");
        var library = Path.Combine(data,"steamapps");
        var game = Path.Combine(library,"common","Big Ambitions");
        string id = ReleaseKey.WorkshopId == 0 ? "999" : ReleaseKey.WorkshopId.ToString();
        var root = Path.Combine(library,"workshop","content","1331550",id);
        var files = new[] { "CommunityPatchSetup.dll", "Signed/CommunityPatch.dll", "Signed/CommunityPatch.Harmony.dll",
            "Signed/release.txt", "Signed/release.sig" };
        foreach (var target in new[]{local,root})
        {
            Directory.CreateDirectory(Path.Combine(target,"Signed"));
            foreach (var file in files) File.Copy(Path.Combine(source,file),Path.Combine(target,file));
        }
        string Selected() => Registration.Resolve(data,game)?.Root;
        var manifest = Path.Combine(data,"steam_mod_manifest.txt");
        File.WriteAllText(manifest,id+"\n");
        Check(Selected()==null,"no consent despite two copies");
        Registration.Save(data,local,local);
        Check(Selected()==root,"Workshop wins after local install");
        Directory.Move(local,local+".old");
        Check(Selected()==root,"Workshop survives disappearance of original local folder");
        Registration.Save(data,id,root);
        File.Delete(manifest);
        Check(Selected()==null,"missing manifest and no local");
        File.WriteAllText(manifest,"1"+id+"\n0\n");
        Check(Selected()==null,"disabled even when subscribed");
        Directory.Move(local+".old",local);
        Check(Selected()==local,"disabled Workshop falls back to local");
        File.WriteAllText(manifest," abc\n"+id+"\n");
        Check(Selected()==root,"enabled by exact ID");
        File.WriteAllText(Path.Combine(root,"Signed/release.sig"),"untrusted");
        Check(Selected()==local,"rejected Workshop falls back to signed local");
        File.Copy(Path.Combine(source,"Signed/release.sig"),Path.Combine(root,"Signed/release.sig"),true);
        Directory.Move(root,root+".old");
        Check(Selected()==local,"unsubscribed Workshop falls back to local");
        Directory.Move(local,local+".old");
        Check(Selected()==null,"neither copy remains");
        Directory.Move(local+".old",local);
        File.WriteAllText(Registration.FileName(data),"0\n"+root);
        Check(Selected()==null,"reject inconsistent consent");
        File.Delete(Registration.FileName(data));
        Check(Selected()==null,"manual off blocks fallback");
        var open = typeof(Doorstop.Entrypoint).Assembly.GetType("CommunityPatch.VerifiedPackage").GetMethod("Open",Hidden);
        Check(open.Invoke(null,new object[]{local})!=null,"bridge accepts valid signed release");
        foreach (string file in files)
        {
            string path = Path.Combine(local,file);
            byte[] buf = File.ReadAllBytes(path);
            buf[buf.Length/2] ^= 0x40;
            File.WriteAllBytes(path,buf);
            bool rejected=false;
            try { open.Invoke(null,new object[]{local}); }
            catch (TargetInvocationException e) when (e.InnerException is CryptographicException) { rejected=true; }
            Check(rejected,"bridge rejects corrupted "+file);
            File.Copy(Path.Combine(source,file),path,true);
        }
        File.WriteAllBytes(Path.Combine(local,files[1]),Array.Empty<byte>());
        try { VerifiedPackage.Open(local); throw new Exception("Accepted truncated file"); }
        catch (InvalidDataException) { Check(true,"truncated update"); }
    }

    static void TestInstaller(string source, string data)
    {
        var root = Path.Combine(data,"ModsLocal","CommunityPatchSetup");
        var game = Path.Combine(data,"Game");
        var gameData = Path.Combine(game,"Big Ambitions_Data");
        Directory.CreateDirectory(Path.Combine(gameData,"Managed"));
        foreach (var path in new[]{"Big Ambitions.exe","UnityPlayer.dll","Big Ambitions_Data/Managed/BigAmbitions.dll"})
            File.WriteAllText(Path.Combine(game,path),"fixture");
        foreach (var file in Directory.GetFiles(source,"*",SearchOption.AllDirectories))
        {
            var copy = Path.Combine(root,file.Substring(source.Length + 1));
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(file,copy,true);
        }
        var consent = Registration.FileName(data);
        var native = Path.Combine(game,"winhttp.dll");
        var config = Path.Combine(game,"doorstop_config.ini");
        var bridge = Path.Combine(game,"CommunityPatch.Bridge.dll");
        var version = Path.Combine(game,".doorstop_version");
        Installer Inspect() => new Installer(gameData,data,root,root);
        try { new Installer(game,data,root,root); throw new Exception("Allowed an unrelated game."); }
        catch (NotSupportedException) { Check(true,"unrelated directory rejected"); }
        Check(Inspect().Inspect()==Installer.State.Absent && !File.Exists(native) && !File.Exists(consent),
            "inspection does not install or activate");
        foreach (var path in new[]{config,bridge,native,version,Path.Combine(game,"version.dll")})
        {
            File.WriteAllText(path,"other");
            try { Inspect().Install(); throw new Exception("Overwrote an existing loader."); }
            catch (IOException) { Check(Inspect().Inspect()==Installer.State.Conflict &&
                File.ReadAllText(path)=="other" && !File.Exists(consent),"preserve " + Path.GetFileName(path)); }
            File.Delete(path);
        }
        foreach (var file in new[]{"Installer/winhttp.dll","Installer/doorstop_config.ini",
            "Installer/doorstop_version.txt","Installer/CommunityPatch.Bridge.dll",
            "Signed/CommunityPatch.dll"})
        {
            var path = Path.Combine(root,file);
            var bytes = File.ReadAllBytes(path);
            bytes[bytes.Length-1] ^= 1;
            File.WriteAllBytes(path,bytes);
            try { Inspect().Install(); throw new Exception("Installed a corrupted package."); }
            catch (CryptographicException) { Check(!File.Exists(native) && !File.Exists(consent),"no write on corrupt "+file); }
            File.Copy(Path.Combine(source,file),path,true);
        }
        var installer = Inspect();
        Directory.CreateDirectory(Path.GetDirectoryName(consent));
        File.WriteAllText(consent,"existing");
        try { installer.Install(); throw new Exception("Replaced previous consent."); }
        catch (IOException) { Check(File.ReadAllText(consent)=="existing" && !File.Exists(native),"existing registration preserved"); }
        File.Delete(consent);
        string item = ReleaseKey.WorkshopId == 0 ? "999" : ReleaseKey.WorkshopId.ToString();
        var workshop = Path.Combine(data,"workshop","content","1331550",item);
        Directory.CreateDirectory(Path.GetDirectoryName(workshop));
        Directory.Move(root,workshop);
        try {
            new Installer(gameData,data,item,workshop).Install();
            throw new Exception("Accepted disabled mod.");
        }
        catch (IOException) { Check(!File.Exists(native) && !File.Exists(bridge) && !File.Exists(config)
            && !File.Exists(version) && !File.Exists(consent),"rollback after failed final verification"); }
        finally { Directory.Move(workshop,root); }
        installer.Install();
        Check(Inspect().Inspect()==Installer.State.Installed && Registration.Resolve(data,game)?.Root==root,"install and opt in");
        Check(File.ReadAllText(config).Contains("target_assembly=CommunityPatch.Bridge.dll") &&
            VerifiedPackage.Hash(File.ReadAllBytes(bridge))==InstallerPins.Bridge,"target verified bridge");
        Check(!Directory.GetFiles(game,"*.tmp").Any(),"no temporary files after installation");
        try { installer.Install(); throw new Exception("Unexpected second install."); }
        catch (IOException) { Check(Inspect().Inspect()==Installer.State.Installed,"refuse duplicate installation"); }
        var initial = File.ReadAllBytes(config);
        installer.Change(false);
        Check(Inspect().Inspect()==Installer.State.Disabled && !File.Exists(consent) &&
            File.ReadAllText(config).Contains("\nenabled=false"),"disable our Doorstop on opt-out");
        installer.Change(true);
        Check(Inspect().Inspect()==Installer.State.Installed && File.ReadAllBytes(config).SequenceEqual(initial)
            && Registration.Resolve(data,game)?.Root==root,"restore exact configuration on reactivation");
        File.AppendAllText(config,"changed");
        Check(Inspect().Inspect()==Installer.State.Conflict,"changed configuration is a conflict");
        try { DoorstopSettings.SetEnabled(game,false); throw new Exception("Changed an unrelated config."); }
        catch (IOException) { Check(File.ReadAllText(config).EndsWith("changed"),"preserve edited settings on auto-disable"); }
    }

    static void TestTargets()
    {
        var targets = new[]{"Actions","Jobs","ProgressTargets"}.SelectMany(name=>
            (MethodInfo[])typeof(GameGuard).GetMethod(name,Hidden).Invoke(null,null)).ToArray();
        foreach (var method in targets)
            Check(method.GetMethodBody()!=null, method.DeclaringType.Name+"."+method.Name);
        Check(targets.Distinct().Count()==11,"all targets distinct");
    }

    sealed class FakeWorkshop : IDependencySource
    {
        internal ulong[] Roots = { 1, 2 };
        internal readonly Dictionary<ulong,WorkshopMod> Mods = new Dictionary<ulong,WorkshopMod>();
        internal readonly Dictionary<ulong,DependencyAction> States = new Dictionary<ulong,DependencyAction>();
        internal readonly List<ulong> Queried = new List<ulong>(), Subscribed = new List<ulong>(),
            Enabled = new List<ulong>(), Downloads = new List<ulong>();
        internal TaskCompletionSource<bool> Pending = new TaskCompletionSource<bool>();
        internal Task<WorkshopMod[]> Response;
        internal bool WriteFails;
        internal ulong FailingId;
        public bool SelectionChanged { get; set; }
        public ulong[] EnabledIds() { SelectionChanged = false; return Roots; }
        public Task<WorkshopMod[]> QueryMods(ulong[] ids)
        {
            if (ids.Length > 50 || ids.Length == 0) throw new Exception("Invalid batch");
            Queried.AddRange(ids);
            return Response ?? Task.FromResult(ids.Where(Mods.ContainsKey).Select(id=>Mods[id]).ToArray());
        }
        public DependencyAction Inspect(ulong id) => States.TryGetValue(id,out var action) ? action : DependencyAction.None;
        internal int Percent = -1;
        public int DownloadPercent(ulong id) => Percent;
        public Task<bool> Subscribe(ulong id) { Subscribed.Add(id); return Pending.Task; }
        public bool Download(ulong id) { Downloads.Add(id); return true; }
        public bool Enable(ulong id)
        {
            if (WriteFails || id==FailingId) throw new IOException("test");
            Enabled.Add(id);
            States[id] = DependencyAction.None;
            return true;
        }
    }

    static void TestDependencies()
    {
        var fake = new FakeWorkshop();
        fake.Mods[1] = new WorkshopMod(1,"First author",3,3,1,0);
        fake.Mods[2] = new WorkshopMod(2,"Different author",3,5);
        fake.Mods[3] = new WorkshopMod(3,"Shared",4);
        fake.Mods[4] = new WorkshopMod(4,"Transitive",3);
        fake.Mods[5] = new WorkshopMod(5,"Already enabled");
        fake.Mods[6] = new WorkshopMod(6,"Disabled parent",7);
        fake.States[3] = DependencyAction.Subscribe;
        fake.States[4] = DependencyAction.Enable;
        var advisor = new DependencyAdvisor(fake);
        var rows = advisor.Rows;
        void Scan(int session,float time)
        {
            for (int i=0;i<8;i++) advisor.Poll(session,time);
        }
        Scan(1,0);
        Check(rows.Count==2 && rows[0].Id==3 && rows[1].Id==4 &&
            rows[0].Parents.Contains("First author") && rows[0].Parents.Contains("Different author") &&
            rows[1].Parents=="Shared","all authors, shared and transitive dependencies");
        Check(fake.Queried.Count==5 && fake.Queried.Distinct().Count()==5 && !fake.Queried.Contains(7UL),
            "cycles, duplicates, disabled roots and already enabled dependencies");
        Check(fake.Subscribed.Count+fake.Enabled.Count+fake.Downloads.Count==0,"checking never makes a change");
        var shared = rows[0];
        var library = rows[1];
        advisor.Choose(shared,DependencyAction.Enable,0);
        advisor.Choose(shared,DependencyAction.Subscribe,0);
        advisor.Choose(shared,DependencyAction.Subscribe,0);
        Check(fake.Subscribed.SequenceEqual(new ulong[]{3}) && shared.Action==DependencyAction.Checking &&
            fake.Enabled.Count==0,"one click subscribes only the requested item exactly once");
        fake.Pending.SetResult(true);
        fake.States[3] = DependencyAction.Downloading;
        advisor.Poll(1,1);
        Check(shared.Action==DependencyAction.Downloading && fake.Enabled.Count==0,"wait for Steam installation");
        Check(shared.Percent==-1,"no invented percentage while waiting for a download size");
        fake.Percent = 42;
        Check(advisor.Poll(1,1.25f) && shared.Percent==42 && !advisor.Poll(1,1.5f),
            "refresh the same row only when Steam's download progress changes");
        fake.States[3] = DependencyAction.Enable;
        advisor.Poll(1,2);
        Check(shared.Percent==-1,"clear progress when the download finishes");
        var installed = advisor.EnableDownloaded(2);
        Check(installed != null && installed.Added.SequenceEqual(new ulong[]{3}) &&
            installed.Dependents.Contains(1UL) && installed.Dependents.Contains(2UL) &&
            advisor.EnableDownloaded(2)==null,"one subscription enables only its installed item and requests one reload");
        advisor.Poll(1,3);
        Check(fake.Enabled.SequenceEqual(new ulong[]{3}) && shared.Action==DependencyAction.Restart,
            "activation retains a restart fallback until loading is verified");
        fake.States[4] = DependencyAction.Download;
        advisor.Choose(library,DependencyAction.Enable,3);
        Check(library.Action==DependencyAction.Download && fake.Enabled.Count==1 && fake.Downloads.Count==0,
            "stale enable click cannot download missing files");
        advisor.Choose(library,DependencyAction.Download,4);
        advisor.Poll(1,5);
        Check(fake.Downloads.SequenceEqual(new ulong[]{4}) && library.Action==DependencyAction.Downloading,
            "explicit download for a subscription without files");
        fake.States[4] = DependencyAction.Enable;
        advisor.Poll(1,6);
        fake.WriteFails = true;
        Check(advisor.EnableDownloaded(6)==null && library.Error && library.Action==DependencyAction.Enable &&
            fake.Enabled.Count==1,"failed automatic write stays actionable");
        fake.WriteFails = false;
        Check(advisor.EnableDownloaded(7)==null,"do not repeat a failed activation automatically");
        advisor.Choose(library,DependencyAction.Enable,7);
        Check(!library.Error && library.Action==DependencyAction.PendingReload,"successful retry offers a reload after a failed write");
        fake.Roots = new ulong[]{6};
        Scan(2,8);
        Check(rows.Count==2 && rows[0].Action==DependencyAction.Unavailable && rows[1].Action==DependencyAction.Retry,
            "no install button for deleted or inaccessible requirements");
        advisor.Choose(shared,DependencyAction.Enable,8);
        Check(fake.Enabled.Count==2,"previous session row ignored");
        var stale = new TaskCompletionSource<WorkshopMod[]>();
        fake.Response = stale.Task;
        Scan(3,9);
        advisor.Poll(3,30);
        Check(rows.Single().Action==DependencyAction.Retry,"metadata timeout offers retry");
        fake.Response = null;
        fake.Mods[7] = new WorkshopMod(7,"Now available");
        fake.States[7] = DependencyAction.Subscribe;
        advisor.Choose(rows[0],DependencyAction.Retry,30);
        Scan(3,31);
        stale.SetResult(new WorkshopMod[]{fake.Mods[1]});
        advisor.Poll(3,32);
        Check(rows.Single().Id==7 && rows[0].Action==DependencyAction.Subscribe,"late metadata cannot overwrite a retry");
        fake.Pending = new TaskCompletionSource<bool>();
        advisor.Choose(rows[0],DependencyAction.Subscribe,32);
        fake.Pending.SetResult(false);
        advisor.Poll(3,33);
        Check(rows[0].Error && rows[0].Action==DependencyAction.Subscribe,"failed subscription can be retried");
        fake.Pending = new TaskCompletionSource<bool>();
        advisor.Choose(rows[0],DependencyAction.Subscribe,34);
        advisor.Poll(3,55);
        Check(rows[0].Error && rows[0].Action==DependencyAction.Subscribe,"unanswered subscription never locks the menu");
        fake.Roots = Enumerable.Range(100,115).Select(n=>(ulong)n).ToArray();
        foreach (ulong id in fake.Roots) fake.Mods[id] = new WorkshopMod(id,"Mod "+id,7);
        fake.Queried.Clear();
        Scan(4,56);
        Check(fake.Queried.Count==116 && rows.Single().Id==7,"Workshop profiles above 100 items are batched");
        fake.Roots = Array.Empty<ulong>();
        fake.SelectionChanged = true;
        int clicks = fake.Subscribed.Count;
        advisor.Choose(rows[0],DependencyAction.Subscribe,56);
        Scan(4,57);
        Check(fake.Subscribed.Count==clicks,"disabling a parent invalidates a pending click");
        Check(rows.Count==0 && fake.Queried.Count==116,"no Steam query for an empty selection");
        Check(SteamWorkshop.ItemUrl(0)==null && SteamWorkshop.ItemUrl(3802209962UL)==
            "https://steamcommunity.com/sharedfiles/filedetails/?id=3802209962" &&
            SteamWorkshop.ItemUrl(18446744073709551614UL).EndsWith("?id=18446744073709551614"),
            "Workshop links use a fixed Steam host and the complete dependency ID");
        Check(WindowText.All.Values.All(w=>w.Dependencies.Subscribe!=w.Dependencies.Enable &&
            w.Dependencies.ViewOnSteam.Contains("Steam") &&
            string.Format(w.Dependencies.RequiredBy,"X").Contains("X")),"dependency choices translated in 22 locales");
    }

    static void TestDownloadActivation()
    {
        var fake = new FakeWorkshop { Roots = new ulong[]{1} };
        fake.Mods[1] = new WorkshopMod(1,"Author",3,4,5,6);
        for (ulong id=3;id<=6;id++) fake.Mods[id] = new WorkshopMod(id,"Library " + id);
        fake.States[3] = fake.States[4] = fake.States[5] = DependencyAction.Subscribe;
        fake.States[6] = DependencyAction.Download;
        var advisor = new DependencyAdvisor(fake);
        void Scan(int session,float time)
        {
            for (int i=0;i<5;i++) advisor.Poll(session,time);
        }
        void Request(ulong id,float time)
        {
            var row = advisor.Rows.Single(r=>r.Id==id);
            advisor.Choose(row,row.Action,time);
        }
        Scan(1,0);
        Request(3,0);
        Request(6,0);
        fake.States[4] = DependencyAction.Enable;
        fake.States[6] = DependencyAction.Downloading;
        Scan(2,1);
        Check(advisor.EnableDownloaded(1)==null && fake.Enabled.Count==0,
            "a focus refresh, pending subscription and unrelated external install do not activate any mod");
        fake.Pending.SetResult(true);
        fake.States[3] = fake.States[6] = DependencyAction.Enable;
        Scan(2,2);
        var plan = advisor.EnableDownloaded(2);
        Check(plan != null && plan.Added.OrderBy(n=>n).SequenceEqual(new ulong[]{3,6}) &&
            plan.Dependents.SequenceEqual(new ulong[]{1}) && advisor.EnableDownloaded(2)==null &&
            !fake.Enabled.Contains(4UL),"group completed requests into one reload across a native refresh");
        advisor.Loaded(plan);
        fake.Pending = new TaskCompletionSource<bool>();
        Request(5,3);
        fake.Pending.SetResult(true);
        fake.States[5] = DependencyAction.None;
        Scan(2,4);
        plan = advisor.EnableDownloaded(4);
        Check(plan != null && plan.Added.SequenceEqual(new ulong[]{5}) && !fake.Enabled.Contains(5UL),
            "a reinstalled dependency already present in the manifest is discovered without rewriting it");
        advisor.Loaded(plan);
        fake.States[5] = DependencyAction.Download;
        Scan(2,5);
        Request(5,5);
        fake.States[5] = DependencyAction.Enable;
        fake.SelectionChanged = true;
        Scan(2,7);
        Check(advisor.EnableDownloaded(7)==null && !fake.Enabled.Contains(5UL),
            "a manual selection change cancels pending automatic activation");
        fake.States[5] = DependencyAction.Subscribe;
        fake.Pending = new TaskCompletionSource<bool>();
        Scan(2,8);
        Request(5,8);
        fake.Pending.SetResult(false);
        fake.States[5] = DependencyAction.Enable;
        Scan(2,9);
        Check(advisor.EnableDownloaded(9)==null,"a failed subscription grants no activation for a later installation");
    }

    static void TestManualReload()
    {
        var fake = new FakeWorkshop();
        fake.Mods[1] = new WorkshopMod(1,"Vehicle",3,4,5);
        fake.Mods[2] = new WorkshopMod(2,"Other mod",4);
        for (ulong id=3;id<=5;id++)
        {
            fake.Mods[id] = new WorkshopMod(id,"Library "+id);
            fake.States[id] = DependencyAction.Enable;
        }
        var advisor = new DependencyAdvisor(fake);
        void Scan(int session,float now)
        {
            for (int i=0;i<5;i++) advisor.Poll(session,now);
        }
        void Enable(ulong id,float now) =>
            advisor.Choose(advisor.Rows.Single(row=>row.Id==id),DependencyAction.Enable,now);
        Scan(1,0);
        fake.FailingId = 3;
        Enable(3,0);
        Check(advisor.ReloadCandidates(null).Length==0,"a failed individual Enable never offers Reload mods");
        fake.FailingId = 0;
        Enable(3,1);
        var first = advisor.ReloadCandidates(null);
        Check(first.Length==1 && first[0].Id==3 && !first[0].Error &&
            advisor.EnableDownloaded(1)==null,"first successful Enable offers reload without starting one");
        Scan(1,2);
        Check(advisor.ReloadCandidates(first)==first,"pending selection survives polling");
        Enable(4,2);
        Check(advisor.ReloadEnabled(first,2)==null,"stale button cannot include an extra selection");
        var both = advisor.ReloadCandidates(first);
        Scan(2,3);
        Check(advisor.ReloadEnabled(both,3)==null,"stale press cannot cross a Workshop rescan");
        both = advisor.ReloadCandidates(null);
        var plan = advisor.ReloadEnabled(both,3);
        Check(plan.Added.OrderBy(id=>id).SequenceEqual(new ulong[]{3,4}) &&
            plan.Dependents.OrderBy(id=>id).SequenceEqual(new ulong[]{1,2}) &&
            fake.Enabled.SequenceEqual(new ulong[]{3,4}) && fake.Downloads.Count==0 && fake.Subscribed.Count==0,
            "reload groups only selected IDs and their affected mods without extra writes or subscriptions");
        Check(advisor.ReloadEnabled(both,3)==null && advisor.ReloadCandidates(null).Length==0 &&
            both.All(r=>r.Action==DependencyAction.Restart),"one reload per selection with a restart fallback");
        advisor.Loaded(plan);
        Scan(2,4);
        Check(advisor.Rows.Single().Id==5,"verified reload clears only the selected requirements");
        Enable(5,5);
        var last = advisor.ReloadCandidates(null);
        fake.SelectionChanged = true;
        Check(advisor.ReloadEnabled(last,5)==null,"external menu change invalidates a manual reload");
        fake.States[5]=DependencyAction.Enable;
        Scan(3,6);
        Check(advisor.ReloadCandidates(null).Length==0,"disabled requirement no longer queued");
        Enable(5,7);
        fake.States[5]=DependencyAction.Download;
        Check(advisor.ReloadEnabled(advisor.ReloadCandidates(null),7)==null &&
            advisor.Rows.Single().Action==DependencyAction.Download,"missing files prevent stale reload without downloading");
        fake.States[3]=fake.States[5]=DependencyAction.Enable;
        Scan(3,8);
        Enable(3,8);
        var bulk = advisor.EnableAll(advisor.EnableCandidates(null),8);
        Check(bulk.Added.OrderBy(id=>id).SequenceEqual(new ulong[]{3,5}) &&
            advisor.ReloadCandidates(null).Length==0,"Enable all includes earlier individual selections in one reload");
        Check(WindowText.All.Count==22 && WindowText.All.Values.All(w=>
            w.Dependencies.Enabled!=w.Dependencies.Restart && w.Dependencies.Reload!=w.Dependencies.EnableAll),
            "all 22 locales distinguish enabled, restart and reload actions");
    }

    static void TestEnableAll()
    {
        TestDownloadActivation();
        var fake = new FakeWorkshop();
        fake.Mods[1] = new WorkshopMod(1,"A",3,4,5,6,7,8,9);
        fake.Mods[2] = new WorkshopMod(2,"B",3);
        for (ulong id=3;id<=8;id++) fake.Mods[id] = new WorkshopMod(id,"Library "+id);
        fake.States[3] = fake.States[4] = DependencyAction.Enable;
        fake.States[5] = DependencyAction.Subscribe;
        fake.States[6] = DependencyAction.Download;
        fake.States[7] = DependencyAction.Downloading;
        var advisor = new DependencyAdvisor(fake);
        for (int i=0;i<4;i++) advisor.Poll(1,0);
        var first = advisor.EnableCandidates(null);
        Check(first.Select(r=>r.Id).SequenceEqual(new ulong[]{3,4}) && advisor.EnableCandidates(first)==first,
            "bulk count excludes duplicates and all non-activatable items");
        fake.States[4] = DependencyAction.Download;
        fake.States[7] = DependencyAction.Enable;
        advisor.Poll(1,1);
        advisor.EnableAll(first,1);
        Check(fake.Enabled.Count==0,"equal counts cannot authorize a different set of dependencies");
        var second = advisor.EnableCandidates(first);
        fake.FailingId = 3;
        var partial = advisor.EnableAll(second,2);
        Check(partial.Added.SequenceEqual(new ulong[]{7}) && partial.Dependents.SequenceEqual(new ulong[]{1}),
            "reload contains only newly enabled libraries and their dependents");
        Check(fake.Enabled.SequenceEqual(new ulong[]{7}) && second[0].Error && second[1].Action==DependencyAction.Restart,
            "a failed write does not hide the rest of the batch");
        fake.FailingId = 0;
        var retry = advisor.EnableCandidates(second);
        Check(retry.Length==1 && retry[0].Id==3,"only failed dependency left to retry");
        advisor.EnableAll(retry,3);
        advisor.EnableAll(retry,3);
        Check(advisor.EnableCandidates(retry).Length==0 && fake.Enabled.SequenceEqual(new ulong[]{7,3}),
            "bulk retry enables one item once without repeating successful writes");
        fake.States[4] = fake.States[6] = DependencyAction.Enable;
        advisor.Poll(1,4);
        var third = advisor.EnableCandidates(null);
        fake.States[4] = DependencyAction.Subscribe;
        var reloaded = advisor.EnableAll(third,5);
        Check(fake.Enabled.SequenceEqual(new ulong[]{7,3,6}) && fake.Downloads.Count==0 && fake.Subscribed.Count==0,
            "bulk action rechecks every installation and cannot subscribe or download");
        advisor.Loaded(reloaded);
        advisor.Poll(1,5.1f);
        Check(advisor.Rows.All(row=>row.Id!=6) && advisor.Rows.Any(row=>row.Id==3 && row.Action==DependencyAction.Restart),
            "only a verified live reload clears its restart notice");
        fake.States[4] = DependencyAction.Enable;
        advisor.Poll(1,6);
        fake.SelectionChanged = true;
        advisor.EnableAll(advisor.EnableCandidates(null),6);
        Check(fake.Enabled.Count==3,"bulk action respects changes in the game's Mods menu");
        Check(WindowText.All.Values.All(w=>string.Format(w.Dependencies.EnableAll,12).Contains("12")),
            "all 22 locales show the number of dependencies to enable");
        var chain = new Dictionary<ulong,WorkshopMod>{
            [1]=new WorkshopMod(1,"Mod",2,3),[2]=new WorkshopMod(2,"Library",3),
            [3]=new WorkshopMod(3,"Base library"),[4]=new WorkshopMod(4,"Unrelated",5),
            [6]=new WorkshopMod(6,"Transitive user",1)};
        var order = new ReloadPlan(chain,new HashSet<ulong>{2,3});
        Check(order.Added.SequenceEqual(new ulong[]{3,2}) && order.Dependents.SequenceEqual(new ulong[]{1,6}),
            "live reload follows dependency order without touching unrelated mods");
        chain[3]=new WorkshopMod(3,"Cycle",2);
        var cyclic = new ReloadPlan(chain,new HashSet<ulong>{2,3});
        Check(cyclic.Added.Count==2 && cyclic.Dependents.Count==2,"reload plan visits shared cycles once");
        Check(ReloadPlan.References(typeof(Tests),new HashSet<string>{"BigAmbitions.ModsInternal"}) &&
            !ReloadPlan.References(typeof(Tests),new HashSet<string>{"SomeOtherLibrary"}),
            "local retries match actual assembly references");
        Check(typeof(ModLifecycleLoader).GetMethod("LoadAddedModEntriesForScopeAsync",Hidden,null,
            new[]{typeof(ModActivationScope),typeof(HashSet<string>)},null)?.ReturnType==typeof(Task),
            "native add-only method for failed entries still available");
        Check(ReloadPlan.Declares("LIB_Example (Example), version 1.0 or newer.","LIB_Example") &&
            !ReloadPlan.Declares("LIB_ExampleTools (Example)","LIB_Example"),"required assembly is an exact name");
        var folder = Path.Combine(Directory.GetCurrentDirectory(),"required-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var entry = new DiscoveredModEntry{ModFolder=folder,EntryType=typeof(Tests)};
            File.WriteAllText(Path.Combine(folder,"REQUIRED_MODS.txt"),"BigAmbitions.ModsInternal (required)\nOther.dll");
            Check(ReloadPlan.MissingRequirement(entry)==null,"loaded SDK libraries and unrelated declarations are allowed");
        }
        finally { Directory.Delete(folder,true); }
    }

    public static void Main(string[] args)
    {
        Check(WindowText.All.Count==22 && WindowText.For("pt-BR")==WindowText.For("pt") &&
            WindowText.For("fr-CH").Continue=="Continuer malgré tout" &&
            WindowText.For("zh_TW").Title!="LOADING MODS" && WindowText.For("tr").Percent(80)=="%80"
            && WindowText.For(null)==WindowText.For("en"),"22 embedded languages and locale fallbacks");
        TestPackage(args[0],args[1]);
        TestInstaller(args[0],Path.Combine(args[1],"Setup"));
        TestReadiness();
        TestDependencies();
        TestManualReload();
        TestEnableAll();
        TestTargets();
        Console.WriteLine("PASS "+checks+" checks");
    }
}

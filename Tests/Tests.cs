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
        Check(gate.Inspect(null)==GateState.Waiting,"no loader");
        Check(gate.Inspect(loader)==GateState.Waiting,"before Steam");
        expected[ModActivationScope.City] = new List<DiscoveredModEntry> { new DiscoveredModEntry { ModId="city" } };
        running.SetValue(loader,42);
        finished.SetValue(loader,42);
        Check(gate.Inspect(loader)==GateState.Waiting,"still initializing");
        running.SetValue(loader,-1);
        Check(gate.Inspect(loader)==GateState.Ready,"no startup mods, City deferred");
        session.SetValue(null,43);
        Check(gate.Inspect(loader)==GateState.Waiting,"previous session insufficient");
        running.SetValue(loader,43);
        expected[init] = new List<DiscoveredModEntry> {
            new DiscoveredModEntry {ModId="A", EntryType=typeof(Sample)},
            new DiscoveredModEntry {ModId="A", EntryType=typeof(SetupMod)}
        };
        active[init] = new List<ActiveModEntry>{new ActiveModEntry {ModId="A",Instance=new Sample()}};
        Check(gate.Inspect(loader)==GateState.Waiting,"one success not enough");
        running.SetValue(loader,-1);
        finished.SetValue(loader,43);
        Check(gate.Inspect(loader)==GateState.Failed && gate.Problem=="A","missing entry despite same mod ID");
        active[init].Add(new ActiveModEntry{ModId="A",Instance=new SetupMod()});
        Check(gate.Inspect(loader)==GateState.Ready,"no MainMenu entries");
        expected[menu] = new List<DiscoveredModEntry> {new DiscoveredModEntry {ModId="B",EntryType=typeof(Sample)}};
        var a = new TaskCompletionSource<bool>();
        var b = new TaskCompletionSource<bool>();
        gate.Track(a.Task); gate.Track(b.Task);
        Check(gate.Inspect(loader)==GateState.Waiting,"discovery and scope changes pending");
        active[menu] = new List<ActiveModEntry> {new ActiveModEntry {ModId="B",Instance=new Sample()}};
        b.SetResult(true);
        Check(gate.Inspect(loader)==GateState.Waiting,"overlapping work");
        a.SetResult(true);
        Check(gate.Inspect(loader)==GateState.Ready,"all expected entries active");
        var failures = (Dictionary<string,string>)ModLifecycleLoader.FailedModMessages;
        failures["X"] = "load failure";
        Check(gate.Inspect(loader)==GateState.Failed,"lifecycle failure");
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
        Directory.CreateDirectory(Path.Combine(local,"Signed"));
        Check(Registration.Resolve(data)==null,"no consent");
        Registration.Save(data,local,local);
        Check(Registration.Resolve(data)==local,"local opt-in");
        var root = Path.Combine(data,"workshop","content","1331550","999");
        Directory.CreateDirectory(root);
        Registration.Save(data,"999",root);
        var manifest = Path.Combine(data,"steam_mod_manifest.txt");
        Check(Registration.Resolve(data)==null,"missing manifest");
        File.WriteAllText(manifest,"1999\n1000\n");
        Check(Registration.Resolve(data)==null,"disabled even when subscribed");
        File.WriteAllText(manifest," abc\n999\n");
        Check(Registration.Resolve(data)==root,"enabled by exact ID");
        File.WriteAllText(Registration.FileName(data),"9\n"+root);
        Check(Registration.Resolve(data)==null,"reject inconsistent item ID");
        File.WriteAllText(Registration.FileName(data),"999\n"+Path.Combine(data,"workshop","content","1331550","1001"));
        Check(Registration.Resolve(data)==null,"missing mod directory");
        var files = new[] { "CommunityPatchSetup.dll", "Signed/CommunityPatch.dll", "Signed/CommunityPatch.Harmony.dll",
            "Signed/release.txt", "Signed/release.sig" };
        foreach (var file in files) File.Copy(Path.Combine(source,file),Path.Combine(local,file));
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

    static void TestTargets()
    {
        var targets = new[]{"Actions","Jobs"}.SelectMany(name=>
            (MethodInfo[])typeof(GameGuard).GetMethod(name,Hidden).Invoke(null,null)).ToArray();
        foreach (var method in targets)
            Check(method.GetMethodBody()!=null, method.DeclaringType.Name+"."+method.Name);
        Check(targets.Distinct().Count()==8,"all targets distinct");
    }

    public static void Main(string[] args)
    {
        TestPackage(args[0],args[1]);
        TestReadiness();
        TestTargets();
        Console.WriteLine("PASS "+checks+" checks");
    }
}

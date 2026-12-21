using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions;
using BigAmbitions.ModsInternal;

namespace CommunityPatch
{
    internal enum GateState { Waiting, Failed, Ready, Acknowledged }

    internal sealed class Readiness
    {
        internal static readonly ModActivationScope[] Required = {
            ModActivationScope.Initialization, ModActivationScope.MainMenu
        };

        // Under the SDK the active ID set collapses all entry points of a mod into one.
        // Match the exact entry classes instead, even if a later scope reset the error list.
        readonly Dictionary<ModActivationScope, List<ActiveModEntry>> active;
        readonly FieldInfo session, finished, running;
        readonly List<Task> jobs = new List<Task>();
        readonly HashSet<(string, Type)> present = new HashSet<(string, Type)>();
        bool faulted;
        readonly List<string> failures = new List<string>();
        int playSession, generation;
        string accepted;
        internal string FailureKey { get; private set; }
        internal string Problem { get; private set; }
        internal readonly LoadProgress Progress = new LoadProgress();

        internal LoadProgress Snapshot(string problem)
        {
            Progress.Sample(active,problem);
            return Progress;
        }

        internal bool IsActive(ModActivationScope scope,DiscoveredModEntry entry)
        {
            return active.TryGetValue(scope,out var entries) && entries.Exists(a =>
                a.ModId == entry.ModId && a.Instance != null && a.Instance.GetType() == entry.EntryType);
        }

        internal Readiness()
        {
            session = Field(typeof(HGModLoader), "PlaySessionId", true);
            finished = Field(typeof(HGModLoader), "_initializedPlaySessionId", false);
            running = Field(typeof(HGModLoader), "_initializingPlaySessionId", false);
            active = (Dictionary<ModActivationScope, List<ActiveModEntry>>)
                Field(typeof(ModLifecycleLoader), "ActiveEntriesByScope", true).GetValue(null);
        }

        static FieldInfo Field(Type owner, string name, bool isStatic) =>
            owner.GetField(name, BindingFlags.NonPublic | (isStatic ? BindingFlags.Static : BindingFlags.Instance))
            ?? throw new MissingFieldException(owner.FullName, name);

        internal void Track(Task work)
        {
            accepted = FailureKey = null;
            generation++;
            if (work == null) faulted = true;
            else jobs.Add(work);
        }

        // All reads occur on Unity's main thread. Never await from inside a mod's OnLoadAsync.
        internal GateState Inspect(HGModLoader loader)
        {
            bool hasLoader = !ReferenceEquals(loader, null);
            int current = (int)session.GetValue(null);
            if (current != playSession)
            {
                playSession = current;
                accepted = null;
            }
            return Evaluate(hasLoader && (int)finished.GetValue(loader) == current
                && (int)running.GetValue(loader) != current);
        }

        internal GateState Evaluate(bool complete)
        {
            Problem = null;
            FailureKey = null;
            failures.Clear();
            for (int i = jobs.Count - 1; i >= 0; --i)
            {
                var job = jobs[i];
                if (!job.IsCompleted) continue;
                if (job.IsFaulted || job.IsCanceled) faulted = true;
                jobs.RemoveAt(i);
            }
            if (jobs.Count > 0 || (!complete && !faulted))
            {
                accepted = null;
                return GateState.Waiting;
            }
            if (faulted) Report("loader","HGModLoader",null);
            foreach (var error in ModDiscoveryRegistry.FailedModReasons) Report("discovery",error.Key,error.Value);
            foreach (var error in ModLifecycleLoader.FailedModMessages) Report("activation",error.Key,error.Value);
            foreach (var scope in Required)
            {
                if (!ModDiscoveryRegistry.Entries.TryGetValue(scope, out var expected)) continue;
                present.Clear();
                if (active.TryGetValue(scope, out var loaded))
                    foreach (var entry in loaded)
                        if (entry.Instance != null) present.Add((entry.ModId, entry.Instance.GetType()));
                foreach (var entry in expected)
                    if (!present.Contains((entry.ModId, entry.EntryType)))
                        Report(scope.ToString(),entry.ModId,entry.EntryType?.FullName,entry.ModDisplayName);
            }
            if (failures.Count == 0) { accepted = null; return GateState.Ready; }
            failures.Sort(StringComparer.Ordinal);
            FailureKey = playSession + ":" + generation + ":" + string.Concat(failures);
            if (accepted == FailureKey) return GateState.Acknowledged;
            accepted = null;
            return GateState.Failed;
        }

        void Report(string stage,string id,string detail,string label=null)
        {
            if (Problem == null) Problem = label ?? id;
            failures.Add(stage + ":" + id.Length + ":" + id + ":" + (detail?.Length ?? 0) + ":" + detail);
        }

        internal bool Accept(string displayed)
        {
            if (displayed == null || displayed != FailureKey) return false;
            accepted = displayed;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions;
using BigAmbitions.ModsInternal;

namespace CommunityPatch
{
    internal enum GateState { Waiting, Failed, Ready }

    internal sealed class Readiness
    {
        static readonly ModActivationScope[] Required = {
            ModActivationScope.Initialization, ModActivationScope.MainMenu
        };

        // Under the SDK the active ID set collapses all entry points of a mod into one.
        // Match the exact entry classes instead, even if a later scope reset the error list.
        readonly Dictionary<ModActivationScope, List<ActiveModEntry>> active;
        readonly FieldInfo session, finished, running;
        readonly List<Task> jobs = new List<Task>();
        readonly HashSet<(string, Type)> present = new HashSet<(string, Type)>();
        bool faulted;
        internal string Problem { get; private set; }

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
            if (work == null) faulted = true;
            else jobs.Add(work);
        }

        // All reads occur on Unity's main thread. Never await from inside a mod's OnLoadAsync.
        internal GateState Inspect(HGModLoader loader)
        {
            bool hasLoader = !ReferenceEquals(loader, null);
            int current = (int)session.GetValue(null);
            return Evaluate(hasLoader && (int)finished.GetValue(loader) == current
                && (int)running.GetValue(loader) != current);
        }

        internal GateState Evaluate(bool complete)
        {
            Problem = null;
            for (int i = jobs.Count - 1; i >= 0; --i)
            {
                var job = jobs[i];
                if (!job.IsCompleted) continue;
                if (job.IsFaulted || job.IsCanceled) faulted = true;
                jobs.RemoveAt(i);
            }
            if (faulted) return Fail("HGModLoader");
            if (!complete || jobs.Count > 0) return GateState.Waiting;
            foreach (var error in ModDiscoveryRegistry.FailedModReasons) return Fail(error.Key);
            foreach (var error in ModLifecycleLoader.FailedModMessages) return Fail(error.Key);
            foreach (var scope in Required)
            {
                if (!ModDiscoveryRegistry.Entries.TryGetValue(scope, out var expected)) continue;
                present.Clear();
                if (active.TryGetValue(scope, out var loaded))
                    foreach (var entry in loaded)
                        if (entry.Instance != null) present.Add((entry.ModId, entry.Instance.GetType()));
                foreach (var entry in expected)
                    if (!present.Contains((entry.ModId, entry.EntryType)))
                        return Fail(entry.ModDisplayName ?? entry.ModId);
            }
            return GateState.Ready;
        }

        GateState Fail(string problem)
        {
            Problem = problem;
            return GateState.Failed;
        }
    }
}

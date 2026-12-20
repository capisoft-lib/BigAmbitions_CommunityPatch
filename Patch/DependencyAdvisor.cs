using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CommunityPatch
{
    internal enum DependencyAction { None, Checking, Subscribe, Download, Downloading, Enable, Restart, Retry, Unavailable }

    internal sealed class WorkshopMod
    {
        internal readonly ulong Id;
        internal readonly string Title;
        internal readonly ulong[] Children;

        internal WorkshopMod(ulong id,string title,params ulong[] children)
        {
            Id = id;
            Title = title;
            Children = children;
        }
    }

    internal interface IDependencySource
    {
        bool SelectionChanged { get; }
        ulong[] EnabledIds();
        Task<WorkshopMod[]> QueryMods(ulong[] ids);
        DependencyAction Inspect(ulong id);
        Task<bool> Subscribe(ulong id);
        bool Download(ulong id);
        bool Enable(ulong id);
    }

    // One session per menu. Only Poll and Choose (Unity's main thread) touch
    // state. Steam metadata is advisory and never joins the game's loading jobs.
    internal sealed class DependencyAdvisor
    {
        internal sealed class Row
        {
            internal readonly ulong Id;
            internal readonly string Title, Parents;
            internal DependencyAction Action;
            internal bool Error;
            internal Task<bool> Subscription;
            internal float Deadline;

            internal Row(ulong id,string title,string parents,DependencyAction action)
            {
                Id = id;
                Title = title;
                Parents = parents;
                Action = action;
            }
        }

        const int BatchSize = 50, MaxExtraItems = 1024;
        const float Timeout = 20;
        readonly IDependencySource source;
        readonly Dictionary<ulong,WorkshopMod> known = new Dictionary<ulong,WorkshopMod>();
        readonly HashSet<ulong> seen = new HashSet<ulong>(), changedHere = new HashSet<ulong>();
        readonly Queue<ulong> queue = new Queue<ulong>();
        readonly List<Row> required = new List<Row>();
        internal readonly List<Row> Rows = new List<Row>();
        int generation = -1, limit;
        float deadline, nextCheck, nextSelectionCheck;
        Task<WorkshopMod[]> query;
        ulong[] batch;
        bool incomplete;

        internal DependencyAdvisor(IDependencySource source) { this.source = source; }

        void Enqueue(ulong id)
        {
            if (id == 0 || seen.Contains(id)) return;
            if (seen.Count >= limit) { incomplete = true; return; }
            seen.Add(id);
            queue.Enqueue(id);
        }

        void Begin(int session)
        {
            generation = session;
            query = null;
            incomplete = false;
            known.Clear();
            queue.Clear();
            seen.Clear();
            required.Clear();
            Rows.Clear();
            var roots = source.EnabledIds();
            limit = roots.Length + MaxExtraItems;
            foreach (var id in roots) Enqueue(id);
            if (queue.Count > 0) Rows.Add(new Row(0,"","",DependencyAction.Checking));
        }

        void Failed()
        {
            query = null;
            queue.Clear();
            required.Clear();
            Rows.Clear();
            Rows.Add(new Row(0,"","",DependencyAction.Retry));
        }

        // Each ID is queried once per pass, even for cycles and shared libraries.
        // Consume a completed batch only if it still belongs to this discovery.
        bool Advance(float now)
        {
            if (query != null)
            {
                if (!query.IsCompleted && now < deadline) return false;
                if (query.Status != TaskStatus.RanToCompletion) { Failed(); return true; }
                foreach (var mod in query.Result)
                {
                    if (Array.IndexOf(batch,mod.Id) < 0 || known.ContainsKey(mod.Id)) continue;
                    known.Add(mod.Id,mod);
                    foreach (var child in mod.Children)
                        if (child != mod.Id) Enqueue(child);
                }
                query = null;
            }
            if (queue.Count > 0)
            {
                batch = new ulong[Math.Min(queue.Count,BatchSize)];
                for (int i=0;i<batch.Length;i++) batch[i] = queue.Dequeue();
                deadline = now + Timeout;
                query = source.QueryMods(batch);
                return false;
            }

            var parents = new Dictionary<ulong,List<string>>();
            foreach (var mod in known.Values)
            {
                foreach (var id in mod.Children.Distinct())
                {
                    if (id == mod.Id || !seen.Contains(id)) continue;
                    if (!parents.TryGetValue(id,out var names)) parents.Add(id,names = new List<string>());
                    names.Add(mod.Title);
                }
            }
            Rows.Clear();
            foreach (var pair in parents)
            {
                bool found = known.TryGetValue(pair.Key,out var mod);
                required.Add(new Row(pair.Key,found ? mod.Title : pair.Key.ToString(),
                    string.Join(", ",pair.Value),found ? DependencyAction.None : DependencyAction.Unavailable));
            }
            if (incomplete || known.Count != seen.Count)
                required.Add(new Row(0,"","",DependencyAction.Retry));
            UpdateRows(now);
            return true;
        }

        internal bool Poll(int session,float now)
        {
            try
            {
                bool rescan = generation != session;
                if (rescan || now >= nextSelectionCheck)
                {
                    nextSelectionCheck = now + 1;
                    rescan |= source.SelectionChanged;
                }
                if (rescan)
                {
                    Begin(session);
                    if (queue.Count > 0) Advance(now);
                    return true;
                }
                if (query != null) return Advance(now);
                return required.Count != 0 && now >= nextCheck && UpdateRows(now);
            }
            catch (Exception) { Failed(); return true; }
        }

        DependencyAction Current(Row row,float now)
        {
            if (row.Id == 0 || row.Action == DependencyAction.Unavailable) return row.Action;
            if (row.Subscription != null)
            {
                var job = row.Subscription;
                if (!job.IsCompleted && now < row.Deadline) return DependencyAction.Checking;
                row.Subscription = null;
                if (job.Status != TaskStatus.RanToCompletion || !job.Result)
                {
                    row.Error = true;
                    row.Deadline = 0;
                }
                else
                {
                    changedHere.Add(row.Id);
                    row.Deadline = now + 5;
                }
            }
            var action = source.Inspect(row.Id);
            if (now < row.Deadline && (action == DependencyAction.Subscribe || action == DependencyAction.Download))
                return DependencyAction.Downloading;
            if (action == DependencyAction.None && changedHere.Contains(row.Id)) return DependencyAction.Restart;
            return action;
        }

        bool UpdateRows(float now)
        {
            nextCheck = now + .5f;
            bool changed = false;
            Rows.Clear();
            foreach (var row in required)
            {
                var previous = row.Action;
                bool error = row.Error;
                row.Action = Current(row,now);
                if (previous != row.Action && error) row.Error = false;
                if (row.Action != DependencyAction.None) Rows.Add(row);
                changed |= previous != row.Action || error != row.Error;
            }
            return changed;
        }

        // The displayed choice is a consent for this item and this action only.
        // A download finishing between draw and click cannot turn it into Enable.
        internal void Choose(Row row,DependencyAction displayed,float now)
        {
            if (row == null || !Rows.Contains(row) || row.Action != displayed) return;
            if (displayed == DependencyAction.Retry) { generation = -1; return; }
            if (displayed != DependencyAction.Subscribe && displayed != DependencyAction.Download &&
                displayed != DependencyAction.Enable) return;
            try
            {
                if (source.SelectionChanged) { generation = -1; return; }
                if (source.Inspect(row.Id) != displayed) { UpdateRows(now); return; }
                row.Error = false;
                if (displayed == DependencyAction.Subscribe)
                {
                    row.Subscription = source.Subscribe(row.Id);
                    row.Deadline = now + Timeout;
                    row.Action = DependencyAction.Checking;
                }
                else if (displayed == DependencyAction.Download)
                {
                    if (!source.Download(row.Id)) row.Error = true;
                    else
                    {
                        changedHere.Add(row.Id);
                        row.Deadline = now + 5;
                        row.Action = DependencyAction.Downloading;
                    }
                }
                else if (source.Enable(row.Id))
                {
                    changedHere.Add(row.Id);
                    row.Action = DependencyAction.Restart;
                }
                else row.Error = true;
                nextCheck = now;
            }
            catch (Exception) { row.Error = true; }
        }
    }
}

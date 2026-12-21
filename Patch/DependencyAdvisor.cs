using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CommunityPatch
{
    internal enum DependencyAction { None, Checking, Subscribe, Download, Downloading, Enable, PendingReload, Restart, Retry, Unavailable }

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
        int DownloadPercent(ulong id);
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
            internal int Percent = -1;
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
        // Only a combined action in this menu can request activation. A Steam
        // page visit, external subscription or unrelated download never does.
        readonly Dictionary<ulong,Row> requested = new Dictionary<ulong,Row>();
        // A successful individual Enable writes the manifest immediately, but the
        // player can select more rows before starting a single discovery pass.
        readonly HashSet<ulong> pendingReload = new HashSet<ulong>();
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
            requested.Clear();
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
                var row = new Row(pair.Key,found ? mod.Title : pair.Key.ToString(),
                    string.Join(", ",pair.Value),found ? DependencyAction.None : DependencyAction.Unavailable);
                // A native refresh on focus can replace every row mid-download.
                if (found && requested.TryGetValue(row.Id,out var prior))
                {
                    row.Subscription = prior.Subscription;
                    row.Deadline = prior.Deadline;
                    requested[row.Id] = row;
                }
                required.Add(row);
            }
            foreach (var id in requested.Keys.Where(id=>!parents.ContainsKey(id) || !known.ContainsKey(id)).ToArray())
                requested.Remove(id);
            pendingReload.RemoveWhere(id => !parents.ContainsKey(id) || !known.ContainsKey(id));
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
                    if (source.SelectionChanged)
                    {
                        requested.Clear();
                        rescan = true;
                    }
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
                    requested.Remove(row.Id);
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
            if (action == DependencyAction.None && pendingReload.Contains(row.Id)) return DependencyAction.PendingReload;
            if (action != DependencyAction.None) pendingReload.Remove(row.Id);
            if (now < row.Deadline && (action == DependencyAction.Subscribe || action == DependencyAction.Download))
                return DependencyAction.Downloading;
            if (action == DependencyAction.Subscribe || action == DependencyAction.Download)
                requested.Remove(row.Id);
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
                int percent = -1;
                if (row.Subscription != null) nextCheck = now + .15f;
                if (row.Action == DependencyAction.Downloading)
                {
                    nextCheck = now + .15f;
                    percent = source.DownloadPercent(row.Id);
                }
                changed |= row.Percent != percent;
                row.Percent = percent;
                if (previous != row.Action && error) row.Error = false;
                if (row.Action != DependencyAction.None) Rows.Add(row);
                changed |= previous != row.Action || error != row.Error;
            }
            return changed;
        }

        // Keep the same snapshot between redraws. A newly finished download or
        // another discovery must invalidate a press, even if the count is equal.
        internal Row[] EnableCandidates(Row[] previous) => Candidates(previous,DependencyAction.Enable);
        internal Row[] ReloadCandidates(Row[] previous) => Candidates(previous,DependencyAction.PendingReload);

        Row[] Candidates(Row[] previous,DependencyAction action)
        {
            int count = 0;
            foreach (var row in Rows)
            {
                if (row.Action != action) continue;
                if (previous == null || count >= previous.Length || previous[count] != row)
                    return Rows.Where(r => r.Action == action).ToArray();
                count++;
            }
            if (count == 0) return Array.Empty<Row>();
            return count == previous.Length ? previous : previous.Take(count).ToArray();
        }

        internal ReloadPlan EnableAll(Row[] displayed,float now)
        {
            if (displayed == null || displayed.Length == 0 || EnableCandidates(displayed) != displayed) return null;
            // Choose rechecks the native selection and the installation immediately
            // before each write. Leave unsuccessful items available for retry.
            foreach (var row in displayed)
            {
                if (row.Action != DependencyAction.Enable) continue;
                Choose(row,DependencyAction.Enable,now);
            }
            // Include earlier individual choices, without writing them twice.
            return ReloadEnabled(ReloadCandidates(null),now);
        }

        internal ReloadPlan ReloadEnabled(Row[] displayed,float now)
        {
            if (displayed == null || displayed.Length == 0 || ReloadCandidates(displayed) != displayed ||
                query != null || generation < 0) return null;
            var added = new HashSet<ulong>();
            try
            {
                if (source.SelectionChanged) { generation = -1; return null; }
                foreach (var row in displayed)
                {
                    if (!pendingReload.Contains(row.Id)) continue;
                    row.Action = Current(row,now);
                    if (row.Action == DependencyAction.PendingReload) added.Add(row.Id);
                }
            }
            catch (Exception) { Failed(); return null; }
            // Consume once. A failed reload keeps the existing restart fallback.
            foreach (var row in displayed)
                if (added.Contains(row.Id)) row.Action = DependencyAction.Restart;
            pendingReload.ExceptWith(added);
            return added.Count == 0 ? null : new ReloadPlan(known,added);
        }

        // Run only from a settled main menu. Recheck Steam immediately before
        // changing the manifest and consume each request once, even on failure.
        internal ReloadPlan EnableDownloaded(float now)
        {
            if (requested.Count == 0 || query != null || generation < 0) return null;
            HashSet<ulong> added = null;
            foreach (var row in Rows)
            {
                if ((row.Action != DependencyAction.Enable && row.Action != DependencyAction.Restart) ||
                    !requested.Remove(row.Id)) continue;
                try
                {
                    if (source.SelectionChanged) { requested.Clear(); generation = -1; break; }
                    var action = source.Inspect(row.Id);
                    if (action == DependencyAction.Enable)
                    {
                        if (!source.Enable(row.Id)) { row.Error = true; continue; }
                    }
                    else if (action != DependencyAction.None) { nextCheck = now; continue; }
                    // A previously unsubscribed ID can still be in the game's
                    // manifest. It needs discovery but no second manifest write.
                    changedHere.Add(row.Id);
                    row.Action = DependencyAction.Restart;
                    if (added == null) added = new HashSet<ulong>();
                    added.Add(row.Id);
                }
                catch (Exception) { row.Error = true; }
            }
            return added == null ? null : new ReloadPlan(known,added);
        }

        internal void Loaded(ReloadPlan plan)
        {
            changedHere.ExceptWith(plan.Added);
            nextCheck = 0;
        }

        // Rechecking the displayed choice prevents a stale button from silently
        // changing its purpose between drawing and clicking.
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
                    requested[row.Id] = row;
                    row.Deadline = now + Timeout;
                    row.Action = DependencyAction.Checking;
                }
                else if (displayed == DependencyAction.Download)
                {
                    if (!source.Download(row.Id)) row.Error = true;
                    else
                    {
                        requested[row.Id] = row;
                        changedHere.Add(row.Id);
                        row.Deadline = now + 5;
                        row.Action = DependencyAction.Downloading;
                    }
                }
                else if (source.Enable(row.Id))
                {
                    changedHere.Add(row.Id);
                    pendingReload.Add(row.Id);
                    row.Action = DependencyAction.PendingReload;
                }
                else row.Error = true;
                nextCheck = now;
            }
            catch (Exception) { row.Error = true; }
        }
    }
}

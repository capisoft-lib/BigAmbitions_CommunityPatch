using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions.ModsInternal;
using Steamworks.Ugc;

namespace CommunityPatch
{
    internal enum ModState { Pending, Working, Done, Failed }

    // Sample on Unity's main thread. The Steam phase counts completed checks
    // (including disabled subscriptions), the activation phase counts unique mods.
    internal sealed class LoadProgress
    {
        internal sealed class Row
        {
            internal string Name;
            internal ulong WorkshopId;
            internal ModState State;
            internal bool Disabled;
        }

        readonly Dictionary<ulong,Task> checks = new Dictionary<ulong,Task>();
        readonly Dictionary<string,Task> loading = new Dictionary<string,Task>();
        readonly Dictionary<string,Row> byId = new Dictionary<string,Row>();
        readonly HashSet<(string,Type)> present = new HashSet<(string,Type)>();
        Task<List<Item>> subscriptions;
        Task discovery;
        internal readonly List<Row> Rows = new List<Row>();
        internal readonly List<Row> WorkshopRows = new List<Row>();
        internal int Checked { get; private set; }
        internal int Generation { get; private set; }
        internal bool Workshop { get; private set; }
        internal int Completed { get; private set; }
        internal int Focus { get; private set; }
        internal string Activating;
        bool refreshing;
        internal int Percent => Rows.Count == 0 ? 0 : 100 * Completed / Rows.Count;

        internal void Begin(bool reload = false)
        {
            Generation++;
            refreshing = reload;
            Activating = null;
            subscriptions = null;
            discovery = null;
            checks.Clear();
            loading.Clear();
            if (reload)
            {
                foreach (var row in WorkshopRows)
                {
                    row.State = ModState.Pending;
                    row.Disabled = !ModManifest.Contains(row.WorkshopId);
                }
            }
            else WorkshopRows.Clear();
            Checked = 0;
            Workshop = true;
        }

        internal void Discover(Task task) => discovery = task;
        internal void EndReload()
        {
            Activating = null;
            if (refreshing && discovery == null) Workshop = false;
            refreshing = false;
        }
        internal void Subscriptions(Task<List<Item>> task) { if (Workshop) subscriptions = task; }
        internal void Check(ulong id, Task task) { if (Workshop && task != null) checks[id] = task; }
        internal void Load(ModActivationScope scope, DiscoveredModEntry entry, Task task)
        {
            if ((scope == ModActivationScope.Initialization || scope == ModActivationScope.MainMenu)
                && entry?.ModId != null && task != null) loading[entry.ModId] = task;
        }

        internal static string Clean(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            if (name.StartsWith("/") || name.StartsWith("\\") || (name.Length > 2 && name[1] == ':'))
                name = Path.GetFileName(name);
            return name.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
        }

        Row Get(string id, string name, ModState initial)
        {
            if (byId.TryGetValue(id,out var row)) return row;
            row = new Row { Name = Clean(string.IsNullOrWhiteSpace(name) ? id : name), State = initial };
            byId.Add(id,row);
            Rows.Add(row);
            return row;
        }

        internal void Sample(Dictionary<ModActivationScope,List<ActiveModEntry>> active, string problem)
        {
            Rows.Clear();
            byId.Clear();
            Completed = 0;
            Focus = -1;
            if (Workshop)
            {
                // Re-read the final check results even if the last item completed
                // between two redraws. Freeze the first list for the final report.
                if (subscriptions?.Status == TaskStatus.RanToCompletion && subscriptions.Result != null)
                {
                    foreach (var item in subscriptions.Result)
                    {
                        var row = Get(item.Id.ToString(),item.Title,ModState.Pending);
                        row.WorkshopId = item.Id.Value;
                        row.Disabled = !ModManifest.Contains(item.Id);
                        if (checks.TryGetValue(item.Id,out var check))
                            row.State = !check.IsCompleted ? ModState.Working :
                                check.Status == TaskStatus.RanToCompletion ? ModState.Done : ModState.Failed;
                    }
                }
                else if (refreshing) Rows.AddRange(WorkshopRows);
                WorkshopRows.Clear();
                WorkshopRows.AddRange(Rows);
                Checked = 0;
                foreach (var row in WorkshopRows) if (row.State == ModState.Done) Checked++;
                if (discovery?.IsCompleted == true || problem != null)
                {
                    Workshop = false;
                    Rows.Clear();
                    byId.Clear();
                    subscriptions = null;
                    checks.Clear();
                }
            }
            if (!Workshop)
            {
                foreach (var scope in Readiness.Required)
                {
                    if (!ModDiscoveryRegistry.Entries.TryGetValue(scope,out var expected)) continue;
                    present.Clear();
                    if (active.TryGetValue(scope,out var entries))
                        foreach (var entry in entries)
                            if (entry.Instance != null) present.Add((entry.ModId,entry.Instance.GetType()));
                    foreach (var entry in expected)
                    {
                        var row = Get(entry.ModId,entry.ModDisplayName,ModState.Done);
                        if (!present.Contains((entry.ModId,entry.EntryType)))
                            row.State = loading.TryGetValue(entry.ModId,out var task) && !task.IsCompleted
                                ? ModState.Working : ModState.Pending;
                    }
                }
                foreach (var error in ModDiscoveryRegistry.FailedModReasons)
                    Get(error.Key,null,ModState.Failed).State = ModState.Failed;
                foreach (var error in ModLifecycleLoader.FailedModMessages)
                    Get(error.Key,null,ModState.Failed).State = ModState.Failed;
                if (Activating != null && byId.TryGetValue(Activating,out var current) && current.State!=ModState.Done)
                    current.State = ModState.Working;
                if (problem != null)
                {
                    if (byId.TryGetValue(problem,out var bad)) bad.State = ModState.Failed;
                    if (problem=="HGModLoader") Get(problem,problem,ModState.Failed).State = ModState.Failed;
                    foreach (var row in Rows)
                        if (row.State == ModState.Pending) row.State = ModState.Failed;
                }
            }
            int failed = -1, pending = -1;
            for (int i=0;i<Rows.Count;i++)
            {
                switch (Rows[i].State)
                {
                    case ModState.Done: Completed++; break;
                    case ModState.Working: if (Focus < 0) Focus = i; break;
                    case ModState.Failed: if (failed < 0) failed = i; break;
                    default: if (pending < 0) pending = i; break;
                }
            }
            if (failed >= 0 && problem != null)
            {
                Focus = -1;
                Rows.Sort((a,b) => (a.State == ModState.Failed ? 0 : 1).CompareTo(b.State == ModState.Failed ? 0 : 1));
                Focus = 0;
            }
            else if (Focus < 0) Focus = failed >= 0 ? failed : pending;
        }
    }
}

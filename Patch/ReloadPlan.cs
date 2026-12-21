using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions.ModsInternal;
using Localizor;
using UnityEngine;

namespace CommunityPatch
{
    // One click, one pass. Discover new Workshop items first, then retry only
    // startup entries that were missing before the click and use those items.
    internal sealed class ReloadPlan
    {
        internal readonly List<ulong> Added = new List<ulong>();
        internal readonly List<ulong> Dependents = new List<ulong>();

        internal ReloadPlan(Dictionary<ulong,WorkshopMod> mods,HashSet<ulong> activated)
        {
            var parents = new Dictionary<ulong,List<ulong>>();
            foreach (var mod in mods.Values)
                foreach (var child in mod.Children)
                {
                    if (!parents.TryGetValue(child,out var ids)) parents[child] = ids = new List<ulong>();
                    ids.Add(mod.Id);
                }
            var affected = new HashSet<ulong>(activated);
            var queue = new Queue<ulong>(activated);
            while (queue.Count>0)
                if (parents.TryGetValue(queue.Dequeue(),out var ids))
                    foreach (var id in ids)
                        if (affected.Add(id)) queue.Enqueue(id);

            var visited = new HashSet<ulong>();
            void Visit(ulong id)
            {
                if (!affected.Contains(id) || !visited.Add(id)) return;
                if (mods.TryGetValue(id,out var mod))
                    foreach (var child in mod.Children) Visit(child);
                (activated.Contains(id) ? Added : Dependents).Add(id);
            }
            foreach (var id in affected) Visit(id);
        }

        static IEnumerable<(ModActivationScope scope,DiscoveredModEntry entry)> StartupEntries()
        {
            foreach (var scope in Readiness.Required)
                if (ModDiscoveryRegistry.Entries.TryGetValue(scope,out var entries))
                    foreach (var entry in entries) yield return (scope,entry);
        }

        internal static bool References(Type entry,HashSet<string> libraries)
        {
            return entry != null && entry.Assembly.GetReferencedAssemblies().Any(a=>libraries.Contains(a.Name));
        }

        internal static bool Declares(string line,string assembly)
        {
            string value = line.TrimStart();
            if (!value.StartsWith(assembly,StringComparison.OrdinalIgnoreCase)) return false;
            return value.Length==assembly.Length || char.IsWhiteSpace(value[assembly.Length]) ||
                value[assembly.Length]=='(' || value[assembly.Length]==',';
        }

        // Avoid running a mod partway through its first initialization when
        // an explicitly required, directly referenced library is not available.
        // Optional references and private copies must keep the SDK's normal path.
        internal static string MissingRequirement(DiscoveredModEntry entry)
        {
            if (string.IsNullOrEmpty(entry.ModFolder) || entry.EntryType == null) return null;
            var file = new FileInfo(Path.Combine(entry.ModFolder,"REQUIRED_MODS.txt"));
            if (!file.Exists || file.Length>65536 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            var lines = File.ReadAllLines(file.FullName);
            var loaded = new HashSet<string>(AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetName().Name),
                StringComparer.OrdinalIgnoreCase);
            foreach (var reference in entry.EntryType.Assembly.GetReferencedAssemblies())
            {
                var name = reference.Name;
                if (loaded.Contains(name) || !lines.Any(line=>Declares(line,name))) continue;
                if (name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                    File.Exists(Path.Combine(entry.ModFolder,name+".dll")) ||
                    File.Exists(Path.Combine(entry.ModFolder,"Dependencies",name+".dll"))) continue;
                return name;
            }
            return null;
        }

        internal async Task<bool> ApplyAsync(Readiness state)
        {
            var failed = StartupEntries().Where(e => !state.IsActive(e.scope,e.entry)).ToArray();
            var newIds = new HashSet<ulong>(Added.Where(ModManifest.Contains));
            if (newIds.Count != Added.Count) return false;
            var discover = new HashSet<ulong>(newIds);
            foreach (var id in Dependents)
                if (ModManifest.Contains(id) && ModDiscoveryRegistry.FailedModReasons.ContainsKey(id.ToString()) &&
                    !ModDiscoveryRegistry.IsDiscovered(id.ToString())) discover.Add(id);

            Debug.Log("[CommunityPatch] Discovering enabled dependencies " + string.Join(", ",Added));
            await ModDiscoveryRegistry.DiscoverSteamModsByIdsAsync(discover);
            state.Snapshot(null);
            foreach (var id in Added)
            {
                if (!ModManifest.Contains(id) || !ModDiscoveryRegistry.IsDiscovered(id.ToString())) return false;
                state.Progress.Activating = id.ToString();
                await Task.Yield();
                await ModLifecycleLoader.ApplyScopeChangesAsync(new HashSet<ulong>{id},new HashSet<ulong>());
            }

            var keys = new HashSet<string>(Added.Select(id=>id.ToString()));
            var startup = StartupEntries().ToArray();
            var addedEntries = startup.Where(e=>keys.Contains(e.entry.ModId)).ToArray();
            if (addedEntries.Any(e=>!state.IsActive(e.scope,e.entry))) return false;
            var libraries = new HashSet<string>(addedEntries.Select(e=>e.entry.EntryType.Assembly.GetName().Name),
                StringComparer.OrdinalIgnoreCase);
            var retry = Dependents.Where(ModManifest.Contains).Select(id=>id.ToString()).ToList();
            // Local mods have no Workshop ID. Match their existing assembly
            // references, never a title, filename guess or string from a log.
            foreach (var item in failed)
            {
                var entry = item.entry;
                if (ulong.TryParse(entry.ModId,out var id) && !ModManifest.Contains(id)) continue;
                if (!retry.Contains(entry.ModId) && References(entry.EntryType,libraries)) retry.Add(entry.ModId);
            }

            // This is the game's own add-only step used by ApplyScopeChangesAsync.
            // It accepts local keys too and does not unload working mod instances.
            var load = typeof(ModLifecycleLoader).GetMethod("LoadAddedModEntriesForScopeAsync",
                BindingFlags.Static|BindingFlags.NonPublic,null,
                new[]{typeof(ModActivationScope),typeof(HashSet<string>)},null);
            if (load == null || load.ReturnType != typeof(Task)) return false;
            bool attempted = false;
            foreach (var scope in Readiness.Required)
            {
                foreach (var key in retry)
                {
                    if (ulong.TryParse(key,out var id) && !ModManifest.Contains(id)) continue;
                    if (!startup.Any(e=>e.scope == scope && e.entry.ModId == key && !state.IsActive(scope,e.entry))) continue;
                    attempted = true;
                    state.Progress.Activating = key;
                    await Task.Yield();
                    Debug.Log("[CommunityPatch] Retrying " + LoadProgress.Clean(key) + " in " + scope);
                    await (Task)load.Invoke(null,new object[]{scope,new HashSet<string>{key}});
                }
            }
            if (attempted) LocalizorManager.LoadLocalizationTables(false);
            if (retry.Any(key=>ModDiscoveryRegistry.FailedModReasons.ContainsKey(key)) ||
                startup.Any(e=>retry.Contains(e.entry.ModId) && !state.IsActive(e.scope,e.entry))) return false;
            Debug.Log("[CommunityPatch] Enabled dependencies loaded. Related startup entries verified.");
            return true;
        }
    }
}

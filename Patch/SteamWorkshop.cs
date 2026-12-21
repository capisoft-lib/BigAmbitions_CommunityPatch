using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BigAmbitions.ModsInternal;
using Steamworks;
using Steamworks.Data;
using Steamworks.Ugc;

namespace CommunityPatch
{
    // Use the Steam session owned by the game. A collection, blueprint, removed
    // item or requirement for another app must never offer an install action.
    internal sealed class SteamWorkshop : IDependencySource
    {
        const uint Game = 1331550;
        readonly HashSet<ulong> selection = new HashSet<ulong>();

        public bool SelectionChanged => !selection.SetEquals(ModManifest.GetIds());

        static void CheckClient()
        {
            if (!SteamClient.IsValid || !SteamClient.IsLoggedOn || SteamClient.AppId.Value != Game)
                throw new InvalidOperationException("Workshop unavailable");
        }

        public ulong[] EnabledIds()
        {
            selection.Clear();
            selection.UnionWith(ModManifest.GetIds());
            if (selection.Count == 0) return Array.Empty<ulong>();
            CheckClient();
            return selection.Where(id => id != 0 && new Item(id).IsSubscribed).ToArray();
        }

        public async Task<WorkshopMod[]> QueryMods(ulong[] ids)
        {
            CheckClient();
            var files = Array.ConvertAll(ids,id => (PublishedFileId)id);
            var result = await Query.Items.WithFileId(files).AllowCachedResponse(0).WithChildren(true).GetPageAsync(1);
            if (!result.HasValue) throw new InvalidOperationException("Workshop query failed");
            using (var page = result.Value)
            {
                var mods = new List<WorkshopMod>();
                foreach (var item in page.Entries)
                {
                    if (item.Result != Result.OK || item.ConsumerApp.Value != Game || item.IsBanned ||
                        item.Tags == null || !item.HasTag("mod") || string.IsNullOrWhiteSpace(item.Title)) continue;
                    mods.Add(new WorkshopMod(item.Id.Value,LoadProgress.Clean(item.Title),
                        item.Children == null ? Array.Empty<ulong>() : Array.ConvertAll(item.Children,c => c.Value)));
                }
                return mods.ToArray();
            }
        }

        public DependencyAction Inspect(ulong id)
        {
            CheckClient();
            var item = new Item(id);
            if (!item.IsSubscribed) return DependencyAction.Subscribe;
            if (item.IsDownloading || item.IsDownloadPending) return DependencyAction.Downloading;
            if (!item.IsInstalled || !Directory.Exists(item.Directory)) return DependencyAction.Download;
            return ModManifest.Contains(id) ? DependencyAction.None : DependencyAction.Enable;
        }

        public int DownloadPercent(ulong id)
        {
            var item = new Item(id);
            // Facepunch returns 1 for queued items, and 0 if Steam has no size yet.
            if (!item.IsDownloading) return -1;
            float amount = item.DownloadAmount;
            if (amount <= 0 && item.DownloadBytesTotal <= 0) return -1;
            return Math.Min(100,(int)(amount*100));
        }

        internal static string ItemUrl(ulong id) => id == 0 ? null :
            "https://steamcommunity.com/sharedfiles/filedetails/?id=" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);

        internal static void OpenItem(ulong id)
        {
            string url = ItemUrl(id);
            if (url == null) return;
            try
            {
                if (SteamClient.IsValid && SteamUtils.IsOverlayEnabled)
                {
                    SteamFriends.OpenWebOverlay(url);
                    UnityEngine.Debug.Log("[CommunityPatch] Workshop overlay requested for " + url);
                    return;
                }
            }
            catch (Exception ex) { UnityEngine.Debug.LogWarning("[CommunityPatch] Steam overlay unavailable: " + ex.Message); }
            UnityEngine.Application.OpenURL(url);
            UnityEngine.Debug.Log("[CommunityPatch] Workshop browser requested for " + url);
        }

        public Task<bool> Subscribe(ulong id) => new Item(id).Subscribe();
        public bool Download(ulong id) => new Item(id).Download();

        public bool Enable(ulong id)
        {
            // The game mutates its in-memory set before saving it. Restore the
            // actual on-disk state if saving fails. Never load code in this menu.
            try
            {
                if (!ModManifest.Add(id)) return false;
                selection.Add(id);
                return true;
            }
            catch
            {
                ModManifest.ReloadFromDisk();
                throw;
            }
        }
    }
}

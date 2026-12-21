using System;
using System.IO;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions.Mods;
using Localizor.LanguageChangeEvent;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: RegisterModClass(typeof(CommunityPatch.SetupMod))]
[assembly: System.Reflection.AssemblyVersion("1.0.1.0")]

namespace CommunityPatch
{
    [ModEntryOnInitializationLoad]
    public sealed class SetupMod : IModBigAmbitions
    {
        ModContext context;
        string profile;
        Installer installer;
        const string Status = "Capisoft.CommunityPatch.Status";
        static bool offered;
        string current;
        public string[] RelativeAssetBundlePaths => Array.Empty<string>();

        public Task OnLoadAsync(ModContext value)
        {
            if (!Application.isEditor)
            {
                Initialize(value,Application.persistentDataPath,Application.dataPath);
                if (!offered && current == "absent") _ = OfferWhenReady(value);
            }
            return Task.CompletedTask;
        }

        void Initialize(ModContext value, string data, string gameData)
        {
            context = value;
            profile = data;
            try
            {
                if (!Environment.Is64BitProcess || typeof(BigAmbitions.HGModLoader).Module.ModuleVersionId != new Guid("fdedeac4-e1ad-4266-8c1e-57f28d2390d6")
                    || typeof(BigAmbitions.ModsInternal.ModLifecycleLoader).Module.ModuleVersionId != new Guid("02a2a912-f7ba-4dd4-a64a-b4f2cb81147c")
                    || typeof(IModBigAmbitions).Module.ModuleVersionId != new Guid("e3119d2b-c5a0-4932-9aba-f0e453e23ff5"))
                    throw new NotSupportedException("Expected Big Ambitions 3682.");
                var selected = Registration.Preferred(data,Directory.GetParent(gameData).FullName,
                    context.ModId,context.ModRootPath);
                if (selected == null || !string.Equals(selected.Root,Path.GetFullPath(context.ModRootPath),
                    StringComparison.OrdinalIgnoreCase)) return;
                installer = new Installer(gameData,profile,context.ModId,context.ModRootPath);
                var state = installer.Inspect();
                var status = AppDomain.CurrentDomain.GetData(Status) as string;
                if (state == Installer.State.Absent && status == null && !File.Exists(Registration.FileName(profile)))
                    Show("absent");
                else if (state == Installer.State.Installed) Show(status ?? "not_started");
                else if (state == Installer.State.Disabled) Show("inactive");
                else Show("conflict");
            }
            catch (Exception ex) { Failure(ex); }
        }

        async Task OfferWhenReady(ModContext owner)
        {
            try
            {
                float deadline = Time.realtimeSinceStartup + 60;
                do
                {
                    await Task.Yield();
                    if (context != owner || current != "absent" || offered) return;
                    if (SceneManager.GetActiveScene().name == "MainMenu" && Application.isFocused &&
                        HudConfirm.onShow != null && !HudConfirm.isOpen && Offer()) return;
                } while (Time.realtimeSinceStartup < deadline);
            }
            catch (Exception ex) { if (context == owner) Failure(ex); }
        }

        // HudConfirm.Show can silently accept when no presenter exists. Call the
        // presenter's event directly, with no keyboard shortcut to skip the prompt.
        bool Ask(string prefix, Action confirm)
        {
            var present = HudConfirm.onShow;
            if (present == null || HudConfirm.isOpen) return false;
            var owner = context;
            bool closed = false;
            present(new LanguageChangeEventDataHolder { Key = prefix + "_title" },
                    new LanguageChangeEventDataHolder { Key = prefix + "_body" },
                    prefix + "_yes", "cp_later", () => {
                        if (closed || owner == null || context != owner) return;
                        closed = true;
                        confirm();
                    }, () => closed = true, false);
            return HudConfirm.isOpen;
        }

        bool Offer()
        {
            if (current != "absent" || context == null) return false;
            if (!Ask("cp_install",Install)) return false;
            offered = true;
            return true;
        }

        void Install()
        {
            if (current != "absent" && current != "confirm") return;
            try
            {
                installer.Install();
                Debug.Log("[CommunityPatch] Doorstop 4.6.0 installed and verified. Restart via Steam.");
                Show("pending");
                Ask("cp_restart",ExitFromMenu);
            }
            catch (Exception ex) { Failure(ex); }
        }

        void ExitFromMenu()
        {
            if (current != "pending" || Application.isEditor || SceneManager.GetActiveScene().name != "MainMenu") return;
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuController>();
            if (menu != null) menu.ExitGame();
        }

        void Failure(Exception ex)
        {
            Debug.LogError("[CommunityPatch] Setup failed. " + ex.GetBaseException().Message);
            Show(ex is UnauthorizedAccessException ? "denied" : "rejected");
        }

        void Show(string status)
        {
            current = status;
            var options = new ModOptions().AddHeader("cp_status_" + status);
            if (status == "absent")
                options.AddButton("cp_install_title", () => { if (!Offer() && current == "absent") Show("confirm"); });
            else if (status == "confirm")
                options.AddButton("cp_install_yes", Install).AddButton("cp_later", () => Show("absent"));
            else if (status == "inactive" || status == "off")
                options.AddButton("cp_enable", () => Change(true));
            else if (status == "active" || status == "pending" || status == "not_started" || (status == "rejected" && installer != null))
                options.AddButton("cp_disable", () => Change(false));
            OptionsService.Register(context.ModId,options);
        }

        void Change(bool enable)
        {
            try
            {
                installer.Change(enable);
                Show(enable ? "pending" : "off");
            }
            catch (Exception ex) { Failure(ex); }
        }

        public Task OnUnloadAsync()
        {
            OptionsService.RemoveModOptions(context.ModId);
            context = null;
            return Task.CompletedTask;
        }
    }
}

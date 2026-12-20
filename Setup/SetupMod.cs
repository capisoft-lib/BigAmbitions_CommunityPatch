using System;
using System.IO;
using System.Threading.Tasks;
using BAModAPI;
using BigAmbitions.Mods;
using UnityEngine;

[assembly: RegisterModClass(typeof(CommunityPatch.SetupMod))]
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]

namespace CommunityPatch
{
    [ModEntryOnInitializationLoad]
    public sealed class SetupMod : IModBigAmbitions
    {
        ModContext context;
        string profile;
        public string[] RelativeAssetBundlePaths => Array.Empty<string>();

        public Task OnLoadAsync(ModContext value)
        {
            context = value;
            profile = Application.persistentDataPath;
            Show(AppDomain.CurrentDomain.GetData("Capisoft.CommunityPatch.Status") as string ?? "absent");
            return Task.CompletedTask;
        }

        void Show(string status)
        {
            OptionsService.Register(context.ModId, new ModOptions()
                .AddHeader("cp_status_" + status)
                .AddButton("cp_enable", () => Change(true))
                .AddButton("cp_disable", () => Change(false)));
        }

        void Change(bool enable)
        {
            try
            {
                if (enable)
                {
                    VerifiedPackage.Open(context.ModRootPath);
                    Registration.Save(profile, context.ModId, context.ModRootPath);
                }
                else
                {
                    var path = Registration.FileName(profile);
                    if (File.Exists(path)) File.Delete(path);
                }
                Show(enable && AppDomain.CurrentDomain.GetData("Capisoft.CommunityPatch.Status") == null
                    ? "absent" : enable ? "pending" : "off");
            }
            catch (Exception ex)
            {
                Debug.LogError("[CommunityPatch] Registration failed. " + ex.Message);
                Show("rejected");
            }
        }

        public Task OnUnloadAsync()
        {
            OptionsService.RemoveModOptions(context.ModId);
            context = null;
            return Task.CompletedTask;
        }
    }
}

using System;
using System.IO;
using System.Reflection;
using CommunityPatch;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    // Managed entry for the official UnityDoorstop 4.x plugin interface, Windows Mono.
    public static class Entrypoint
    {
        const string Status = "Capisoft.CommunityPatch.Status";
        static bool started;

        public static void Start()
        {
            if (started) return;
            started = true;
            // Do not call Unity native API or Harmony before Unity initializes.
            SceneManager.sceneLoaded += FirstScene;
        }

        static void FirstScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "StartupScene" && scene.name != "MainMenu") return;
            SceneManager.sceneLoaded -= FirstScene;
            Activate(scene.name, Application.persistentDataPath);
        }

        static void Activate(string sceneName, string data)
        {
            var domain = AppDomain.CurrentDomain;
            domain.SetData(Status, "inactive");
            try
            {
                string root = Registration.Resolve(data);
                if (root == null) return;
                var package = VerifiedPackage.Open(root);
                foreach (var a in domain.GetAssemblies())
                {
                    var name = a.GetName().Name;
                    if (name == "CommunityPatch" || name == "CommunityPatch.Harmony")
                        throw new InvalidOperationException("Duplicate package assembly.");
                }
                // Use the exact buffers that were verified, without reopening the files.
                Assembly.Load(package.Harmony);
                var patch = Assembly.Load(package.Patch);
                patch.GetType("CommunityPatch.GameGuard", true).GetMethod("Install",
                    BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { sceneName });
                domain.SetData(Status, "active");
                Debug.Log("[CommunityPatch] Signed guard ready in " + sceneName);
            }
            catch (Exception ex)
            {
                domain.SetData(Status, "rejected");
                Debug.LogError("[CommunityPatch] Early patch unavailable. " + ex.GetBaseException().Message);
            }
        }
    }
}

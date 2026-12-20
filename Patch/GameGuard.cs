using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BigAmbitions;
using BigAmbitions.ModsInternal;
using HarmonyLib;
using Scenes.MainMenu;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: AssemblyVersion("0.1.0.0")]

namespace CommunityPatch
{
    public static class GameGuard
    {
        const string Owner = "capisoft.bigambitions.communitypatch.start";
        static Readiness state;
        static HGModLoader loader;
        static string previous;

        // Resolve every target before installing anything. In particular a confirmation can
        // run long after Load() and its callback can create a copy of the user's save.
        internal static MethodInfo[] Actions()
        {
            var transition = typeof(LoadGame).GetNestedTypes(BindingFlags.NonPublic)
                .Concat(new[]{typeof(LoadGame)})
                .SelectMany(t => t.GetMethods(AccessTools.allDeclared))
                .Single(m => m.Name.StartsWith("<Load>g__LoadTransition|", StringComparison.Ordinal));
            return new[] {
                Target(typeof(LoadGame), "Load"), transition,
                Target(typeof(MainMenuController), "NewGame"),
                Target(typeof(MainMenuController), "StartNewGame")
            };
        }

        internal static MethodInfo[] Jobs() => new[] {
            Target(typeof(HGModLoader), "InitializeMods"),
            Target(typeof(ModDiscoveryRegistry), "DiscoverAllModsAsync"),
            Target(typeof(ModDiscoveryRegistry), "DiscoverSteamModsByIdsAsync"),
            Target(typeof(ModLifecycleLoader), "ApplyScopeChangesAsync")
        };

        static MethodInfo Target(Type type, string name) =>
            type.GetMethods(AccessTools.allDeclared).Single(m => m.Name == name);

        public static void Install(string initialScene)
        {
            if (state != null) return;
            // The private session fields and compiler-generated confirmation are build-specific.
            if (typeof(HGModLoader).Module.ModuleVersionId != new Guid("fdedeac4-e1ad-4266-8c1e-57f28d2390d6")
                || typeof(ModLifecycleLoader).Module.ModuleVersionId != new Guid("02a2a912-f7ba-4dd4-a64a-b4f2cb81147c")
                || typeof(BAModAPI.IModBigAmbitions).Module.ModuleVersionId != new Guid("e3119d2b-c5a0-4932-9aba-f0e453e23ff5"))
                throw new NotSupportedException("Unreviewed game build. Expected Big Ambitions 3682.");
            var actions = Actions();
            var jobs = Jobs();
            if (actions.Any(m => m.ReturnType != typeof(void)) || jobs.Any(m => m.ReturnType != typeof(Task)))
                throw new NotSupportedException("Unexpected game API.");
            state = new Readiness();
            var harmony = new Harmony(Owner);
            try
            {
                var guard = new HarmonyMethod(Target(typeof(GameGuard), nameof(Allow))) { priority = Priority.First };
                var observe = new HarmonyMethod(Target(typeof(GameGuard), nameof(Observe)));
                foreach (var action in actions) harmony.Patch(action, prefix: guard);
                foreach (var job in jobs) harmony.Patch(job, postfix: observe);
                SceneManager.sceneLoaded += OnScene;
                if (initialScene == "MainMenu") AttachMenu();
            }
            catch
            {
                SceneManager.sceneLoaded -= OnScene;
                harmony.UnpatchAll(Owner);
                state = null;
                throw;
            }
        }

        static void Observe(Task __result) => state.Track(__result);

        static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainMenu") AttachMenu();
        }

        static void AttachMenu()
        {
            previous = null;
            loader = UnityEngine.Object.FindObjectOfType<HGModLoader>();
            var controller = UnityEngine.Object.FindObjectOfType<MainMenuController>();
            if (controller == null) return;
            if (!controller.GetComponent<MenuStatus>()) controller.gameObject.AddComponent<MenuStatus>();
        }

        static bool Allow()
        {
            // Always sample again on an actual click, even during the UI's refresh interval.
            return Inspect(out _) == GateState.Ready;
        }

        internal static GateState Inspect(out string problem)
        {
            GateState result;
            try
            {
                if (loader == null) loader = UnityEngine.Object.FindObjectOfType<HGModLoader>();
                result = state.Inspect(loader);
                problem = state.Problem;
            }
            catch (Exception ex)
            {
                result = GateState.Failed;
                problem = ex.GetType().Name;
            }
            string message = result.ToString() + " " + problem;
            if (previous != message)
            {
                previous = message;
                Debug.Log("[CommunityPatch] " + message);
            }
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BigAmbitions;
using BigAmbitions.ModsInternal;
using HarmonyLib;
using Scenes.MainMenu;
using UnityEngine;
using UnityEngine.SceneManagement;
using BAModAPI;
using Steamworks.Ugc;

[assembly: AssemblyVersion("1.0.1.0")]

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

        internal static MethodInfo[] ProgressTargets()
        {
            var steam = typeof(ModDiscoveryRegistry).Assembly.GetType("BigAmbitions.ModsInternal.SteamModDownloader",true);
            return new[] { Target(steam,"GetSubscribedModItems"), Target(steam,"EnsureModInstalled"),
                Target(typeof(ModLifecycleLoader),"TryLoadDiscoveredEntryAsync") };
        }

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
                foreach (var job in jobs)
                    if (job.DeclaringType == typeof(ModDiscoveryRegistry))
                        harmony.Patch(job, prefix: Hook(nameof(Begin)), postfix: Hook(nameof(Discover)));
                    else harmony.Patch(job, postfix: observe);
                var progress = ProgressTargets();
                harmony.Patch(progress[0],postfix: Hook(nameof(Subscriptions)));
                harmony.Patch(progress[1],postfix: Hook(nameof(Check)));
                harmony.Patch(progress[2],prefix: Hook(nameof(WaitForRequirements)),postfix: Hook(nameof(Load)));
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
        static HarmonyMethod Hook(string name) => new HarmonyMethod(Target(typeof(GameGuard),name));
        internal static bool Reloading { get; private set; }
        static void Begin()
        {
            // A button click has already reset the report before the first await.
            if (!Reloading) state.Progress.Begin();
        }
        internal static void Reload(DependencyAdvisor advisor,ReloadPlan plan)
        {
            if (Reloading) return;
            Reloading = true;
            state.Progress.Begin(reload:true);
            Observe(ReloadAsync(advisor,plan));
        }
        static async Task ReloadAsync(DependencyAdvisor advisor,ReloadPlan plan)
        {
            try
            {
                // Register one guard job across discovery, activation and retries,
                // including the frames between native asynchronous operations.
                await Task.Yield();
                await Task.Yield();
                if (await plan.ApplyAsync(state)) advisor.Loaded(plan);
                else Debug.LogWarning("[CommunityPatch] Some dependencies still require a restart.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CommunityPatch] Reload failed. Restart required. " + ex.GetBaseException().Message);
            }
            finally
            {
                state.Progress.EndReload();
                Reloading = false;
            }
        }
        static void Discover(Task __result) { Observe(__result); state.Progress.Discover(__result); }
        static void Subscriptions(Task<List<Item>> __result) => state.Progress.Subscriptions(__result);
        static void Check(ulong itemId,Task __result) => state.Progress.Check(itemId,__result);
        static float nextRepaint;
        static bool WaitForRequirements(ModActivationScope scope,DiscoveredModEntry discoveredEntry,ref Task __result)
        {
            if (Application.isEditor || discoveredEntry == null || !Readiness.Required.Contains(scope)) return true;
            try
            {
                string missing = ReloadPlan.MissingRequirement(discoveredEntry);
                if (missing == null) return true;
                // Leave this entry inactive. The readiness check will report it,
                // and the native loader can make its first attempt after activation.
                Debug.Log("[CommunityPatch] Waiting for " + missing + " before initializing " +
                    LoadProgress.Clean(discoveredEntry.ModId));
                __result = Task.CompletedTask;
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CommunityPatch] Could not inspect declared requirements: " + ex.GetType().Name);
                return true;
            }
        }
        static void Load(ModActivationScope scope,DiscoveredModEntry discoveredEntry,ref Task __result)
        {
            state.Progress.Load(scope,discoveredEntry,__result);
            // Let Unity draw between batches of synchronous callbacks. Only yield
            // after a completed entry, never defer City or insert a timed delay.
            if (Application.isEditor || (scope != ModActivationScope.Initialization && scope != ModActivationScope.MainMenu)
                || __result?.Status != TaskStatus.RanToCompletion || Time.realtimeSinceStartup < nextRepaint
                || System.Threading.SynchronizationContext.Current?.GetType().Name != "UnitySynchronizationContext") return;
            nextRepaint = Time.realtimeSinceStartup + 1f/60;
            __result = Repaint();
        }
        static async Task Repaint() { await Task.Yield(); }
        internal static LoadProgress Snapshot(string problem) => state.Snapshot(problem);
        internal static string FailureKey => state.FailureKey;
        internal static void Accept(string displayed)
        {
            if (Inspect(out _) == GateState.Failed && state.Accept(displayed))
                Debug.Log("[CommunityPatch] Player acknowledged the current mod failures.");
        }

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
            var result = Inspect(out _);
            return result == GateState.Ready || result == GateState.Acknowledged;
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

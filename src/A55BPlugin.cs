// The BepInEx plugin that makes the game load A55BEvictor.Runtime.dll (BepInEx loads only assemblies that hold a plugin), so
// the A-55B prefab's runtime components (A55BSpoilers) bind when Blueprinter loads the bundle. Compiled only into the game
// copy (define A55B_RELEASE, build-a55b-runtime.ps1); the editor copy in the mod folder's Plugins stays BepInEx-free, as the
// SB-3's does. One line at load, nothing per frame (no debug code in what ships).
#if A55B_RELEASE
using BepInEx;
using UnityEngine;

namespace A55BEvictor
{
    // The ID stays (installs and dependencies); the version is A55BBuilder.Version, generated into ReleaseInfo by the build.
    // Blueprinter 2.2.0 or later (game 0.35; a version-bound dependency is a hard dependency): BepInEx refuses to load us on an
    // older Blueprinter, with a line in its log, instead of the bundle failing at load.
    [BepInPlugin("evictor.a55b", "A-55B Evictor runtime", ReleaseInfo.Version)]
    [BepInDependency("com.nikkorap.blueprinter", "2.2.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        void Awake() { Logger.LogInfo("A-55B Evictor runtime " + ReleaseInfo.Version + " loaded."); }

        // Game 0.35: rebuild the A-55B's default loadout once Blueprinter has put it in the encyclopedia (A55BCompat). Checked
        // every 2 s (a reflection walk of the encyclopedia's aircraft list); after that only a reloaded definition does any work.
        // Also the physical HUD extras (the AB-4's), so the 0.35 boot hides and starts the physical HUD (A55BCompat.FillPhysicalHudExtras).
        // 2026-12-18 (code review): the encyclopedia is read through its loader (no "not preloaded" error before the menu has
        // loaded it); once both jobs are done the poll only asks A55BCompat.EncyclopediaUnchanged (encyclopedia, list length, our
        // definition's parameters) and runs them again when something changed; a job that throws is retried, and only after
        // MaxFailures throws in a row is it given up, with one warning.
        const int MaxFailures = 3;
        float nextLoadoutCheck; int loadoutFailures, hudExtrasFailures; bool loadoutDone, hudExtrasDone;
        void Update()
        {
            if (Time.unscaledTime < nextLoadoutCheck) return;
            nextLoadoutCheck = Time.unscaledTime + 2f;
            bool loadoutLive = loadoutFailures < MaxFailures, hudLive = hudExtrasFailures < MaxFailures;
            if (!loadoutLive && !hudLive) { enabled = false; return; }
            if ((loadoutDone || !loadoutLive) && (hudExtrasDone || !hudLive))
            {
                bool unchanged;
                try { unchanged = A55BCompat.EncyclopediaUnchanged(); } catch (System.Exception) { unchanged = false; }
                if (unchanged) return;
            }
            if (loadoutLive)
                try { loadoutDone = A55BCompat.ApplyDefaultLoadout(); loadoutFailures = 0; }
                catch (System.Exception e)
                {
                    loadoutDone = false;
                    if (++loadoutFailures >= MaxFailures) Logger.LogWarning("A-55B 0.35 default loadout failed: " + e.Message);
                }
            if (hudLive)
                try { hudExtrasDone = A55BCompat.FillPhysicalHudExtras(); hudExtrasFailures = 0; }
                catch (System.Exception e)
                {
                    hudExtrasDone = false;
                    if (++hudExtrasFailures >= MaxFailures) Logger.LogWarning("A-55B 0.35 physical HUD extras failed: " + e.Message);
                }
            if ((loadoutDone || loadoutFailures >= MaxFailures) && (hudExtrasDone || hudExtrasFailures >= MaxFailures))
                try { A55BCompat.RememberEncyclopedia(); } catch (System.Exception) { }
        }
    }
}
#endif

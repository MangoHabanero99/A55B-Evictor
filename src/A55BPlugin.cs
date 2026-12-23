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
        // TFR height (evictor.a55b.cfg, or the in-game Configuration Manager): taken at once, also while the TFR flies
        void Awake()
        {
            var height = Config.Bind("Terrain following", "Height", 25, new BepInEx.Configuration.ConfigDescription(
                "Height over the ground the terrain following holds, in metres. Hold Flight Assist to switch it on and off.",
                new BepInEx.Configuration.AcceptableValueList<int>(25, 50, 75)));
            A55BTfr.ClearanceMetres = height.Value;
            height.SettingChanged += (s, e) => A55BTfr.ClearanceMetres = height.Value;
            // the big screens' look (A55BScreens.DefaultLook): taken at once, also in flight
            var look = Config.Bind("Cockpit", "Display look", "A-55B", new BepInEx.Configuration.ConfigDescription(
                "Look of the engine, radar and stores screens. A-55B: the aircraft's own sharp pages. Default: the plainer look, with the game's own dials and radar.",
                new BepInEx.Configuration.AcceptableValueList<string>("A-55B", "Default")));
            A55BScreens.DefaultLook = look.Value == "Default";
            look.SettingChanged += (s, e) => A55BScreens.DefaultLook = look.Value == "Default";
            // the stock shared with the SFB-81 (A55BSupply): from the next mission on
            var share = Config.Bind("Aircraft stock", "Share with SFB-81", true,
                "The A-55B and the SFB-81 share one stock of aircraft: an SFB-81 built or returned can be flown as either. Off: each has its own, and in a mission that stocks only SFB-81s there are no A-55Bs in stock. Takes effect when the next mission starts. In multiplayer the host's setting counts.");
            A55BSupply.Share = share.Value;
            share.SettingChanged += (s, e) => A55BSupply.Share = share.Value;
            Logger.LogInfo("A-55B Evictor runtime " + ReleaseInfo.Version + " loaded.");
        }

        // Game 0.35: rebuild the A-55B's default loadout once Blueprinter has put it in the encyclopedia (A55BCompat). Checked
        // every 2 s (a reflection walk of the encyclopedia's aircraft list); after that only a reloaded definition does any work.
        // Also the physical HUD extras (the AB-4's), so the 0.35 boot hides and starts the physical HUD (A55BCompat.FillPhysicalHudExtras).
        // 2026-12-18 (code review): the encyclopedia is read through its loader (no "not preloaded" error before the menu has
        // loaded it); once both jobs are done the poll only asks A55BCompat.EncyclopediaUnchanged (encyclopedia, list length, our
        // definition's parameters) and runs them again when something changed; a job that throws is retried, and only after
        // MaxFailures throws in a row is it given up, with one warning.
        // One line per job; each returns true when nothing is left to do.
        const int MaxFailures = 3;
        sealed class Job { public string name; public System.Func<bool> run; public bool done; public int failures; public bool Live => failures < MaxFailures; }
        readonly Job[] jobs =
        {
            new Job { name = "default loadout", run = A55BCompat.ApplyDefaultLoadout },
            new Job { name = "physical HUD extras", run = A55BCompat.FillPhysicalHudExtras },
            new Job { name = "hit sounds and effects", run = A55BCompat.FillRenamedAssets },
            new Job { name = "empty weapon options", run = A55BCompat.AddEmptyOptions },
            new Job { name = "shaders of the screens' materials", run = A55BCompat.UseGameShaders },
        };
        float nextCheck;
        void Update()
        {
            A55BSupply.Step();   // the stock shared with the SFB-81 (host only)
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 2f;
            bool live = false, settled = true;
            foreach (var job in jobs) { live |= job.Live; settled &= job.done || !job.Live; }
            if (!live) return;
            if (settled)
            {
                bool unchanged;
                try { unchanged = A55BCompat.EncyclopediaUnchanged(); } catch (System.Exception) { unchanged = false; }
                if (unchanged) return;
            }
            settled = true;
            foreach (var job in jobs)
            {
                if (job.Live)
                    try { job.done = job.run(); job.failures = 0; }
                    catch (System.Exception e)
                    {
                        job.done = false;
                        if (++job.failures >= MaxFailures) Logger.LogWarning("A-55B 0.35 " + job.name + " failed: " + e.Message);
                    }
                settled &= job.done || !job.Live;
            }
            if (settled) try { A55BCompat.RememberEncyclopedia(); } catch (System.Exception) { }
        }
    }
}
#endif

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
        // pilot, 2026-12-30: "include a summary in the config saying that both TFR is whatever key you set flight assist to, and dump fuel is whatever key you set toggle engine to". Fixed text, one line a control
        static readonly (string what, string how, string more)[] Controls =
        {
            ("Terrain following (TFR)", "Hold the key you set for Flight Assist", "Switches the TFR on and off. A short press is still flight assist."),
            ("Fuel dump", "Hold the key you set for Toggle Engine", "In flight only: dumps and burns fuel while you hold it, down to 20 % fuel. A short press still switches the engines off."),
        };
        // the in-game Configuration Manager reads these by name
        sealed class ConfigurationManagerAttributes { public bool? ReadOnly; public bool? HideDefaultButton; }

        // TFR height (evictor.a55b.cfg, or the in-game Configuration Manager): taken at once, also while the TFR flies
        void Awake()
        {
            foreach (var (what, how, more) in Controls)
                Config.Bind("Controls", what, how, new BepInEx.Configuration.ConfigDescription("For information, not a setting: the key is set in the game's own controls menu. " + more + " The flight info screen in the cockpit shows the key.",
                    new BepInEx.Configuration.AcceptableValueList<string>(how), new ConfigurationManagerAttributes { ReadOnly = true, HideDefaultButton = true }));
            var height = Config.Bind("Terrain following", "Height", 25, new BepInEx.Configuration.ConfigDescription(
                "Height over the ground the terrain following holds, in metres. Hold Flight Assist to switch it on and off.",
                new BepInEx.Configuration.AcceptableValueList<int>(25, 50, 75)));
            A55BTfr.ClearanceMetres = height.Value;
            height.SettingChanged += (s, e) => A55BTfr.ClearanceMetres = height.Value;
            var voice = Config.Bind("Terrain following", "Voice", true, "On: a voice says TFR on, TFR off and TFR standby. Off: no voice; the three beeps when the terrain following fails stay.");
            A55BTfr.Voice = voice.Value; voice.SettingChanged += (s, e) => A55BTfr.Voice = voice.Value;
            var dumpVoice = Config.Bind("Fuel dump", "Voice", true, "On: a voice says fuel dump on and fuel dump off. Hold the engine key (Toggle Engine) in flight to dump and burn fuel; a short press still switches the engines off.");
            A55BFuelDump.Voice = dumpVoice.Value; dumpVoice.SettingChanged += (s, e) => A55BFuelDump.Voice = dumpVoice.Value;
            // the big screens' look (A55BScreens.DefaultLook): taken at once, also in flight
            var look = Config.Bind("Cockpit", "Display look", "A-55B", new BepInEx.Configuration.ConfigDescription(
                "Look of the engine, radar and stores screens. A-55B: the aircraft's own sharp pages. Default: the plainer look, with the game's own dials and radar.",
                new BepInEx.Configuration.AcceptableValueList<string>("A-55B", "Default")));
            A55BScreens.DefaultLook = look.Value == "Default";
            look.SettingChanged += (s, e) => A55BScreens.DefaultLook = look.Value == "Default";
            // where the A-55B's stock comes from (A55BFactoryStock), as the SB-3's settings: from the next mission on
            const string stock = "Aircraft stock", next = " Takes effect when the next mission starts. In multiplayer the host's setting counts.";
            var on = Config.Bind(stock, "A-55Bs in missions", true, "The main switch. On: each time a factory finishes an SFB-81 Darkreach its side also gets one A-55B, and a mission's starting SFB-81s count the same way. Off: missions give nobody an A-55B, neither players nor the AI, and the settings below do nothing. Free flights, and missions made with A-55Bs in them, always have them." + next);
            A55BFactoryStock.InMissions = on.Value; on.SettingChanged += (s, e) => A55BFactoryStock.InMissions = on.Value;
            foreach (var map in A55BFactoryStock.Maps)
            {
                var who = Config.Bind(stock, map.name, map.sides, new BepInEx.Configuration.ConfigDescription("Which side's factories supply A-55Bs on this map. A side with no SFB-81 factory in the mission gets none either way. Free flights are not affected." + next,
                    new BepInEx.Configuration.AcceptableValueList<string>(A55BFactoryStock.Both, A55BFactoryStock.Bdf, A55BFactoryStock.Pala, A55BFactoryStock.None)));
                map.sides = who.Value; who.SettingChanged += (s, e) => map.sides = who.Value;
            }
            // our own RWR light and lock tone, as the SB-3's settings (pilot, 2026-12-28): taken at once
            var rwrLight = Config.Bind("Radar warning (RWR)", "Dash light", true, "Off: the RWR light on the A-55B's dash stays dark when a radar finds or locks you.");
            var rwrVolume = Config.Bind("Radar warning (RWR)", "Lock tone volume", 100, new BepInEx.Configuration.ConfigDescription(
                "Loudness in percent of the A-55B's own pulsing tone while a radar has you locked. 0 is silent, 100 is normal, 200 is twice as loud. The game's own warnings are not changed.",
                new BepInEx.Configuration.AcceptableValueRange<int>(0, 200)));
            void Rwr() { A55BCockpit.RwrLight = rwrLight.Value; A55BCockpit.RwrVolume = rwrVolume.Value / 100f; }
            Rwr(); rwrLight.SettingChanged += (s, e) => Rwr(); rwrVolume.SettingChanged += (s, e) => Rwr();
            Logger.LogInfo("A-55B Evictor runtime " + ReleaseInfo.Version + " loaded.");
        }

        // What has to wait until Blueprinter has put the A-55B in the encyclopedia (A55BCompat). Checked
        // every 2 s (a reflection walk of the encyclopedia's aircraft list); after that only a reloaded definition does any work.
        // Also the aircraft's own HUD prefabs, flat and 3D (A55BHud).
        // 2026-12-18 (code review): the encyclopedia is read through its loader (no "not preloaded" error before the menu has
        // loaded it); once the jobs are done the poll only asks A55BCompat.EncyclopediaUnchanged (encyclopedia, list length, our
        // definition's parameters) and runs them again when something changed; a job that throws is retried, and only after
        // MaxFailures throws in a row is it given up, with one warning.
        // One line per job; each returns true when nothing is left to do.
        const int MaxFailures = 3;
        sealed class Job { public string name; public System.Func<bool> run; public bool done; public int failures; public bool Live => failures < MaxFailures; }
        readonly Job[] jobs =
        {
            new Job { name = "mount names", run = A55BCompat.FixMountNames },
            new Job { name = "own HUD", run = A55BHud.GiveOwn },
            new Job { name = "hit sounds and effects", run = A55BCompat.FillRenamedAssets },
            new Job { name = "stacked loads", run = A55BPackStacks.Make },
            new Job { name = "shaders of the screens' materials", run = A55BCompat.UseGameShaders },
            new Job { name = "loading pictures' side", run = A55BLoadingSide.Put },
            new Job { name = "look ahead", run = A55BCompat.LookAhead },
        };
        float nextCheck;
        void Update()
        {
            A55BView.Wake();
            A55BFactoryStock.Step();   // one A-55B for each SFB-81 a factory finishes (host only)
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

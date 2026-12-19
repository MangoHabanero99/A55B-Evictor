// A-55B boot-up (game 0.35; pilot, 2026-12-17: "Ask sb3 chat how it designed boot up sequence for sb3 and then design one for
// a55b"). The game's own 0.35 boot, as the SB-3's (docs/sb3-boot-sequence-design.md, editor SuperBuccaneerBoot.cs): a stock
// BootHandler on the tac screen holds the ignition off at a landed cockpit spawn, shows the title and "> WAITING FOR THROTTLE
// INPUT", and on the first throttle input turns the ignition on, types the boot text over the stock boot time, starts the HUD at the
// {hud_start} line, then pulses each boot screen on and lets target selection resume (BootHandler.IsBooting).
// The A-55B differs from the SB-3 in one way: its tac screen is the AB-4's stock prefab (Cockpit.tacScreenUIPrefab), which we
// do not own, and A55BScreens draws every face from a canvas of its own. So the boot is set up at runtime by A55BScreens when the
// game spawns the tac screen (A55BScreens.BootSetup): the AB-4 screen's own BootHandler is taken over if it has one, otherwise one
// is added (with a TacScreenAudioSource if none is registered); its title, text, title bar and video image are ours, over the
// centre face; its boot screens are our five faces; its sequence is built from BootLines below (the AB-4's sounds and video are
// kept when it has them: stock assets used at runtime, nothing shipped).
// The cockpit follows the boot through Phase (A55BCockpit's lamps): cold and dark, a 1 s lamp test at ignition, then normal.
// Boot text: one line per element, (type 0 INSTANTANEOUS / 1 LINE_BY_LINE, weight, text); the weights share the stock boot time. The game
// fills {platform_name} {player_name} {map_name} {faction} {hardpoint_status} {radar_status} {designator_status} {jammer_status}
// {new_line} and starts the HUD at {hud_start}. No {jammer_status}: the A-55B carries no jammer (its ECM pods were removed).
// One log line per spawn, nothing per frame.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BBoot
    {
        // 2026-12-17 restyled after the stock KR-67 Ifrit boot (the pilot's clip, read by the SB-3 session): black screen, a white
        // title in a thin white box at the top left ("<OS> 0.35rc1 / LOADING <platform>.<ext>"), the aircraft's wireframe turntable
        // (A55BScreens.bootVideo, a55b_boot_video.py) above white, bottom-anchored text that scrolls up, "> " section headers ruled
        // underneath, a status column with the statuses in green.
        public const string Title = "EVX_OS 0.35rc1 / LOADING {platform_name}.evprf";
        // 2026-12-17 (pilot: "just make the boot sequence match the time length that stock planes do"; it was 9 s, the SB-3's length):
        // the text and video times are the stock tac screen's own BootHandler values (A55BScreens.BootSetup reads them from the AB-4's
        // handler before replacing it), else the game's defaults below (0.35 IL, BootHandler..ctor). The game spreads the elements'
        // weights over bootSequenceTime (ProcessBootSequence); our clip is played over the video time (VideoPlayer.playbackSpeed)
        public const float StockTextSeconds = 7f, StockVideoSeconds = 5f;
        public const float LampTestSeconds = 1f;      // every cockpit lamp lit for this long once the ignition is on
        // a plain "OK": the game replaces every "OK" in the boot text with its themed green "<b><color=#..>OK</color></b>"
        // (0.35 IL, ProcessBootSequence), and {hud_start} with nothing, so a line that starts the HUD writes its own OK too
        const string Ok = "OK";
        const string Column = "<pos=62%>";                         // the status column (the log is on the narrow left face)
        // 0.35 IL (ProcessBootSequence / ShowBootSequenceInner), pilot's screenshot 2026-12-17 ("Nothing else appears except this first
        // row"): {new_line} is NOT a line break. The game replaces it with a bold rule of 100 em dashes, the stock rule under each
        // header; lines break on a real '\n', and a LINE_BY_LINE element reveals one '\n'-line at a time. (Joined by {new_line},
        // every item ran on one line behind a rule and was cut off at the face's edge.)
        static string Header(string text) => "> " + text + "\n{new_line}";
        // the items under a header, one '\n' line each, indented two (non-breaking) spaces as on the stock screens
        static string Items(params string[] lines) => "\u00A0\u00A0" + string.Join("\n\u00A0\u00A0", lines);
        // 2026-12-17, second pass after the pilot ("look at the stock video ... you're missing a lot of the visual work"): indented
        // items, the stock's fuller navigation section and its closing "> Program ... exited with code 0" line; the HUD starts at the
        // NAV SYSTEM status, as the stock HUD comes up while the navigation lines run.
        public static readonly (int type, float weight, string text)[] BootLines =
        {
            (0, .3f,  Header("Performing systems checks")),
            (1, 1.7f, Items("ENGINES" + Column + Ok, "WING SWEEP" + Column + Ok, "WPN SYSTEM" + Column + "{hardpoint_status}",
                            "RADAR" + Column + "{radar_status}", "LSR DESIGNATOR" + Column + "{designator_status}")),
            (0, .3f,  Header("Verifying flight status")),
            (1, 1.1f, Items("Found profile <b>{player_name}.ID</b>", "Connecting to <b>{faction}</b> mesh network", "DATALINK" + Column + Ok)),
            (0, .3f,  Header("Synchronizing navigation system")),
            (1, 1.3f, Items("Loading <b>{map_name}.NAV</b> file", "Validating data integrity", "SUMCHECK" + Column + Ok, "NAV SYSTEM" + Column + Ok + "{hud_start}")),
            (0, .35f, "> Program EVX_BOOT.ks exited with code 0"),
        };

        // ---- the cockpit's boot phase ----
        public const int Ready = 0, Cold = 1, LampTest = 2, Starting = 3;
        static FieldInfo fBooting, fIgnition; static bool looked; static float ignitionAt = -1f;

        /// <summary>Ready unless the game's BootHandler is booting the local aircraft: Cold (ignition off), LampTest (the first
        /// LampTestSeconds after the ignition comes on), Starting (the boot text runs).</summary>
        public static int Phase(Component aircraft)
        {
            if (!looked)
            {
                looked = true;
                var asm = aircraft ? aircraft.GetType().Assembly : null;
                var tBoot = asm?.GetType("BootHandler", false);
                fBooting = tBoot?.GetField("IsBooting", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                fIgnition = aircraft ? FastRead.Up(aircraft.GetType(), "Ignition") : null;
            }
            if (fBooting == null || !FastRead.Bool(fBooting, null)) { ignitionAt = -1f; return Ready; }
            if (!aircraft || !FastRead.Bool(fIgnition, aircraft, true)) { ignitionAt = -1f; return Cold; }
            if (ignitionAt < 0f) ignitionAt = Time.time;
            return Time.time - ignitionAt < LampTestSeconds ? LampTest : Starting;
        }
    }
}

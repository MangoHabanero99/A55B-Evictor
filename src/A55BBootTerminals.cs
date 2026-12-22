// The boot-up's side terminals (pilot, 2026-12-21: "redesign the boot up sequence to have misc terminal text appear on the screens
// where currently nothing is happening"). The centre screen has the wireframe and the left one the game's own boot log; these are
// the lower, the right and the top screen, black until then. Text only, no Unity types (tfr-sim previews it); drawn by
// A55BScreens.BootTerminals. They run over the stock boot time and end with it, so the boot is no longer than before.
// One table a screen, one line an entry: time weight, text. In the text:
//   "name|OK"   the part after | goes to the status column, green (WARN amber)
//   "name|%"    a progress bar that fills over the line's time, then OK
//   "#n"        n lines of memory dump, run through quickly
using System;
using System.Collections.Generic;
using System.Text;

namespace A55BEvictor
{
    internal static class A55BBootTerminals
    {
        public const int Lower = 0, Right = 1, Top = 2;
        public static readonly string[] Titles = { "NAV / TERRAIN  tty2", "AIRFRAME / STORES  tty3", null };
        public static readonly int[] Rows = { 19, 24, 2 }, Columns = { 48, 48, 42 };   // lines shown; characters a line holds
        public static string Green = "#5CF58C";   // the player's HUD colour when it is not the stock green (A55BScreensTheme)
        const string Amber = "#FFB82E", Grey = "#8FA39A";

        static readonly (float weight, string text)[][] Script =
        {
            new[]
            {
                (.5f, "$ modprobe radar_nav tfr_core"), (.4f, "[0.004] radar_nav: 2 antennas found"), (.4f, "[0.011] tfr_core: dual channel, cross check|OK"),
                (.3f, "$ memtest /dev/navram"), (.8f, "#9"), (.4f, "navram 65536K tested, 0 errors|OK"),
                (.4f, "$ ins --align --fast"), (.5f, "gyro X  drift 0.002 deg/h|OK"), (.4f, "gyro Y  drift 0.003 deg/h|OK"), (.4f, "gyro Z  drift 0.002 deg/h|OK"), (1.1f, "coarse align|%"),
                (.4f, "$ mount -r /dev/tape0 /terrain"), (1.6f, "terrain tiles|%"), (.4f, "obstacle file: masts, towers, lines|OK"),
                (.4f, "$ radalt --selftest"), (.4f, "beam 1  0.0 m|OK"), (.4f, "beam 2  0.0 m|OK"), (.7f, "#6"),
                (.4f, "$ tfrd --clearance 25,50,75"), (.4f, "set heights loaded|OK"), (.4f, "fly-up channel armed|OK"), (.4f, "stick override|OK"), (.4f, "tfrd: standing by for pilot|OK"),
                (.5f, "map server listening|OK"), (.4f, "$ exit"),
            },
            new[]
            {
                (.5f, "$ bitd --all --verbose"), (.4f, "[0.002] bus A 1553B, 31 terminals|OK"), (.4f, "[0.006] bus B 1553B, 31 terminals|OK"),
                (.4f, "$ hydctl status"), (.4f, "system 1  3000 psi|OK"), (.4f, "system 2  2990 psi|OK"), (.4f, "utility   3010 psi|OK"),
                (.4f, "$ wingctl --sweep-check"), (1.2f, "sweep actuators|%"), (.4f, "pivot pins L / R locked|OK"), (.4f, "flap and slat interlock|OK"),
                (.3f, "$ dump /dev/smsram"), (.9f, "#10"),
                (.4f, "$ smsd --inventory"), (.4f, "forward bay doors L / R|OK"), (.4f, "main bay doors|OK"), (.4f, "wing pylons 1-8|OK"), (.4f, "release circuits safe|OK"),
                (1.1f, "squib continuity|%"), (.4f, "$ capsuled --check"), (.4f, "separation charges safe|OK"), (.4f, "capsule rocket, parachutes|OK"), (.4f, "oxygen 1800 psi|OK"),
                (.5f, "strain gauges zeroed|OK"), (.4f, "$ exit"),
            },
            new[]
            {
                (1f, "CMDS SELF TEST|%"), (.5f, "FLARE MAGAZINES|OK"), (.6f, "PWR BUS 28V DC / 115V AC|OK"), (1f, "LASER CODE 1688 LOADED|OK"), (1.1f, "WEAPON DATA LINK|%"),
                (.6f, "GUN SAFETY PIN|OK"), (.6f, "MASTER ARM SAFE|OK"), (1f, "DISPLAY DIMMING|%"), (.6f, "ALL STATIONS REPORT|OK"),
            },
        };

        static readonly float[] total = new float[Script.Length]; static readonly StringBuilder text = new StringBuilder(4096); static readonly List<string> shown = new List<string>();

        /// <summary>What a screen shows. at: 0..1 of the boot, below 0 while it waits for the throttle; blink: the cursor is lit.</summary>
        public static string Text(int screen, float at, bool blink)
        {
            string cursor = blink ? "_" : "\u00A0";
            if (at < 0f) return Wrap(screen == Top ? "STANDBY" + cursor : "> standby" + cursor);
            var lines = Script[screen];
            if (total[screen] == 0f) foreach (var l in lines) total[screen] += l.weight;
            float now = Math.Min(1f, at) * total[screen], t = 0f; shown.Clear(); bool typing = false;
            for (int i = 0; i < lines.Length && t <= now; i++)
            {
                float part = Math.Min(1f, (now - t) / lines[i].weight); t += lines[i].weight; string s = lines[i].text;
                if (s[0] == '#')
                {
                    int n = int.Parse(s.Substring(1)), upTo = Math.Min(n, 1 + (int)(part * n));
                    for (int k = 0; k < upTo; k++) shown.Add(Dump(screen * 100 + i, k));
                }
                else if (s[0] == '$')
                {
                    // a command is typed, a character at a time, in the first half of its time
                    int n = Math.Min(s.Length, 1 + (int)(part * 2f * s.Length)); typing = n < s.Length;
                    shown.Add(typing ? s.Substring(0, n) + cursor : s);
                }
                else shown.Add(Line(s, part, Columns[screen]));
            }
            text.Length = 0;
            int first = Math.Max(0, shown.Count - Rows[screen] + (screen == Top ? 0 : 1));
            for (int i = first; i < shown.Count; i++) { if (i > first) text.Append('\n'); text.Append(shown[i]); }
            if (screen != Top && !typing) text.Append('\n').Append(cursor);
            return Wrap(text.ToString());
        }
        static string Wrap(string s) => "<mspace=0.56em>" + s + "</mspace>";

        const int StatusWidth = 6, BarWidth = 14;
        static string Line(string s, float part, int columns)
        {
            int bar = s.IndexOf('|'); if (bar < 0) return s;
            string name = s.Substring(0, bar), status = s.Substring(bar + 1);
            if (status == "%" && part < 1f)
            {
                int full = (int)(part * BarWidth), percent = (int)(part * 100f);
                return Pad(name, columns - BarWidth - 7) + "[" + new string('#', full) + new string('.', BarWidth - full) + "]" + percent.ToString().PadLeft(3) + "%";
            }
            if (status == "%") status = "OK";
            // the status comes a moment after the name
            return part < .5f ? name : Pad(name, columns - StatusWidth) + "<color=" + (status == "WARN" ? Amber : Green) + ">" + status + "</color>";
        }
        static string Pad(string s, int width) => s.Length >= width - 1 ? s + " " : s + " " + new string('.', width - s.Length - 2) + " ";

        // a line of a memory dump: made up, but the same every time
        static string Dump(int seed, int row)
        {
            var b = new StringBuilder("<color=" + Grey + ">"); b.Append((0x4000 + seed * 0x140 + row * 12).ToString("X6")).Append("  ");
            uint h = (uint)(seed * 7919 + row * 104729 + 1);
            for (int i = 0; i < 12; i++) { unchecked { h ^= h << 13; h ^= h >> 17; h ^= h << 5; } b.Append((h & 0xff).ToString("X2")).Append(i == 5 ? "  " : " "); }
            return b.Append("</color>").ToString();
        }
    }
}

// The screens' pages in the SB-3's look (pilot, 2026-12-21: "Keep the same layout for the main screen we have but update the look to
// match the updates we did to the SB-3"): thin green lines on black, filled arcs, amber and red only for warnings. Each panel is laid
// out as the screen it replaces and only draws what it is given; A55BScreensPages.cs reads the game for them. The aircraft drawing on
// the health screen stays the damage panel's own (pilot: "DONT change the ... damage layout we design ... the drawing i mean").
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace A55BEvictor
{
    // a 270 degree dial, open at the bottom, its name in the opening and its reading in the middle (the SB-3 master page's)
    static class A55BDial
    {
        static Vector2 On(Vector2 c, float r, float share) { float a = (-135f + 270f * share) * Mathf.Deg2Rad; return c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r; }
        internal const int ScaleLines = 47, ArcLines = 38;
        internal static void Scale(A55BPage.Strokes s, Vector2 c, float r)
        {
            float k = r / 20f;
            for (int i = 0; i < 36; i++) s.Add(On(c, r, i / 36f), On(c, r, (i + 1.05f) / 36f), .5f);
            for (int i = 0; i <= 10; i++) s.Add(On(c, r, i / 10f), On(c, r + (i % 5 == 0 ? 3.4f : 2f) * k, i / 10f), .5f);
        }
        internal static void Arc(A55BPage.Strokes s, Vector2 c, float r, float share)
        {
            share = Mathf.Clamp01(share); int n = Mathf.CeilToInt(share * 36f); float k = r / 20f;
            for (int i = 0; i < n; i++) s.Add(On(c, r - 2.6f * k, share * i / n), On(c, r - 2.6f * k, Mathf.Min(share, share * (i + 1.06f) / n)), 2.8f * k);
            s.Add(On(c, r - 6.5f * k, share), On(c, r + 1.2f * k, share), 1f * k);
        }
        internal static Color Grade(float share, float amber, float red) => share >= red ? A55BPage.Red : share >= amber ? A55BPage.Amber : A55BPage.Bright;
    }

    // left screen: ENG 1 over ENG 2 (state, thrust, RPM), then HEAT, THROTTLE and POWER
    sealed class A55BEnginePanel
    {
        internal const float Detent = .002f, MilShare = .98f;     // of the throttle where reheat starts
        internal readonly A55BPage page;
        internal float throttle, reheatFrom = .9f, heat, heatShare, power; internal readonly float[] thrust = new float[2], thrustShare = new float[2], rpm = new float[2]; internal readonly string[] state = { "--", "--" };
        readonly A55BPage.Paint[] box = new A55BPage.Paint[2]; readonly A55BPage.Strokes[] arcs = new A55BPage.Strokes[2]; readonly A55BPage.Line[] stateText = new A55BPage.Line[2], thrustText = new A55BPage.Line[2], rpmText = new A55BPage.Line[2];
        readonly Vector2[] thrustAt = new Vector2[2], rpmAt = new Vector2[2]; readonly float[] thrustDrawn = new float[2], rpmDrawn = new float[2]; readonly float radius, heatRadius; readonly Vector2 heatAt;
        readonly A55BPage.Strokes heatArc, level, burn, charge; readonly A55BPage.Line heatText, throttleText, powerText; readonly GameObject mil; float heatDrawn;
        readonly float barTop, barBottom, barWidth, throttleX, powerX, lineAt;

        internal A55BEnginePanel(Transform anchor, Vector2 size, Material text, Material line, float reheat)
        {
            reheatFrom = reheat; page = new A55BPage("A55B engines page", anchor, .001f, size.x * 1000f, size.y * 1000f, text, line); var p = page; var c = p.content; float W = p.W, H = p.H, pad = W * .02f, rowsH = H * .6f, rowH = rowsH / 2f;
            p.Quads(c, "backing", new List<Vector4> { new Vector4(0, 0, W, H) }, 0f, Color.black);
            var scale = new A55BPage.Strokes(p, c, "dials", 5 * A55BDial.ScaleLines, -.4f, A55BPage.Dim); scale.Begin();
            // the engines, a row each: name and state, thrust, RPM (the widths of the screen before)
            float rw = W - 2 * pad, rh = rowH - 2 * pad, tw = rw * .28f, gw = rw * .36f; radius = Mathf.Min(gw * .40f, rh * .39f); float u = radius / 20f;
            for (int e = 0; e < 2; e++)
            {
                float x = pad, y = e * rowH + pad, mid = y + rh / 2f + 1.5f * u; var frame = new List<Vector4>(); A55BPage.Frame(frame, x, y, x + rw, y + rh, .5f); box[e] = p.Quads(c, "engine box " + e, frame, -.4f, A55BPage.Dim);
                p.Text(c, "engine " + e, x + 1f, y + rh * .30f, tw - 1f, rh * .17f, 1, A55BPage.Bright, "ENG " + (e + 1), Mathf.Min(9.6f, rh * .17f)); stateText[e] = p.Text(c, "state " + e, x + 1f, y + rh * .53f, tw - 1f, rh * .13f, 1, A55BPage.Bright, "--", Mathf.Min(8.4f, rh * .148f));
                thrustAt[e] = new Vector2(x + tw + gw / 2f, mid); rpmAt[e] = new Vector2(x + tw + gw * 1.5f, mid);
                thrustText[e] = Dial(c, scale, "THRUST kN", thrustAt[e], radius); rpmText[e] = Dial(c, scale, "RPM", rpmAt[e], radius); arcs[e] = new A55BPage.Strokes(p, c, "engine arcs " + e, 2 * A55BDial.ArcLines, -.5f, A55BPage.Bright);
            }
            // HEAT, THROTTLE, POWER. The letters are as tall as on the game's own panel, which this replaced (pilot, 2026-12-21: "increase the
            // size of the text on the screens to match what it was prior to our changes"): capitals 5.6 to 6.6 mm
            float top = rowsH + pad, bh = H - top - pad, cw = W / 3f; heatRadius = Mathf.Min(cw * .38f, bh * .36f); heatAt = new Vector2(cw * .5f, top + bh / 2f + heatRadius * .08f);
            heatText = Dial(c, scale, "HEAT", heatAt, heatRadius); heatArc = new A55BPage.Strokes(p, c, "heat arc", A55BDial.ArcLines, -.5f, A55BPage.Bright); scale.End();
            float label = Mathf.Min(8.6f, bh * .11f); barTop = top + label * 1.35f; barBottom = top + bh - label * 1.35f; barWidth = Mathf.Min(15f, cw * .27f); throttleX = cw * 1.5f; powerX = cw * 2.5f; lineAt = Mathf.Lerp(barBottom, barTop, reheatFrom);
            var lines = new List<Vector4>();
            foreach (var (name, x) in new[] { ("THROTTLE", throttleX), ("POWER", powerX) })
            {
                p.Text(c, name, x - cw / 2f, top, cw, label * 1.5f, 1, A55BPage.Label, name, label); A55BPage.Frame(lines, x - barWidth / 2f, barTop, x + barWidth / 2f, barBottom, .5f);
                float full = name == "THROTTLE" ? lineAt : barTop;       // 100 % dry sits on the amber line
                for (int i = 0; i <= 10; i++) { float y = Mathf.Lerp(barBottom, full, i / 10f), t = i % 5 == 0 ? 4f : 2.2f; lines.Add(new Vector4(x - barWidth / 2f - 1.5f - t, y - .25f, x - barWidth / 2f - 1.5f, y + .25f)); }
            }
            p.Quads(c, "bars", lines, -.4f, A55BPage.Dim);
            p.Quads(c, "reheat mark", new List<Vector4> { new Vector4(throttleX - barWidth / 2f - 5.5f, lineAt - .4f, throttleX + barWidth / 2f + 3f, lineAt + .4f) }, -.8f, A55BPage.Amber);
            mil = Word(c, "MIL", A55BPage.Amber, (LetterM, -3.5f), (LetterI, 0f), (LetterL, 3.3f)); mil.SetActive(false);
            throttleText = p.Text(c, "throttle value", throttleX - cw / 2f, barBottom + label * .1f, cw, label * 1.5f, 1, A55BPage.Bright, "--", label * 1.12f); powerText = p.Text(c, "power value", powerX - cw / 2f, barBottom + label * .1f, cw, label * 1.5f, 1, A55BPage.Bright, "--", label * 1.12f);
            level = new A55BPage.Strokes(p, c, "throttle level", 1, -.25f, A55BPage.Label); burn = new A55BPage.Strokes(p, c, "reheat level", 1, -.3f, A55BPage.Red); charge = new A55BPage.Strokes(p, c, "power level", 1, -.25f, A55BPage.Label);
        }
        A55BPage.Line Dial(Transform c, A55BPage.Strokes scale, string name, Vector2 at, float r)
        {
            A55BDial.Scale(scale, at, r); page.Text(c, name, at.x - r * 1.3f, at.y + r * .79f, r * 2.6f, r * .34f, 1, A55BPage.Label, name, Mathf.Clamp(r * .386f, 5f, 8.6f), -.3f);
            return page.Text(c, name + " value", at.x - r * .66f, at.y - r * .25f, r * 1.32f, r * .42f, 1, A55BPage.Bright, "--", r * .457f, -.3f);
        }
        // letters as strokes, over filled areas (a glyph cell is opaque black); x -1..1, y -2 top .. 2 bottom
        static readonly Vector4[] LetterM = { new Vector4(-1, 2, -1, -2), new Vector4(-1, -2, 0, .2f), new Vector4(0, .2f, 1, -2), new Vector4(1, -2, 1, 2) }, LetterI = { new Vector4(0, -2, 0, 2) }, LetterL = { new Vector4(-1, -2, -1, 2), new Vector4(-1, 2, 1, 2) };
        GameObject Word(Transform under, string name, Color colour, params (Vector4[] shape, float x)[] letters)
        {
            float room = lineAt - barTop - 1f, y = (barTop + .6f + lineAt - .4f) / 2f, ky = Mathf.Min(1.3f, room * .145f), kx = Mathf.Min(1.3f, (barWidth - 3f) / 10f); int n = 0; foreach (var l in letters) n += l.shape.Length;
            var s = new A55BPage.Strokes(page, under, name, n, -.6f, colour); s.Begin();
            foreach (var (shape, x) in letters) foreach (var b in shape) s.Add(new Vector2(throttleX + (x + b.x) * kx, y + b.y * ky), new Vector2(throttleX + (x + b.z) * kx, y + b.w * ky), .7f);
            s.End(); return s.paint.r.gameObject;
        }

        /// <summary>glide: how far the dials move towards their reading in this frame (1: all the way); words: the texts too.</summary>
        internal void Draw(float glide, bool words)
        {
            var p = page; bool reheat = throttle > reheatFrom + Detent, dry = throttle >= reheatFrom * MilShare && !reheat;
            level.Begin(); Bar(level, throttleX, Mathf.Min(throttle, reheatFrom)); level.End(); charge.Begin(); Bar(charge, powerX, power); charge.End();
            // pilot, 2026-12-21: "red throttle area shouldnt say AB in the top and isntead should fill up as AB goes from 0-100%"
            float lit = reheat ? Mathf.Clamp01((throttle - reheatFrom) / Mathf.Max(.01f, 1f - reheatFrom)) : 0f;
            burn.Begin(); if (reheat) burn.Add(new Vector2(throttleX, lineAt), new Vector2(throttleX, lineAt - lit * (lineAt - barTop - 1f)), barWidth - 2.4f); burn.End();
            if (mil.activeSelf != dry) mil.SetActive(dry);
            heatDrawn += (heatShare - heatDrawn) * glide; heatArc.Begin(); A55BDial.Arc(heatArc, heatAt, heatRadius, heatDrawn); heatArc.End(); var hot = A55BDial.Grade(heatShare, .5f, .8f); p.Colour(heatArc.paint, hot);
            for (int e = 0; e < 2; e++)
            {
                thrustDrawn[e] += (thrustShare[e] - thrustDrawn[e]) * glide; rpmDrawn[e] += (rpm[e] - rpmDrawn[e]) * glide;
                var a = arcs[e]; a.Begin(); A55BDial.Arc(a, thrustAt[e], radius, thrustDrawn[e]); A55BDial.Arc(a, rpmAt[e], radius, rpmDrawn[e]); a.End();
            }
            if (!words) return;
            for (int e = 0; e < 2; e++)
            {
                var colour = state[e] == "INOPERABLE" ? A55BPage.Red : state[e] == "FAULT" ? A55BPage.Amber : A55BPage.Bright; bool well = colour == A55BPage.Bright;
                p.Colour(arcs[e].paint, colour); p.Colour(box[e], well ? A55BPage.Dim : colour); p.Write(stateText[e], state[e], colour);
                p.Write(thrustText[e], thrust[e].ToString("0.0", CultureInfo.InvariantCulture), colour); p.Write(rpmText[e], Percent(rpm[e]), colour);
            }
            p.Write(heatText, heat.ToString("0.0", CultureInfo.InvariantCulture), hot); p.Write(powerText, Percent(power), power < .15f ? A55BPage.Red : power < .3f ? A55BPage.Amber : A55BPage.Bright);
            // pilot, 2026-12-21: "Throttle should also be 0-100%, MIL, then AB": 100 % is full dry power, where reheat starts; then "the AB text for the throttle should also scale 0-100% like it does on the HUD"
            p.Write(throttleText, reheat ? "AB " + Percent(lit) : dry ? "MIL" : Percent(throttle / Mathf.Max(.01f, reheatFrom)), reheat ? A55BPage.Red : dry ? A55BPage.Amber : A55BPage.Bright);
        }
        void Bar(A55BPage.Strokes s, float x, float share) { share = Mathf.Clamp01(share); s.Add(new Vector2(x, barBottom - 1f), new Vector2(x, barBottom - 1f - share * (barBottom - barTop - 2f)), barWidth - 2.4f); }
        static string Percent(float share) => Mathf.RoundToInt(Mathf.Clamp01(share) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
    }

    // health screen: the numbered hardpoint squares over the aircraft drawing, and the stations' boxes under it (the drawing itself is
    // the canvas's, seen through the glass above the boxes)
    sealed class A55BStoresPanel
    {
        internal struct Load { public string store; public int rounds; public bool mounted, unarmed; }     // unarmed: a store without weapons (a pod)
        internal readonly A55BPage page; readonly A55BPage.Paint[] marks, boxes; readonly A55BPage.Line[] loads; readonly Vector4[] squares; readonly int[] stationOf; readonly Load[] shown;
        static readonly Color NoStore = new Color(.16f, .42f, .24f);

        internal A55BStoresPanel(Transform anchor, Vector2 size, Material text, Material line, Rect picture, Rect stores, Vector4[] squares, int[] stationOf, IList<string> names)
        {
            this.squares = squares; this.stationOf = stationOf; page = new A55BPage("A55B stores page", anchor, .001f, size.x * 1000f, size.y * 1000f, text, line); var p = page; var c = p.content; float W = p.W, H = p.H;
            const float under = 4f;      // the glass is laid out 185 mm wide in a 181 mm frame: the black ends under the frame, 82 to 90.5 mm from the middle
            p.Quads(c, "backing", new List<Vector4> { new Vector4(under, H * (stores.y - .003f), W - under, H) }, 0f, Color.black);
            float bw = W * picture.width, bh = H * picture.height, s = Mathf.Min(bw, bh), x0 = W * picture.x + (bw - s) / 2f, y0 = H * picture.y + (bh - s) / 2f;
            marks = new A55BPage.Paint[squares.Length]; var digits = new A55BPage.Strokes(p, c, "station numbers", Mathf.Max(1, squares.Length) * 7, -.8f, Color.black); digits.Begin();
            for (int i = 0; i < squares.Length; i++)
            {
                var m = squares[i]; float half = s * .0255f * (m.w > 0f ? m.w : 1f); var at = new Vector2(x0 + m.x * s, y0 + m.y * s);
                marks[i] = p.Quads(c, "station mark " + i, new List<Vector4> { new Vector4(at.x - half, at.y - half, at.x + half, at.y + half) }, -.6f, NoStore); A55BPage.Digit(digits, (Station(i) + 1) % 10, at, Vector2.right, Vector2.down, half * .29f, half * .2f);
            }
            digits.End();
            // two columns (an odd last one takes the whole row): number and name over the store and its rounds
            int n = names.Count, rows = Mathf.Max(1, (n + 1) / 2); boxes = new A55BPage.Paint[n]; loads = new A55BPage.Line[n]; shown = new Load[n]; float cw = W * stores.width / 2f, rh = H * stores.height / rows, gx = W * .008f, gy = H * .005f;
            for (int i = 0; i < n; i++)
            {
                float x = W * stores.x + i % 2 * cw + gx, y = H * stores.y + i / 2 * rh + gy, w = (i == n - 1 && n % 2 == 1 ? 2f : 1f) * cw - 2 * gx, h = rh - 2 * gy; var frame = new List<Vector4>(); A55BPage.Frame(frame, x, y, x + w, y + h, .5f);
                boxes[i] = p.Quads(c, "station box " + i, frame, -.4f, A55BPage.Dim); p.Text(c, "station " + i, x + 2.5f, y + h * .08f, w - 5f, h * .34f, 0, A55BPage.Label, (i + 1) + "  " + names[i].ToUpperInvariant(), Mathf.Min(5.6f, h * .37f), -.3f, 40);
                loads[i] = p.Text(c, "store " + i, x + 2.5f, y + h * .46f, w - 5f, h * .46f, 0, A55BPage.Label, "EMPTY", Mathf.Min(8.4f, h * .525f), -.3f, 40); shown[i].rounds = int.MinValue;
            }
        }
        int Station(int mark) { int set = (int)squares[mark].z; return set < stationOf.Length ? stationOf[set] : set; }
        internal int Stations => loads.Length;
        internal void Show(int station, Load now)
        {
            var was = shown[station]; if (was.rounds == now.rounds && was.mounted == now.mounted && was.unarmed == now.unarmed && was.store == now.store) return; shown[station] = now;
            bool loaded = now.mounted && (now.unarmed || now.rounds > 0); var colour = !now.mounted ? A55BPage.Label : loaded ? A55BPage.Bright : A55BPage.Amber;
            page.Write(loads[station], now.mounted ? now.store.ToUpperInvariant() + (now.unarmed || now.store == "LOST" ? "" : "  x" + now.rounds.ToString(CultureInfo.InvariantCulture)) : "EMPTY", colour); page.Colour(boxes[station], now.mounted && !loaded ? A55BPage.Amber : A55BPage.Dim);
            for (int i = 0; i < marks.Length; i++) if (Station(i) == station) page.Colour(marks[i], !now.mounted ? NoStore : loaded ? A55BPage.Bright : A55BPage.Amber);
        }
    }

    // the lower screen (map or terrain radar over the telemetry, one glass in one frame): the radar screen's frame round all of it
    // (pilot, 2026-12-23: "Add a green border on the display like the radar has to the map / TFR screen")
    sealed class A55BLowerFrame
    {
        internal readonly A55BPage page;
        internal A55BLowerFrame(Transform mapAnchor, Vector2 map, float telemetryHeight, Material text, Material line)      // the map's glass (m) and the height of the telemetry's, which goes on under it
        {
            page = new A55BPage("A55B lower screen frame", mapAnchor, .001f, map.x * 1000f, map.y * 1000f, text, line);
            var frame = new List<Vector4>(); A55BPage.Frame(frame, 1.2f, 1.2f, page.W - 1.2f, page.H + telemetryHeight * 1000f - 1.2f, .5f); page.Quads(page.content, "frame", frame, -.4f, A55BPage.Label);
        }
    }

    // centre screen: frame, rings and ranges round the game's own radar picture (cone, sweep and contacts stay the game's)
    sealed class A55BRadarPanel
    {
        internal readonly A55BPage page;
        internal A55BRadarPanel(Transform anchor, Vector2 size, Material text, Material line, Vector2 centre, float radius)     // mm from the glass's top-left; radius: 40 km
        {
            page = new A55BPage("A55B radar page", anchor, .001f, size.x * 1000f, size.y * 1000f, text, line); var p = page; var c = p.content; float W = p.W, H = p.H;
            var frame = new List<Vector4>(); A55BPage.Frame(frame, 1.2f, 1.2f, W - 1.2f, H - 1.2f, .5f); p.Quads(c, "frame", frame, -.4f, A55BPage.Label);
            var rings = new A55BPage.Strokes(p, c, "rings", 4 * 96 + 4, -.2f, A55BPage.Dim); var numbers = new A55BPage.Strokes(p, c, "ranges", 64, -.3f, A55BPage.Label); rings.Begin(); numbers.Begin();
            bool In(Vector2 q) => q.x > 1.8f && q.x < W - 1.8f && q.y > 1.8f && q.y < H - 1.8f;
            for (int r = 1; r <= 4; r++)
            {
                Vector2 On(float deg) => centre + new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad), -Mathf.Cos(deg * Mathf.Deg2Rad)) * (radius * r / 4f);
                for (int a = 0; a < 96; a++) { var from = On(a * 3.75f); var to = On(a * 3.75f + 3.85f); if (In(from) && In(to)) rings.Add(from, to, .35f); }
                var at = On(-45f) + new Vector2(-4.2f, -3.2f); A55BPage.Digit(numbers, r, at - new Vector2(1.7f, 0), Vector2.right, Vector2.down, 1f, .5f); A55BPage.Digit(numbers, 0, at + new Vector2(1.7f, 0), Vector2.right, Vector2.down, 1f, .5f);
            }
            rings.Add(new Vector2(2f, centre.y), new Vector2(W - 2f, centre.y), .3f); rings.Add(new Vector2(centre.x, 2f), new Vector2(centre.x, H - 2f), .3f); rings.End(); numbers.End();
        }
    }
}

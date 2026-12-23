// The terrain radar page's lines and letters (pilot, 2026-12-22: "improve the look of the TFR display when its on, it looks very "AI" with
// all the different colors"): one sharp page as the telemetry's and the engines' (A55BPage: same letters, same two greens, same rules),
// laid over the map's glass. Brightness, line weight and dashes tell things apart; amber and red only for a warning.
//   head     TERRAIN RADAR, and what the terrain following does at the right
//   sector   edges, the 4 and 8 km arcs, our track (dashed), the antenna; the return itself is A55BTfrPicture's, on the canvas under it
//   row      SET HEIGHT and RADAR ALT, laid out as the telemetry's rows
//   profile  the ground along our track (solid, filled), the height we are to hold over it (dashed), us and where our path points; a
//            line every kilometre, the distance at the end of the strip and its height on the left
// Drawn only from what it is given; A55BTfrPage.cs reads the game for it.
using System.Collections.Generic;
using UnityEngine;

namespace A55BEvictor
{
    sealed class A55BTfrPanel
    {
        internal const float Tall = 164f;                                   // the layout's height (mm); its width follows the glass
        const float Margin = 5f, Title = 7.6f, Row = 6.4f, Small = 5.2f;    // the telemetry page's margin, title and row; the scales' figures
        const float HeadRule = 14f, ApexAt = 99f, Reach = 81f, RowAt = 103f, StripTop = 116f, StripBottom = 152f, StripLeft = 20f;
        const int Points = A55BTfrPicture.ProfilePoints, MostKilometres = 12;
        static readonly Color Ground = new Color(.055f, .16f, .09f);        // the filled ground, under the Dim lines

        internal readonly A55BPage page; readonly float middle, stripRight;
        readonly A55BPage.Line state, set, alt, high, far; readonly A55BPage.Strokes antenna, fill, ground, hold, path, kilometres; readonly Transform own;
        float shownFar = -1f, shownSpan = -1f; int shownSet = -1, shownAlt = -1;

        /// <summary>Where the radar's return goes on the glass (mm from the top-left).</summary>
        internal Rect Sector { get { float half = Reach * A55BTfrPicture.W / 2f / A55BTfrPicture.Radius; return new Rect(middle - half, ApexAt - Reach, 2f * half, Reach); } }

        internal A55BTfrPanel(Transform anchor, Vector2 size, Material text, Material line)
        {
            float unit = size.y / Tall; page = new A55BPage("A55B terrain radar page", anchor, unit, size.x / unit, Tall, text, line); var p = page; var c = p.content; float W = p.W, right = W - Margin; middle = W / 2f; stripRight = right;
            p.Text(c, "title", Margin, 4f, 70f, 8f, 0, A55BPage.Bright, "TERRAIN RADAR", Title); state = p.Text(c, "state", right - 60f, 4f, 60f, 8f, 2, A55BPage.Bright, "", Title);
            // the row under the sector: two columns, a label left and its value right in each
            float inner = 4f; p.Text(c, "set height", Margin, RowAt, 40f, Row, 0, A55BPage.Label, "SET HEIGHT", Row); set = p.Text(c, "set height value", middle - inner - 34f, RowAt, 34f, Row, 2, A55BPage.Bright, "--", Row);
            p.Text(c, "radar alt", middle + inner, RowAt, 40f, Row, 0, A55BPage.Label, "RADAR ALT", Row); alt = p.Text(c, "radar alt value", right - 34f, RowAt, 34f, Row, 2, A55BPage.Bright, "--", Row);
            p.Quads(c, "rules", new List<Vector4> { new Vector4(Margin, HeadRule, right, HeadRule + .4f), new Vector4(middle - .2f, RowAt - .3f, middle + .2f, RowAt + Row + .3f) }, -.7f, A55BPage.Label);
            // the sector
            var lines = new A55BPage.Strokes(p, c, "sector", 2 * 48 + 2 + 20, -.3f, A55BPage.Dim); lines.Begin();
            for (int k = 1; k <= 2; k++)
            {
                for (int i = 0; i < 48; i++) lines.Add(On(-1f + i / 24f, k / 2f), On(-1f + (i + 1.04f) / 24f, k / 2f), .4f);
                var at = On(1f, k / 2f); p.Text(c, "range " + k, at.x + 2.2f, at.y - 2.8f, 20f, Small, 0, A55BPage.Label, (A55BTfrPicture.Range / 2000f * k).ToString("0") + " km", Small);
            }
            lines.Add(On(-1f, 0f), On(-1f, 1f), .4f); lines.Add(On(1f, 0f), On(1f, 1f), .4f);
            for (int i = 0; i < 18; i++) lines.Add(On(0f, i / 18f), On(0f, (i + .5f) / 18f), .4f);
            lines.End(); antenna = new A55BPage.Strokes(p, c, "antenna", 1, -.4f, A55BPage.Label);
            // the profile
            var frame = new List<Vector4>(); A55BPage.Frame(frame, StripLeft, StripTop, stripRight, StripBottom, .4f); p.Quads(c, "strip", frame, -.65f, A55BPage.Dim);
            fill = new A55BPage.Strokes(p, c, "ground fill", Points - 1, -.2f, Ground); kilometres = new A55BPage.Strokes(p, c, "kilometres", MostKilometres, -.3f, A55BPage.Dim);
            ground = new A55BPage.Strokes(p, c, "ground", Points - 1, -.4f, A55BPage.Label); hold = new A55BPage.Strokes(p, c, "set height line", Points, -.45f, A55BPage.Bright); path = new A55BPage.Strokes(p, c, "flight path", 1, -.5f, A55BPage.Bright);
            own = p.Shape(c, "us", new[] { new Vector2(StripLeft + .6f, middleY - 2f), new Vector2(StripLeft + 5.2f, middleY), new Vector2(StripLeft + .6f, middleY + 2f) }, new[] { 0, 1, 2 }, -.55f, A55BPage.Bright).r.transform; own.gameObject.SetActive(false);
            high = p.Text(c, "strip height", 0f, StripTop - .5f, StripLeft - 1.6f, Small, 2, A55BPage.Label, "", Small); far = p.Text(c, "strip length", stripRight - 40f, StripBottom + 1.6f, 40f, Small, 2, A55BPage.Label, "", Small);
        }
        const float middleY = (StripTop + StripBottom) / 2f;
        // a point of the sector: across -1..1 from edge to edge, out 0..1 of the range
        Vector2 On(float across, float reach) { float a = across * A55BTfrPicture.HalfAngle * Mathf.Deg2Rad; return new Vector2(middle + Mathf.Sin(a) * reach * Reach, ApexAt - Mathf.Cos(a) * reach * Reach); }

        /// <summary>The antenna, in degrees off our track.</summary>
        internal void Antenna(float azimuth) { float a = azimuth / A55BTfrPicture.HalfAngle; antenna.Begin(); antenna.Add(On(a, 0f), On(a, 1f), .6f); antenna.End(); }

        internal void Profile(A55BTfrPicture of)
        {
            if (!of.HasProfile) return;
            float wide = stripRight - StripLeft, step = wide / (Points - 1), tall = StripBottom - StripTop; float Y(float h) => Mathf.Clamp(StripBottom - (h - of.Low) / of.Span * tall, StripTop + .4f, StripBottom - .4f);
            fill.Begin(); ground.Begin(); hold.Begin(); float y0 = Y(of.Ground[0]), s0 = Y(of.Ground[0] + of.Clearance), x0 = StripLeft;
            for (int i = 1; i < Points; i++)
            {
                float x1 = StripLeft + i * step, y1 = Y(of.Ground[i]), s1 = Y(of.Ground[i] + of.Clearance), mid = (x0 + x1) / 2f;
                fill.Add(new Vector2(mid, (y0 + y1) / 2f), new Vector2(mid, StripBottom - .4f), step * 1.03f); ground.Add(new Vector2(x0, y0), new Vector2(x1 + .1f, y1), .7f);
                if (i % 3 != 0) hold.Add(new Vector2(x0, s0), new Vector2(x1 + .1f, s1), .5f);
                x0 = x1; y0 = y1; s0 = s1;
            }
            fill.End(); ground.End(); hold.End();
            kilometres.Begin(); float every = of.Far > 1000f * MostKilometres ? 2000f : 1000f; for (float d = every; d < of.Far; d += every) { float x = StripLeft + d / of.Far * wide; kilometres.Add(new Vector2(x, StripTop), new Vector2(x, StripBottom), .3f); } kilometres.End();
            // us at the strip's left end, and our path over its first two fifths (no farther than the strip is tall)
            float yo = Y(of.Own), run = wide * .4f, rise = of.Slope * of.Far * .4f / of.Span * tall, room = rise > 0f ? yo - StripTop - .6f : StripBottom - .6f - yo, share = Mathf.Abs(rise) > room ? Mathf.Max(0f, room) / Mathf.Abs(rise) : 1f;
            path.Begin(); path.Add(new Vector2(StripLeft + 5f, yo - rise * Mathf.Min(1f, 5f / run) * share), new Vector2(StripLeft + Mathf.Max(5.1f, run * share), yo - rise * share), .9f); path.End();
            own.localPosition = new Vector3(0f, middleY - yo, 0f); if (!own.gameObject.activeSelf) own.gameObject.SetActive(true);
            float length = Mathf.Round(of.Far / 100f); if (length != shownFar) { shownFar = length; page.Write(far, (length / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km"); }
            if (of.Span != shownSpan) { shownSpan = of.Span; page.Write(high, of.Span.ToString("0") + " m"); }
        }

        static readonly string[] metres = new string[2001];     // each made once
        static string Metres(int m) => m < 0 || m >= metres.Length ? m + " m" : metres[m] ??= m + " m";
        internal void Words(A55BTfr.Show now, int setHeight, int radarAlt, float time)
        {
            bool lit = Mathf.Repeat(time, .5f) < .3f; Color Flash(Color c) => lit ? c : new Color(c.r * .3f, c.g * .3f, c.b * .3f);
            switch (now)
            {
                case A55BTfr.Show.Standby: page.Write(state, "TFR STANDBY", A55BPage.Label); break;     // the stick or a steep bank has it: nothing is wrong, the HUD says so too
                case A55BTfr.Show.FlyUp: page.Write(state, "TFR FLY UP", Flash(A55BPage.Amber)); break;
                case A55BTfr.Show.Fail: page.Write(state, "TFR FAIL", Flash(A55BPage.Red)); break;
                default: page.Write(state, "TFR ON", A55BPage.Bright); break;
            }
            if (setHeight != shownSet) { shownSet = setHeight; page.Write(set, Metres(setHeight)); }
            if (radarAlt != shownAlt) { shownAlt = radarAlt; page.Write(alt, Metres(radarAlt)); }
            page.Colour(alt.paint, radarAlt < setHeight * .6f ? A55BPage.Amber : A55BPage.Bright);     // well under the set height
        }
    }
}
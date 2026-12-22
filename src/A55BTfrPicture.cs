// The terrain radar picture (pilot, 2026-12-21: "IF TFR is on, can we also change the lower screen to show a radar scan version of
// the ground in front of us? along with the set height of the TFR?"). Pixels only, no Unity types, so tfr-sim draws the same picture
// offline for review. A55BTfrPage.cs feeds it and puts the lettering over it.
//   top:    the ground ahead as a radar sees it, seen from above: a sector of +-HalfAngle out to Range, swept a column at a time.
//           Slopes facing us return brightly, slopes turned away and ground hidden behind a ridge are darker (from 25 m up a ridge
//           hides most of what is behind it, so hidden ground stays readable), water is nearly black; ground above our own height
//           turns from green to amber over AmberOver metres.
//   bottom: the profile the terrain following flies: the ground along the track, the set height over it (dashed), our height and
//           where the flight path points.
using System;

namespace A55BEvictor
{
    internal sealed class A55BTfrPicture
    {
        public const int W = 512, H = 480;
        public const int Columns = 91, Bins = 90;
        public const float HalfAngle = 45f, Range = 8000f;          // degrees either side; m
        const float AmberOver = 160f, Hidden = .5f;
        public const int ApexX = W / 2, ApexY = 332, Radius = 268;  // px from the top-left
        public const int ProfileX = 14, ProfileY = 366, ProfileW = W - 28, ProfileH = 104;

        public readonly byte[] Pixels = new byte[W * H * 4];        // RGBA, bottom row first (as Unity's textures)
        readonly int[] cell = new int[W * H];                       // the sector cell of a pixel, -1 outside
        readonly byte[] grid = new byte[W * H];                     // the range arcs and edges over it
        readonly int[][] columnPixels = new int[Columns][];

        struct Rgb { public float r, g, b; public Rgb(float r, float g, float b) { this.r = r; this.g = g; this.b = b; } }
        static Rgb Back, Dim, Lit, Grid;      // greens: Theme() gives them the player's HUD colour
        static readonly Rgb AmberDark = new Rgb(.1f, .045f, .005f), AmberLit = new Rgb(1f, .74f, .2f), SetLine = new Rgb(.45f, .95f, 1f);

        static A55BTfrPicture() { Theme((r, g, b) => (r, g, b)); }
        /// <summary>Passes each of the picture's greens through `tint`; draw it again afterwards.</summary>
        public static void Theme(Func<float, float, float, (float r, float g, float b)> tint)
        {
            Rgb T(float r, float g, float b) { var c = tint(r, g, b); return new Rgb(c.r, c.g, c.b); }
            Back = T(.012f, .03f, .02f); Dim = T(.03f, .2f, .1f); Lit = T(.36f, 1f, .56f); Grid = T(.16f, .5f, .3f);
        }

        public A55BTfrPicture()
        {
            var lists = new System.Collections.Generic.List<int>[Columns]; for (int c = 0; c < Columns; c++) lists[c] = new System.Collections.Generic.List<int>();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int p = y * W + x; cell[p] = -1;
                double dx = x + .5 - ApexX, dy = ApexY - (y + .5), r = Math.Sqrt(dx * dx + dy * dy), a = Math.Atan2(dx, dy) * 180 / Math.PI;
                if (dy > 0 && r < Radius && Math.Abs(a) <= HalfAngle)
                {
                    int c = Clamp((int)((a + HalfAngle) / (2 * HalfAngle) * Columns), 0, Columns - 1), b = Clamp((int)(r / Radius * Bins), 0, Bins - 1);
                    cell[p] = c * Bins + b; lists[c].Add(p);
                    if (Math.Abs(r % (Radius / 4.0) - Radius / 8.0) > Radius / 8.0 - .6 && r > 8) grid[p] = 1;   // every quarter of the range
                    if (Math.Abs(dx) < .6 && y % 8 < 3) grid[p] = 1;                                         // the track
                    if (Math.Abs(Math.Abs(a) - HalfAngle) * r * Math.PI / 180 < 1.2) grid[p] = 1;            // the edges
                }
                else if (r >= Radius && r < Radius + 1.6 && dy > 0 && Math.Abs(a) <= HalfAngle) grid[p] = 2;
            }
            for (int c = 0; c < Columns; c++) columnPixels[c] = lists[c].ToArray();
            Clear();
        }

        public void Clear()
        {
            for (int p = 0; p < W * H; p++) Set(p, grid[p] != 0 ? Grid : Back);
        }

        public static float Azimuth(int column) => ((column + .5f) / Columns * 2f - 1f) * HalfAngle;
        public static float Distance(int bin) => (bin + .5f) / Bins * Range;

        /// <summary>One column of the sweep: the ground's heights at each bin (over sea level), our own height and the set height.</summary>
        public void Column(int c, float[] ground, float own, float clearance)
        {
            var level = new float[Bins]; var amber = new float[Bins];
            float highest = -10f, step = Range / Bins;
            for (int b = 0; b < Bins; b++)
            {
                float d = Distance(b), h = ground[b], look = (h - own) / d;               // the slope of the line of sight to it
                bool seen = look >= highest - .002f; highest = Math.Max(highest, look);
                float rise = (h - (b > 0 ? ground[b - 1] : h)) / step;                    // facing us +, away -
                bool water = h <= .5f;
                float v = water ? .05f : .42f + .75f * Clamp(rise / .35f, -.42f, .7f);
                v *= 1.08f - .3f * d / Range;                                             // a little weaker far out
                if (!seen && !water) v *= Hidden;
                if (!water) v *= .84f + .32f * Speckle(c * 7919 + b);
                level[b] = Clamp(v, 0f, 1f); amber[b] = water ? 0f : Clamp((h - own) / AmberOver, 0f, 1f);
            }
            foreach (int p in columnPixels[c])
            {
                int b = cell[p] % Bins; float v = level[b];
                var k = Mix(v < .12f ? Mix(Back, Dim, v / .12f) : Mix(Dim, Lit, (v - .12f) / .88f), Mix(AmberDark, AmberLit, v), amber[b]);
                if (grid[p] == 1) k = Mix(k, Grid, .55f);
                Set(p, k);
            }
        }

        /// <summary>The profile strip. dist (ascending over the first `points`) and ground as the terrain following has them.</summary>
        public void Profile(float[] dist, float[] ground, int points, float travelled, float own, float climbSlope, float clearance)
        {
            float far = Math.Max(500f, dist[points - 1]), low = own, high = own;
            for (int i = 0; i < points; i++) { low = Math.Min(low, ground[i]); high = Math.Max(high, ground[i] + clearance); }
            float span = Math.Max(high - low, clearance * 4f); low -= span * .06f; span *= 1.18f;
            int seg = 0;
            for (int x = 0; x < ProfileW; x++)
            {
                float d = travelled + (far - travelled) * x / (ProfileW - 1);
                while (seg < points - 2 && dist[seg + 1] < d) seg++;
                float t = Clamp((d - dist[seg]) / Math.Max(1f, dist[seg + 1] - dist[seg]), 0f, 1f), g = ground[seg] + (ground[seg + 1] - ground[seg]) * t;
                float yg = (g - low) / span * ProfileH, ys = (g + clearance - low) / span * ProfileH, yp = (own + climbSlope * (d - travelled) - low) / span * ProfileH;
                bool dash = x % 12 < 7, path = x % 6 < 3 && x < ProfileW * 2 / 5;
                for (int y = 0; y < ProfileH; y++)       // up from the strip's bottom
                {
                    var k = y < yg ? Mix(Dim, Back, .25f + .6f * (yg - y) / ProfileH) : Back;
                    if (x % (ProfileW / 4) == 0 && x > 0) k = Mix(k, Grid, .35f);
                    if (Math.Abs(y - yg) < 1.1f) k = Lit;
                    if (dash && Math.Abs(y - ys) < 1f) k = SetLine;
                    if (path && Math.Abs(y - yp) < .8f) k = AmberLit;
                    if (y == 0 || y == ProfileH - 1 || x == 0 || x == ProfileW - 1) k = Grid;
                    Set((ProfileY + ProfileH - 1 - y) * W + ProfileX + x, k);
                }
            }
            // us: an arrowhead at the left edge, at our height
            int oy = (int)((own - low) / span * ProfileH);
            for (int x = 1; x < 13; x++) for (int y = oy - 6; y <= oy + 6; y++)
                if (y > 0 && y < ProfileH - 1 && Math.Abs(y - oy) <= (13 - x) * .5f) Set((ProfileY + ProfileH - 1 - y) * W + ProfileX + x, AmberLit);
        }

        void Set(int p, Rgb k)
        {
            int o = ((H - 1 - p / W) * W + p % W) * 4;
            Pixels[o] = B(k.r); Pixels[o + 1] = B(k.g); Pixels[o + 2] = B(k.b); Pixels[o + 3] = 255;
        }
        static byte B(float v) => (byte)(Clamp(v, 0f, 1f) * 255f + .5f);
        static Rgb Mix(Rgb a, Rgb b, float t) => new Rgb(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t);
        static float Speckle(int i) { unchecked { uint h = (uint)i * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xffff) / 65535f; } }
        static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
        static int Clamp(int x, int lo, int hi) => x < lo ? lo : x > hi ? hi : x;
    }
}

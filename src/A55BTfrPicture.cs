// The terrain radar's return (pilot, 2026-12-21: "IF TFR is on, can we also change the lower screen to show a radar scan version of
// the ground in front of us?"), and the numbers of the profile under it. Pixels only, no Unity types. A55BTfrPage.cs feeds it;
// A55BTfrPanel.cs draws every line and letter over it.
// 2026-12-22 (pilot: "improve the look of the TFR display when its on, it looks very "AI" with all the different colors"): one green, told
// apart by brightness alone. The sector of +-HalfAngle out to Range is swept a column at a time: slopes facing us return more, slopes
// turned away and ground hidden behind a ridge less, water almost nothing. Ground as high as we are or higher is drawn at full
// brightness, everything below us at Under of it (it was amber).
using System;

namespace A55BEvictor
{
    internal sealed class A55BTfrPicture
    {
        public const int Columns = 91, Bins = 90;
        public const float HalfAngle = 45f, Range = 8000f;          // degrees either side; m
        public const int Radius = 300, W = 426, H = 300;            // px: the sector alone, its point at the middle of the bottom edge
        public const int ApexX = W / 2, ApexY = H;
        const float Hidden = .58f, Under = .74f, AboveOver = 60f;   // m over us until full brightness

        public readonly byte[] Pixels = new byte[W * H * 4];        // RGBA, bottom row first (as Unity's textures)
        readonly int[][] columnPixels = new int[Columns][];
        readonly float[] along = new float[W * H], grain = new float[W * H];    // a pixel's place among the bins; the return's own unevenness
        readonly float[] level = new float[Bins];

        struct Rgb { public float r, g, b; public Rgb(float r, float g, float b) { this.r = r; this.g = g; this.b = b; } }
        static Rgb Dark, Dim, Lit;      // greens: Theme() gives them the player's HUD colour

        static A55BTfrPicture() { Theme((r, g, b) => (r, g, b)); }
        /// <summary>Passes the picture's greens through `tint`; draw it again afterwards.</summary>
        public static void Theme(Func<float, float, float, (float r, float g, float b)> tint)
        {
            Rgb T(float r, float g, float b) { var c = tint(r, g, b); return new Rgb(c.r, c.g, c.b); }
            Dark = T(.008f, .024f, .014f); Dim = T(.07f, .25f, .13f); Lit = T(.45f, 1f, .6f);
        }

        public A55BTfrPicture()
        {
            var lists = new System.Collections.Generic.List<int>[Columns]; for (int c = 0; c < Columns; c++) lists[c] = new System.Collections.Generic.List<int>();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int p = y * W + x;
                double dx = x + .5 - ApexX, dy = ApexY - (y + .5), r = Math.Sqrt(dx * dx + dy * dy), a = Math.Atan2(dx, dy) * 180 / Math.PI;
                if (r >= Radius || Math.Abs(a) > HalfAngle) continue;
                int c = Clamp((int)((a + HalfAngle) / (2 * HalfAngle) * Columns), 0, Columns - 1);
                // the beam is wide and its pulse short: the unevenness runs across the sweep, a beam wide and two pixels deep
                along[p] = Clamp((float)(r / Radius * Bins - .5), 0f, Bins - 1.001f); grain[p] = .76f + .42f * Speckle(c * 7919 + (int)(r / 2)); lists[c].Add(p);
            }
            for (int c = 0; c < Columns; c++) columnPixels[c] = lists[c].ToArray();
            Clear();
        }

        public void Clear()
        {
            for (int p = 0; p < W * H; p++) Set(p, new Rgb(0f, 0f, 0f));
            foreach (var list in columnPixels) foreach (int p in list) Set(p, Dark);
        }

        public static float Azimuth(int column) => ((column + .5f) / Columns * 2f - 1f) * HalfAngle;
        public static float Distance(int bin) => (bin + .5f) / Bins * Range;

        /// <summary>One column of the sweep: the ground's heights at each bin (over sea level), our own height and the set height.</summary>
        public void Column(int c, float[] ground, float own, float clearance)
        {
            float highest = -10f, step = Range / Bins;
            for (int b = 0; b < Bins; b++)
            {
                float d = Distance(b), h = ground[b], look = (h - own) / d;               // the slope of the line of sight to it
                bool seen = look >= highest - .002f; highest = Math.Max(highest, look);
                float rise = (h - (b > 0 ? ground[b - 1] : h)) / step;                    // facing us +, away -
                if (h <= .5f) { level[b] = .02f; continue; }                               // water
                float v = (.46f + .55f * Clamp(rise / .35f, -.42f, .7f)) * (seen ? 1f : Hidden);
                float above = Clamp((h - own) / AboveOver, 0f, 1f);
                level[b] = v * (Under + (1f - Under) * above) + .10f * above;
            }
            foreach (int p in columnPixels[c])
            {
                int b = (int)along[p]; float t = along[p] - b, v = Clamp((level[b] * (1f - t) + level[b + 1] * t) * grain[p], 0f, 1f);
                Set(p, v < .3f ? Mix(Dark, Dim, v / .3f) : Mix(Dim, Lit, (v - .3f) / .7f));
            }
        }

        // ---------------------------------------------------------------- the profile's numbers, evenly spaced from us to Far
        public const int ProfilePoints = 97;
        public readonly float[] Ground = new float[ProfilePoints];  // over sea level
        public float Far { get; private set; } = 1000f;             // m ahead at the right-hand end
        public float Own { get; private set; }
        public float Slope { get; private set; }
        public float Clearance { get; private set; }                    // the set height over the ground
        public float Low { get; private set; }
        public float Span { get; private set; } = Spans[0];         // m from the strip's bottom to its top
        public bool HasProfile { get; private set; }
        static readonly float[] Spans = { 100f, 150f, 200f, 300f, 400f, 600f, 800f, 1200f, 1600f, 2400f, 3200f, 4800f }; int span;      // fixed steps: the scale stands still and can be read

        /// <summary>The profile. dist (ascending over the first `points`) and ground as the terrain following has them.</summary>
        public void Profile(float[] dist, float[] ground, int points, float travelled, float own, float climbSlope, float clearance)
        {
            Far = Math.Max(500f, dist[points - 1] - travelled); Own = own; Slope = climbSlope; Clearance = clearance; float low = own, high = own; int seg = 0;
            for (int i = 0; i < ProfilePoints; i++)
            {
                float d = travelled + Far * i / (ProfilePoints - 1);
                while (seg < points - 2 && dist[seg + 1] < d) seg++;
                float t = Clamp((d - dist[seg]) / Math.Max(1f, dist[seg + 1] - dist[seg]), 0f, 1f), g = Ground[i] = ground[seg] + (ground[seg + 1] - ground[seg]) * t;
                low = Math.Min(low, g); high = Math.Max(high, g + clearance);
            }
            float need = (high - low) * 1.12f;
            while (span < Spans.Length - 1 && Spans[span] < need) span++;
            while (span > 0 && Spans[span - 1] * .8f >= need) span--;
            Span = Spans[span]; Low = low - Span * .05f; HasProfile = true;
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
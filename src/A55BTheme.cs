// The cockpit's greens follow the player's HUD colour (pilot, 2026-12-21: "make it so the green color of the cockpit can change if the
// user changes the HUD color"). In 0.35 that is the active theme's "HUD Primary Text Color" (ThemeManager.Active.HudTheme.TextStyles,
// the item labelled HUD_TextMainColor; the old HUDColorR/G/B settings are no longer read by the HUD).
// Tint() takes a colour as designed for the stock green HUD and gives it in the player's: only greens change (GreenFrom..GreenTo
// degrees of hue), so amber, red, cyan, white and grey keep their meaning. With the stock HUD colour nothing changes at all.
// Users compare Version, which steps when the colour changes; Poll looks at most every PollEvery seconds.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BTheme
    {
        static readonly Color StockHud = new Color(.502f, 1f, .514f);
        const float PollEvery = .5f, GreenFrom = 85f, GreenTo = 175f, LeastBright = .55f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static int Version { get; private set; }
        internal static bool Stock { get; private set; } = true;
        static float next, hue, saturation, bright, stockSaturation; static Color last = StockHud; static readonly A55BTries tries = new A55BTries();
        static PropertyInfo active; static FieldInfo hudTheme, styles, label, labelName, style, colour;

        internal static void Poll()
        {
            if (tries.Resting || Time.unscaledTime < next) return;
            next = Time.unscaledTime + PollEvery;
            try { if (Read(out var c) && Different(c, last)) Take(c); tries.Worked(); }
            catch (Exception e) { active = null; tries.Failed("A-55B: the cockpit keeps its own green, the HUD colour could not be read: " + e.Message); }
        }
        static bool Different(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > .01f;
        static void Take(Color c)
        {
            last = c; Stock = !Different(c, StockHud);
            Color.RGBToHSV(StockHud, out _, out stockSaturation, out _); Color.RGBToHSV(c, out hue, out saturation, out bright);
            Version++;
        }

        static bool Read(out Color c)
        {
            c = StockHud;
            if (active == null)
            {
                active = Type.GetType("NuclearOption.UIStyleSystem.ThemeManager, Assembly-CSharp")?.GetProperty("Active", Any);
                if (active == null) throw new Exception("no ThemeManager.Active");
            }
            var group = active.GetValue(null, null); if (group == null) return false;                       // not loaded yet
            hudTheme ??= FastRead.Up(group.GetType(), "hudTheme") ?? throw new Exception("no hudTheme");
            var theme = hudTheme.GetValue(group); if (theme == null) return false;
            styles ??= FastRead.Up(theme.GetType(), "TextStyles") ?? throw new Exception("no TextStyles");
            if (!(styles.GetValue(theme) is IList list)) return false;
            foreach (var item in list)
            {
                if (item == null) continue;
                var t = item.GetType();
                label ??= t.GetField("Label", Any); labelName ??= t.GetField("labelName", Any); style ??= t.GetField("Style", Any) ?? throw new Exception("no Style");
                string n = label?.GetValue(item) is UnityEngine.Object o && o ? o.name : labelName?.GetValue(item) as string;
                if (n != "HUD_TextMainColor") continue;
                var s = style.GetValue(item); colour ??= s.GetType().GetField("Color", Any) ?? throw new Exception("no Color");
                c = (Color)colour.GetValue(s); return true;
            }
            return false;
        }

        internal static Color Tint(Color designed)
        {
            if (Stock) return designed;
            Color.RGBToHSV(designed, out float h, out float s, out float v);
            if (s < .02f || h * 360f < GreenFrom || h * 360f > GreenTo) return designed;
            var c = Color.HSVToRGB(hue, Mathf.Clamp01(s * saturation / Mathf.Max(.01f, stockSaturation)), v * Mathf.Lerp(LeastBright, 1f, bright));
            c.a = designed.a; return c;
        }
        internal static string Hex(Color c) { Color32 b = c; return "#" + b.r.ToString("X2") + b.g.ToString("X2") + b.b.ToString("X2"); }
    }
}

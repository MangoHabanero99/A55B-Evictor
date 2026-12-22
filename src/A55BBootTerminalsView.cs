// Draws the boot-up's side terminals (A55BBootTerminals) on the lower, right and top screens: black backings, titles and texts under
// the game's boot title bar, which the game's BootHandler shows while it boots and hides at the end, just before it pulses the
// screens on. Nothing here changes the boot itself: when it fails, those screens are black as before.
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        const float TerminalEvery = .04f, TerminalFill = .92f, MonoWidth = .56f, LineHeight = 1.22f;   // s between updates; share of the face's width; the letters' cell (em)
        sealed class Terminal { public int screen; public Action<string> set; public Component text; public string shown; }
        Terminal[] terminals; float terminalNext, ignitionSeen = -1f; bool terminalsRan;

        void TerminalSetup(RectTransform bar, RectTransform centre, RectTransform lower, RectTransform right, RectTransform top)
        {
            var list = new System.Collections.Generic.List<Terminal>();
            foreach (var (screen, face) in new[] { (A55BBootTerminals.Lower, lower), (A55BBootTerminals.Right, right), (A55BBootTerminals.Top, top) })
            {
                if (!face) continue;
                float w = face.sizeDelta.x, h = face.sizeDelta.y; int rows = A55BBootTerminals.Rows[screen], columns = A55BBootTerminals.Columns[screen];
                var r = NewRect(bar, "A55B boot terminal " + screen, face.anchoredPosition - centre.anchoredPosition, face.sizeDelta);
                Picture(r, "terminal backing", null, Vector2.zero, face.sizeDelta, Color.black);
                Rect box;
                string name = A55BBootTerminals.Titles[screen];
                if (name != null)
                {
                    var tb = BootTitleBox;
                    Outline(r, "terminal title box", tb, w, h, Mathf.Max(1.5f, h * BootLineShare), Color.white);
                    var tt = BootText(r, new Rect(tb.x + .02f, tb.y, tb.width - .03f, tb.height), 513, Color.white, w * BootTitleEm); SetProp(tt, "text", name);   // MidlineLeft
                    box = new Rect((1f - TerminalFill) / 2f, .12f, TerminalFill, .85f);
                }
                else box = Band(new Rect((1f - TerminalFill) / 2f, .08f, TerminalFill, .84f));
                var clip = NewRect(r, "terminal text", new Vector2(w * box.x, -h * box.y), new Vector2(w * box.width, h * box.height));
                if (rectMask != null) clip.gameObject.AddComponent(rectMask);
                float size = Mathf.Min(clip.sizeDelta.x / (columns * MonoWidth), clip.sizeDelta.y / (rows * LineHeight));
                var t = BootText(clip, new Rect(0f, 0f, 1f / .94f, 1f), name != null ? 257 : 513, Color.white, size);   // TopLeft / MidlineLeft (Text narrows its box to 94 %)
                if (!t) continue;
                if (Get(t, "overflowMode") is Enum om) SetProp(t, "overflowMode", Enum.ToObject(om.GetType(), 0));       // Overflow: the mask clips
                SetProp(t, "richText", true);
                var set = Setter<string>(t, "text"); if (set == null) continue;
                list.Add(new Terminal { screen = screen, text = t, set = set });
            }
            terminals = list.ToArray();
        }

        // while the game's handler boots: waiting (ignition off), then the script over the boot's own time
        void BootTerminals()
        {
            if (Time.time < terminalNext) return;
            terminalNext = Time.time + TerminalEvery;
            if (!BootingNow()) { if (terminalsRan) terminals = null; return; }
            terminalsRan = true;
            if (A55BBoot.Phase(aircraft) == A55BBoot.Cold) ignitionSeen = -1f; else if (ignitionSeen < 0f) ignitionSeen = Time.time;
            float at = ignitionSeen < 0f ? -1f : (Time.time - ignitionSeen) / Mathf.Max(1f, bootTextSeconds);
            bool blink = Mathf.Repeat(Time.time, .6f) < .35f;
            foreach (var t in terminals)
            {
                if (!t.text) continue;
                string s = A55BBootTerminals.Text(t.screen, at, blink);
                if (s != t.shown) { t.shown = s; t.set(s); }
            }
        }
    }
}

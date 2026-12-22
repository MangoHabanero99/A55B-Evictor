// The terrain following's state on the HUD (pilot, 2026-12-21: "should be on the HUD display if its on or off"): a copy of the wing
// gauge's label one line over it (pilot, same day: "move the TFR indicator to above the WING instead of below"), on the 0.35 physical HUD and the legacy one alike (as the MAX label). One line per state in
// Look: TFR 25m (the set clearance) while it flies, TFR OFF dimmed, TFR STBY while the stick or a steep bank has it, TFR UP
// flashing in an emergency climb, TFR FAIL flashing when it has dropped out.
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        const float TfrLine = 1.2f;      // the line spacing, in letter heights
        static readonly Color TfrAmber = new Color(1f, .72f, .15f, 1f), TfrRed = new Color(1f, .2f, .15f, 1f);
        A55BTfr tfr; string tfrOnText; float tfrOnFor = -1f;

        sealed class TfrLabel
        {
            public Component label; public Transform source, own; public Func<Bounds> bounds; public Action<string> setText; public Action<Color> setColour; public Func<float> size; public Action<float> setSize; public float sized;
            public Func<Color> live; public Color colour; public string text; public Color shown; public bool drawn;
        }

        void TfrSetup() { if (!aircraft || tfr) return; tfr = aircraft.GetComponent<A55BTfr>(); if (!tfr) tfr = aircraft.gameObject.AddComponent<A55BTfr>(); if (!aircraft.GetComponent<A55BOverspeed>()) aircraft.gameObject.AddComponent<A55BOverspeed>(); }

        TfrLabel MakeTfrLabel(Component source)
        {
            if (!source) return null;
            var go = Instantiate(source.gameObject, source.transform.parent, false); go.name = "A55B TFR label";
            var l = go.GetComponent(source.GetType());
            var t = new TfrLabel
            {
                label = l, source = source.transform, own = go.transform, bounds = Getter<Bounds>(source, "textBounds"), live = Getter<Color>(source, "color"),
                setText = Setter<string>(l, "text"), setColour = Setter<Color>(l, "color"), colour = Get(source, "color") is Color c ? c : Color.green, drawn = true
            };
            t.size = Getter<float>(source, "fontSize"); t.setSize = Setter<float>(l, "fontSize"); if (t.size != null) t.sized = t.size();
            t.colour.a = 1f;
            if (t.bounds == null || t.setText == null || t.setColour == null) { Destroy(go); return null; }
            return t;
        }

        // the state's text and colour
        (string text, Color colour) Look(A55BTfr.Show state, Color colour)
        {
            bool lit = Mathf.Repeat(Time.time, .5f) < .3f; Color Flash(Color c) { if (!lit) c.a = .15f; return c; }
            switch (state)
            {
                case A55BTfr.Show.On:
                    if (tfrOnFor != A55BTfr.ClearanceMetres) { tfrOnFor = A55BTfr.ClearanceMetres; tfrOnText = "TFR " + tfrOnFor.ToString("0") + "m"; }
                    return (tfrOnText, colour);
                case A55BTfr.Show.Standby: return ("TFR STBY", TfrAmber);
                case A55BTfr.Show.FlyUp: return ("TFR UP", Flash(TfrAmber));
                case A55BTfr.Show.Fail: return ("TFR FAIL", Flash(TfrRed));
                default: colour.a = .45f; return ("TFR OFF", colour);
            }
        }

        void TfrFrame(TfrLabel t)
        {
            if (t == null || !t.label || !t.source) return;
            var state = tfr ? tfr.State : A55BTfr.Show.None;
            bool draw = state != A55BTfr.Show.None;
            if (t.drawn != draw) { t.drawn = draw; t.own.gameObject.SetActive(draw); }
            if (!draw) return;
            if (t.size != null && t.setSize != null) { float f = t.size(); if (f != t.sized) { t.sized = f; t.setSize(f); } }     // the player changed the HUD's text size
            float line = t.bounds().size.y;   // the letters of the WING label
            if (line > 0f) t.own.localPosition = t.source.localPosition + t.source.localRotation * new Vector3(0f, line * TfrLine * t.source.localScale.y, 0f);
            if (t.live != null) { t.colour = t.live(); t.colour.a = 1f; }   // the HUD's own colour, also after the player changes it
            var (text, colour) = Look(state, t.colour);
            if (!ReferenceEquals(text, t.text)) { t.text = text; t.setText(text); }
            if (colour != t.shown) { t.shown = colour; t.setColour(colour); }
        }
    }
}

// A-55B intake fans (pilot, 2026-12-10: "refit the intake size and give it a blurry disc effect when on"). Each engine's fan face
// at the end of its intake duct turns with the engine (Turbofan.currentRPM / maxRPM, at maxSpin deg/s at full RPM, as the SB-3's
// compressor), and while the engine runs (RPM above blurOn of its idle, minRPM; off again below blurOff of it) a translucent blur
// disc over the blades shows, as the SB-3's compressor blur and the stock fan blur. Drawn only while the fan or its disc is on
// screen. Pilot, 2026-12-22 ("The tip of the intake should be spinning into a blur"): the spinner stands ahead of the disc, so its spiral
// could be followed; while the disc shows, the fan wears `running`, its own material with the spinner's art averaged round the axis.
// Serialized fields: Unity objects, primitives and arrays only (SB-3 0.11.15). Game types by reflection.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BIntakeFans : MonoBehaviour
    {
        public Component[] engines = new Component[0];   // Turbofan, one per fan
        public Transform[] spins = new Transform[0];     // the fan's spin node (turns about its local Z, the engine axis)
        public Renderer[] fans = new Renderer[0];        // the fan face
        public Renderer[] blurs = new Renderer[0];       // the blur disc over it
        public Material still, running;                  // the fan's material with the engine stopped / running
        public float maxSpin = 1800f, blurOn = .6f, blurOff = .5f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo fRpm, fMax, fMin; bool failed;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        void Wear(int i, Material m)
        {
            if (!m || i >= fans.Length || !fans[i]) return;
            var mats = fans[i].sharedMaterials; bool hit = false;
            for (int k = 0; k < mats.Length; k++) if (mats[k] == still || mats[k] == running) { mats[k] = m; hit = true; }
            if (hit) fans[i].sharedMaterials = mats;
        }

        void Awake() { A55BCompat.UnderTheHaze(blurs); }

        void Update()
        {
            if (A55BView.Headless) { enabled = false; return; }      // drawing only
            if (failed) return;
            try
            {
                for (int i = 0; i < spins.Length; i++)
                {
                    var eng = i < engines.Length ? engines[i] : null; var spin = spins[i];
                    if (!eng || !spin) continue;
                    bool seen = (i < fans.Length && fans[i] && fans[i].isVisible) || (i < blurs.Length && blurs[i] && blurs[i].isVisible);
                    if (!seen) continue;
                    fRpm = fRpm ?? Up(eng.GetType(), "currentRPM"); fMax = fMax ?? Up(eng.GetType(), "maxRPM"); fMin = fMin ?? Up(eng.GetType(), "minRPM");
                    // (2026-12-18, code review: FastRead, no boxed FieldInfo.GetValue per frame)
                    float rpm = fRpm != null ? Mathf.Max(0f, FastRead.Float(fRpm, eng)) : 0f;
                    float max = fMax != null ? Mathf.Max(1f, FastRead.Float(fMax, eng, 1f)) : 1f;
                    float idle = fMin != null ? Mathf.Max(1f, FastRead.Float(fMin, eng, 1f)) : max * .3f;
                    spin.Rotate(Vector3.forward, maxSpin * Mathf.Clamp01(rpm / max) * Time.deltaTime, Space.Self);
                    if (i < blurs.Length && blurs[i])
                    {
                        bool on = rpm >= idle * (blurs[i].enabled ? blurOff : blurOn);
                        if (blurs[i].enabled != on) { blurs[i].enabled = on; Wear(i, on ? running : still); }
                    }
                }
            }
            catch (Exception e) { failed = true; Debug.LogWarning("A55BIntakeFans: intake fans stopped: " + e.Message); }
        }
    }
}

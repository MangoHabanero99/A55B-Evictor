// A-55B nozzle petals (pilot, 2026-12-10: "Animate the nozzle petals to adjust based on thrust / AB"). Each engine's 12 petals
// and 12 seals hang on their own hinges (Blender v.55/v.62), modelled at 0 deg; v.62 drove them in Blender from a throttle slider by
// the usual afterburning-fighter schedule, and nothing drove them in game. Here each engine's native JetNozzle drives its 24 hinges:
//   dry:    open idleOpen at idle, closing to 0 (the modelled, smallest exit) by dryClosed of the engine's spool (JetNozzle.thrustRatio, the Turbofan's spoolRatio:
//           v.62 closed from throttle 0.6 of the 0.9 dry range) and staying closed to full dry power;
//   reheat: open reheatOpen x the afterburner amount (JetNozzle.afterburners[0].afterburnerAmount, the native stage's own smoothed
//           value, as the plume's): the exit grows through reheat;
// the larger of the two. Each hinge turns about its local X (the Blender hinge axis), its open direction measured by the builder.
// A nozzle section shot off (UnitPart.detachedFromUnit) keeps its last pose. Only drawn detail: updated every frame while a petal
// is on screen, else every 0.5 s.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only (SB-3 0.11.15). Game types by reflection.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BNozzlePetals : MonoBehaviour
    {
        public Component[] nozzles = new Component[0];     // JetNozzle, one per engine
        public Transform[] hinges = new Transform[0];      // every petal and seal hinge of every engine
        public int[] engineOf = new int[0];                // each hinge's index in nozzles
        public Quaternion[] rest = new Quaternion[0];      // each hinge's local rotation at the modelled pose (0 deg)
        public float[] openSign = new float[0];            // +1 or -1: the local X turn that opens it (builder measurement)
        // 2026-12-31 (pilot: petals without nodes of their own): the shipped plane has each engine's petals as one mesh with an "open" shape (builder,
        // DrawMerge.Opening) and no hinges; the hinges above are what the builder measures on before it makes them
        public SkinnedMeshRenderer[] shapes = new SkinnedMeshRenderer[0]; public float shapeDegrees = 10f;      // per engine; its opening at weight 100
        public Renderer[] watch = new Renderer[0];         // one petal per engine: on screen or not
        public float idleOpen = 5f, reheatOpen = 10f, dryClosed = .667f;   // deg, deg, share of the spool (v.62 schedule)
        // the exit at the petal tips, per engine (builder measurement): radius at the modelled pose and its growth per degree open.
        // Pilot, 2026-12-10: "Size of the afterburner exhaust should change based on the petal nozzle adjustment": A55BReheat
        // widens its plume by ExitScale
        public float[] exitRadius = new float[0], exitRadiusPerDegree = new float[0];

        // the exit's size now over its size at the modelled pose (the plume's design size), for one engine's nozzle
        public float ExitScale(Component nozzle)
        {
            int e = Array.IndexOf(nozzles, nozzle);
            if (e < 0 || shown == null || e >= shown.Length || float.IsNaN(shown[e]) || e >= exitRadius.Length || exitRadius[e] <= 0f) return 1f;
            return (exitRadius[e] + exitRadiusPerDegree[e] * shown[e]) / exitRadius[e];
        }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo fRpm, fStages, fAmount, fPart;
        float[] shown; float nextSlow; bool failed; Component unit;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        // the schedule: degrees open for a spool share and an afterburner amount (also used by the editor's Verify)
        public float Opening(float rpm, float reheat)
        {
            float dry = idleOpen * (1f - Mathf.Clamp01(rpm / Mathf.Max(dryClosed, 1e-3f)));
            return Mathf.Max(dry, reheatOpen * Mathf.Clamp01(reheat));
        }

        void Update()
        {
            if (A55BView.Headless) { enabled = false; return; }      // drawing only
            if (failed || nozzles.Length == 0) return;
            // performance pass (2026-12-12): also slow beyond 1 km (Unit.displayDetail), as the game's own far effects
            if (!unit) unit = GetComponentInParent(Type.GetType("Aircraft, Assembly-CSharp") ?? typeof(Transform));
            if (!A55BView.Due(watch, unit, ref nextSlow, .5f)) return;
            try { Step(); }
            catch (Exception e) { failed = true; Debug.LogWarning("A55BNozzlePetals: nozzle petals stopped: " + e.Message); }
        }

        void Step()
        {
            if (shown == null || shown.Length != nozzles.Length) { shown = new float[nozzles.Length]; for (int i = 0; i < shown.Length; i++) shown[i] = float.NaN; }
            for (int e = 0; e < nozzles.Length; e++)
            {
                var nz = nozzles[e]; if (!nz) continue;
                fRpm = fRpm ?? Up(nz.GetType(), "thrustRatio");   // Turbofan.FixedUpdate passes its spoolRatio here
                fStages = fStages ?? Up(nz.GetType(), "afterburners");
                fPart = fPart ?? Up(nz.GetType(), "part");
                var part = FastRead.Object(fPart, nz) as Component;
                if ((part && A55BCompat.PartDetached(part)) || A55BNozzleLoss.Lost(nz)) continue;   // shot off: keeps its last pose
                float rpm = FastRead.Float(fRpm, nz, 1f), reheat = 0f;
                var stages = FastRead.Object(fStages, nz) as IList;   // (2026-12-18, code review: FastRead, not FieldInfo.GetValue per frame)
                if (stages != null && stages.Count > 0 && stages[0] != null)
                {
                    fAmount = fAmount ?? stages[0].GetType().GetField("afterburnerAmount", Any);
                    if (fAmount != null) reheat = FastRead.Float(fAmount, stages[0]);
                }
                float deg = Opening(rpm, reheat);
                if (!float.IsNaN(shown[e]) && Mathf.Abs(deg - shown[e]) < .02f) continue;
                shown[e] = deg;
                if (e < shapes.Length && shapes[e]) { shapes[e].SetBlendShapeWeight(0, 100f * Mathf.Clamp01(deg / Mathf.Max(shapeDegrees, .01f))); continue; }
                for (int i = 0; i < hinges.Length; i++)
                    if (engineOf[i] == e && hinges[i]) hinges[i].localRotation = rest[i] * Quaternion.AngleAxis(openSign[i] * deg, Vector3.right);
            }
        }
    }
}

// A-55B visual wing flex (pilot, 2026-12-10: "Ok let's add visual flex to the wings by load"). Stock aircraft have no flex and
// their lift acts on the centre body; the SB-3 bends its outer wing and tip about the cuts by the bending moment at the cut
// (Systems.UpdateWingLoads / PoseWingFlex). The same here, drawn only (no damage, no failure: the joints, sized as the AB-4's, do
// that the stock way):
//   load factor n from the core body's own velocity change (as the SB-3: physics steps, smoothed);
//   bending moment at the wing1 / wing2 cut, per side: n g (W x liftArm - sum of outboard part masses x their arms), W the
//   attached aircraft's mass, liftArm the elliptic share of half the lift outboard of the cut x its arm (builder), the outboard
//   parts (outer wing, wingtip, outer flap) with their stores and fuel relieving it;
//   shown = that moment / the moment at limit load at the design weight (builder), smoothed, clamped;
//   each flexing part's flex node (a child of the part holding its meshes, pylons, stores, lights and emitters; never the part,
//   its joint anchors or lift node, so physics is untouched) turns about the wing1 / wing2 cut by cut1Degrees x shown, and the
//   wingtip's also about the wing2 / tip cut by cut2Degrees x shown. Pivots and axes are in each part's own space, so the flex
//   follows the swing wing at any sweep and needs no shared hierarchy (in Complex Physics the parts leave it at spawn).
// Only the plane the player on this computer flies flexes (pilot, 2026-12-31: "turn off wing flex on other planes ... just for visuals for the pilot"; no stock plane
// flexes): every other one eases to rest and then does nothing here.
// A side whose outer wing has broken away goes back to rest. Drawn only while a flexing part is on screen, except a side whose
// flex nodes carry physics (the outer pylons' hardpoints with their stores: colliders, launch points), which is posed every physics
// step on every copy whatever the camera does (2026-12-18, code review: A55BPhysicsNodes).
// Serialized fields: Unity objects, primitives, Unity structs and arrays only (SB-3 0.11.15). Game types by reflection.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BWingFlex : MonoBehaviour
    {
        public Transform[] nodes = new Transform[0];        // flex nodes (children of their part, identity at rest)
        public int[] nodeSide = new int[0];                 // 0 left, 1 right
        public Vector3[] cut1Pivot = new Vector3[0], cut1Axis = new Vector3[0];   // in the node's part's space
        public Vector3[] cut2Pivot = new Vector3[0], cut2Axis = new Vector3[0];
        public bool[] useCut2 = new bool[0];                // the wingtip: also about the tip cut
        public Component[] sideWing = new Component[0];     // per side: the outer wing part (wing2)
        public Component[] outboardParts = new Component[0]; public int[] outboardSide = new int[0]; public float[] outboardArm = new float[0];
        public float[] liftArm = new float[0];              // per side, m (elliptic outboard share of half the lift x its arm)
        public float[] limitMoment = new float[0];          // per side, N m at limit load, design weight
        public float[] cut1Degrees = new float[0], cut2Degrees = new float[0];    // per side, at limit load
        public Renderer[] watch = new Renderer[0];          // per side: a flexing skin (on screen or not)
        public float loadLag = .12f, flexLag = .08f, minShown = -.6f, maxShown = 1.5f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Rigidbody body; Vector3 lastVelocity; float lastTime = -1f, loadG = 1f, nextMass;
        float[] shown, posed; float totalMass = -1f; float[] partMass; bool[] sidePhysics;
        Component unit; FieldInfo fMass, fParts; bool failed, looked, mine, resting; Func<object, bool> isLocal; float nextLocal;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        bool Gone(Component part)
        {
            if (!part) return true;
            return A55BCompat.PartDetached(part);
        }

        void FixedUpdate()
        {
            if (failed) return;
            if (Time.time >= nextLocal)
            {
                nextLocal = Time.time + .25f; if (!unit) unit = GetComponent("Aircraft");
                if (!looked && unit) { looked = true; isLocal = A55BView.LocalTest(unit); }
                mine = unit && isLocal != null && isLocal(unit); if (mine) resting = false;
            }
            if (resting) { A55BView.Rest(this, unit); return; }
            if (!body) { body = GetComponent<Rigidbody>(); if (!body) return; }
            var v = body.velocity;
            if (lastTime < 0f) { lastVelocity = v; lastTime = Time.fixedTime; return; }
            float step = Time.fixedTime - lastTime; if (step <= 0f) return;
            var accelG = (v - lastVelocity) / (9.81f * step); lastVelocity = v; lastTime = Time.fixedTime;
            float n = Vector3.Dot(accelG - Physics.gravity / 9.81f, transform.up);
            if (float.IsNaN(n) || float.IsInfinity(n) || Mathf.Abs(n) > 40f) return;
            loadG = Mathf.Lerp(loadG, n, 1f - Mathf.Exp(-step / Mathf.Max(.01f, loadLag)));
            Draw();
        }

        void Masses()
        {
            if (Time.time < nextMass && totalMass > 0f) return;
            nextMass = Time.time + .25f;
            if (!unit) unit = GetComponent("Aircraft");
            fParts = fParts ?? (unit ? Up(unit.GetType(), "partLookup") : null);
            var parts = fParts?.GetValue(unit) as IList;
            float w = 0f;
            if (parts != null)
                foreach (var o in parts)
                {
                    var p = o as Component; if (!p || Gone(p)) continue;
                    fMass = fMass ?? Up(p.GetType(), "mass");
                    w += FastRead.Float(fMass, p);
                }
            totalMass = w > 1000f ? w : (body ? body.mass : 20000f);
            if (partMass == null || partMass.Length != outboardParts.Length) partMass = new float[outboardParts.Length];
            for (int i = 0; i < outboardParts.Length; i++)
            {
                var p = outboardParts[i];
                if (!p || Gone(p)) { partMass[i] = 0f; continue; }
                fMass = fMass ?? Up(p.GetType(), "mass");
                partMass[i] = FastRead.Float(fMass, p);
            }
        }

        // the bending at the cut / its limit value, for one side at load factor n
        public float LimitFraction(int side, float n)
        {
            float m = totalMass * liftArm[side];
            for (int i = 0; i < outboardParts.Length; i++) if (outboardSide[i] == side) m -= partMass[i] * outboardArm[i];
            return n * 9.81f * m / Mathf.Max(1f, limitMoment[side]);
        }

        // 2026-12-18: posed in the physics step (from FixedUpdate), not every drawn frame: a flex node carries its part's
        // hardpoints and stores (colliders), and moving those between physics steps let the engine shift the wing bodies
        // (A55BWingHold.FixedUpdate has the measurement). Time.deltaTime is the fixed step here.
        void Draw()
        {
            if (failed || nodes.Length == 0) return;
            try
            {
                Masses();
                if (shown == null || shown.Length != liftArm.Length) { shown = new float[liftArm.Length]; posed = new float[liftArm.Length]; for (int s = 0; s < posed.Length; s++) posed[s] = float.NaN; }
                if (sidePhysics == null || sidePhysics.Length != liftArm.Length)
                {
                    sidePhysics = new bool[liftArm.Length]; var hardpoints = A55BPhysicsNodes.Hardpoints(unit);
                    for (int i = 0; i < nodes.Length && i < nodeSide.Length; i++)
                        if (nodeSide[i] >= 0 && nodeSide[i] < sidePhysics.Length && A55BPhysicsNodes.Carries(nodes[i], hardpoints)) sidePhysics[nodeSide[i]] = true;
                }
                for (int s = 0; s < shown.Length; s++)
                {
                    bool gone = s < sideWing.Length && Gone(sideWing[s]);
                    float target = gone || !mine ? 0f : Mathf.Clamp(LimitFraction(s, loadG), minShown, maxShown);
                    shown[s] = Mathf.Lerp(shown[s], target, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(.01f, flexLag)));
                    if (gone) shown[s] = 0f;
                    // the aircraft the camera follows is posed off screen too (A55BWingHold: the first frame of an outside view)
                    // and a side whose flex nodes carry physics, whatever the camera does (2026-12-18, code review)
                    bool seen = sidePhysics[s] || (s < watch.Length && watch[s] && watch[s].isVisible) || A55BView.Followed(unit);
                    if (!seen && !gone) continue;
                    if (!float.IsNaN(posed[s]) && Mathf.Abs(shown[s] - posed[s]) < .002f) continue;
                    Pose(s, shown[s]); posed[s] = shown[s];
                }
                if (!mine && Array.TrueForAll(shown, x => Mathf.Abs(x) < .002f)) { for (int s = 0; s < shown.Length; s++) { Pose(s, 0f); shown[s] = posed[s] = 0f; } resting = true; lastTime = -1f; }
            }
            catch (Exception e) { failed = true; foreach (var n in nodes) if (n) { n.localPosition = Vector3.zero; n.localRotation = Quaternion.identity; } Debug.LogWarning("A55BWingFlex: wing flex stopped: " + e.Message); }
        }

        // every node of one side at a fraction of its limit flex (also used by the editor's Verify)
        public void Pose(int side, float fraction)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                var t = nodes[i]; if (!t || nodeSide[i] != side) continue;
                var r1 = Quaternion.AngleAxis(cut1Degrees[side] * fraction, cut1Axis[i]); var c1 = cut1Pivot[i];
                if (useCut2[i])
                {
                    var r2 = Quaternion.AngleAxis(cut2Degrees[side] * fraction, cut2Axis[i]); var c2 = cut2Pivot[i];
                    t.localRotation = r1 * r2;
                    t.localPosition = r1 * (c2 - r2 * c2 - c1) + c1;
                }
                else { t.localRotation = r1; t.localPosition = c1 - r1 * c1; }
            }
        }
    }
}

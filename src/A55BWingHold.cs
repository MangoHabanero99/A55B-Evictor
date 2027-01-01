// A-55B swing-wing hold (pilot, 2026-12-14: "the wing base is clipping through the glove", then "wing flex shouldn't apply to the
// innermost piece of the variable swept wing"). A55BWingFlex never poses wing1, but wing1 hangs on the game's swing-wing hinge
// (SwingWingController -> AeroPart.SetHingeJoint, a PhysX HingeJoint about the anchor's Z), and every part outboard of it (wing2,
// wingtip, flap1, flap2) on part joints to it. Under load those joints give a little, which shows as the inner wing bending
// and its root sinking into the glove. Drawn only, as the flex: per side, the sweep angle is read from wing1's turn about the
// anchor's Z relative to the glove's anchor (swing-twist), and a hold node on each of those parts (holding everything drawn
// under the part, flex node included; never the part, its joint anchors or lift node) puts its drawing where the part would be
// if the hinge and the part joints were rigid at that angle. The parts, their bodies and joints are untouched.
// A side stops (holds reset) once its wing1 has left the aircraft; a part that has left is reset and skipped.
// Drawn only while the side's watched skin is on screen, except a side (or the root droop) whose hold nodes carry physics: the
// hardpoints with their stores (colliders, launch points) and wing1's lift node ride these holds, so those are posed every physics
// step on every copy, whatever the camera does (2026-12-18, code review: A55BPhysicsNodes).
// Serialized fields: Unity objects, primitives, Unity structs, arrays.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BWingHold : MonoBehaviour
    {
        public Transform[] anchor = new Transform[0];          // per side: the glove's wingSweepAnchor (hinge axis = its local Z)
        public Component[] wing = new Component[0];             // per side: the wing1 UnitPart
        public Vector3[] wingPosInAnchor = new Vector3[0];      // per side: wing1 in the anchor's space at the build (spread) pose
        public Quaternion[] wingRotInAnchor = new Quaternion[0];
        public Renderer[] watch = new Renderer[0];              // per side: wing1's skin
        public Transform[] holds = new Transform[0];            // hold nodes (children of their part, identity at rest)
        public Component[] holdPart = new Component[0];         // each hold's UnitPart
        public int[] holdSide = new int[0];
        public Vector3[] partPosInWing = new Vector3[0];        // each hold's part in wing1's space at the build pose
        public Quaternion[] partRotInWing = new Quaternion[0];
        // Root droop (pilot, 2026-12-15, screenshot of a loaded wing on the ground: "when there's a wing load, the wing literally just
        // sags lower, is there any way to visually improve the look so it looks like it angles downward?"). The glove is a part of its
        // own on joints to the core, the forward fuselage and the engine; under store weight those give and the glove, with the swing
        // wing on it, drops straight down, leaving a step at its seams. Drawn only: each root part (glove, gloveaft) is drawn rigid on
        // the core, then turned about the wing root line (along the core's forward axis through rootPoint) by the angle that drops
        // wing1's centre by the glove's own drop; wing1 and everything on it follow the drawn glove (the hinge anchor's drawn pose)
        public Transform core;
        public Component[] rootPart = new Component[0];         // the root parts (gloves first, one per side, then the rest)
        public Transform[] rootHold = new Transform[0];         // their hold nodes
        public int[] rootSide = new int[0];
        public Vector3[] rootPosInCore = new Vector3[0];        // each root part in the core's space at the build pose
        public Quaternion[] rootRotInCore = new Quaternion[0];
        public Vector3[] rootPoint = new Vector3[0];            // per side: a point on the wing root line (core space)
        public float[] droopArm = new float[0];                 // per side: wing1's centre from the root line (m)
        public Vector3[] anchorPosInGlove = new Vector3[0];     // per side: the hinge anchor in the glove's space at the build pose
        public Quaternion[] anchorRotInGlove = new Quaternion[0];
        public float maxDroopDeg = 4f;
        Matrix4x4[] drawnAnchor = new Matrix4x4[0]; bool[] drooping = new bool[0];

        // per side: the root turn (core space) from the glove's drop off its build pose
        Quaternion Droop(int s, Component glove)
        {
            var d = core.InverseTransformPoint(glove.transform.position) - rootPosInCore[s];
            float arm = s < droopArm.Length ? Mathf.Max(.5f, droopArm[s]) : 1f;
            float deg = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(d.y / arm, -1f, 1f)) * Mathf.Rad2Deg, -maxDroopDeg, maxDroopDeg);
            // positive deg lifts the outboard side (Unity: a positive turn about +Z takes +X toward +Y), so the turn is outward x deg
            float outward = Mathf.Sign(rootPosInCore[s].x - rootPoint[s].x);
            return Quaternion.AngleAxis(outward * deg, Vector3.forward);
        }

        // the root parts drawn rigid on the core and turned about the root line; the anchor's drawn pose per side
        void RootDroop()
        {
            if (!core || rootPart.Length == 0) return;
            if (drawnAnchor.Length != wing.Length) { drawnAnchor = new Matrix4x4[wing.Length]; drooping = new bool[wing.Length]; }
            for (int s = 0; s < wing.Length; s++)
            {
                drooping[s] = false;
                if (s >= rootPart.Length || Gone(rootPart[s]))
                {
                    // the glove has left: its side's root holds go back to rest (2026-12-17, code review)
                    for (int i = 0; i < rootHold.Length; i++) if (rootSide[i] == s && rootHold[i]) Rest(rootHold[i]);
                    continue;
                }
                var q = Droop(s, rootPart[s]);
                var turn = core.localToWorldMatrix * Matrix4x4.Translate(rootPoint[s]) * Matrix4x4.Rotate(q) * Matrix4x4.Translate(-rootPoint[s]);
                for (int i = 0; i < rootHold.Length; i++)
                {
                    if (rootSide[i] != s || !rootHold[i]) continue;
                    var p = rootPart[i];
                    if (Gone(p)) { rootHold[i].localPosition = Vector3.zero; rootHold[i].localRotation = Quaternion.identity; continue; }
                    var local = p.transform.worldToLocalMatrix * turn * Matrix4x4.TRS(rootPosInCore[i], rootRotInCore[i], Vector3.one);
                    if (Pose(local, out var hp, out var hq)) SetShare(rootHold[i], hp, hq, Share(hp, hq, HoldMaxMetres, HoldMaxDegrees)); else Rest(rootHold[i]);
                }
                drawnAnchor[s] = turn * Matrix4x4.TRS(rootPosInCore[s], rootRotInCore[s], Vector3.one) * Matrix4x4.TRS(anchorPosInGlove[s], anchorRotInGlove[s], Vector3.one);
                drooping[s] = true;
            }
        }

        bool failed, resting, hooked; bool[] stopped, rested; Component self;
        // 2026-12-18 (code review): per side, its holds carry physics (A55BPhysicsNodes.Carries): posed whatever the camera does;
        // likewise the root holds
        bool[] sidePhysics; bool rootPhysics;
        void FindPhysics()
        {
            sidePhysics = new bool[wing.Length];
            var hardpoints = A55BPhysicsNodes.Hardpoints(self);
            for (int i = 0; i < holds.Length; i++)
                if (i < holdSide.Length && holdSide[i] >= 0 && holdSide[i] < sidePhysics.Length && !sidePhysics[holdSide[i]] && A55BPhysicsNodes.Carries(holds[i], hardpoints)) sidePhysics[holdSide[i]] = true;
            rootPhysics = false;
            foreach (var h in rootHold) if (A55BPhysicsNodes.Carries(h, hardpoints)) { rootPhysics = true; break; }
        }

        bool Gone(Component p)
        {
            if (!p) return true;
            return A55BCompat.PartDetached(p);
        }

        // Commanded sweep (pilot, 2026-12-15: "variable wings sweep around when rolling at high speeds"). The game's swing-wing
        // hinge is a sprung HingeJoint whose spring target is the controller's currentAngle (IL: RotatorInput -> AeroPart.SetHingeJoint
        // targetPosition), so under roll loads the wing swings about that target against the spring. The drawn sweep is the
        // commanded one: at spawn the physical sweep p0 and the spring target t0 are taken, and the first time the target has moved
        // SweepCalibrateDeg the sign between the two is read from their changes; from then on the drawn sweep is p0 + sign x
        // (target - t0). Before that (the wing never swept) it stays at p0.
        // 2026-12-15 (pilot: "if i tab out and do something and then tab back in, the wings on the A-55B explode/break up in
        // pieces"). The first version took p0 / t0 on the first frame the wing was drawn, whatever the wing was doing, and read
        // the sign once, from one frame, even when the wing itself had not moved yet (Sign of about zero); a wrong reference or
        // sign stayed for the rest of the flight. Now: the reference is taken only once the spring target has stood still for
        // SweepSettleSeconds (the wing is on it); the sign is read only once the wing itself has followed by SweepFollowDeg; until
        // both are known the drawn sweep is the wing's own; and whenever the drawn sweep is more than SweepTrustDeg from the wing's
        // own for SweepDistrustSeconds, all of it is thrown away and learned again.
        // 2026-12-17 (pilot: "analyze the way the wing sweeping it set up, currently it moves in a "jank" manner sometimes"). Three
        // causes, all in this drawing, none in the game's sweep (its controller moves the spring target a steady 8 deg/s):
        //   1. the first sweep after each reference: the drawn wing stood still at p0 for the target's first SweepCalibrateDeg,
        //      then jumped those 3 deg onto the wing's own angle, then jumped again onto the commanded one. Now it stands at p0
        //      only while the target has not left t0 (SweepStillDeg), follows the wing's own angle until the sign is known, and
        //      the sign, once known, is kept through a new reference (it is geometry; only a distrusted drawing forgets it);
        //   2. every change of what is drawn (p0 / the wing's own angle / the commanded angle, and the fall back to the wing's
        //      own after a distrust) was a step. Each is now eased: the step is carried and run off at SweepEaseDegPerSecond;
        //   3. the spring target moves once a physics step and was read once a drawn frame, so at a frame rate above the physics
        //      rate the wing stood for some frames and stepped on others. The target is now sampled each physics step and drawn
        //      between the last two samples, as Unity interpolates a body.
        const float SweepCalibrateDeg = 3f, SweepFollowDeg = 1.5f, SweepSettleSeconds = .5f, SweepTrustDeg = 6f, SweepDistrustSeconds = .5f;
        const float SweepStillDeg = .05f, SweepEaseDegPerSecond = 3f, SweepEaseMaxDeg = 8f;
        const int DrawOwn = 0, DrawHeld = 1, DrawCommanded = 2;
        HingeJoint[] hinge; float[] nextHingeLook, p0, t0, sweepSign, lastTarget, steadySince, wrongSince, carry, lastDrawn;
        bool[] signKnown; int[] lastMode;
        static float TwistDeg(Quaternion d) => 2f * Mathf.Atan2(d.z, d.w) * Mathf.Rad2Deg;
        void Forget(int s, bool keepSign)
        {
            p0[s] = float.NaN; steadySince[s] = Time.time; wrongSince[s] = -1f;
            if (!keepSign) signKnown[s] = false;
        }
        void Unseen(int s) { if (lastDrawn != null && s < lastDrawn.Length) lastDrawn[s] = float.NaN; }   // nothing to ease from

        // 2026-12-18: the holds are written in the physics step (see FixedUpdate below), so the spring target is read there,
        // once a step, as it stands; the body itself carries the sweep between steps (Unity interpolates it)
        float Target(int s) => hinge[s].spring.targetPosition;
        float Eased(int s, float raw, int mode)
        {
            if (float.IsNaN(lastDrawn[s])) carry[s] = 0f;
            else if (mode != lastMode[s])
            {
                carry[s] = lastDrawn[s] - raw;
                if (Mathf.Abs(carry[s]) > SweepEaseMaxDeg) carry[s] = 0f;       // not a change of drawing: a hitch, a re-made joint
            }
            carry[s] = Mathf.MoveTowards(carry[s], 0f, SweepEaseDegPerSecond * Time.deltaTime);
            lastMode[s] = mode;
            return lastDrawn[s] = raw + carry[s];
        }
        float DrawnSweep(int s, float physical)
        {
            if (hinge == null || hinge.Length != wing.Length)
            {
                int n = wing.Length;
                hinge = new HingeJoint[n]; p0 = new float[n]; t0 = new float[n]; sweepSign = new float[n]; signKnown = new bool[n];
                lastTarget = new float[n]; steadySince = new float[n]; wrongSince = new float[n];
                carry = new float[n]; lastDrawn = new float[n]; lastMode = new int[n];
                nextHingeLook = new float[n];
                for (int i = 0; i < n; i++)
                {
                    p0[i] = lastTarget[i] = lastDrawn[i] = float.NaN;
                    steadySince[i] = Time.time; wrongSince[i] = -1f;
                }
            }
            // simple physics has no hinge: look for one at most twice a second, not every frame (2026-12-17, code review)
            if (!hinge[s] && wing[s] && Time.time >= nextHingeLook[s])
            {
                nextHingeLook[s] = Time.time + .5f;
                foreach (var hj in wing[s].GetComponents<HingeJoint>()) if (hj.useSpring) { hinge[s] = hj; break; }
                Forget(s, true);                // a new joint (spawn, repair, re-made after a break): its zero is not the old one's
                if (!hinge[s]) return Eased(s, physical, DrawOwn);
            }
            if (!hinge[s]) return Eased(s, physical, DrawOwn);
            float t = Target(s);
            if (float.IsNaN(lastTarget[s]) || Mathf.Abs(t - lastTarget[s]) > .01f) steadySince[s] = Time.time;
            lastTarget[s] = t;
            if (float.IsNaN(p0[s]))
            {
                if (Time.time - steadySince[s] < SweepSettleSeconds) return Eased(s, physical, DrawOwn);
                p0[s] = physical; t0[s] = t;
            }
            // TwistDeg spans +-360 (a quaternion's two hemispheres): read the wing's own angle on p0's turn (2026-12-17, code review)
            physical = p0[s] + Mathf.DeltaAngle(p0[s], physical);
            if (!signKnown[s])
            {
                if (Mathf.Abs(t - t0[s]) < SweepStillDeg) return Eased(s, p0[s], DrawHeld);       // not swept since the reference: held there
                if (Mathf.Abs(t - t0[s]) < SweepCalibrateDeg || Mathf.Abs(physical - p0[s]) < SweepFollowDeg) return Eased(s, physical, DrawOwn);
                sweepSign[s] = Mathf.Sign((physical - p0[s]) * (t - t0[s]));
                signKnown[s] = true;
            }
            float drawn = p0[s] + sweepSign[s] * (t - t0[s]);
            if (Mathf.Abs(Mathf.DeltaAngle(drawn, physical)) > SweepTrustDeg)
            {
                if (wrongSince[s] < 0f) wrongSince[s] = Time.time;
                else if (Time.time - wrongSince[s] > SweepDistrustSeconds) { Forget(s, false); return Eased(s, physical, DrawOwn); }
            }
            else wrongSince[s] = -1f;
            return Eased(s, drawn, DrawCommanded);
        }

        // A hold only ever takes up the give of a joint: centimetres and a few degrees (the swing wing's hold also the wing's
        // swing about its spring, which at the tip is more). A hold asked for more than this is not looking at joint give (a part
        // torn loose but not yet marked detached, a pose read across a physics hitch), so the part is drawn where it really is
        // 2026-12-18 (pilot: "the wingtips also sometimes teleport a meter or 2 away while rolling at high speeds", then, on the
        // physics-step build, "rotating at high speeds also causes the swing wing parts to glitch an teleport a bit"). The Pause
        // Probe: in hard rolls the wing2 / wingtip / flap2 holds of the pilot's aircraft flipped between 1.1-1.2 m and nothing,
        // several times a second, and the real tip stood 0.7 m off its place even in gentle slow-motion samples: the wing
        // really swings and bends that far, and the old limit (1.2 m, 15 deg) switched a hold straight to rest and back as the
        // wing crossed it. Now a hold over the limit is shortened, not dropped: Share() is the fraction of it that fits, and
        // every hold of a side is drawn at that one fraction (the smallest among them), so the side stays one piece and the
        // drawing leaves the rigid pose gradually, with no jump at the limit. The limit itself is wider (2 m, 25 deg).
        const float HoldMaxMetres = 2f, HoldMaxDegrees = 25f;
        // a hold as a move and a turn; false when it is no pose at all (NaN, a collapsed axis)
        internal static bool Pose(Matrix4x4 local, out Vector3 p, out Quaternion q)
        {
            p = local.GetColumn(3); q = Quaternion.identity;
            Vector3 f = local.GetColumn(2), u = local.GetColumn(1);
            if (float.IsNaN(p.x + p.y + p.z + f.x + f.y + f.z + u.x + u.y + u.z) || f.sqrMagnitude < 1e-8f || u.sqrMagnitude < 1e-8f) return false;
            q = Quaternion.LookRotation(f, u);
            return true;
        }
        // the fraction of a hold that stays within the limits (1: all of it)
        internal static float Share(Vector3 p, Quaternion q, float maxMetres, float maxDegrees)
        {
            float k = 1f, m = p.magnitude, a = Quaternion.Angle(Quaternion.identity, q);
            if (m > maxMetres) k = maxMetres / m;
            if (a > maxDegrees) k = Mathf.Min(k, maxDegrees / a);
            return k;
        }
        internal static void SetShare(Transform t, Vector3 p, Quaternion q, float k)
        {
            if (k >= 1f) { t.localPosition = p; t.localRotation = q; }
            else { t.localPosition = p * k; t.localRotation = Quaternion.Slerp(Quaternion.identity, q, k); }
        }
        static void Rest(Transform t) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; }
        Vector3[] holdP = new Vector3[0]; Quaternion[] holdQ = new Quaternion[0]; bool[] holdOk = new bool[0];

        // where wing1 would be (world) with a rigid hinge at its present (commanded) sweep angle
        // 2026-12-17 (code review, confirmed in the game's IL: AeroPart.SetHingeJoint). In simple physics (every remote aircraft, AI
        // on clients, a local aircraft far off) the game has no hinge: it parents wing1 under the anchor and turns the anchor itself
        // (localEulerAngles = 0, 0, sweep). Measured against the live anchor the sweep then read zero, and the root droop's
        // build-pose anchor drew the wing spread while it was swept (and the holds popped once they passed Believable); after a
        // simple-to-complex change the anchor kept its last angle and the wing was drawn off by it. So the sweep is measured, and
        // the wing drawn, against the anchor's build pose on the glove, which neither physics mode moves. Without a glove (gone,
        // or not bound) it falls back to the live anchor as before.
        bool BuildAnchor(int s, out Matrix4x4 m)
        {
            m = Matrix4x4.identity;
            if (s >= rootPart.Length || s >= anchorPosInGlove.Length || Gone(rootPart[s])) return false;
            m = rootPart[s].transform.localToWorldMatrix * Matrix4x4.TRS(anchorPosInGlove[s], anchorRotInGlove[s], Vector3.one);
            return true;
        }

        public Matrix4x4 Ideal(int s)
        {
            var a = anchor[s]; var w = wing[s].transform;
            bool built = BuildAnchor(s, out var bm);
            var aRot = built ? bm.rotation : a.rotation;
            var rel = Quaternion.Inverse(aRot) * w.rotation;                 // wing1 in the anchor's space now
            var d = rel * Quaternion.Inverse(wingRotInAnchor[s]);            // its turn from the build pose
            var twist = new Quaternion(0f, 0f, d.z, d.w);                    // the part of it about the hinge (anchor Z)
            float m = Mathf.Sqrt(twist.z * twist.z + twist.w * twist.w);
            twist = m > 1e-6f ? new Quaternion(0f, 0f, twist.z / m, twist.w / m) : Quaternion.identity;
            if (Application.isPlaying) twist = Quaternion.AngleAxis(DrawnSweep(s, TwistDeg(twist)), Vector3.forward);
            // on the glove's drawn (root-drooped) anchor when the root droop runs, else on the anchor as it is
            var am = (s < drooping.Length && drooping[s]) ? drawnAnchor[s] : built ? bm : a.localToWorldMatrix;
            return am * Matrix4x4.TRS(twist * wingPosInAnchor[s], twist * wingRotInAnchor[s], Vector3.one);
        }

        // 2026-12-18 (pilot: "When the game is paused, the wings on the A55B will randomly slightly teleport offset and back ...
        // this seems to be causing the "wings breaking" when I pause and tab out"; then "do the fix since that's what stock does").
        // The holds were written every drawn frame (LateUpdate). A hold node carries everything under its part, the hardpoints
        // and so the mounted stores with their colliders included; written between physics steps, where a body's transform is
        // its interpolated (lagging) pose, the engine re-based the wing body from that pose: measured with the Pause Probe, a
        // paused wing2 crept 0.3-1.6 mm a frame (body 3.4 m aft in 25 s), its hold compensating until it reached HoldMaxMetres
        // and let go (the visible jump), and physics snapped it back on resume (the breaks). The game moves what hangs under
        // a wing body only inside the physics step (SwingWingController.FixedUpdate -> RotatorInput.Animate turns the AB-4's
        // pylons there), where the transform is the physics pose. So the holds are written in FixedUpdate too: nothing is
        // written while the game is paused, and the easing (Time.deltaTime is the fixed step here) runs on physics time.
        void FixedUpdate()
        {
            if (failed) return;
            try
            {
                if (stopped == null || stopped.Length != wing.Length) { stopped = new bool[wing.Length]; rested = new bool[wing.Length]; }
                // 2026-12-18 (pilot: "when I switch to third person view, the very first frame has the swing wings sitting higher and
                // then they immediately sit in a lower position"): from the cockpit the wings are off screen, so their holds
                // were at rest, and they came back only at the first physics step after the view changed. The aircraft the
                // camera follows (the pilot's own, or one spectated) is posed whether its wings are on screen or not
                if (!self) self = GetComponent("Aircraft");
                // 2026-12-31: at rest without joints, as A55BRigidDraw; back with them, the sweep is eased from nothing (Unseen)
                if (A55BPhysicsNodes.HoldsRest(self)) { if (!resting) { resting = true; foreach (var h in rootHold) if (h) Rest(h); for (int s = 0; s < wing.Length; s++) { Reset(s); Unseen(s); } }
                    // a wing called lost lets go of its hinge on every plane with joints, drawn rigid or not (B57)
                    if (A55BPhysicsNodes.Simple(self)) A55BPhysicsNodes.Sleep(this, self, ref hooked);
                    else for (int s = 0; s < wing.Length; s++) if (!stopped[s] && Gone(wing[s])) { Release(wing[s]); stopped[s] = true; }
                    return; }
                resting = false;
                if (sidePhysics == null || sidePhysics.Length != wing.Length) FindPhysics();
                bool followed = A55BView.Followed(self);
                bool anySeen = followed || rootPhysics;
                for (int s = 0; s < watch.Length; s++) if (watch[s] && watch[s].isVisible) anySeen = true;
                if (anySeen || watch.Length == 0) RootDroop();
                for (int s = 0; s < wing.Length; s++)
                {
                    if (stopped[s]) continue;
                    if (!anchor[s] || Gone(wing[s])) { Reset(s); Release(wing[s]); stopped[s] = true; continue; }
                    // off screen: nothing is posed, and the holds go to rest, so a pose worked out before the window was left
                    // (alt-tab, minimised) is never what is drawn on the first frame back; never a side whose holds carry physics
                    if (!followed && !sidePhysics[s] && s < watch.Length && watch[s] && !watch[s].isVisible) { if (!rested[s]) { Reset(s); rested[s] = true; } Unseen(s); continue; }
                    rested[s] = false;
                    var ideal = Ideal(s);
                    // every hold of the side, then the one fraction of them all that keeps the largest within the limit
                    if (holdP.Length != holds.Length) { holdP = new Vector3[holds.Length]; holdQ = new Quaternion[holds.Length]; holdOk = new bool[holds.Length]; }
                    float share = 1f;
                    for (int i = 0; i < holds.Length; i++)
                    {
                        holdOk[i] = false;
                        if (holdSide[i] != s || !holds[i] || Gone(holdPart[i])) continue;
                        var want = ideal * Matrix4x4.TRS(partPosInWing[i], partRotInWing[i], Vector3.one);
                        holdOk[i] = Pose(holdPart[i].transform.worldToLocalMatrix * want, out holdP[i], out holdQ[i]);
                        if (holdOk[i]) share = Mathf.Min(share, Share(holdP[i], holdQ[i], HoldMaxMetres, HoldMaxDegrees));
                    }
                    for (int i = 0; i < holds.Length; i++)
                    {
                        if (holdSide[i] != s || !holds[i]) continue;
                        if (holdOk[i]) SetShare(holds[i], holdP[i], holdQ[i], share); else Rest(holds[i]);   // gone, or no pose
                    }
                }
            }
            catch (Exception e) { failed = true; foreach (var h in holds) if (h) Rest(h); Debug.LogWarning("A55BWingHold: wing hold stopped: " + e.Message); }
        }

        // 2026-12-28 (pilot: "wing shows broken but is still attached"). The game also calls a part lost when it is 0.5 m off its place and turned
        // 10 deg from its parent (AeroPart.CheckAttachment; a swept wing always is). That takes its lift but leaves the swing-wing hinge whole, so
        // the wing flew on as a dead one. Lost is lost: the hinge goes, as AeroPart.BreakAllJoints does with the ordinary joints
        static void Release(Component lost) { if (lost) foreach (var h in lost.GetComponents<HingeJoint>()) Destroy(h); }

        void Reset(int s)
        {
            for (int i = 0; i < holds.Length; i++)
                if (holdSide[i] == s && holds[i]) { holds[i].localPosition = Vector3.zero; holds[i].localRotation = Quaternion.identity; }
        }
    }
}

// A-55B rigid drawing of one part on another (pilot, 2026-12-15: "rolling at high speeds exposes the crack that connects the
// elevator tip"). The tailplane tip is a part of its own on joints to the tailplane; under roll and pitch loads the joints give
// and the seam between them opens. Drawn only, as A55BWingHold: each entry's hold node (between the part and its drawn contents)
// puts the drawing where the part would be if it sat rigid on its reference part at the build pose. Bodies, joints, colliders
// untouched. An entry stops (hold reset) once either part has left the aircraft. Only while the part's watched renderer is on
// screen, except an entry whose hold carries physics (and the entries it rides), posed on every copy whatever the camera does
// (2026-12-18, code review: FindPhysics). Serialized fields: Unity objects, primitives, Unity structs and arrays.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BRigidDraw : MonoBehaviour
    {
        public Component[] part = new Component[0];        // the UnitPart drawn rigid
        public Component[] reference = new Component[0];   // the UnitPart it is drawn on
        public Transform[] hold = new Transform[0];        // the part's hold node (identity at rest)
        public Vector3[] posInRef = new Vector3[0];        // the part in the reference's space at the build pose
        public Quaternion[] rotInRef = new Quaternion[0];
        public Renderer[] watch = new Renderer[0];
        // 2026-12-15 (pilot: "tail cracks on the upper piece and the part that connects the tail to the fuselage are visible at
        // high speed rolls"): entries chain (tailboom on engine, fin on tailboom, fin tip and rudder on fin ...). An entry whose
        // reference is drawn by an earlier entry (refEntry >= 0) rides that entry's drawn pose, so no seam along the chain opens
        public int[] refEntry = new int[0];
        // 2026-12-17 (pilot, a screenshot of hairline gaps along the LERX / fuselage / cockpit section cuts in level flight: "Plane
        // cracks are showing in normal flight; should be hidden and only show when plane breaks"). Every section is a body of its
        // own on joints, and since the solver went from 30/12 to 12/4 iterations (v.185) the joints give enough for the cuts to
        // open a few millimetres. Every section is now an entry, chained back to the core (the builder's RigidDrawPairs):
        //   referenceNode   the reference's node where it is no UnitPart of its own to ask (the core): never "gone"
        //   restInCockpit   an entry left where it really is while the camera sits in this aircraft's cockpit (the escape
        //                   capsule: the game's cockpit camera rides that body, so the cockpit must not move against it)
        public Transform[] referenceNode = new Transform[0];
        public bool[] restInCockpit = new bool[0];
        public Component aircraft;
        Matrix4x4[] drawn;
        const float HoldMaxMetres = .6f, HoldMaxDegrees = 12f;   // the chain (boom, fin, fin tip) adds up; joint give is far less

        bool failed, resting, hooked; bool[] stopped;
        // 2026-12-18 (code review): an entry whose hold carries physics (A55BPhysicsNodes.Carries: the bay and heater-bay hardpoints
        // with their stores, the flare ejectors, the stabilators' and rudders' lift nodes, the tail tips' joint anchors) is posed every
        // physics step on every copy, never put to rest because it is off screen; so is every entry it rides (its refEntry chain),
        // or its pose would still follow the camera through theirs
        bool[] physics;
        void FindPhysics()
        {
            physics = new bool[part.Length];
            var hardpoints = A55BPhysicsNodes.Hardpoints(aircraft);
            for (int i = 0; i < part.Length && i < hold.Length; i++) physics[i] = A55BPhysicsNodes.Carries(hold[i], hardpoints);
            for (int i = part.Length - 1; i >= 0; i--)
            {
                int r = i < refEntry.Length ? refEntry[i] : -1;
                if (physics[i] && r >= 0 && r < i) physics[r] = true;
            }
        }
        // 2026-12-22 (pilot: "pilot also pops through the canopy frame when ejecting"): the escape capsule leaves through its own joints and
        // its part never reads detached, so its hold went on drawing shell, canopy and frame back towards the aircraft, up to HoldMaxMetres,
        // while the pilot figure (on the body: it carries a collider) rose with the real capsule. A launched capsule is gone too.
        Component[] capsule; FieldInfo fLaunched;
        void FindCapsules()
        {
            capsule = new Component[part.Length];
            for (int i = 0; i < part.Length; i++)
            {
                capsule[i] = part[i] ? part[i].GetComponent("EscapeCapsule") : null;
                if (capsule[i] && fLaunched == null) fLaunched = FastRead.Up(capsule[i].GetType(), "launched");
            }
        }
        bool Launched(int i) => capsule[i] && fLaunched != null && FastRead.Bool(fLaunched, capsule[i]);
        bool Gone(Component p)
        {
            if (!p) return true;
            return A55BCompat.PartDetached(p);
        }

        // 2026-12-18: written in the physics step, as A55BWingHold (there for the reason): nothing under a part body is moved
        // between physics steps or while the game is paused
        void FixedUpdate()
        {
            if (failed) return;
            try
            {
                if (stopped == null || stopped.Length != part.Length) { stopped = new bool[part.Length]; drawn = new Matrix4x4[part.Length]; }
                // 2026-12-31 (players: slow in multiplayer): without joints nothing gives, so there is nothing to hide: the holds rest
                if (A55BPhysicsNodes.HoldsRest(aircraft)) { if (!resting) { resting = true; foreach (var h in hold) if (h) { h.localPosition = Vector3.zero; h.localRotation = Quaternion.identity; } } A55BPhysicsNodes.Sleep(this, aircraft, ref hooked); return; }
                resting = false;
                if (physics == null || physics.Length != part.Length) FindPhysics();
                if (capsule == null || capsule.Length != part.Length) FindCapsules();
                bool asked = false, inCockpit = false, followed = aircraft && A55BView.Followed(aircraft);
                for (int i = 0; i < part.Length; i++)
                {
                    drawn[i] = part[i] ? part[i].transform.localToWorldMatrix : Matrix4x4.identity;   // as it is, unless drawn below
                    if (stopped[i] || !hold[i]) continue;
                    var refNode = i < referenceNode.Length && referenceNode[i] ? referenceNode[i] : (i < reference.Length && reference[i] ? reference[i].transform : null);
                    bool refGone = i < reference.Length && reference[i] ? Gone(reference[i]) : !refNode;
                    if (Gone(part[i]) || refGone || Launched(i)) { hold[i].localPosition = Vector3.zero; hold[i].localRotation = Quaternion.identity; stopped[i] = true; continue; }
                    if (i < restInCockpit.Length && restInCockpit[i])
                    {
                        if (!asked) { asked = true; inCockpit = aircraft && A55BView.CockpitView(aircraft); }
                        if (inCockpit) { hold[i].localPosition = Vector3.zero; hold[i].localRotation = Quaternion.identity; continue; }
                    }
                    int r = i < refEntry.Length ? refEntry[i] : -1;
                    bool refDrawn = r >= 0 && r < i && !stopped[r];
                    // 2026-12-15 (pilot: parts "explode/break up in pieces" after tabbing out and back): off screen the hold goes to
                    // rest, so no pose from before the window was left is drawn on the first frame back; and a hold asked for more
                    // than joint give (HoldMax*) draws the part where it really is (A55BWingHold.Believable)
                    // (2026-12-18: not on the aircraft the camera follows, which is posed off screen too: A55BWingHold)
                    // (2026-12-18: never an entry that carries physics, or that one rides: FindPhysics)
                    if (!physics[i] && i < watch.Length && watch[i] && !watch[i].isVisible && !refDrawn && !followed) { hold[i].localPosition = Vector3.zero; hold[i].localRotation = Quaternion.identity; continue; }
                    var refM = refDrawn ? drawn[r] : refNode.localToWorldMatrix;
                    var want = refM * Matrix4x4.TRS(posInRef[i], rotInRef[i], Vector3.one);
                    var local = part[i].transform.worldToLocalMatrix * want;
                    if (!A55BWingHold.Pose(local, out var hp, out var hq)) { hold[i].localPosition = Vector3.zero; hold[i].localRotation = Quaternion.identity; continue; }
                    // 2026-12-18: a hold over the limit is shortened to it, not dropped (A55BWingHold.Share: no jump at the limit);
                    // what rides this entry rides the pose it is really drawn at
                    float share = A55BWingHold.Share(hp, hq, HoldMaxMetres, HoldMaxDegrees);
                    A55BWingHold.SetShare(hold[i], hp, hq, share);
                    drawn[i] = share >= 1f ? want : part[i].transform.localToWorldMatrix * Matrix4x4.TRS(hold[i].localPosition, hold[i].localRotation, Vector3.one);
                }
            }
            catch (Exception e) { failed = true; foreach (var h in hold) if (h) { h.localPosition = Vector3.zero; h.localRotation = Quaternion.identity; } Debug.LogWarning("A55BRigidDraw: stopped: " + e.Message); }
        }

        // 2026-12-18 (pilot: "the A-55B "jolts" slightly when I switch views and go back to cockpit view"). The camera rides the
        // capsule's body from the frame the cockpit view is entered, but the capsule's hold went to rest only at the next
        // physics step, so the cockpit was drawn off its camera by the joint's give for a frame or two. Entering the cockpit
        // view puts those holds to rest in the same frame (once: a hold already at rest is not written). They carry no collider
        // (the builder's RigidKeep leaves those on the body), so this write between physics steps moves no body. Leaving the
        // cockpit view, the next physics step draws them rigid again.
        void LateUpdate()
        {
            if (failed || !aircraft || restInCockpit.Length == 0 || stopped == null) return;
            if (!A55BView.CockpitView(aircraft)) return;
            for (int i = 0; i < hold.Length && i < restInCockpit.Length; i++)
            {
                if (!restInCockpit[i] || !hold[i] || stopped[i]) continue;
                if (hold[i].localPosition != Vector3.zero || hold[i].localRotation != Quaternion.identity)
                { hold[i].localPosition = Vector3.zero; hold[i].localRotation = Quaternion.identity; }
            }
        }
    }
}

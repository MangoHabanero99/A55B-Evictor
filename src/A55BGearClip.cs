// A-55B gear from its Blender clip (pilot, 2026-12-08: "rear wheels are not springing on the joint and instead the axle is going
// up and down"; "rear landing gears not stowing properly and the doors are not opening correctly").
//
// The game's LandingGear swings one hinge about one axis, turns one strut, straight-lines each door's Euler angles and at the
// end zeroes them, and slides the wheel's carrier along the strut for the suspension. The A-55B main legs also shorten 0.40 m
// as they stow, twist 90 deg, fold their braces and torque links, and the upper door opens only part of the way through.
// So the game's gear keeps contact, springs, brakes, steering and its retract/door state machine on hidden stand-in nodes
// (fold driver, door driver, unsprung), and this component poses the visible gear from the Blender clip (baked per frame by
// the builder: frame 0 down, StowFrame stowed, ShutFrame doors shut):
//   frame = fold < 1 ? StowFrame x fold : StowFrame + (ShutFrame - StowFrame) x (1 - doorOpen)
// fold = the fold driver's turn / foldDegrees; doorOpen = the door driver's turn / 90 (the game opens the doors over 1 s before
// a leg moves down and shuts them over 1 s after it is up). With the gear down, the oleo (the slide: piston, knuckle, axle,
// wheel) follows the game's suspension along the strut, and the two torque links are turned about their pivots so they
// still meet at the elbow.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only (SB-3 0.11.15).
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BGearClip : MonoBehaviour
    {
        // one entry per gear
        public Transform[] foldDriver = new Transform[0];   // the game's gearHinge (hidden)
        public Quaternion[] foldBase = new Quaternion[0];  // its local rotation with the gear down
        public float[] foldDegrees = new float[0];
        public Transform[] doorDriver = new Transform[0];   // the game's one gear door (hidden): identity shut, 90 deg about X open
        public Transform[] unsprung = new Transform[0], bumpStop = new Transform[0];   // the game's suspension nodes (hidden)
        public float[] restDrop = new float[0];             // suspensionTravel - wheelRadius
        public Transform[] slide = new Transform[0];        // the oleo's moving part (null: none)
        public Transform[] linkUpper = new Transform[0], linkLower = new Transform[0];   // torque links (null: none)
        public Vector3[] elbowUpper = new Vector3[0], elbowLower = new Vector3[0];       // each link's elbow end, in its own space
        // the clip: node i of gear nodeGear[i], frames samples each
        public Transform[] nodes = new Transform[0];
        public int[] nodeGear = new int[0];
        public Vector3[] pos = new Vector3[0];
        public Quaternion[] rot = new Quaternion[0];
        public int frames;
        public float stowFrame = 90f, shutFrame = 120f;
        // 2026-12-12 (pilot: "when the landing gears break off, they appear like they're stowed in the aircraft instead of just
        // breaking off into the ground"): the game's LandingGear.BreakWheel takes the gearHinge (our fold driver) out of the
        // aircraft and gives it a Rigidbody; its turn then reads as "folded", and the clip posed the leg stowed. A gear whose fold
        // driver has a Rigidbody is broken: posing stops, and its visible leg (visibleLeg, when the driver is a hidden stand-in:
        // the main legs) moves under the driver as it is at that moment, so it falls with it and the game's Destroy takes it too.
        public Transform[] visibleLeg = new Transform[0];   // null: the fold driver is the visible hinge itself (nose)

        // pilot, 2026-12-22 (the nose gear in game, its collar pushed up the chrome and the links left behind): "the bottom part of it
        // should be fixed to the gear". The nose's oleo and torque links are not in the clip (its hinge alone retracts), so their rest
        // pose is kept from the first pose on and put back before every new one; a clip gear's comes from the clip
        bool[] fromClip, based;
        float[] shown; Vector3[] slideBase; Vector3[] lowerBasePos; Quaternion[] upperBaseRot, lowerBaseRot; bool[] broken;

        public float Frame(float fold, float doorOpen) => fold < .999f ? stowFrame * Mathf.Clamp01(fold) : stowFrame + (shutFrame - stowFrame) * (1f - Mathf.Clamp01(doorOpen));

        public float Fold(int g) => foldDriver[g] ? Mathf.Clamp01(Quaternion.Angle(foldDriver[g].localRotation, foldBase[g]) / Mathf.Max(1f, Mathf.Abs(foldDegrees[g]))) : 0f;
        // the cockpit's gear lamps (A55BCockpit): a leg broken off (its fold driver gone or taken out with a Rigidbody)
        public bool Broken(int g) => g < foldDriver.Length && ((broken != null && g < broken.Length && broken[g]) || !foldDriver[g] || foldDriver[g].GetComponent<Rigidbody>());
        public float DoorOpen(int g) => doorDriver[g] ? Mathf.Clamp01(Quaternion.Angle(doorDriver[g].localRotation, Quaternion.identity) / 90f) : 1f;

        void Ensure()
        {
            int n = foldDriver.Length;
            if (shown != null && shown.Length == n) return;
            shown = new float[n]; slideBase = new Vector3[n]; lowerBasePos = new Vector3[n]; upperBaseRot = new Quaternion[n]; lowerBaseRot = new Quaternion[n];
            broken = new bool[n]; based = new bool[n]; fromClip = new bool[n];
            for (int g = 0; g < n; g++) fromClip[g] = slide[g] && Array.IndexOf(nodes, slide[g]) >= 0;
            for (int g = 0; g < n; g++) shown[g] = -1f;
        }

        // the clip pose of gear g at a (fractional) frame
        public void PoseAt(int g, float frame)
        {
            Ensure();
            float f = Mathf.Clamp(frame, 0f, frames - 1); int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, frames - 1); float t = f - a;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodeGear[i] != g || !nodes[i]) continue;
                int k = i * frames;
                nodes[i].localPosition = Vector3.Lerp(pos[k + a], pos[k + b], t);
                nodes[i].localRotation = Quaternion.Slerp(rot[k + a], rot[k + b], t);
            }
            shown[g] = frame;
            if (based[g] && !fromClip[g])
            {
                if (slide[g]) slide[g].localPosition = slideBase[g];
                if (linkUpper[g]) linkUpper[g].localRotation = upperBaseRot[g];
                if (linkLower[g]) { linkLower[g].localPosition = lowerBasePos[g]; linkLower[g].localRotation = lowerBaseRot[g]; }
                return;
            }
            based[g] = true;
            if (slide[g]) slideBase[g] = slide[g].localPosition;
            if (linkUpper[g]) upperBaseRot[g] = linkUpper[g].localRotation;
            if (linkLower[g]) { lowerBasePos[g] = linkLower[g].localPosition; lowerBaseRot[g] = linkLower[g].localRotation; }
        }

        // the oleo pushed up the strut by c (m) from the clip pose, the torque links re-solved to meet; returns the elbow gap (m)
        public float Compress(int g, float c)
        {
            Ensure();
            if (!slide[g]) return 0f;
            var up = unsprung[g] ? unsprung[g].up : Vector3.up;
            var s = slide[g];
            s.localPosition = slideBase[g] + (s.parent ? s.parent.InverseTransformVector(up * c) : up * c);
            var lu = linkUpper[g]; var ll = linkLower[g];
            if (!lu || !ll) return 0f;
            lu.localRotation = upperBaseRot[g]; ll.localPosition = lowerBasePos[g]; ll.localRotation = lowerBaseRot[g];
            if (Mathf.Abs(c) < 1e-5f) return (lu.TransformPoint(elbowUpper[g]) - ll.TransformPoint(elbowLower[g])).magnitude;
            Vector3 p1 = lu.position, e = lu.TransformPoint(elbowUpper[g]), p2 = ll.position, e2 = ll.TransformPoint(elbowLower[g]);
            float la = (e - p1).magnitude, lb = (e2 - p2).magnitude;
            var n = Vector3.Cross(e - p1, p2 - p1).normalized;
            ll.position = p2 + up * c; var p2n = ll.position;
            var d = p2n - p1; float dl = d.magnitude; if (dl < 1e-4f) return 0f;
            var u = d / dl;
            float x = (la * la - lb * lb + dl * dl) / (2f * dl), h = Mathf.Sqrt(Mathf.Max(0f, la * la - x * x));
            var w = Vector3.Cross(n, u).normalized; if (Vector3.Dot(w, e - p1) < 0) w = -w;
            var en = p1 + u * x + w * h;
            lu.rotation = Quaternion.FromToRotation(e - p1, en - p1) * lu.rotation;
            var e2now = ll.TransformPoint(elbowLower[g]);
            ll.rotation = Quaternion.FromToRotation(e2now - p2n, en - p2n) * ll.rotation;
            return (lu.TransformPoint(elbowUpper[g]) - ll.TransformPoint(elbowLower[g])).magnitude;
        }

        // the game's suspension compression of gear g: how far its unsprung sits above where it hangs at full extension
        public float Compression(int g)
        {
            if (!unsprung[g] || !bumpStop[g]) return 0f;
            return Vector3.Dot(unsprung[g].position - bumpStop[g].position, unsprung[g].up) + restDrop[g];
        }

        // 2026-12-17 (pilot: "make the landing gear bay doors break off if they hit the ground"): the doors' tear-off runs beside
        // the clip (A55BGearDoors, added here at spawn); a door it frees leaves the clip, or it would be posed where it was
        void Start() { if (!GetComponent<A55BGearDoors>()) gameObject.AddComponent<A55BGearDoors>(); }
        public void Release(Transform door)
        {
            for (int i = 0; i < nodes.Length; i++) if (nodes[i] && (nodes[i] == door || nodes[i].IsChildOf(door))) nodes[i] = null;
            watch = null;   // the on-screen watch list is rebuilt without it
        }

        // performance pass (2026-12-12): the visible gear is drawn detail only, so it is posed every frame while it is on screen
        // within 1 km and every 0.25 s otherwise (A55BView.Due); the broken-leg check runs every frame
        Renderer[] watch; Component unit; float nextSlow;

        // 2026-12-31: with its gear up and locked the game's LandingGear is off, and only a gear order or the loss of a leg can move anything (0.35 IL: OnSetGear,
        // BreakWheel). So on another player's plane this rests then, once every leg is posed behind shut doors, until the game raises one of those two events
        const int LockedRetracted = 1;
        System.Reflection.FieldInfo fGearState; bool hookTried, hooked;
        void RestStowed()
        {
            if (!A55BView.Remote(unit) || FastRead.Int(fGearState ??= FastRead.Up(unit.GetType(), "gearState"), unit) != LockedRetracted) return;
            if (!hookTried)
            {
                hookTried = true; int legs = 0;
                foreach (var c in unit.GetComponentsInChildren(unit.GetType().Assembly.GetType("LandingGear", true), true)) if (A55BView.WakeOn(this, c, "onGearBreak")) legs++;
                hooked = legs == foldDriver.Length && A55BView.WakeOn(this, unit, "onSetGear");
            }
            if (hooked) enabled = false;
        }

        void LateUpdate()
        {
            Ensure();
            if (watch == null) { watch = A55BView.Watch(nodes); unit = GetComponent("Aircraft"); }
            bool due = A55BView.Due(watch, unit, ref nextSlow, .25f), still = due;
            for (int g = 0; g < foldDriver.Length; g++)
            {
                if (broken[g]) continue;
                if (!foldDriver[g] || foldDriver[g].GetComponent<Rigidbody>())
                {
                    broken[g] = true;
                    Stowed(g, false);
                    var leg = g < visibleLeg.Length ? visibleLeg[g] : null;
                    if (leg && foldDriver[g]) leg.SetParent(foldDriver[g], true);
                    continue;
                }
                if (!due) continue;
                float fold = Fold(g), frame = Frame(fold, DoorOpen(g));
                if (Mathf.Abs(frame - shown[g]) > 1e-3f) PoseAt(g, frame);
                if (slide[g]) Compress(g, fold < .01f ? Mathf.Clamp(Compression(g), -.05f, 1f) : 0f);
                Stowed(g, frame >= shutFrame - .01f); still &= stowHidden[g];
            }
            if (still) RestStowed();
        }

        // 2026-12-18 (pilot, a screenshot of two dark dots on the nose's side panel: "in high G turns the landing gear lights pop
        // through the bay doors"). The gear mounts stay on their section's body (they hold the gear's colliders: the builder's
        // RigidKeep), while the doors are drawn rigid on the reference part (A55BRigidDraw); under load the section's joints give,
        // the doors are drawn where a rigid airframe would have them and the stowed gear where its body really is, so the lamps
        // and wheels can stand through the shut doors. A stowed gear behind shut doors cannot be seen, so it is not drawn: every
        // renderer under the gear's mount (the visible leg's, or the fold driver's, ancestor that is a child of its UnitPart) except anything named as a
        // door, through Renderer.forceRenderingOff (the game and A55BLods own `enabled`). Drawn again as soon as a door opens, and
        // for good once the leg has broken off.
        Renderer[][] stowRenderers; bool[] stowHidden;
        void Stowed(int g, bool hide)
        {
            if (stowHidden == null || stowHidden.Length != foldDriver.Length) { stowHidden = new bool[foldDriver.Length]; stowRenderers = new Renderer[foldDriver.Length][]; }
            if (stowHidden[g] == hide) return;
            if (stowRenderers[g] == null) stowRenderers[g] = MountRenderers(g);
            foreach (var r in stowRenderers[g]) if (r) r.forceRenderingOff = hide;
            stowHidden[g] = hide;
        }
        Renderer[] MountRenderers(int g)
        {
            var driver = g < visibleLeg.Length && visibleLeg[g] ? visibleLeg[g] : foldDriver[g];   // main legs: the visible hinge
            if (!driver) return new Renderer[0];
            var partType = Type.GetType("UnitPart, Assembly-CSharp", false);
            Transform mount = driver;
            while (mount.parent && !(partType != null && mount.parent.GetComponent(partType)) && mount.parent != transform) mount = mount.parent;
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in mount.GetComponentsInChildren<Renderer>(true))
            {
                bool door = false;
                for (var t = r.transform; t && t != mount.parent; t = t.parent) if (t.name.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0) { door = true; break; }
                if (!door) list.Add(r);
            }
            return list.ToArray();
        }
    }
}

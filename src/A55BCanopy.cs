// A-55B canopy and hatch from the Blender clip (pilot's cockpit wiring spec, section 6; v.132 EvictorCanopy.fbx).
// The canopy (canopyHinge, forward-hinged, 0 shut .. 42 deg at frame openFrame) and the aft hatch (canopyAftHinge, opening
// frames 6..30 to 55 deg) each ride two-stage jacks the clip poses with them. The game's Canopy keeps its open amount
// (openAmount, raised by Aircraft.OpenCanopies: the hangar preview, and after an escape-capsule landing) and cracks the inner
// glass; it turns nothing (no canopyHinges). This component poses every clip node at
//   frame = openFrame x max(Canopy.openAmount, parked)
// where parked eases to 1 at parkedRate/s while the aircraft stands on its wheels, stopped, at idle (the SB-3's parked-canopy
// rule, SuperBuccaneerSystems.parkedCanopyRate) and back to 0 otherwise. Only until it first closes (closedOnce): after that only
// the game's own open amount opens it. The canopy never jettisons: the escape capsule
// launches with it shut (EscapeCapsule.canopies is empty).
// Serialized fields: Unity objects, primitives, Unity structs and arrays only. Per-frame game reads go through FastRead (2026-12-18).
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BCanopy : MonoBehaviour
    {
        public Component canopy;                       // the game's Canopy
        public A55BGearClip gear;                      // weight on wheels (its gears' compression)
        public Transform[] nodes = new Transform[0];   // canopy, hatch and their jacks
        public Vector3[] pos = new Vector3[0];
        public Quaternion[] rot = new Quaternion[0];
        public int frames;
        public float openFrame = 30f;
        public float parkedRate = .35f;                // 0 -> 1 in about 3 s
        // pilot, 2026-12-10: "have the glass canopy close first, then the rear canopy piece second". The nodes are two groups (0 the
        // canopy, 1 the aft hatch), each moving over its own clip frames (groupStart .. groupEnd); of the open amount the hatch takes
        // the first hatchShare and the canopy the rest, so opening lifts the hatch, then the canopy, and closing shuts the canopy
        // first, then the hatch (checked in Blender: the hatch's first frame past shut reaches 4.2 mm into the shut canopy's seam,
        // less than the 18 mm the two already overlap there shut, and clears from the next). Old prefabs without groups pose all
        // nodes at one frame, as before
        public int[] group = new int[0];
        public float[] groupStart = new float[0], groupEnd = new float[0];
        public float hatchShare = .5f;

        // pilot, 2026-12-12: "Damage to the cockpit area should also damage the cockpit glass". The game's Canopy cracks its glass
        // (canopy_int's _Cracked_Amount) from its one attachedPart, our capsule, which sits inside the cockpit section and is seldom
        // hit. Here every part in crackParts drives it, with the game's curve sqrt(1 - clamp01((HP - crackStartHP) / (100 -
        // crackStartHP))) on the worst of them, written on each part's damage event (after the game's own write) and on repair.
        public Component[] crackParts = new Component[0];
        public Renderer[] crackGlass = new Renderer[0];
        public float crackStartHP = 60f;
        static readonly int CrackedId = Shader.PropertyToID("_Cracked_Amount");
        FieldInfo fHp; float crackShown = -1f;

        void Start()
        {
            for (int i = 0; i < crackParts.Length; i++)
            {
                var part = crackParts[i]; if (!part) continue;
                var ev = part.GetType().GetEvent("onApplyDamage", Any);
                if (fHp == null) fHp = FastRead.Up(part.GetType(), "hitPoints");
                if (ev == null || fHp == null) continue;
                var bind = typeof(A55BCanopy).GetMethod(nameof(BindCrack), BindingFlags.Instance | BindingFlags.NonPublic).MakeGenericMethod(ev.EventHandlerType.GetGenericArguments()[0]);
                bind.Invoke(this, new object[] { part, ev });
            }
        }
        void BindCrack<T>(Component part, EventInfo ev) { Action<T> h = _ => { if (this) Crack(); }; ev.GetAddMethod(true).Invoke(part, new object[] { h }); }

        public float CrackAmount()
        {
            float worst = 0f;
            foreach (var p in crackParts)
            {
                if (!p) continue;
                float hp = fHp != null && fHp.FieldType == typeof(float) ? FastRead.Float(fHp, p, 100f) : 100f;
                worst = Mathf.Max(worst, Mathf.Sqrt(1f - Mathf.Clamp01((hp - crackStartHP) / Mathf.Max(1f, 100f - crackStartHP))));
            }
            return worst;
        }

        void Crack()
        {
            // written on every damage event, even when unchanged, so it stands over the game's own write from the capsule alone
            float a = CrackAmount(); crackShown = a;
            cracked = true; foreach (var r in crackGlass) if (r) r.material.SetFloat(CrackedId, a);
        }
        // r.material above is a copy per pane; nobody else gives them back
        bool cracked;
        void OnDestroy() { if (cracked) foreach (var r in crackGlass) if (r) Destroy(r.material); }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo fOpen, fInputs, fThrottle; Component aircraft; Rigidbody body;
        bool bound; float parked, shown = -1f;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        void Bind()
        {
            bound = true;
            if (canopy) fOpen = Up(canopy.GetType(), "openAmount");
            aircraft = GetComponent("Aircraft"); body = GetComponent<Rigidbody>();
            // the capsule part is Aircraft.cockpit (air spawns move parts off the root before the first frame, so not a child search first)
            var cockpitPart = aircraft ? Up(aircraft.GetType(), "cockpit")?.GetValue(aircraft) as Component : null;
            capsule = cockpitPart ? cockpitPart.GetComponent("EscapeCapsule") : null;
            if (!capsule) foreach (var c in GetComponentsInChildren<Component>(true)) if (c && c.GetType().Name == "EscapeCapsule") { capsule = c; break; }
            if (capsule) fLaunched = Up(capsule.GetType(), "launched");
            if (aircraft) { fInputs = Up(aircraft.GetType(), "controlInputs"); fThrottle = fInputs?.FieldType.GetField("throttle", Any); }
        }

        // pilot, 2026-12-17: "the canopy glass shouldnt open when ejected". Game 0.35 IL (Aircraft.EjectionSequence): with an escape
        // capsule it launches the capsule, waits, then runs RpcJettisonCanopy, which calls OpenCanopies if the aircraft counts as
        // landed (the wreck down by then) and Canopy.Eject otherwise (a no-op here: no ejectionTransform). OpenCanopies raised our
        // Canopy's openAmount and this component opened the glass on the flying capsule. So once the capsule has launched the canopy
        // stays shut (the parked rule too). A ground egress (landed: no capsule, the game opens the canopy) is unchanged.
        Component capsule; FieldInfo fLaunched;
        internal bool CapsuleLaunched => capsule && fLaunched != null && FastRead.Bool(fLaunched, capsule);
        public float Amount => CapsuleLaunched ? 0f : Mathf.Max(parked, canopy && fOpen != null ? Mathf.Clamp01(FastRead.Float(fOpen, canopy)) : 0f);

        public void PoseAt(float frame)
        {
            for (int i = 0; i < nodes.Length; i++) PoseNode(i, frame);
            shown = frame;
        }

        void PoseNode(int i, float frame)
        {
            if (!nodes[i]) return;
            float f = Mathf.Clamp(frame, 0f, frames - 1); int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, frames - 1); float t = f - a;
            int k = i * frames;
            nodes[i].localPosition = Vector3.Lerp(pos[k + a], pos[k + b], t);
            nodes[i].localRotation = Quaternion.Slerp(rot[k + a], rot[k + b], t);
        }

        // the clip frame each group shows at open amount u (see group)
        public float GroupFrame(int g, float u)
        {
            float local = g == 1 ? Mathf.Clamp01(u / Mathf.Max(1e-3f, hatchShare)) : Mathf.Clamp01((u - hatchShare) / Mathf.Max(1e-3f, 1f - hatchShare));
            return Mathf.Lerp(groupStart[g], groupEnd[g], local);
        }

        public void PoseAmount(float u)
        {
            bool grouped = group.Length == nodes.Length && groupStart.Length >= 2 && groupEnd.Length >= 2;
            if (!grouped) { PoseAt(openFrame * u); return; }
            for (int i = 0; i < nodes.Length; i++) PoseNode(i, GroupFrame(Mathf.Clamp(group[i], 0, 1), u));
            shown = openFrame * u;
        }

        // pilot, 2026-12-22: "stop the canopy from reopening once it closes for the first time and your parked. stock planes dont do
        // that". The crew closes it once, by raising the throttle while it stands open or by moving off; from then on the parked rule
        // is off. An aircraft that starts in the air is moving, so it never opens after its landing either. A wheel settling at the
        // spawn is neither, so it does not count as a closing.
        const float MovingOff = 2f;   // m/s
        bool closedOnce;

        bool Parked()
        {
            if (closedOnce || !gear || !body || fInputs == null) return false;
            bool loaded = false;
            for (int g = 0; g < gear.foldDriver.Length; g++) loaded |= gear.Fold(g) < .01f && gear.Compression(g) > .015f;
            var inputs = FastRead.Object(fInputs, aircraft);
            float throttle = inputs != null && fThrottle != null ? FastRead.Float(fThrottle, inputs, 1f) : 1f;
            float speed = body.velocity.magnitude;
            if (speed > MovingOff || (parked > 0f && throttle >= .02f)) { closedOnce = true; return false; }
            return loaded && speed < .5f && throttle < .02f;
        }

        // performance pass (2026-12-12): the parked test (reflection) runs every 0.25 s. The canopy, hatch and jacks are posed only
        // when the opening changes, every frame then (2026-12-13, pilot: "The animation for the canopy opening looks like its 3 frames
        // per second on the aircraft spawn screen": the preview aircraft has no view distance, so the far-away 0.25 s gate held it)
        float nextParked; bool parkedNow;

        void LateUpdate()
        {
            if (!bound) Bind();
            if (Application.isPlaying)
            {
                if (Time.time >= nextParked) { nextParked = Time.time + .25f; parkedNow = Parked(); }
                parked = Mathf.MoveTowards(parked, parkedNow ? 1f : 0f, parkedRate * Time.deltaTime);
            }
            float u = Amount;
            if (Mathf.Abs(openFrame * u - shown) > 1e-3f) PoseAmount(u);
        }
    }
}

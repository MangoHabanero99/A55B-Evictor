// A-55B wing spoilers (pilot, 2026-12-08): up-only spoilers for roll and yaw, each one held down once the wing sweep tucks it
// under the glove ("do the runtime script but also turn off each spoiler when it gets tucked into the wing").
//
// The game's control surfaces cannot do this: a ControlSurface turns its visible mesh by input x range, clamped to +-range
// (equal both ways), and the only up-only motion (the split) follows yaw and zero throttle, never roll
// (ControlSurfaceJob_Math). So the stock wing ControlSurface keeps the roll aerodynamics on a hidden driver node, and this
// component moves the visible spoilers:
//   raise = clamp01(rollShare * roll * rollDir + yawShare * yaw * yawDir) * maxUp      (deg, up only)
// rollDir is the side's wing ControlSurface roll sign times the spoiler's up sign, so a spoiler rises where that surface would
// swing up (the down-going wing); yawDir is the side the AB-4's split drag brakes open for the same yaw (right for yaw > 0).
// A spoiler is held down from (tuckDeg - lead) of sweep, where tuckDeg is measured in Blender (a55b_spoiler_tuck.py: the
// sweep from which it slides under fixed structure or, raised, would touch it) and lead covers the time it needs to close
// while the wing keeps sweeping. A side's wing ControlSurface is locked (stock SetLocked) once lockWhenTucked of its
// spoilers are tucked, so the roll authority goes with them.
//
// Serialized fields are Unity objects, primitives and arrays only (SB-3 0.11.15: a nested [Serializable] class on a runtime
// component arrived null in game). Game types are reached by reflection (the DLL references UnityEngine only).
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BSpoilers : MonoBehaviour
    {
        public Transform[] hinges = new Transform[0];   // spoiler hinge nodes (turn about local X)
        public float[] upSign = new float[0];           // +1 / -1: the local-X turn that raises it
        public float[] rollDir = new float[0];          // +1 / -1: roll input sign that raises it
        public float[] yawDir = new float[0];           // +1 / -1: yaw input sign that raises it
        public float[] tuckDeg = new float[0];          // sweep (deg) from which it is tucked; 999 = never
        public int[] rotator = new int[0];              // index of its wing's RotatorInput in the SwingWingController
        public Component[] wingPart = new Component[0]; // the UnitPart it rides (held still once detached)
        public Component swingWing;                     // SwingWingController
        public Component[] rollSurfaces = new Component[0];  // each side's stock wing ControlSurface (roll aero)
        public int[] rollSurfaceRotator = new int[0];
        public int lockWhenTucked = 2;
        public float maxUp = 45f, rollShare = 1f, yawShare = .6f, servoSpeed = 120f, sweepRate = 10f;

        // the big wing vapours at the bend: full size with the wing spread, vapourSweptSize of it at full sweep (pilot, 2026-12-28)
        public ParticleSystem[] sweepVapour = new ParticleSystem[0];
        public float vapourSweptSize = .5f, vapourFullSweep = 54.5f;
        ParticleSystem.MinMaxCurve[] vapourSize, vapourSpeed; float vapourNow = 1f;
        // both ends of the random range: startSizeMultiplier sets the upper one only
        static ParticleSystem.MinMaxCurve Times(ParticleSystem.MinMaxCurve c, float k) => c.mode == ParticleSystemCurveMode.TwoConstants ? new ParticleSystem.MinMaxCurve(c.constantMin * k, c.constantMax * k) : new ParticleSystem.MinMaxCurve(c.constant * k);
        public float VapourShare(float sweep) => Mathf.Lerp(1f, vapourSweptSize, sweep / vapourFullSweep);
        void Vapour(float sweep)
        {
            if (sweepVapour.Length == 0) return;
            if (vapourSize == null) { vapourSize = Array.ConvertAll(sweepVapour, p => p ? p.main.startSize : default); vapourSpeed = Array.ConvertAll(sweepVapour, p => p ? p.main.startSpeed : default); }
            float share = VapourShare(sweep); if (Mathf.Abs(share - vapourNow) < .01f) return; vapourNow = share;
            for (int i = 0; i < sweepVapour.Length; i++) if (sweepVapour[i]) { var m = sweepVapour[i].main; m.startSize = Times(vapourSize[i], share); m.startSpeed = Times(vapourSpeed[i], share); }      // new puffs only
        }

        Quaternion[] rest; float[] now;
        object inputs; FieldInfo fRoll, fYaw, fRotators, fCurrentAngle;
        MethodInfo mDetached, mSetLocked;
        bool[] lockedNow; bool ok;

        void Start()
        {
            rest = new Quaternion[hinges.Length]; now = new float[hinges.Length];
            for (int i = 0; i < hinges.Length; i++) if (hinges[i]) rest[i] = hinges[i].localRotation;
            lockedNow = new bool[rollSurfaces.Length];
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var aircraft = GetComponent("Aircraft");
            var getInputs = aircraft ? aircraft.GetType().GetMethod("GetInputs", Any) : null;
            inputs = getInputs != null ? getInputs.Invoke(aircraft, null) : null;
            if (inputs != null) { fRoll = inputs.GetType().GetField("roll", Any); fYaw = inputs.GetType().GetField("yaw", Any); }
            if (swingWing) fRotators = swingWing.GetType().GetField("rotators", Any);
            var rot = fRotators != null ? fRotators.GetValue(swingWing) as Array : null;
            if (rot != null && rot.Length > 0) fCurrentAngle = rot.GetValue(0).GetType().GetField("currentAngle", Any);
            if (wingPart.Length > 0 && wingPart[0]) mDetached = wingPart[0].GetType().GetMethod("IsDetached", Any, null, Type.EmptyTypes, null);
            if (rollSurfaces.Length > 0 && rollSurfaces[0]) mSetLocked = rollSurfaces[0].GetType().GetMethod("SetLocked", Any);
            ok = fRoll != null && fYaw != null && fCurrentAngle != null;
            if (!ok) Debug.LogError("A-55B spoilers: could not bind the inputs or the wing sweep; spoilers stay closed.");
        }

        float Sweep(int r)
        {
            var rot = FastRead.Object(fRotators, swingWing) as Array;
            return rot != null && r >= 0 && r < rot.Length ? FastRead.Float(fCurrentAngle, rot.GetValue(r)) : 0f;
        }

        // the raise (deg) spoiler i wants for these inputs at this sweep; also used by the editor review
        public float Target(int i, float roll, float yaw, float sweep)
        {
            float lead = sweepRate * maxUp / Mathf.Max(1f, servoSpeed);   // sweep covered while it closes from full
            if (sweep >= tuckDeg[i] - lead) return 0f;
            return Mathf.Clamp01(rollShare * roll * rollDir[i] + yawShare * yaw * yawDir[i]) * maxUp;
        }

        public void Pose(int i, float deg)
        {
            if (hinges[i]) hinges[i].localRotation = (rest != null && rest.Length == hinges.Length ? rest[i] : hinges[i].localRotation) * Quaternion.AngleAxis(upSign[i] * deg, Vector3.right);
        }

        // performance pass (2026-12-12): inputs read through FastRead, each wing's sweep read once a frame, the detached test every
        // 0.5 s; the servo and the roll-surface locks run every frame, the visible hinges are posed every frame only while on screen
        // within 1 km (else every 0.25 s, at the servo's current angle)
        public Renderer[] watch = new Renderer[0];      // what shows them (the builder joins a wing's moving pieces into one object); empty: what hangs on the hinges
        Component unit; float nextSlow, nextDetached; bool[] detached; float[] sweepNow = new float[0], posed;

        void Update()
        {
            if (!ok) return;
            float roll = FastRead.Float(fRoll, inputs), yaw = FastRead.Float(fYaw, inputs);
            float dt = Time.deltaTime;
            var rot = FastRead.Object(fRotators, swingWing) as Array;   // (2026-12-18, code review: FastRead, not FieldInfo.GetValue per frame)
            int nr = rot != null ? rot.Length : 0;
            if (sweepNow.Length != nr) sweepNow = new float[nr];
            for (int r = 0; r < nr; r++) sweepNow[r] = FastRead.Float(fCurrentAngle, rot.GetValue(r));
            if (nr > 0) Vapour(sweepNow[0]);
            if (detached == null || detached.Length != hinges.Length || Time.time >= nextDetached)
            {
                nextDetached = Time.time + .5f;
                if (detached == null || detached.Length != hinges.Length) detached = new bool[hinges.Length];
                for (int i = 0; i < hinges.Length; i++) detached[i] = mDetached != null && i < wingPart.Length && wingPart[i] && (bool)mDetached.Invoke(wingPart[i], null);
            }
            if (!unit) { if (watch.Length == 0) watch = A55BView.Watch(hinges); unit = GetComponent("Aircraft"); }
            bool due = A55BView.Due(watch, unit, ref nextSlow, .25f);
            if (posed == null) posed = Array.ConvertAll(now, _ => float.NaN);
            for (int i = 0; i < hinges.Length; i++)
            {
                if (!hinges[i]) continue;
                if (detached[i]) continue;   // debris keeps its last pose
                int ri = rotator[i]; float sweep = ri >= 0 && ri < nr ? sweepNow[ri] : 0f;
                float target = Target(i, roll, yaw, sweep);
                now[i] = Mathf.MoveTowards(now[i], target, servoSpeed * dt);
                if (due && now[i] != posed[i]) Pose(i, posed[i] = now[i]);      // a spoiler that stands still is not written again
            }
            // a side's roll surface goes with its spoilers: locked once lockWhenTucked of them are tucked
            if (mSetLocked == null) return;
            for (int k = 0; k < rollSurfaces.Length; k++)
            {
                if (!rollSurfaces[k]) continue;
                int rk = rollSurfaceRotator[k]; int tucked = 0; float sweep = rk >= 0 && rk < nr ? sweepNow[rk] : 0f;
                for (int i = 0; i < hinges.Length; i++) if (rotator[i] == rollSurfaceRotator[k] && sweep >= tuckDeg[i]) tucked++;
                bool lockIt = tucked >= lockWhenTucked;
                if (lockIt != lockedNow[k]) { mSetLocked.Invoke(rollSurfaces[k], new object[] { lockIt }); lockedNow[k] = lockIt; }
            }
        }
    }
}

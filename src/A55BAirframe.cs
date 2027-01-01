// A-55B airframe in Complex Physics (in-game test 11, pilot, 2026-12-08: "sparks fly on turns, and parts look like they move too
// much when im in flight where I can see the seams").
//   - Self-collisions off: the game joins each part to its neighbours with collision off on that joint only; parts that are
//     not joined to each other still collide, and in a hard turn the flexing airframe brings neighbouring hulls together
//     (contact sparks). Every pair of the aircraft's own part colliders ignores each other, as the SB-3 does for its hulls
//     (Systems.IgnoreSelfHullCollisions). Redone when the set of enabled colliders changes (Unity forgets an ignored pair
//     once a collider is switched off).
//   - Stiffer joints (OFF since test 12, jointHeavier 1: mass scaling makes each joint push its two parts unequally, so the
//     gear's support and the engines' thrust barely reached the airframe; it sat on its nose and stayed put at full reheat):
//     each part joint the game creates (AeroPart.CreateJoints) solves with its connected part treated
//     jointHeavier times heavier (connectedMassScale = 1 / jointHeavier), so the correction lands on the lighter, outer part
//     and it follows its parent; part bodies get more solver iterations. As the SB-3's crew-capsule weld (1.0.1,
//     CapsuleWeldHullWeight 5, 30 / 12 iterations). Masses, break strengths and separation are unchanged. The swing-wing
//     hinges (HingeJoint, spring-driven sweep) are left as the game makes them.
// The game creates bodies and joints at spawn and again after repairs, so both are checked once a second.
// Serialized fields: Unity objects, primitives and arrays only.
using UnityEngine;

namespace A55BEvictor
{
    [DefaultExecutionOrder(30000)]
    public sealed class A55BAirframe : MonoBehaviour
    {
        public Collider[] selfColliders = new Collider[0];   // every part hull of the aircraft (from the prefab)
        public Component[] parts = new Component[0];         // the AeroParts, whose bodies and joints the game creates
        public float jointHeavier = 5f;
        public int solverIterations = 30, velocityIterations = 12;

        float next; int signature = int.MinValue;

        // Focus guard (2026-12-15, pilot: "the wings broke again after tabbing back in. It's a real break"). Nothing in the mod
        // breaks a part, and the cause in the game is not proven: a joint force spike in the burst of physics steps after the
        // hitch, or the game's own rule that zeroes every joint of a part its aero job reports "splashed" above 83 m/s
        // (AeroPart.ApplyJobFields). So from the moment the window loses focus until GuardSeconds after it has it back, and for
        // GuardSeconds after any real-time gap of HitchSeconds between two physics steps, every joint of the aircraft's parts is
        // held unbreakable; then each takes back the strength it had (or the last one the game gave it meanwhile). This component
        // runs last in the step (DefaultExecutionOrder), so a strength the game zeroes in the same step is back before the
        // physics solve. (Its per-event warning, the evidence for the cause, was removed 2026-12-17 under the no-debug-code rule.)
        const float GuardSeconds = 3f, HitchSeconds = .25f;
        Joint[] heldJoint; float[] heldForce, heldTorque; Component[] heldOwner;
        // 2026-12-17 (code review, confirmed in the game's IL): the game detaches a shot part by AeroPart.ApplyDamage writing its
        // joints' strengths x max((hitPoints - structuralThreshold) / (100 - structuralThreshold), 0), i.e. 0 once its hit points
        // are at or below its structural threshold. The guard used to give such a joint back its last strength above zero, so a
        // part shot off while the window was out of focus or during a hitch stayed on. On release a joint whose part is at or
        // below its structural threshold now gets 0 back (the game's own break); a zero from anything else (the splash rule the
        // guard is there for) still gets its strength back.
        System.Reflection.FieldInfo fHp, fThreshold;
        bool DamageBroken(Component part)
        {
            if (!part) return false;
            if (fHp == null) { fHp = FastRead.Up(part.GetType(), "hitPoints"); fThreshold = FastRead.Up(part.GetType(), "structuralThreshold"); }
            if (fHp == null || fThreshold == null) return false;
            return FastRead.Float(fHp, part, 100f) <= FastRead.Float(fThreshold, part, -1e9f);
        }
        bool guarding; float guardUntil, lastStepReal;

        // 2026-12-18 (code review, pilot approved): the guard is for the aircraft the local player flies only. Held for every A-55B,
        // a listen-server host who tabbed out made every AI A-55B it simulates unbreakable until it came back. Locality is asked of
        // the game (GameManager.IsLocalAircraft(Aircraft)) only when a guard would start (focus lost, a pause, a hitch), never per
        // frame. If the method cannot be found the guard stays off (the stock behaviour), with one warning.
        static System.Reflection.MethodInfo isLocalAircraft; static bool localLooked;
        Component aircraftComponent;
        bool LocalAircraft()
        {
            if (!aircraftComponent) aircraftComponent = GetComponent("Aircraft");
            if (!aircraftComponent) return false;
            if (!localLooked)
            {
                localLooked = true;
                var gm = aircraftComponent.GetType().Assembly.GetType("GameManager", false);
                isLocalAircraft = gm?.GetMethod("IsLocalAircraft", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                                                null, new[] { aircraftComponent.GetType() }, null);
                if (isLocalAircraft == null || isLocalAircraft.ReturnType != typeof(bool))
                { isLocalAircraft = null; Debug.LogWarning("A-55B joint guard: GameManager.IsLocalAircraft not found; the focus and hitch guard is off."); }
            }
            if (isLocalAircraft == null) return false;
            try { return isLocalAircraft.Invoke(null, new object[] { aircraftComponent }) is bool b && b; }
            catch (System.Exception) { return false; }
        }

        // Game 0.35 (2026-12-17): build the engine and air-noise sound sources the 0.34.6-built prefab lacks. Awake (last of the
        // aircraft's components, DefaultExecutionOrder) so they exist before the network spawn's OnStartClient -> SetCockpitSounds.
        void Awake()
        {
            var aircraft = GetComponent("Aircraft");
            WhiteGearGlow();
            try { A55BCompat.RepairAudio(aircraft); }
            catch (System.Exception e) { Debug.LogWarning("A-55B 0.35 audio repair failed: " + e.Message); }
            try
            {
                A55BCompat.RepairWarningLights(aircraft); A55BCompat.FillGlassTextures(aircraft);
            }
            catch (System.Exception e) { Debug.LogWarning("A-55B 0.35 cockpit repair failed: " + e.Message); }
            try { HookPhysicsLod(); } catch (System.Exception e) { Debug.LogWarning("A-55B airframe: no word of a change of physics: " + e.Message); }
        }

        // The game has just given every section a new body (Aircraft.SetComplexPhysics raises this after the last joint), and Unity forgets ignored pairs then: at once, not at the next look a
        // second later, or overlapping sections push each other apart on joints that are still soft (2026-12-31, B88). As the SB-3 (Systems.SyncAirframeMass)
        void OnPhysicsLod()
        {
            if (!this) return;
            try { IgnoreSelf(); Stiffen(); next = 0f; } catch (System.Exception e) { Debug.LogWarning("A-55B airframe at a change of physics: " + e.Message); }
        }
        void HookPhysicsLod()
        {
            var craft = GetComponent("Aircraft"); var ev = craft ? craft.GetType().GetEvent("onSetPhysicsLod", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) : null;
            if (ev != null && ev.EventHandlerType == typeof(System.Action)) ev.GetAddMethod(true).Invoke(craft, new object[] { (System.Action)OnPhysicsLod });
        }

        void Start()
        {
            var unit = GetComponent("Aircraft");
            if (unit) A55BCompat.PruneDoppler(unit);
            if (unit && !GetComponent<A55BAiLow>()) gameObject.AddComponent<A55BAiLow>();     // the AI's fast, low flight
        }

        // pilot, 2026-12-21: "make the gear lights white like it is on the SB3": the game's glow picture (lights_runway) glows orange
        // (24, 16.5, 12.8) whatever colour its particle has; ours take one white copy of the game's material, shared by every A-55B
        static Material whiteGlow; static readonly int GlowId = Shader.PropertyToID("_EmissionColor");
        void WhiteGearGlow()
        {
            foreach (var r in GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (!r.name.StartsWith("gearlight", System.StringComparison.Ordinal) || !r.sharedMaterial || !r.sharedMaterial.HasProperty(GlowId)) continue;
                if (!whiteGlow) { whiteGlow = new Material(r.sharedMaterial) { name = "A55B gear light glow" }; float g = r.sharedMaterial.GetColor(GlowId).maxColorComponent * .7f; whiteGlow.SetColor(GlowId, new Color(g, g, g)); }
                r.sharedMaterial = whiteGlow;
            }
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus) { if (guarding || LocalAircraft()) Guard(float.PositiveInfinity); }
            else if (guarding && Time.timeScale > 0f) EndGuardSoon();   // paused: Update ends it once time runs again
        }

        // 2026-12-18 (Pause Probe): the guard's GuardSeconds after focus came back ran out while the game was still paused (no
        // physics step runs then), so it came off at the very first step after resuming. The guard now also holds through a game
        // pause (time scale 0) and ends GuardSeconds after time runs again, and never before GuardSteps physics steps have run
        // (slow motion: 3 s of real time can be a handful of steps).
        const int GuardSteps = 30;
        int guardStepsLeft; bool pausedGuard;   // pausedGuard: this pause has been seen (and guarded if the aircraft is the local one)
        void EndGuardSoon() { guardUntil = Time.realtimeSinceStartup + GuardSeconds; guardStepsLeft = GuardSteps; }
        void Update()
        {
            if (Time.timeScale == 0f) { if (!pausedGuard) { pausedGuard = true; if (guarding || LocalAircraft()) Guard(float.PositiveInfinity); } }
            else if (pausedGuard) { pausedGuard = false; if (guarding && Application.isFocused) EndGuardSoon(); }
        }

        void OnApplicationPause(bool paused) { OnApplicationFocus(!paused); }

        void Guard(float until)
        {
            if (!guarding)
            {
                var list = new System.Collections.Generic.List<Joint>();
                for (int i = 0; i < parts.Length; i++) if (parts[i]) list.AddRange(parts[i].GetComponents<Joint>());
                heldJoint = list.ToArray(); heldForce = new float[heldJoint.Length]; heldTorque = new float[heldJoint.Length];
                heldOwner = new Component[heldJoint.Length];
                for (int i = 0, k = 0; i < parts.Length; i++) if (parts[i]) foreach (var _ in parts[i].GetComponents<Joint>()) heldOwner[k++] = parts[i];
                for (int i = 0; i < heldJoint.Length; i++) { heldForce[i] = heldJoint[i].breakForce; heldTorque[i] = heldJoint[i].breakTorque; }
                guarding = true; guardUntil = until; guardStepsLeft = GuardSteps;
            }
            else if (until > guardUntil) guardUntil = until;
            HoldJoints();
        }

        void HoldJoints()
        {
            for (int i = 0; i < heldJoint.Length; i++)
            {
                var j = heldJoint[i]; if (!j) continue;
                float f = j.breakForce, t = j.breakTorque;
                if (!float.IsPositiveInfinity(f)) { if (f > 0f) heldForce[i] = f; j.breakForce = float.PositiveInfinity; }
                if (!float.IsPositiveInfinity(t)) { if (t > 0f) heldTorque[i] = t; j.breakTorque = float.PositiveInfinity; }
            }
        }

        void Release()
        {
            for (int i = 0; i < heldJoint.Length; i++)
            {
                var j = heldJoint[i]; if (!j) continue;
                bool broken = DamageBroken(heldOwner[i]);
                if (float.IsPositiveInfinity(j.breakForce)) j.breakForce = broken ? 0f : heldForce[i];
                if (float.IsPositiveInfinity(j.breakTorque)) j.breakTorque = broken ? 0f : heldTorque[i];
            }
            guarding = false;
            heldJoint = null; heldOwner = null;
        }

        void FixedUpdate()
        {
            float real = Time.realtimeSinceStartup, gap = lastStepReal > 0f ? real - lastStepReal : 0f;
            lastStepReal = real;
            if (gap > HitchSeconds && Time.timeScale > .5f && (guarding || LocalAircraft())) Guard(real + GuardSeconds);
            if (guarding)
            {
                HoldJoints();
                if (real > guardUntil && guardStepsLeft-- <= 0) Release();
            }
            if (!liftArmsDone) SplitLiftArms();
            if (Time.time < next) return;
            next = Time.time + 1f;
            IgnoreSelf();
            Stiffen();
        }

        // Game 0.35 lift point in Simplified physics (pilot, 2026-12-17: "Add the fix", after the SB-3's AIs flooded the log with
        // "trying to apply force ... at too great a distance" and one blew apart; the SB-3's GameCompat.SplitLiftArm). 0.35 IL:
        // AeroPart.GetOrCreateJobField (from AeroPart_OnInitialize, once: it returns early when the job exists) copies the
        // component's centerOfLift into the aero job, which turns it into torque by rotation only (AeroJob_Math); nothing else reads
        // the job's copy. Simplified physics (AeroPart.ApplyJobFields with simplePhysics: AI and distant aircraft) instead pushes the
        // root body at liftNormal.TransformPoint(centerOfLift), reading the component's field live. Our builder puts each
        // liftNormal at the surface's aerodynamic centre and stores centerOfLift as the part origin -> centre offset (0.03 -
        // 0.63 m, lift transforms at scale 1), so that push landed the arm again beyond the centre. Once a part's job exists its
        // component field is set to zero: the job keeps the arm, the simplified push lands on the centre. Parts that never get
        // a job (remote copies: AeroPart_OnInitialize skips remoteSim) are left as they are after LiftArmGiveUp seconds.
        // 2026-12-18 (code review): read through cached IL accessors (no boxing per part per step), and a copy the game has made
        // remote (Unit.remoteSim, set once at spawn by SetLocalSim(false); remote -> local is refused after spawn) stops at once:
        // it never gets a job.
        const float LiftArmGiveUp = 30f;
        bool liftArmsDone; float liftArmsStart = -1f;
        static System.Reflection.FieldInfo fArm, fJobFields, fRemoteSim; static System.Reflection.PropertyInfo pIsCreated; static bool remoteLooked;
        void SplitLiftArms()
        {
            if (liftArmsStart < 0f) liftArmsStart = Time.time;
            try
            {
                if (fArm == null)
                {
                    var any = System.Array.Find(parts, p => p);
                    if (!any) { liftArmsDone = true; return; }
                    fArm = FastRead.Up(any.GetType(), "centerOfLift"); fJobFields = FastRead.Up(any.GetType(), "JobFields");
                    pIsCreated = fJobFields?.FieldType.GetProperty("IsCreated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    if (fArm == null || fArm.FieldType != typeof(Vector3) || pIsCreated == null || pIsCreated.PropertyType != typeof(bool))
                    { liftArmsDone = true; Debug.LogWarning("A-55B 0.35 lift arm: AeroPart fields not found; Simplified physics keeps the authored lift point."); return; }
                }
                if (!aircraftComponent) aircraftComponent = GetComponent("Aircraft");
                if (!remoteLooked && aircraftComponent) { remoteLooked = true; fRemoteSim = FastRead.Up(aircraftComponent.GetType(), "<remoteSim>k__BackingField"); }
                bool remote = aircraftComponent && FastRead.Bool(fRemoteSim, aircraftComponent);
                int waiting = 0, moved = 0;
                foreach (var p in parts)
                {
                    if (!p || A55BFast.Value(fArm, p, Vector3.zero) == Vector3.zero) continue;
                    if (remote || !A55BFast.FieldProperty(fJobFields, pIsCreated, p, false)) { waiting++; continue; }
                    fArm.SetValue(p, Vector3.zero); moved++;   // once per part
                }
                if (waiting == 0 || remote || Time.time - liftArmsStart > LiftArmGiveUp)
                {
                    liftArmsDone = true;
                }
            }
            catch (System.Exception e) { liftArmsDone = true; Debug.LogWarning("A-55B 0.35 lift arm failed: " + e.Message); }
        }

        public int IgnoreSelf()
        {
            int sig = 17, n = 0;
            for (int i = 0; i < selfColliders.Length; i++)
            {
                var c = selfColliders[i];
                bool on = c && c.enabled && c.gameObject.activeInHierarchy;
                sig = sig * 31 + (on ? i + 1 : 0);
                var body = on ? c.attachedRigidbody : null; if (body) sig = sig * 31 + body.GetInstanceID();     // also when a section gets a new body (simple to complex physics)
            }
            if (sig == signature) return 0;
            signature = sig;
            for (int i = 0; i < selfColliders.Length; i++)
            {
                // both colliders must be active (Unity refuses, with an error, a pair with an inactive one); 2026-12-18 review
                var a = selfColliders[i]; if (!a || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                for (int j = i + 1; j < selfColliders.Length; j++)
                {
                    var b = selfColliders[j]; if (!b || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                    Physics.IgnoreCollision(a, b, true); n++;
                }
            }
            return n;
        }

        public int Stiffen()
        {
            int n = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i]; if (!p) continue;
                var rb = p.GetComponent<Rigidbody>(); if (!rb || (A55BCompat.PartDetached(p) && !p.GetComponent<Joint>())) continue;      // a loose wreck keeps the solver steps the game gave it
                rb.solverIterations = Mathf.Max(rb.solverIterations, solverIterations);
                rb.solverVelocityIterations = Mathf.Max(rb.solverVelocityIterations, velocityIterations);
                if (jointHeavier == 1f) continue;   // off (in-game test 12: unequal joint pushes sank the airframe onto its nose)
                foreach (var j in p.GetComponents<Joint>())
                {
                    if (j is HingeJoint) continue;
                    if (Mathf.Approximately(j.connectedMassScale, 1f / jointHeavier)) continue;
                    j.massScale = 1f; j.connectedMassScale = 1f / jointHeavier; n++;
                }
            }
            return n;
        }
    }
}

// A-55B copies of the SB-3's store behaviours (pilot, 2026-12-09 loadout pass: the SB-3 Pave Spike and the AGR-50 (x6 since 2026-12-19) on the
// A-55B, "Port into A-55B": the A-55B must not need the SB-3 installed). Same code as the SB-3's runtime (SuperBuccaneerLaserPod.cs,
// SuperBuccaneerHeartPiercer.cs, release 1.3.1) under A-55B names; the copied store prefabs (A55BLoadouts.cs) are bound to these.
//   A55BLaserPod          the pod raises its aircraft's LaserDesignator.maxTargets by targetsPerPod and its visual detectors' range
//                         to SpotRangeMetres while it hangs on it (counted per detector, given back on detach, removal or disable)
//   A55BHeartPiercerIgnition  ends the AGR-50 motor's delay by distance: clearanceMetres ahead of the tube mouth along the aircraft's
//                         axis; holds Motor.topSpeed at topSpeedMach at the round's altitude
//   A55BHeartPiercerCanards   the flying round's canards swing open over deploySeconds (visual)
//   A55BHeartPiercerTube  plays the cell's phtunk once when its round starts to slide
// Serialized: Unity objects and primitives only. One warning per pod on a fault, no other logging.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BLaserPod : MonoBehaviour
    {
        public int targetsPerPod = 1;
        // 2026-12-19 (pilot: the AGR-50 description must say an SB-3 Pave Spike on an outer pylon gives its full 20 km; asked, "Pod
        // gives 20 km"): while a pod hangs on the aircraft, visual spotting and LaserDesignator.range go to 20 km (were 15 km spotting,
        // the aircraft's own 15 km laser). Both counted per detector / designator, so two pods raise once and the last one to go puts
        // the old value back. Magnification is unchanged (2), so a target whose own visibility x 2 is less (tanks, 13 km) is still
        // seen nearer; one spotted by someone else can be lased to 20 km.
        public const float SpotRangeMetres = 20000f, LaserRangeMetres = 20000f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Dictionary<Component, float> laserBase = new Dictionary<Component, float>();
        static readonly Dictionary<Component, int> laserUsers = new Dictionary<Component, int>();
        FieldInfo laserRange; Component rangeOn;   // the designator this pod raised (null: not raised)
        void RaiseLaserRange()
        {
            if (rangeOn || !designator) return;
            laserRange ??= Up(designator.GetType(), "range");
            if (laserRange == null || laserRange.FieldType != typeof(float)) return;
            float now = (float)laserRange.GetValue(designator);
            if (!laserUsers.TryGetValue(designator, out int users) || users <= 0) { laserBase[designator] = now; users = 0; }
            laserUsers[designator] = users + 1; rangeOn = designator;
            if (now < LaserRangeMetres) laserRange.SetValue(designator, LaserRangeMetres);
        }
        void LowerLaserRange()
        {
            var d = rangeOn; rangeOn = null;
            if ((object)d == null || !laserUsers.TryGetValue(d, out int users)) return;
            if (--users > 0) { laserUsers[d] = users; return; }
            laserUsers.Remove(d);
            if (laserBase.TryGetValue(d, out float before) && d && laserRange != null && Mathf.Approximately((float)laserRange.GetValue(d), Mathf.Max(before, LaserRangeMetres))) laserRange.SetValue(d, before);
            laserBase.Remove(d);
        }

        static readonly Dictionary<Component, float> spotBase = new Dictionary<Component, float>();
        static readonly Dictionary<Component, int> spotUsers = new Dictionary<Component, int>();
        Component[] spotting; int spotTries;
        Component aircraft, designator, part; FieldInfo maxTargets; MethodInfo isDetached;
        int added; bool lost; float next; bool logged, errorLogged;

        static FieldInfo RangeField(Component detector)
        {
            for (var t = detector.GetType(); t != null; t = t.BaseType) { var f = t.GetField("visualRange", Any | BindingFlags.DeclaredOnly); if (f != null && f.FieldType == typeof(float)) return f; }
            return null;
        }
        List<Component> VisualDetectors()
        {
            var found = new List<Component>(); var t = aircraft.GetType();
            if (t.GetField("EOTS", Any)?.GetValue(aircraft) is Component eots && eots) found.Add(eots);
            if (t.GetField("targetDetectors", Any)?.GetValue(aircraft) is IEnumerable all) foreach (var d in all) if (d is Component c && c && !found.Contains(c)) found.Add(c);
            // 0.35 dropped Aircraft.targetDetectors: take every TargetDetector on the aircraft (RaiseSpotting skips those without a visual range)
            if (t.GetField("targetDetectors", Any) == null)
                foreach (var c in aircraft.GetComponentsInChildren<Component>(true))
                    if (c && c.GetType().Name == "TargetDetector" && !found.Contains(c)) found.Add(c);
            return found;
        }
        void RaiseSpotting()
        {
            if (spotting != null || !aircraft) return;
            var raised = new List<Component>();
            foreach (var d in VisualDetectors())
            {
                var f = RangeField(d); if (f == null) continue;
                float now = (float)f.GetValue(d);
                if (!spotUsers.TryGetValue(d, out int users) || users <= 0) { if (now <= 0f) continue; spotBase[d] = now; users = 0; }
                spotUsers[d] = users + 1;
                if (now < SpotRangeMetres) f.SetValue(d, SpotRangeMetres);
                raised.Add(d);
            }
            if (raised.Count > 0) spotting = raised.ToArray();
        }
        void LowerSpotting()
        {
            if (spotting == null) return;
            foreach (var d in spotting)
            {
                if (!spotUsers.TryGetValue(d, out int users)) continue;
                if (--users > 0) { spotUsers[d] = users; continue; }
                spotUsers.Remove(d);
                if (spotBase.TryGetValue(d, out float before) && d) { var f = RangeField(d); if (f != null && Mathf.Approximately((float)f.GetValue(d), Mathf.Max(before, SpotRangeMetres))) f.SetValue(d, before); }
                spotBase.Remove(d);
            }
            spotting = null;
        }
        static bool Is(Type t, string name) { for (; t != null; t = t.BaseType) if (t.Name == name) return true; return false; }
        static Component Ancestor(Transform from, string typeName)
        {
            for (var t = from; t; t = t.parent) foreach (var c in t.GetComponents<Component>()) if (c && Is(c.GetType(), typeName)) return c;
            return null;
        }
        // pilot, 2026-12-10: the laser count stayed at 2 with a pod fitted. The pod's pylon section is its own body and leaves the
        // aircraft root's hierarchy at spawn, so the aircraft is found through the section's UnitPart.parentUnit (the hierarchy only as
        // a fall-back), and the pod counts as lost only when that part detaches, never for not being under the root
        bool Bind()
        {
            if (!part) { part = Ancestor(transform.parent, "UnitPart"); isDetached = part ? part.GetType().GetMethod("IsDetached", Any, null, Type.EmptyTypes, null) : null; }
            if (!aircraft && part && Up(part.GetType(), "parentUnit")?.GetValue(part) is Component u && u && Is(u.GetType(), "Aircraft")) aircraft = u;
            if (!aircraft) aircraft = Ancestor(transform.parent, "Aircraft");
            if (!aircraft) return false;
            if (!designator)
            {
                designator = aircraft.GetType().GetMethod("GetLaserDesignator", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null) as Component;
                maxTargets = designator ? designator.GetType().GetField("maxTargets", Any) : null;
            }
            return designator && maxTargets != null;
        }
        bool Detached()
        {
            if (!aircraft) return true;
            if (!part) return !transform.IsChildOf(aircraft.transform);
            if (Up(part.GetType(), "parentUnit")?.GetValue(part) is Component u && u != aircraft) return true;
            return isDetached != null && isDetached.Invoke(part, null) is bool d && d;
        }
        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }
        void Change(int delta)
        {
            if (!designator || maxTargets == null) return;
            int before = (int)maxTargets.GetValue(designator), after = Mathf.Max(1, before + delta);
            maxTargets.SetValue(designator, after); added += after - before;
        }
        void Update()
        {
            if (Time.time < next || lost) return;
            next = Time.time + .5f;
            try
            {
                if (added == 0)
                {
                    // (no aircraft above it: a loadout-menu preview; only a pod on an aircraft that has no designator is reported)
                    if (!Bind()) { if (!logged && aircraft && Time.time > 10f) { logged = true; Debug.LogWarning($"A55B laser pod: no aircraft or laser designator above {name}; it adds nothing."); } return; }
                    if (Detached()) { lost = true; return; }
                    Change(targetsPerPod); RaiseLaserRange(); RaiseSpotting();
                }
                else if (Detached()) { lost = true; Change(-added); LowerLaserRange(); LowerSpotting(); }
                else if (spotting == null && spotTries++ < 20) RaiseSpotting();
            }
            catch (Exception e) { if (!errorLogged) { errorLogged = true; Debug.LogWarning("A55B laser pod: " + e.Message); } next = Time.time + 5f; }
        }
        void OnDisable()
        {
            try { if (added != 0) Change(-added); } catch (Exception) { }
            try { LowerLaserRange(); } catch (Exception) { rangeOn = null; }
            try { LowerSpotting(); } catch (Exception) { spotting = null; }
            added = 0;
        }
    }

    [DefaultExecutionOrder(-50)]
    public sealed class A55BHeartPiercerIgnition : MonoBehaviour
    {
        public float clearanceMetres = 3f, mouthAheadOfPivot = -1.26f, tailBehindPivot = 1.2185f, topSpeedMach = 3f;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static Type missileType; static PropertyInfo ownerProperty; static FieldInfo motorsField, delayField, topSpeedField;
        static Func<float> localSeaY; static bool seaResolved;
        Component missile; object motor; Transform owner; Rigidbody body, ownerBody; Vector3 mouthLocal; bool started, lit, failed;

        void OnEnable() { started = lit = false; owner = null; }
        static bool Bind(Component c)
        {
            if (missileType != null) return motorsField != null && delayField != null && ownerProperty != null;
            missileType = c.GetType(); ownerProperty = missileType.GetProperty("owner", Any); motorsField = missileType.GetField("motors", Any);
            var motorType = motorsField?.FieldType.GetElementType(); delayField = motorType?.GetField("delayTimer", Any); topSpeedField = motorType?.GetField("topSpeed", Any);
            return motorsField != null && delayField != null && ownerProperty != null;
        }
        static float SeaY(Component c)
        {
            if (!seaResolved)
            {
                seaResolved = true;
                var getter = c.GetType().Assembly.GetType("Datum")?.GetProperty("LocalSeaY", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
                try { if (getter != null && getter.ReturnType == typeof(float)) localSeaY = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), getter); } catch (Exception) { localSeaY = null; }
            }
            try { float y = localSeaY != null ? localSeaY() : 0f; return float.IsNaN(y) ? 0f : y; } catch { return 0f; }
        }
        Component FindMissile() { foreach (var c in GetComponents<Component>()) if (c && c.GetType().Name == "Missile") return c; return null; }
        void FixedUpdate()
        {
            if (failed) return;
            if (!missile)
            {
                missile = FindMissile();
                if (!missile || !Bind(missile)) { failed = true; return; }
                if (motorsField.GetValue(missile) is Array motors && motors.Length > 0) motor = motors.GetValue(0);
            }
            if (topSpeedMach > 0f && motor != null && topSpeedField != null)
            {
                float h = transform.position.y - SeaY(missile);
                A55BFast.WriteFloat(topSpeedField, motor, topSpeedMach * Mathf.Max(340f - .005f * h, 290f));   // (2026-12-18, code review: no boxed SetValue per step)
            }
            if (lit) return;
            if (!started)
            {
                var o = ownerProperty.GetValue(missile) as Component; if (!o) return;
                owner = o.transform; body = GetComponent<Rigidbody>(); ownerBody = o.GetComponentInParent<Rigidbody>();
                mouthLocal = owner.InverseTransformPoint(transform.position + transform.forward * mouthAheadOfPivot); started = true;
            }
            if (!owner) { lit = true; return; }
            Vector3 tail = transform.position - transform.forward * tailBehindPivot, forward = owner.forward;
            float ahead = Vector3.Dot(tail - owner.TransformPoint(mouthLocal), forward);
            float closing = body && ownerBody ? Vector3.Dot(body.velocity - ownerBody.GetPointVelocity(tail), forward) : 0f;
            if (ahead + Mathf.Max(0f, closing) * Time.fixedDeltaTime < clearanceMetres) return;
            lit = true;
            if (!(motorsField.GetValue(missile) is Array ms)) return;
            foreach (var m in ms) if (m != null && (float)delayField.GetValue(m) > 0f) { delayField.SetValue(m, 0f); break; }
        }
    }

    public sealed class A55BHeartPiercerCanards : MonoBehaviour
    {
        public Transform[] canards; public float foldDegrees = 90f, deploySeconds = .4f;
        float age; bool open;
        void OnEnable() { age = 0f; open = false; Pose(0f); }
        void Update()
        {
            if (open) return;
            age += Time.deltaTime; float u = Mathf.Clamp01(age / Mathf.Max(deploySeconds, 1e-3f));
            Pose(u * u * (3f - 2f * u)); if (u >= 1f) open = true;
        }
        void Pose(float deployed) { if (canards == null) return; var e = new Vector3(0f, 0f, foldDegrees * (1f - deployed)); foreach (var c in canards) if (c) c.localEulerAngles = e; }
    }

    public sealed class A55BHeartPiercerTube : MonoBehaviour
    {
        public AudioSource phtunk; public float pitchMin = .92f, pitchMax = 1.08f;
        Vector3 last; bool played;
        void OnEnable() { last = transform.localPosition; played = false; }
        void LateUpdate()
        {
            Vector3 p = transform.localPosition;
            if (!played && p.z - last.z > .001f && phtunk) { played = true; phtunk.pitch = UnityEngine.Random.Range(pitchMin, pitchMax); phtunk.Play(); }
            last = p;
        }
    }
}

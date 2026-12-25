// A-55B cockpit instruments, levers and lamps (pilot's cockpit wiring spec, sections 2-5, 2026-12-08). The builder writes one
// table entry per instrument (A55BBuilder.CockpitWiring); this component only reads the aircraft and moves what the tables say.
//   dials:  a pivot turned about its local Z (into the face) by the dial's curve of its source (piecewise linear, degrees
//           clockwise from 12 o'clock as the pilot sees it; Unity turns + counter-clockwise seen along +Z, so by minus that),
//           the source wrapped first where it repeats (altimeter, clock). Rest pose = the authored pose (first frame).
//   ball:   the attitude indicator's disc turns against the roll about its local Z and scrolls its ball texture by the pitch.
//   levers: a pivot turned about its local X (mode 0, degrees) or slid along its local Z (mode 1, metres) by its curve.
//   lamps:  a renderer switched on while its condition holds (the lit overlay over a printed cell).
// The stick is the game's own Cockpit.Joystick; the MSL lamps are the game's CockpitWarningLights.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only (SB-3 0.11.15). Game types by reflection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BCockpit : MonoBehaviour
    {
        // sources (dials, levers, lamps)
        public const int IAS = 0, AltHundreds = 1, AltThousands = 2, Vsi = 3, G = 4, PeakG = 5, ClockH = 6, ClockM = 7, ClockS = 8,
                         ThrottleL = 10, ThrottleR = 11, Sweep = 12, GearDown = 13, Yaw = 14, BrakeL = 15, BrakeR = 16,
                         Flap = 20, Airbrake = 21, ParkBrake = 22, Laser = 23, Rwr = 24, Ecm = 25, Bay = 26, Caution = 27,
                         FireL = 28, FireR = 29, GearGreen = 30, AbL = 31, AbR = 32, RunL = 33, RunR = 34, GearOut = 35, Tfr = 36;
        // (Laser, 23, has no lamp since 2026-12-21: pilot, "replace LSR button with TFR button"; the LASER field is on the top screen)
        // (Caution, 27, has no lamp since 2026-12-15: the pilot's row redesign put GEAR in its place)

        public Transform[] dial = new Transform[0];
        public int[] dialSource = new int[0];
        public float[] dialWrap = new float[0];
        public int[] dialCurve = new int[0], dialPoints = new int[0];      // first point and point count in curveIn/curveOut
        public Transform[] lever = new Transform[0];
        public int[] leverSource = new int[0], leverMode = new int[0];
        public int[] leverCurve = new int[0], leverPoints = new int[0];
        public float[] curveIn = new float[0], curveOut = new float[0];
        // digital readouts in the dials' windows (pilot: "add the value that's happening in the rectangle"): an anchor per window
        // (local Z into the face), its source and format (0 whole, 1 thousands, 2 clock HH:MM:SS from hours, 3 degrees), an offset
        // added to the value, and the window's size (m); the text is the game's TextMeshPro, made at bind
        public Transform[] readout = new Transform[0];
        public int[] readoutSource = new int[0], readoutFormat = new int[0];
        public float[] readoutOffset = new float[0], readoutWidth = new float[0], readoutHeight = new float[0];
        public Color readoutColour = new Color(.27f, .96f, .53f);
        // pilot, 2026-12-09: "have the wing sweep angle say "NICE" instead of 69 degrees when we are at max sweep" (degree readouts)
        public int readoutNiceAt = 69; public string readoutNice = "NICE";
        public Transform ball; public Renderer ballRenderer;
        public float ballScaleV = .3f, ballPerDegree = 5f / 1280f;       // UV of the ball texture per degree of pitch
        public Renderer[] lamp = new Renderer[0];
        public int[] lampSource = new int[0], lampIndex = new int[0];
        // the lit button caps that follow the boot (BootCaps), and each one's place in the blink order
        public Renderer[] bootCap = new Renderer[0];
        public int[] bootCapGroup = new int[0];
        // what it reads
        public Component[] engines = new Component[0];   // Turbofan, port then starboard
        public Component[] highLift = new Component[0], bayDoors = new Component[0];
        public Component[] nozzles = new Component[0];   // JetNozzle, port then starboard (AB 1 / AB 2: their reheat)
        public float rwrPing = 1.6f;                     // RWR flashes this long after each of the game's radar warnings
        public Transform sweepAnchor;                    // the swing wing's anchor (kept; the game does not turn it)
        public Component swingWing; public float sweepMax = 54.5f;   // the game's SwingWingController: rotator 0's swing amount x sweepMax
        public float runningRpm = .25f;                  // ENG START lamps: lit while the engine turns above this share of its RPM
        public A55BBrakeClip brake; public A55BGearClip gear;
        public float fuelCaution = .15f;                 // caution below this share of fuel

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft; Rigidbody body; bool bound;
        FieldInfo fInputs, fThrottle, fYaw, fBrake, fOperable, fPosition, fOpenAmount, fLaser, fLased, fKnownRadar, fEcm, fFuelLevel;
        // review fixes (2026-12-18): every per-frame read goes through FastRead or a delegate made once (no FieldInfo.GetValue,
        // Invoke or boxing each frame)
        Func<float, float> densityOf; Func<float> seaY; object levelInfo; FieldInfo fTimeOfDay; float nextLevelLook;
        Quaternion[] dialRest, leverRest; Vector3[] leverPos; Quaternion ballRest; MaterialPropertyBlock block;
        Vector3 lastVelocity; float g = 1f, peakG = 1f, lastFixed = -1f, vsi;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        public void Bind()
        {
            bound = true;
            aircraft = GetComponent("Aircraft"); body = GetComponent<Rigidbody>();
            dialRest = Array.ConvertAll(dial, d => d ? d.localRotation : Quaternion.identity);
            leverRest = Array.ConvertAll(lever, l => l ? l.localRotation : Quaternion.identity);
            leverPos = Array.ConvertAll(lever, l => l ? l.localPosition : Vector3.zero);
            if (ball) ballRest = ball.localRotation;
            if (!aircraft) return;
            var at = aircraft.GetType();
            fInputs = Up(at, "controlInputs"); var it = fInputs?.FieldType;
            if (it != null) { fThrottle = it.GetField("throttle", Any); fYaw = it.GetField("yaw", Any); fBrake = it.GetField("brake", Any); }
            fLaser = Up(at, "laserDesignator"); fKnownRadar = Up(at, "knownRadarSources"); fEcm = Up(at, "ecmIntensity"); fFuelLevel = Up(at, "fuelLevel");
            if (engines.Length > 0 && engines[0]) fOperable = Up(engines[0].GetType(), "operable");
            if (highLift.Length > 0 && highLift[0]) fPosition = Up(highLift[0].GetType(), "position");
            if (bayDoors.Length > 0 && bayDoors[0]) fOpenAmount = Up(bayDoors[0].GetType(), "openAmount");
            var asm = at.Assembly;
            var li = asm.GetType("LevelInfo");
            var mDensity = li?.GetMethod("GetAirDensity", Static, null, new[] { typeof(float) }, null);
            if (mDensity != null && mDensity.ReturnType == typeof(float)) try { densityOf = (Func<float, float>)Delegate.CreateDelegate(typeof(Func<float, float>), mDensity); } catch (Exception) { densityOf = null; }
            fTimeOfDay = li?.GetField("timeOfDay", Any);
            var seaGet = asm.GetType("Datum")?.GetProperty("LocalSeaY", Static)?.GetGetMethod(true);
            if (seaGet != null && seaGet.ReturnType == typeof(float)) try { seaY = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), seaGet); } catch (Exception) { seaY = null; }
            // RWR (pilot: "RWR should ping when the plane gets a radar ping"): the game's Aircraft.onRadarWarning, as its tac screen hears it
            var ev = Up(at, "onRadarWarning");
            if (ev != null && ev.FieldType.IsGenericType)
            {
                var arg = System.Linq.Expressions.Expression.Parameter(ev.FieldType.GetGenericArguments()[0], "w");
                var call = System.Linq.Expressions.Expression.Call(System.Linq.Expressions.Expression.Constant(this), typeof(A55BCockpit).GetMethod(nameof(RadarPing), Any),
                                                                   System.Linq.Expressions.Expression.Convert(arg, typeof(object)));
                var handler = System.Linq.Expressions.Expression.Lambda(ev.FieldType, call, arg).Compile();
                ev.SetValue(aircraft, Delegate.Combine(ev.GetValue(aircraft) as Delegate, handler));
                rwrHandler = handler; rwrField = ev;
            }
            if (nozzles.Length > 0 && nozzles[0]) fAfterburners = Up(nozzles[0].GetType(), "afterburners");
        }
        Delegate rwrHandler; FieldInfo rwrField, fAfterburners, fAbAmount, fIsTarget, fDetected, fEmitter;
        // pilot, 2026-12-09: "RWR should only blink on when the 'beep' sound of a radar blip goes off or continuously flash and make a
        // warning beep sound when we're selected as a target, which happens when the radar line is red on the map", then "make the
        // warning beep sound an actual RWR sound. On a yellow radar ping, RWR should stay on for a second. On a gray radar, quick blip".
        // Every Aircraft.onRadarWarning is one blip (the game's RadarWarning beeps and DynamicMap draws the line). The line's colour
        // (DynamicMap.ShowRadarPing): red (TargetPing) with isTarget (Aircraft.RpcGetRadarWarning: a ground or ship radar that has
        // detected us and has us as its target), yellow (DetectedPing) with detected, grey (PassivePing) otherwise. Grey: rwrBlink;
        // yellow: rwrDetected steady; red: rwrFlashHz flashing and our lock tone looping while isTarget warnings keep coming (within
        // rwrTargetHold, or 1.5x that radar's last gap between them if longer).
        public float rwrBlink = .2f, rwrDetected = 1f, rwrFlashHz = 4f, rwrTargetHold = 2.5f;
        // the lock tone: our own pulsed tone (no game clip), on the game's radar-warning mixer: frequency Hz, pulses per second, the
        // pulse's on share, volume
        public float rwrToneHz = 1200f, rwrTonePulses = 8f, rwrToneDuty = .55f, rwrToneVolume = .35f;
        float rwrBlinkUntil = -1f, rwrTargetUntil = -1f; readonly Dictionary<object, float> rwrLastTarget = new Dictionary<object, float>();
        // pilot, 2026-12-10: "RWR noise sometimes lingers longer than it should" (a radar with long gaps between warnings held the tone up
        // to 1.5x its gap after the lock ended). Each locking emitter is now dropped as soon as the game's own test says it no longer
        // targets us (Unit.CheckIsTarget, the test the warning's isTarget comes from), or it is gone, checked every rwrLockCheck s; the
        // hold above stays only as the upper bound
        public float rwrLockCheck = .25f;
        readonly Dictionary<object, float> rwrLocks = new Dictionary<object, float>(); readonly List<object> rwrDrop = new List<object>();
        MethodInfo mCheckIsTarget; float rwrNextCheck;
        const float RwrGapWindow = 10f; const int RwrKeepEmitters = 16; readonly List<object> rwrStale = new List<object>();
        void RadarPing(object w)
        {
            float now = Time.time; rwrBlinkUntil = Mathf.Max(rwrBlinkUntil, now + rwrBlink);
            if (w == null) return;
            if (fIsTarget == null) { var wt = w.GetType(); fIsTarget = wt.GetField("isTarget", Any); fDetected = wt.GetField("detected", Any); fEmitter = wt.GetField("emitter", Any); }
            if (fDetected?.GetValue(w) is bool d && d) rwrBlinkUntil = Mathf.Max(rwrBlinkUntil, now + rwrDetected);
            if (!(fIsTarget?.GetValue(w) is bool t) || !t) return;
            var em = fEmitter?.GetValue(w) ?? this; float hold = rwrTargetHold;
            if (rwrLastTarget.TryGetValue(em, out var last) && now - last < RwrGapWindow) hold = Mathf.Max(hold, (now - last) * 1.5f);
            rwrLastTarget[em] = now;
            // only gaps under RwrGapWindow are used, so older emitters are dropped (they held references to dead radars all session)
            if (rwrLastTarget.Count > RwrKeepEmitters)
            {
                rwrStale.Clear();
                foreach (var kv in rwrLastTarget) if (now - kv.Value >= RwrGapWindow) rwrStale.Add(kv.Key);
                foreach (var k in rwrStale) rwrLastTarget.Remove(k);
            }
            rwrLocks[em] = now + hold;
            rwrTargetUntil = Mathf.Max(rwrTargetUntil, now + hold);
        }
        void RwrLocks()
        {
            if (rwrLocks.Count == 0 || Time.time < rwrNextCheck) return;
            rwrNextCheck = Time.time + rwrLockCheck; rwrDrop.Clear(); float until = -1f;
            foreach (var kv in rwrLocks)
            {
                bool keep = Time.time < kv.Value;
                if (keep && kv.Key is Component c)
                {
                    if (!c) keep = false;
                    else
                    {
                        if (mCheckIsTarget == null || !mCheckIsTarget.DeclaringType.IsInstanceOfType(c))
                            mCheckIsTarget = c.GetType().GetMethod("CheckIsTarget", Any, null, new[] { aircraft.GetType().BaseType ?? aircraft.GetType() }, null)
                                             ?? c.GetType().GetMethods(Any).FirstOrDefault(m => m.Name == "CheckIsTarget" && m.GetParameters().Length == 1);
                        try { if (mCheckIsTarget != null && mCheckIsTarget.Invoke(c, new object[] { aircraft }) is bool still && !still) keep = false; }
                        catch { }
                    }
                }
                if (keep) until = Mathf.Max(until, kv.Value); else rwrDrop.Add(kv.Key);
            }
            foreach (var k in rwrDrop) rwrLocks.Remove(k);
            rwrTargetUntil = rwrLocks.Count > 0 ? until : Mathf.Min(rwrTargetUntil, Time.time);
        }
        // the lock tone loops on its own AudioSource while we are a radar's target, for the local pilot only
        // review fixes (2026-12-18): the source and its clip are made only once this aircraft is the local one (AI and other
        // players' A-55Bs never get them), the local test is a delegate made once, and the mixer group is read through
        // SoundManager.i (a static property: SoundManager has no static field of its own type, so the tone played unmixed)
        Func<object, bool> isLocal; AudioSource rwrSource; AudioClip rwrClip; bool rwrLooked, rwrMade;
        void RwrTone()
        {
            bool locked = Time.time < rwrTargetUntil && Time.timeScale > 0f;     // quiet in a pause, which also stops the lock's clock
            if (!locked) { if (rwrSource && rwrSource.isPlaying) rwrSource.Stop(); return; }
            if (!rwrLooked) { rwrLooked = true; isLocal = LocalTest(); }
            bool local = false;
            if (isLocal != null) try { local = isLocal(aircraft); } catch (Exception) { local = false; }
            if (!local) { if (rwrSource && rwrSource.isPlaying) rwrSource.Stop(); return; }
            if (!rwrMade) MakeRwrSource();
            if (rwrSource && !rwrSource.isPlaying) rwrSource.Play();
        }
        // GameManager.IsLocalAircraft(Unit or Aircraft), as a delegate on the aircraft object
        Func<object, bool> LocalTest()
        {
            var m = aircraft.GetType().Assembly.GetType("GameManager")?.GetMethods(Static)
                .FirstOrDefault(x => x.Name == "IsLocalAircraft" && x.ReturnType == typeof(bool) && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.IsInstanceOfType(aircraft));
            if (m == null) return null;
            try
            {
                var p = System.Linq.Expressions.Expression.Parameter(typeof(object), "a");
                var call = System.Linq.Expressions.Expression.Call(m, System.Linq.Expressions.Expression.Convert(p, m.GetParameters()[0].ParameterType));
                return System.Linq.Expressions.Expression.Lambda<Func<object, bool>>(call, p).Compile();
            }
            catch (Exception) { return null; }
        }
        void MakeRwrSource()
        {
            rwrMade = true;
            rwrSource = gameObject.AddComponent<AudioSource>();
            rwrClip = LockTone();
            rwrSource.clip = rwrClip; rwrSource.loop = true; rwrSource.playOnAwake = false; rwrSource.spatialBlend = 0f; rwrSource.volume = rwrToneVolume;
            // SoundManager's radar-warning mixer group (the channel its radar beeps use), through its singleton SoundManager.i
            var sm = aircraft.GetType().Assembly.GetType("SoundManager");
            object smi = null;
            try { smi = sm?.GetProperty("i", Static)?.GetValue(null, null); } catch (Exception) { smi = null; }
            if (smi is UnityEngine.Object so && so && Up(sm, "RadarWarningMixer")?.GetValue(smi) is UnityEngine.Audio.AudioMixerGroup g) rwrSource.outputAudioMixerGroup = g;
        }
        AudioClip LockTone()
        {
            const int rate = 44100; int period = Mathf.Max(1, Mathf.RoundToInt(rate / rwrTonePulses)), on = Mathf.RoundToInt(period * rwrToneDuty);
            var data = new float[period]; float ramp = rate * .004f;   // 4 ms edges, no clicks
            for (int i = 0; i < on; i++)
            {
                float env = Mathf.Min(1f, Mathf.Min(i, on - 1 - i) / ramp);
                float ph = 2f * Mathf.PI * rwrToneHz * i / rate;
                data[i] = env * (.8f * Mathf.Sin(ph) + .2f * Mathf.Sin(3f * ph));   // a little edge, as an RWR's tone
            }
            var clip = AudioClip.Create("A55B RWR lock", period, 1, rate, false); clip.SetData(data, 0); return clip;
        }
        void OnDisable() { A55BCockpitShadows.Release(this); A55BCockpitShade.Release(this); }
        void OnDestroy()
        {
            A55BCockpitShade.Release(this); A55BCockpitShadows.Release(this);
            if (rwrHandler != null && aircraft) rwrField.SetValue(aircraft, Delegate.Remove(rwrField.GetValue(aircraft) as Delegate, rwrHandler));
            if (rwrClip) Destroy(rwrClip);   // made at runtime: not freed with the aircraft
        }
        FieldInfo fRotators, fCurAngle, fMinAngle; Func<float> swingOf; object swingOfRotator; Func<float>[] rpmOf; bool rpmLooked;
        object Rotator0()
        {
            if (!swingWing) return null;
            if (fRotators == null) fRotators = Up(swingWing.GetType(), "rotators");
            return FastRead.Object(fRotators, swingWing) is object[] rs && rs.Length > 0 ? rs[0] : null;
        }
        float SweepDegrees()
        {
            var r0 = Rotator0(); if (r0 == null) return 0f;
            if (fCurAngle == null) { fCurAngle = Up(r0.GetType(), "currentAngle"); fMinAngle = Up(r0.GetType(), "minAngle"); }
            if (fCurAngle == null || fMinAngle == null) return SwingAmount() * sweepMax;
            return FastRead.Float(fCurAngle, r0) - FastRead.Float(fMinAngle, r0);
        }
        float SwingAmount()
        {
            var r0 = Rotator0(); if (r0 == null) return 0f;
            if (!ReferenceEquals(r0, swingOfRotator))
            {
                swingOfRotator = r0; swingOf = null;
                var m = r0.GetType().GetMethod("GetSwingAmount", Any, null, Type.EmptyTypes, null);
                if (m != null && m.ReturnType == typeof(float)) try { swingOf = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), r0, m); } catch (Exception) { swingOf = null; }
            }
            try { return swingOf != null ? swingOf() : 0f; } catch (Exception) { return 0f; }
        }
        bool Running(int i)
        {
            if (!Operable(i)) return false;
            // the game's IEngine.GetRPMRatio (what its engine page's RPM dial shows), through the interface (it may be explicit);
            // one delegate per engine, made once
            if (!rpmLooked)
            {
                rpmLooked = true; rpmOf = new Func<float>[engines.Length];
                for (int k = 0; k < engines.Length; k++)
                {
                    if (!engines[k]) continue;
                    var m = engines[k].GetType().GetInterface("IEngine")?.GetMethod("GetRPMRatio") ?? engines[k].GetType().GetMethod("GetRPMRatio", Any, null, Type.EmptyTypes, null);
                    if (m != null && m.ReturnType == typeof(float)) try { rpmOf[k] = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), engines[k], m); } catch (Exception) { rpmOf[k] = null; }
                }
            }
            try { return i < rpmOf.Length && rpmOf[i] != null && rpmOf[i]() > runningRpm; } catch (Exception) { return false; }
        }
        bool Reheat(int i)
        {
            if (i >= nozzles.Length || !nozzles[i] || fAfterburners == null || !Operable(i)) return false;
            if (!(FastRead.Object(fAfterburners, nozzles[i]) is object[] stages)) return false;
            foreach (var s in stages)
            {
                if (s == null) continue;
                if (fAbAmount == null) fAbAmount = s.GetType().GetField("afterburnerAmount", Any);
                if (FastRead.Float(fAbAmount, s) > .05f) return true;
            }
            return false;
        }

        object LevelInfo()
        {
            if (levelInfo is UnityEngine.Object o && o) return levelInfo;
            if (fTimeOfDay == null) return null;
            // not found yet: looked for at most once a second (the dials ask every frame)
            if (Time.time < nextLevelLook) return null;
            nextLevelLook = Time.time + 1f; levelInfo = null;
            for (var t = fTimeOfDay.DeclaringType; t != null && levelInfo == null; t = t.BaseType)   // a SceneSingleton: a static of its own type
            {
                foreach (var f in t.GetFields(Static)) if (fTimeOfDay.DeclaringType.IsAssignableFrom(f.FieldType)) { levelInfo = f.GetValue(null); if (levelInfo != null) break; }
                if (levelInfo == null) foreach (var p in t.GetProperties(Static)) if (fTimeOfDay.DeclaringType.IsAssignableFrom(p.PropertyType)) { try { levelInfo = p.GetValue(null, null); } catch { } if (levelInfo != null) break; }
            }
            return levelInfo;
        }

        float Input(FieldInfo f) { var inputs = FastRead.Object(fInputs, aircraft); return inputs != null ? FastRead.Float(f, inputs) : 0f; }
        bool Operable(int i) => i < engines.Length && engines[i] && FastRead.Bool(fOperable, engines[i], true);

        float Altitude()
        {
            float sea = 0f; try { if (seaY != null) sea = seaY(); } catch (Exception) { }
            return transform.position.y - sea;
        }

        float Density(float alt)
        {
            try { if (densityOf != null) return densityOf(alt); } catch (Exception) { densityOf = null; }
            return 1.225f * Mathf.Exp(-alt / 8500f);
        }

        float Hours()
        {
            var li = LevelInfo();
            if (li != null) return FastRead.Float(fTimeOfDay, li);
            return (float)DateTime.UtcNow.TimeOfDay.TotalHours;
        }

        // pilot, 2026-12-25: "landing gear lever twitches up and down when i eject": a leg broken off tumbles, and its turn read as its
        // fold. Only whole legs count; with none left, or once the capsule has gone, the lever stays where it was
        A55BCanopy hood; float leverDown = 1f;
        float GearLever()
        {
            if (!hood) hood = GetComponent<A55BCanopy>();
            if (!gear || hood && hood.CapsuleLaunched) return leverDown;
            float f = 0; int n = 0;
            for (int i = 0; i < gear.foldDriver.Length; i++) if (!gear.Broken(i)) { f += gear.Fold(i); n++; }
            return n == 0 ? leverDown : leverDown = 1f - f / n;
        }

        public float Value(int source)
        {
            switch (source)
            {
                case IAS: { float tas = body ? body.velocity.magnitude : 0f; return tas * Mathf.Sqrt(Density(Altitude()) / 1.225f) * 1.943844f; }
                case AltHundreds: case AltThousands: return Altitude() * 3.28084f;
                case Vsi: return vsi;
                case G: return g;
                case PeakG: return peakG;
                case ClockH: return Hours();
                case ClockM: return Hours() * 60f;
                case ClockS: return Hours() * 3600f;
                case ThrottleL: return Operable(0) ? Input(fThrottle) : 0f;
                case ThrottleR: return Operable(1) ? Input(fThrottle) : 0f;
                // pilot: "the wing sweep widget in the cockpit not working": the game sweeps the wing about its anchor without turning
                // the anchor; its own swing amount (SwingWingController.rotators[0].GetSwingAmount(), what its HUD gauge shows)
                // degrees from spread: the rotator's own angle (A55BSweepLimit caps maxAngle with wing stores, so the swing amount, a
                // share of the capped range, no longer says how far the wing is swept)
                case Sweep: return SweepDegrees();
                case GearDown: return GearLever();
                case Yaw: return Input(fYaw);
                case BrakeL: case BrakeR: return Mathf.Clamp01(Input(fBrake));
            }
            return 0f;
        }

        A55BTfr tfr;
        bool Lit(int source, int index)
        {
            switch (source)
            {
                case Flap: foreach (var h in highLift) if (h && FastRead.Float(fPosition, h) > .05f) return true; return false;
                case Airbrake: return brake && brake.leaf.Length > 0 && (brake.Frame(0) > 1f || (brake.leaf.Length > 1 && brake.Frame(1) > 1f));
                // pilot, 2026-12-17: "BRK light should also light up if landing gear break is used": lit whenever the wheel brake
                // is applied, at any speed (was: parking brake only, brake over half and below 1 m/s)
                case ParkBrake: return Input(fBrake) > .05f;
                case Laser: { var ld = FastRead.Object(fLaser, aircraft) as Component; if (!ld) return false; if (fLased == null) fLased = Up(ld.GetType(), "lasedTargets"); return FastRead.Object(fLased, ld) is ICollection c && c.Count > 0; }
                // one blink per radar blip; flashing while a radar has us as its target (RadarPing)
                case Rwr: return Time.time < rwrBlinkUntil || (Time.time < rwrTargetUntil && Mathf.Repeat(Time.time * rwrFlashHz, 1f) < .5f);
                // the terrain following: steady while on, flashing for the seconds after it has failed
                case Tfr:
                    if (!tfr) tfr = GetComponent<A55BTfr>();
                    if (!tfr) return false;
                    var ts = tfr.State;
                    return ts == A55BTfr.Show.Fail ? Mathf.Repeat(Time.time * gearFlashHz, 1f) < .5f : ts != A55BTfr.Show.Off && ts != A55BTfr.Show.None;
                case AbL: return Reheat(0);
                case AbR: return Reheat(1);
                // pilot: "ENG 1 2 start should stay lit if engine is on, off if engine is off"
                case RunL: return Running(0);
                case RunR: return Running(1);
                case Ecm: return FastRead.Float(fEcm, aircraft) > .05f;
                case Bay: foreach (var d in bayDoors) if (d && FastRead.Float(fOpenAmount, d) > .05f) return true; return false;
                case Caution: return !Operable(0) || !Operable(1) || (fFuelLevel != null && FastRead.Float(fFuelLevel, aircraft, 1f) < fuelCaution);
                case FireL: return !Operable(0);
                case FireR: return !Operable(1);
                case GearGreen: return GearState(index) > 0;
                // the annunciator GEAR: dark with the gear stowed, otherwise steady in the colour of the legs' own lamps (it flashed
                // while a leg moved or was broken off until 2026-12-21; pilot: "gear light is blinking for some unknown reason, fix")
                case GearOut: return GearWorst() != GearOff;
            }
            return false;
        }

        // Pilot, 2026-12-15: "Landing gear 3 lights should change color depending on gear deployment or if gear breaks off". Each
        // gear lamp (one per leg) is off with the leg stowed, green down and locked, amber in transit and red once the leg has
        // broken off. The lamp's emission takes the state's colour through a property block (the lit art is white letters).
        public Color gearDownColour = new Color(.3f, 1f, .45f), gearTransitColour = new Color(1f, .68f, .12f), gearBrokenColour = new Color(1f, .18f, .12f);
        public float gearLampEmission = 1.6f;   // as the builder's LampOn
        public float gearFlashHz = 2f;          // the TFR lamp's flash after a failure
        const int GearOff = 0, GearLocked = 1, GearMoving = 2, GearGone = 3;
        int GearState(int index)
        {
            if (!gear || index < 0 || index >= gear.foldDriver.Length) return GearOff;
            if (gear.Broken(index)) return GearGone;
            float f = gear.Fold(index);
            return f < .01f ? GearLocked : f > .99f ? GearOff : GearMoving;
        }
        // the GEAR annunciator's: red with any leg broken off, amber while any moves, green with those that are out locked
        int GearWorst() { int worst = GearOff; if (gear) for (int i = 0; i < gear.foldDriver.Length; i++) worst = Mathf.Max(worst, GearState(i)); return worst; }
        int[] gearShown;
        void GearLampColour(int i)
        {
            if (gearShown == null || gearShown.Length != lamp.Length) { gearShown = new int[lamp.Length]; for (int k = 0; k < gearShown.Length; k++) gearShown[k] = -1; }
            int s = lampSource[i] == GearOut ? GearWorst() : GearState(lampIndex[i]);
            if (s == GearOff || s == gearShown[i]) return;
            gearShown[i] = s;
            var c = s == GearLocked ? gearDownColour : s == GearMoving ? gearTransitColour : gearBrokenColour;
            if (gearBlock == null) gearBlock = new MaterialPropertyBlock();
            lamp[i].GetPropertyBlock(gearBlock);
            gearBlock.SetColor("_EmissionColor", new Color(c.r * gearLampEmission, c.g * gearLampEmission, c.b * gearLampEmission).gamma);
            gearBlock.SetColor("_BaseColor", c);
            lamp[i].SetPropertyBlock(gearBlock);
        }
        MaterialPropertyBlock gearBlock;

        float Curve(int start, int count, float x)
        {
            if (count <= 0) return 0f;
            if (x <= curveIn[start]) return curveOut[start];
            for (int i = start + 1; i < start + count; i++)
                if (x <= curveIn[i]) return Mathf.Lerp(curveOut[i - 1], curveOut[i], Mathf.InverseLerp(curveIn[i - 1], curveIn[i], x));
            return curveOut[start + count - 1];
        }

        // Performance pass (2026-12-12): instruments, lamps, readouts and the cabin floods are only seen from the cockpit view, so
        // they are posed only while the main camera is in cockpit mode on this aircraft (A55BView.CockpitView), and posed once at
        // once on entering it. Leaving it switches the lit lamps, the readouts and the floods off (the floods ship off). The G and
        // VSI filters run only while the camera follows this aircraft (its own pilot in any view, or a spectator).
        public Light[] cabinFloods = new Light[0];
        bool viewed, steadied;
        // Pilot, 2026-12-19: "Cockpit light flickers on and off depending on brightness". The floods shipped as RenderMode Auto: URP
        // gives each renderer only so many additional lights, ranked by importance and then by how bright each light is at the
        // renderer, so the dim floods (0.3) dropped out whenever a brighter light (landing light, nav lights, another aircraft's or a
        // base's lights) took their slot, and came back when it dimmed or left. Important (ForcePixel) lights are ranked first.
        // Pilot, 2026-12-21: dim the warm floods in daylight so direct sun & canopy-frame shadows dominate (full brightness at night).
        const LightRenderMode FloodRenderMode = LightRenderMode.ForcePixel;
        const float FloodDayIntensity = .05f, FloodNightIntensity = .30f, SunDayElev = 8f, SunNightElev = -4f;
        static FieldInfo fLevelSun;
        float floodClock = -1f;

        void UpdateFloodDayNight()
        {
            if (cabinFloods == null || cabinFloods.Length == 0 || Time.time < floodClock) return;
            floodClock = Time.time + .5f;
            float darkness = 0f;
            if (fLevelSun == null) fLevelSun = fTimeOfDay?.DeclaringType.GetField("sun", Any);
            var sun = fLevelSun != null && LevelInfo() is object level ? fLevelSun.GetValue(level) as Light : null;
            if (sun)
            {
                float elev = Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
                darkness = Mathf.Clamp01(Mathf.InverseLerp(SunDayElev, SunNightElev, elev));
            }
            float intensity = Mathf.Lerp(FloodDayIntensity, FloodNightIntensity, darkness);
            foreach (var l in cabinFloods) if (l) l.intensity = intensity;
        }

        void SetCockpitOnly(bool on)
        {
            foreach (var l in cabinFloods)
            {
                if (!l) continue;
                if (l.renderMode != FloodRenderMode) l.renderMode = FloodRenderMode;
                if (l.enabled != on) l.enabled = on;
            }
            if (on) { floodClock = -1f; UpdateFloodDayNight(); }
            if (!on)
            {
                foreach (var r in lamp) if (r && r.enabled) r.enabled = false;
                if (readoutText != null) foreach (var t in readoutText) if (t && t.GetComponent<Renderer>() is Renderer rr) rr.enabled = false;
            }
            else if (readoutText != null) foreach (var t in readoutText) if (t && t.GetComponent<Renderer>() is Renderer rr) rr.enabled = true;
        }

        void FixedUpdate()
        {
            if (!bound) Bind();
            if (!body) return;
            if (!A55BView.Followed(aircraft)) { lastFixed = -1f; return; }
            float dt = Time.fixedTime - lastFixed;
            var v = body.velocity;
            if (lastFixed >= 0f && dt > 0f)
            {
                float n = Vector3.Dot((v - lastVelocity) / (9.81f * dt) - Physics.gravity / 9.81f, transform.up);
                if (!float.IsNaN(n) && Mathf.Abs(n) < 40f) g = Mathf.Lerp(g, n, 1f - Mathf.Exp(-dt / .12f));
                peakG = Mathf.Max(peakG, g);
            }
            vsi = Mathf.Lerp(vsi, v.y * 196.8504f / 1000f, 1f - Mathf.Exp(-Mathf.Max(dt, 0f) / .4f));   // thousands of ft/min
            lastVelocity = v; lastFixed = Time.fixedTime;
        }

        bool stopped;      // an instrument could not read the aircraft (a wreck): they stay as they are, one line in the log
        void Stop(Exception e) { stopped = true; if (rwrSource) rwrSource.Stop(); Debug.LogWarning("A55BCockpit: instruments stopped: " + e.Message); }
        void LateUpdate()
        {
            if (!bound) Bind();
            if (aircraft && !stopped) try { RwrLocks(); RwrTone(); } catch (Exception e) { Stop(e); }
            bool inCockpit = aircraft && A55BView.CockpitView(aircraft);
            if (inCockpit != viewed) { viewed = inCockpit; SetCockpitOnly(inCockpit); }
            if (inCockpit)
            {
                var e = transform.eulerAngles;   // the aircraft's attitude: nose up +, right wing down +
                if (!stopped) try { Apply(Value, Lit, -Mathf.DeltaAngle(0f, e.x), -Mathf.DeltaAngle(0f, e.z)); } catch (Exception x) { Stop(x); }
                UpdateFloodDayNight();
            }
            KeepCockpitNearClip(inCockpit);
            A55BCockpitShadows.Keep(this, inCockpit); A55BCockpitShade.Keep(this, inCockpit);
            if (inCockpit) { steadied = true; A55BSteadyExposure.Keep(true); } else if (steadied) { steadied = false; A55BSteadyExposure.Keep(false); }
        }

        // Pilot, first v.132 flight: "my view glitches out of the cockpit way too easily from every angle". The game's cockpit camera
        // clips at 0.2 m; the A-55B's canopy, frame, hatch and sills are about that close to the eye, and closer with the game's head
        // motion, so they were cut away and the outside showed. As the SB-3 (SuperBuccaneerSystems.KeepCockpitNearClip, 0.11.28):
        // 0.05 m while the main camera is in cockpit mode on this aircraft, and the game's 0.2 m back on leaving it, unless another
        // camera state has set its own value since.
        // Pilot, 2026-12-10: "IF i zoom out all the way in the cockpit and turn my head back as much as I can, I can see through the
        // glass a little bit": at the widest view (about 110 deg) with the head well to the side, 0.05 m cut away the inner side pane
        // 3-5 cm from the head and the outer pane showed its culled back (canopy session, v38_canopy_lookback_check.py: 154,430 leaking
        // rays at 0.05 m, 86 at 0.01 m with the eye 2 cm off the glass). 0.01 m now; Unity's reversed depth keeps the far precision
        // Pilot, 2026-12-10: "I can't see far in the cockpit vs. other planes". A fixed 0.01 m near clip (20x closer than the game's
        // 0.2 m) leaves the depth buffer almost no steps kilometres out, so distant ground ran together with the sky and haze. The near
        // clip now follows the cockpit: each frame it is NearClipShare of the view depth of the nearest cockpit surface point inside
        // the view (nearClipPoints, sampled by the builder every 2 cm over the canopy, frames, sills and hatch within 0.7 m of the eye,
        // in nearClipFrame's space), between CockpitNearClip and StockCockpitNearClip. Head centred it is about 0.1 m; it reaches
        // 0.01 m only with the head against the glass, the look-back case above.
        public const float CockpitNearClip = .01f, StockCockpitNearClip = .2f, NearClipShare = .7f;
        public Transform nearClipFrame; public Vector3[] nearClipPoints = new Vector3[0];
        Camera nearClipCamera; float lastNearClip = -1f;
        // Performance pass (2026-12-12): the 14,908 points are grouped once into cells of NearClipCell (in nearClipFrame's space),
        // each with its centre and radius; a cell is skipped whole when its sphere is behind the camera, farther than the nearest
        // point found so far, or outside the widened view. The answer is the same as testing every point (no point is dropped).
        const float NearClipCell = .08f;
        Vector3[] cellCentre; float[] cellRadius; int[] cellStart; Vector3[] cellPoints;
        void BuildCells()
        {
            var cells = new Dictionary<Vector3Int, List<Vector3>>();
            foreach (var p in nearClipPoints)
            {
                var k = new Vector3Int(Mathf.FloorToInt(p.x / NearClipCell), Mathf.FloorToInt(p.y / NearClipCell), Mathf.FloorToInt(p.z / NearClipCell));
                if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Vector3>();
                l.Add(p);
            }
            cellCentre = new Vector3[cells.Count]; cellRadius = new float[cells.Count]; cellStart = new int[cells.Count + 1]; cellPoints = new Vector3[nearClipPoints.Length];
            int c = 0, n = 0;
            foreach (var l in cells.Values)
            {
                var b = new Bounds(l[0], Vector3.zero); foreach (var p in l) b.Encapsulate(p);
                cellCentre[c] = b.center; cellRadius[c] = b.extents.magnitude; cellStart[c] = n;
                foreach (var p in l) cellPoints[n++] = p;
                c++;
            }
            cellStart[c] = n;
        }
        float NearestCockpitDepth(Camera cam)
        {
            if (!nearClipFrame || nearClipPoints.Length == 0) return CockpitNearClip / NearClipShare;
            if (cellStart == null) BuildCells();
            var toCam = cam.transform.worldToLocalMatrix * nearClipFrame.localToWorldMatrix;
            float tv = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad) * 1.1f, th = tv * cam.aspect, best = float.MaxValue;
            float scale = toCam.lossyScale.x;   // nearClipFrame is unscaled in the camera's space (lossyScale ~1); kept general
            for (int c = 0; c < cellCentre.Length; c++)
            {
                var cc = toCam.MultiplyPoint3x4(cellCentre[c]); float r = cellRadius[c] * Mathf.Max(scale, 1f);
                if (cc.z + r <= 0f || cc.z - r >= best) continue;
                float z = Mathf.Max(cc.z + r, 0f);   // the cell's widest reach of the (widened) view
                if (Mathf.Abs(cc.x) - r > z * th + .02f || Mathf.Abs(cc.y) - r > z * tv + .02f) continue;
                for (int i = cellStart[c]; i < cellStart[c + 1]; i++)
                {
                    var q = toCam.MultiplyPoint3x4(cellPoints[i]);
                    if (q.z <= 0f || q.z >= best || Mathf.Abs(q.x) > q.z * th + .02f || Mathf.Abs(q.y) > q.z * tv + .02f) continue;
                    best = q.z;
                }
            }
            return best;
        }
        void KeepCockpitNearClip(bool inCockpit)
        {
            if (!aircraft) return;
            var cam = A55BView.MainCamera(aircraft);
            if (!inCockpit || !cam)
            {
                if (nearClipCamera && Mathf.Abs(nearClipCamera.nearClipPlane - lastNearClip) < 1e-4f) nearClipCamera.nearClipPlane = StockCockpitNearClip;
                nearClipCamera = null; return;
            }
            float n = Mathf.Clamp(NearestCockpitDepth(cam) * NearClipShare, CockpitNearClip, StockCockpitNearClip);
            if (Mathf.Abs(cam.nearClipPlane - n) < 1e-4f) return;
            cam.nearClipPlane = n; nearClipCamera = cam; lastNearClip = n;
        }

        // everything posed from given values (LateUpdate: the aircraft's; the editor's review renders: test values)
        public void Apply(Func<int, float> value, Func<int, int, bool> lit, float pitch, float roll)
        {
            if (!bound) Bind();
            for (int i = 0; i < dial.Length; i++)
            {
                if (!dial[i]) continue;
                float x = value(dialSource[i]);
                if (dialWrap[i] > 0f) x = Mathf.Repeat(x, dialWrap[i]);
                // local Z points into the face, along the pilot's view: Unity turns + counter-clockwise seen that way (the first review
                // render had every needle mirrored), so a clockwise reading turns by minus its degrees
                dial[i].localRotation = dialRest[i] * Quaternion.AngleAxis(-Curve(dialCurve[i], dialPoints[i], x), Vector3.forward);
            }
            for (int i = 0; i < lever.Length; i++)
            {
                if (!lever[i]) continue;
                float y = Curve(leverCurve[i], leverPoints[i], value(leverSource[i]));
                if (leverMode[i] == 1) lever[i].localPosition = leverPos[i] + leverRest[i] * Vector3.forward * y;
                else lever[i].localRotation = leverRest[i] * Quaternion.AngleAxis(y, Vector3.right);
            }
            if (ball)
            {
                ball.localRotation = ballRest * Quaternion.AngleAxis(roll, Vector3.forward);   // + = counter-clockwise to the pilot: a right bank
                if (ballRenderer)
                {
                    if (block == null) block = new MaterialPropertyBlock();
                    ballRenderer.GetPropertyBlock(block);
                    block.SetVector("_BaseMap_ST", new Vector4(1f, ballScaleV, 0f, .5f - ballScaleV / 2f + pitch * ballPerDegree));
                    ballRenderer.SetPropertyBlock(block);
                }
            }
            // 0.35 boot-up (A55BBoot): dark while the ignition is off, every lamp lit for the lamp test, then their own logic
            int boot = A55BBoot.Phase(aircraft);
            for (int i = 0; i < lamp.Length; i++)
            {
                if (!lamp[i]) continue;
                bool on = boot == A55BBoot.Cold ? false : boot == A55BBoot.LampTest ? true : lit(lampSource[i], lampIndex[i]);
                if (on && (lampSource[i] == GearGreen || lampSource[i] == GearOut)) GearLampColour(i);
                if (lamp[i].enabled != on) lamp[i].enabled = on;
            }
            BootCaps(boot);
            if (readout.Length > 0)
            {
                if (readoutText == null) MakeReadouts();
            A55BTheme.Poll();
            if (themeSeen != A55BTheme.Version)   // the player's HUD colour has changed
            {
                themeSeen = A55BTheme.Version;
                foreach (var t in readoutText) if (t) t.GetType().GetProperty("color")?.SetValue(t, A55BTheme.Tint(readoutColour), null);
            }
                for (int i = 0; i < readout.Length && i < readoutText.Length; i++)
                {
                    if (!readoutText[i]) continue;
                    float x = value(readoutSource[i]) + readoutOffset[i];
                    int f = readoutFormat[i];
                    int key = f == 2 ? Mathf.FloorToInt(Mathf.Repeat(x, 24f) * 3600f) : Mathf.RoundToInt(x);
                    if (key == readoutShown[i]) continue;
                    readoutShown[i] = key;
                    string s = f == 1 ? key.ToString("N0") : f == 2 ? $"{key / 3600:00}:{key / 60 % 60:00}:{key % 60:00}" : f == 3 ? (key == readoutNiceAt ? readoutNice : key + "°") : key.ToString();
                    pText?.SetValue(readoutText[i], s, null);
                }
            }
        }

        // Pilot, 2026-12-18: "More of the buttons in the cabin should blink during the boot up sequence". The panels' lit button
        // caps (the amber, white and sage LED caps all over the dash, consoles and walls; the builder splits each colour into a
        // few groups of caps, A55BBuilder.BootCaps) follow the boot too: dark while the ignition is off, all bright for the lamp
        // test, then each group blinks out of step with the others while the boot text runs, and they are steady at their own
        // glow once the boot is over (the material's, the property block cleared).
        const float BootCapTest = 2.4f, BootCapLow = .1f, BootCapRate = 2.3f, BootCapOn = .55f, BootCapStep = .37f;
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        int bootCapPhase = A55BBoot.Ready; float[] bootCapLevel; Color[] bootCapBase; MaterialPropertyBlock capBlock;
        void BootCaps(int boot)
        {
            if (bootCap.Length == 0 || boot == A55BBoot.Ready && bootCapPhase == A55BBoot.Ready) return;
            if (bootCapLevel == null)
            {
                bootCapLevel = new float[bootCap.Length]; bootCapBase = new Color[bootCap.Length]; capBlock = new MaterialPropertyBlock();
                for (int i = 0; i < bootCap.Length; i++)
                {
                    var m = bootCap[i] ? bootCap[i].sharedMaterial : null;
                    bootCapBase[i] = m && m.HasProperty(EmissionColorId) ? m.GetColor(EmissionColorId).linear : Color.black;
                    bootCapLevel[i] = 1f;
                }
            }
            bootCapPhase = boot;
            for (int i = 0; i < bootCap.Length; i++)
            {
                var r = bootCap[i]; if (!r) continue;
                float level = boot == A55BBoot.Cold ? 0f : boot == A55BBoot.LampTest ? BootCapTest : boot == A55BBoot.Ready ? 1f
                            : Mathf.Repeat(Time.time * BootCapRate + (i < bootCapGroup.Length ? bootCapGroup[i] : i) * BootCapStep, 1f) < BootCapOn ? 1f : BootCapLow;
                if (level == bootCapLevel[i]) continue;
                bootCapLevel[i] = level;
                if (level == 1f) { r.SetPropertyBlock(null); continue; }
                r.GetPropertyBlock(capBlock); capBlock.SetColor(EmissionColorId, (bootCapBase[i] * level).gamma); r.SetPropertyBlock(capBlock);
            }
        }

        int themeSeen; Component[] readoutText; int[] readoutShown; PropertyInfo pText;
        const float ReadoutUnits = 100f;
        // the readouts' texts: the game's TextMeshPro (3D) in the font of the tac screen's clock, auto-sized to each window, centred
        void MakeReadouts()
        {
            readoutText = new Component[readout.Length]; readoutShown = new int[readout.Length];
            for (int i = 0; i < readoutShown.Length; i++) readoutShown[i] = int.MinValue;
            var tmp = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro");
            if (tmp == null) { Debug.LogWarning("A55BCockpit: no TextMeshPro, the dial readouts stay empty"); return; }
            pText = tmp.GetProperty("text");
            object Of(object o, string field) => o == null ? null : A55BCompat.Fld(o.GetType(), field)?.GetValue(o);
            var clock = Of(Of(GetComponent<A55BScreens>()?.cockpit, "tacScreen"), "timeDisplay"); var font = clock?.GetType().GetProperty("font")?.GetValue(clock, null) as UnityEngine.Object;   // none: TextMeshPro's own
            for (int i = 0; i < readout.Length; i++)
            {
                if (!readout[i]) continue;
                var go = new GameObject("readout text"); go.layer = readout[i].gameObject.layer;
                go.transform.SetParent(readout[i], false);
                var c = go.AddComponent(tmp);
                // pilot, 2026-12-09: "wing sweep and IAS widget rectangle are missing their live numbers". TextMeshPro's auto-size
                // searches the font size in steps of at least 0.05, and a 5 mm window needs a size near 0.05: the altimeter's fitted
                // the first step, the IAS and sweep windows did not and fell to the minimum (a speck). The text is laid out
                // ReadoutUnits times larger and the object scaled down by as much, so the search has room.
                if (go.transform is RectTransform r) { r.pivot = new Vector2(.5f, .5f); r.sizeDelta = new Vector2(readoutWidth[i], readoutHeight[i]) * ReadoutUnits; r.localPosition = Vector3.zero; r.localRotation = Quaternion.identity; r.localScale = Vector3.one / ReadoutUnits; }
                void Set(string n, object v) { var p = tmp.GetProperty(n); if (p != null && p.CanWrite) p.SetValue(c, v, null); }
                if (font) Set("font", font);
                Set("enableWordWrapping", false); Set("enableAutoSizing", true); Set("fontSizeMin", .5f); Set("fontSizeMax", 200f);
                var al = tmp.GetProperty("alignment"); if (al != null) al.SetValue(c, Enum.ToObject(al.PropertyType, 514), null);   // centre
                Set("color", A55BTheme.Tint(readoutColour)); Set("text", "");
                var mr = go.GetComponent<MeshRenderer>(); if (mr) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; }
                readoutText[i] = c;
            }
        }
    }
}

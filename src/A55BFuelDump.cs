// A-55B fuel dump, "dump and burn" as the F-111 did it (pilot, 2026-12-30: "add a feature for the A55B to do FUEL DUMP if the engine ignition button is held ... shoot out flames from between the
// engines from a small nozzle ... a new small door that stays shut and only opens if FUEL DUMP is held ... smoke for the first 1-2m out the engine and then a fireball"; then "have the length and size of
// the fuel dump also scale with the thrust ... a deeper sound, like the afterburner", "your IR signature goes up to 50", "visible to other players", a voice, and the cockpit's FUEL DUMP legend lit).
//
// The key. The game's "Toggle Engine" switches the ignition the moment it goes down (PilotPlayerState.PlayerControls, GetButtonDown -> Aircraft.CmdToggleIgnition). In flight with the engines on we send the
// same command straight back, so they never stop, and wait: let go within HoldSeconds and it is sent once more (the engines go off, as the game has it); held longer, the dump runs until the key is let go.
//
// Other players. Every machine that can show an A-55B has this mod, and the game sends each aircraft's stick, throttle and brake to all of them. While dumping, the brake carries a mark of 3/4096 (Marked):
// too small to do or show anything (the game's own indicators ask for 0.02), exact enough to survive the 16-bit numbers it is sent as. The others read it off the inputs they receive and run the same door,
// fire, sound and heat. Nothing else is sent and nothing of the game's is patched.
//
// Heat. A missile's seeker compares its target's IRSource with the flares it sees; the nozzles write theirs every physics step as Lerp(IRMin, IRMax, thrust) + the reheat's share. While the fire burns those
// numbers give DumpHeat; they are put back afterwards.
// Serialized fields: Unity objects, primitives and arrays only. Game types by reflection, read through FastRead.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    [DefaultExecutionOrder(-900)]      // the mark goes in after the game's Update has read the keys and before its LateUpdate sends the inputs
    public sealed class A55BFuelDump : MonoBehaviour
    {
        // wired by the builder (A55BBuilderFuelDump.cs)
        public Transform door, jackBody, jackRod, fire;     // door: the hinge pivot (x along the hinge); fire: the burning part, scaled with the thrust
        public ParticleSystem spray; public ParticleSystem[] flames = new ParticleSystem[0]; public Light glow;
        public Component part;                              // the nozzle section it all hangs on
        public Component[] nozzles = new Component[0];      // JetNozzle, port and starboard
        public float fullThrust = 1f;                       // N, both engines at full reheat
        public AudioClip lightUp, sayOn, sayOff;
        public float doorOpen = 42f, glowIntensity = 6f;

        public static bool Voice = true;                    // the plugin's setting
        public const float FullTankSeconds = 180f, Reserve = .20f, DumpHeat = 50f, HoldSeconds = .25f, LeastSpeed = 60f;
        // key to fire: .25 + .75 x .15 + .10 = .46 s; it was .91 (pilot, 2026-12-30: "decrease the time of the fuel catching by 50%")
        const float DoorSeconds = .35f, DoorOpensIn = .15f, SprayAt = .75f, LightsAfter = .10f, LeastSize = .42f, FireSize = 1.3f /* pilot, 2026-12-30: "about 30% bigger", as the F-111's */, RoarPitch = .62f, RoarVolume = .85f, MuffledAbove = 420f, MarkLasts = .5f;

        /// <summary>The door is open or opening because fuel is being dumped (the cockpit's FUEL DUMP legend).</summary>
        public bool Dumping { get; private set; }
        /// <summary>The fuel is burning behind the aircraft.</summary>
        public bool Burning { get; private set; }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft; bool usable; float open, sprayFor, share = .3f, roarLevel, markSeen = -9f, pilotAt, fuelAt; Quaternion doorRest, bodyRest, rodRest; Vector3 jackWay, holdOnDoor;
        FieldInfo fDisabled, fIgnition, fInputs, fBrake, fCapacity, fPlayer, fControlsOn, fGear, fRadarAlt, fThrust, fIrMin, fIrMax, fBurners, fBurnerHeat; MethodInfo mToggle; Func<bool> localSim; Func<float> fuelLevel; Func<float, bool> useFuel; Action<object, float> setBrake;
        object keys; Func<string, bool> keyDown, keyHeld; bool mine, wasRunning; float pressedAt = -1f; bool asked;
        AudioSource roar, bang; bool soundTried;

        // ---------------------------------------------------------------- the mark on the brake
        const float Step = 1f / 64f, Mark = 3f / 4096f;
        internal static bool IsMarked(float brake) { float over = brake - Mathf.Floor(brake / Step) * Step; return over > .0004f && over < .0011f; }
        internal static float Marked(float brake, bool on)
        {
            if (!on) return IsMarked(brake) ? Mathf.Floor(brake / Step) * Step : brake;      // a trigger half pulled may fall on it by chance
            return Mathf.Floor(Mathf.Clamp(brake, 0f, 1f - Step) / Step) * Step + Mark;
        }

        void Awake()
        {
            Rest();
            Fire(false, true);
            try { Bind(); usable = true; } catch (Exception e) { Debug.LogWarning("A-55B fuel dump: not available: " + e.Message); }
        }
        /// <summary>Remembers how the shut door and its jack stand; once, before the first Pose.</summary>
        public void Rest()
        {
            if (door) doorRest = door.localRotation;
            if (jackBody && jackRod)
            {
                bodyRest = jackBody.localRotation; rodRest = Quaternion.Inverse(jackBody.parent.rotation) * jackRod.rotation; holdOnDoor = door.InverseTransformPoint(jackRod.position);
                jackWay = jackBody.parent.InverseTransformVector(jackRod.position - jackBody.position).normalized;
            }
        }
        void Bind()
        {
            aircraft = GetComponent("Aircraft"); if (!aircraft) throw new Exception("no aircraft");
            var t = aircraft.GetType(); var asm = t.Assembly; FieldInfo Need(Type o, string n) => FastRead.Up(o, n) ?? throw new Exception(o.Name + "." + n + " not found");
            fDisabled = Need(t, "disabled"); fIgnition = Need(t, "Ignition"); fInputs = Need(t, "controlInputs"); fBrake = Need(fInputs.FieldType, "brake"); fCapacity = Need(t, "fuelCapacity"); fGear = Need(t, "gearDeployed"); fRadarAlt = Need(t, "radarAlt");
            mToggle = t.GetMethod("CmdToggleIgnition", Any, null, Type.EmptyTypes, null) ?? throw new Exception("CmdToggleIgnition not found");
            localSim = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), aircraft, (t.GetProperty("LocalSim", Any) ?? throw new Exception("LocalSim not found")).GetGetMethod(true));
            fuelLevel = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), aircraft, t.GetMethod("GetFuelLevel", Any, null, Type.EmptyTypes, null) ?? throw new Exception("GetFuelLevel not found"));
            useFuel = (Func<float, bool>)Delegate.CreateDelegate(typeof(Func<float, bool>), aircraft, t.GetMethod("UseFuel", Any, null, new[] { typeof(float) }, null) ?? throw new Exception("UseFuel not found"));
            setBrake = (o, v) => fBrake.SetValue(o, v);
            var gm = asm.GetType("GameManager", true); fPlayer = gm.GetField("playerInput", Static) ?? throw new Exception("GameManager.playerInput not found"); fControlsOn = gm.GetField("flightControlsEnabled", Static);
            var jet = asm.GetType("JetNozzle", true); fThrust = Need(jet, "totalThrust"); fIrMin = Need(jet, "IRMin"); fIrMax = Need(jet, "IRMax"); fBurners = Need(jet, "afterburners"); fBurnerHeat = Need(fBurners.FieldType.GetElementType(), "IRIntensity");
        }

        // ---------------------------------------------------------------- every frame
        void LateUpdate()
        {
            if (!usable || !aircraft) return;
            bool whole = !FastRead.Bool(fDisabled, aircraft) && !A55BCompat.PartDetached(part);
            if (Time.time >= pilotAt) { pilotAt = Time.time + .5f; mine = TryGetComponent<A55BTfr>(out _); }      // only the local pilot's own aircraft has one (A55BScreens)
            var inputs = FastRead.Object(fInputs, aircraft); float brake = FastRead.Float(fBrake, inputs);
            if (mine)
            {
                Keys(whole);
                if (Dumping || IsMarked(brake)) setBrake(inputs, Marked(brake, Dumping));
            }
            else if (!localSim())
            {
                if (IsMarked(brake)) markSeen = Time.time;
                Dumping = whole && Time.time - markSeen < MarkLasts;
            }
            else { Dumping = false; if (IsMarked(brake)) setBrake(inputs, Marked(brake, false)); }      // flown by the AI here: its braking must not look like a dump to the others
            Run(whole, Time.deltaTime);
        }

        void Keys(bool whole)
        {
            bool running = FastRead.Bool(fIgnition, aircraft);
            var p = FastRead.Object(fPlayer, null);
            if (!ReferenceEquals(p, keys))
            {
                keys = p; keyDown = keyHeld = null;
                Func<string, bool> Of(string n) { var m = p.GetType().GetMethod(n, new[] { typeof(string) }); return m == null ? null : (Func<string, bool>)Delegate.CreateDelegate(typeof(Func<string, bool>), p, m); }
                if (p != null) { keyDown = Of("GetButtonDown"); keyHeld = Of("GetButton"); if (keyDown == null || keyHeld == null) { usable = false; Debug.LogWarning("A-55B fuel dump: not available: the game's key reading was not found"); return; } }
            }
            bool can = whole && keyDown != null && FastRead.Bool(fControlsOn, null, true);
            if (can && keyDown("Toggle Engine") && pressedAt < 0f && wasRunning && Flying())
            {
                pressedAt = Time.time; asked = false;
                mToggle.Invoke(aircraft, null);       // back on at once: the game has just switched the engines off
            }
            else if (pressedAt >= 0f)
            {
                bool held = can && keyHeld("Toggle Engine");
                if (!asked && held && Time.time - pressedAt >= HoldSeconds) { asked = true; Begin(); }
                if (!held)
                {
                    pressedAt = -1f;
                    if (asked) End(null); else if (can) mToggle.Invoke(aircraft, null);      // a tap: the engines off, as the game has it
                }
                else if (Dumping && !Flying()) End("Fuel dump <b>Off</b>: too slow or on the ground");
                else if (Dumping && fuelLevel() <= Reserve) End("Fuel dump <b>Off</b>: " + (Reserve * 100f).ToString("0") + "% fuel left");
            }
            if (pressedAt < 0f) wasRunning = running;     // as it was before the key went down
            if (Dumping && !whole) Dumping = false;
        }
        bool Flying() => Speed() > LeastSpeed && !(FastRead.Bool(fGear, aircraft) && FastRead.Float(fRadarAlt, aircraft, 99f) < 1f);
        float Speed() { var body = GetComponent<Rigidbody>(); return body ? body.velocity.magnitude : 0f; }
        void Begin()
        {
            if (fuelLevel() <= Reserve) { Report("Fuel dump unavailable: " + (Reserve * 100f).ToString("0") + "% fuel or less"); return; }
            Dumping = true; Report("Fuel dump <b>On</b>"); Say(sayOn);
        }
        void End(string message) { if (!Dumping) return; Dumping = false; Report(message ?? "Fuel dump <b>Off</b>"); Say(sayOff); }

        void FixedUpdate()
        {
            if (!usable || !mine || !Dumping || open < SprayAt || !localSim()) return;
            useFuel(FastRead.Float(fCapacity, aircraft) * Time.fixedDeltaTime / FullTankSeconds);
        }

        // ---------------------------------------------------------------- the door, the spray and the fire: the same on every machine
        void Run(bool whole, float dt)
        {
            bool want = Dumping && whole;
            if (!want && open <= 0f && !Burning && roarLevel <= 0f) return;
            open = Mathf.MoveTowards(open, want || Burning ? 1f : 0f, dt / (want || Burning ? DoorOpensIn : DoorSeconds)); Pose(open);
            bool sprays = want && open >= SprayAt; sprayFor = sprays ? sprayFor + dt : 0f; bool burns = sprays && sprayFor >= LightsAfter;
            if (spray && spray.isEmitting != sprays) { if (sprays) spray.Play(false); else spray.Stop(false, ParticleSystemStopBehavior.StopEmitting); }
            float thrust = 0f; foreach (var n in nozzles) if (n) thrust += FastRead.Float(fThrust, n);
            share = Mathf.MoveTowards(share, Mathf.Clamp01(thrust / Mathf.Max(1f, fullThrust)), dt * 1.2f);
            if (burns != Burning) { Fire(burns, false); if (burns && whole) { Sounds(); if (bang) bang.PlayOneShot(lightUp, 1f); } }
            Size(share); Sound(whole, dt);
        }
        /// <summary>The door and its jack at 0 (shut) to 1 (open).</summary>
        public void Pose(float at)
        {
            if (!door) return;
            float s = at * at * (3f - 2f * at); door.localRotation = doorRest * Quaternion.AngleAxis(-doorOpen * s, Vector3.right);
            if (!jackBody || !jackRod) return;
            var hold = door.TransformPoint(holdOnDoor); var turn = Quaternion.FromToRotation(jackWay, jackBody.parent.InverseTransformVector(hold - jackBody.position).normalized);
            jackBody.localRotation = turn * bodyRest; jackRod.position = hold; jackRod.rotation = jackBody.parent.rotation * turn * rodRest;
        }
        /// <summary>The fire's size at a share of full thrust.</summary>
        public void Size(float thrust)
        {
            float k = FireSize * Mathf.Lerp(LeastSize, 1f, thrust); if (fire) fire.localScale = new Vector3(k, k, k);
            if (glow && glow.enabled) glow.intensity = glowIntensity * k * (1f + .25f * (Mathf.PerlinNoise(Time.time * 11f, .3f) * 2f - 1f));
        }
        void Fire(bool on, bool force)
        {
            if (!force && Burning == on) return;
            Burning = on;
            foreach (var f in flames) if (f) { if (on) f.Play(false); else f.Stop(false, ParticleSystemStopBehavior.StopEmitting); }
            if (glow) glow.enabled = on;
            if (!force) Heat(on);
        }
        readonly List<(object of, FieldInfo f, float was)> heatWas = new List<(object, FieldInfo, float)>();
        void Heat(bool on)
        {
            foreach (var h in heatWas) h.f.SetValue(h.of, h.was);
            heatWas.Clear(); if (!on) return;
            void Put(object o, FieldInfo f, float v) { heatWas.Add((o, f, FastRead.Float(f, o))); f.SetValue(o, v); }
            foreach (var n in nozzles)
            {
                if (!n) continue;
                Put(n, fIrMin, DumpHeat); Put(n, fIrMax, DumpHeat);
                if (fBurners.GetValue(n) is Array burners) foreach (var b in burners) if (b != null) Put(b, fBurnerHeat, 0f);
            }
        }
        void OnDisable() { if (Burning) Fire(false, false); Dumping = false; if (roar) roar.Stop(); }

        // ---------------------------------------------------------------- sound: the reheat's own roar, deeper, and the whoomp of the fuel catching fire
        void Sounds()
        {
            if (soundTried) return;
            soundTried = true; var at = fire ? fire : transform;
            roar = A55BCompat.RoarCopy(aircraft, at, "A55B fuel dump roar"); if (!roar) return;
            roar.loop = true; roar.pitch = RoarPitch; roar.volume = 0f; roar.dopplerLevel = 0f;
            bang = A55BCompat.RoarCopy(aircraft, at, "A55B fuel dump light-up"); if (bang) { bang.clip = null; bang.loop = false; bang.pitch = 1f; bang.volume = 1f; bang.dopplerLevel = 0f; }
        }
        void Sound(bool whole, float dt)
        {
            roarLevel = Mathf.MoveTowards(roarLevel, Burning && whole ? 1f : 0f, dt / (Burning ? .5f : .35f));
            if (!roar) return;
            bool on = roarLevel > 0f; if (roar.isPlaying != on) { if (on) roar.Play(); else roar.Stop(); }
            if (!on) return;
            bool inside = mine && A55BView.CockpitView(aircraft); roar.volume = RoarVolume * roarLevel * Mathf.Lerp(.6f, 1f, share) * (inside ? .8f : 1f); roar.pitch = RoarPitch * Mathf.Lerp(.94f, 1.05f, share);
            Muffle(roar, inside); Muffle(bang, inside);
        }
        static void Muffle(AudioSource s, bool inside)
        {
            if (!s) return;
            if (!s.TryGetComponent<AudioLowPassFilter>(out var wall)) { if (!inside) return; wall = s.gameObject.AddComponent<AudioLowPassFilter>(); wall.cutoffFrequency = MuffledAbove; }
            if (wall.enabled != inside) wall.enabled = inside;
        }

        // ---------------------------------------------------------------- the pilot's own messages, where the game puts its own
        void Report(string text)
        {
            try
            {
                var asm = aircraft.GetType().Assembly; var type = asm.GetType("AircraftActionsReport", false);
                if (A55BCompat.Single(type) is UnityEngine.Object o && o) type.GetMethod("ReportText", Any, null, new[] { typeof(string), typeof(float) }, null)?.Invoke(o, new object[] { text, 4f });
            }
            catch (Exception) { }
        }
        void Say(AudioClip clip)
        {
            if (!Voice || !clip) return;
            try { var m = aircraft.GetType().Assembly.GetType("SoundManager", false)?.GetMethod("PlayInterfaceOneShot", Static | BindingFlags.Instance, null, new[] { typeof(AudioClip) }, null); if (m != null && m.IsStatic) m.Invoke(null, new object[] { clip }); }
            catch (Exception) { }
        }
    }
}

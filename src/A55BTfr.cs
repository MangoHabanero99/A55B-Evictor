// A-55B terrain following (pilot, 2026-12-21: "design a TFR (Terrain Following Radar) feature ... it should allow autohover over
// ground like the real life interdictors used. The user should be able to toggle it on and off ... should be on the HUD display if
// its on or off"; then "no voice for turning TFR on and off. Let's implement it with harmony").
//
// Holding Flight Assist switches it. In 0.35 that hold calls ControlsFilter.ToggleAutoHover, which returns at once on an aircraft
// without auto hover (ours); the key is read here the way the game reads it, so nothing of the game's is changed for it.
// While on, it flies pitch only and holds the set clearance over the ground ahead; roll, yaw and throttle stay the pilot's.
// The game's order each physics step (0.35 IL): PilotPlayerState writes the stick into ControlInputs, Aircraft.FilterInputs calls
// ControlsFilter.Filter (auto hover, aim assist, FlyByWire.Filter), the surfaces move. The pitch command goes in at the start of
// Filter (A55BControlsFilter), so the fly-by-wire's G and angle-of-attack limits still hold.
// Stick pitch overrides it at once, and it takes over again when the stick is centred; it also waits past SteepBank.
// It switches itself off with the gear down, and fails (HUD, three beeps) when too slow, when the radar is lost or the
// fly-by-wire is off. The control law is A55BTfrLaw, the scan's numbers A55BTfrScan (both flown offline by tfr-sim).
// Added by A55BScreens at the local pilot's cockpit setup, so no other aircraft has one.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BTfr : MonoBehaviour
    {
        public static float ClearanceMetres = 25f;          // 25, 50 or 75: the plugin's setting (A55BPlugin)
        public enum Show { None, Off, On, Standby, FlyUp, Fail }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float EngageSpeed = 110f, LeastSpeed = 95f;   // m/s
        const float EngageHeight = 1500f;                   // m over the ground
        const float StickTaken = .1f, StickReleased = .35f; // the stick's pitch share that overrides; s centred before it resumes
        const float SteepBank = .42f;                       // cosine of the bank (65 deg) past which it waits
        const float FailShown = 6f;                         // s the HUD shows FAIL

        internal static A55BTfr Active;                     // the one switched on; read by the patch
        internal object Filter => core?.Filter;

        Component aircraft; bool bound, usable, on; float failUntil = -1f, stickAt = -99f; bool standby;
        A55BTfrCore core; FieldInfo fDisabled, fEjected; Component cockpitPart;     // core: the scan and the flying, shared with the AI's (A55BAiLow)
        FieldInfo fPlayer, fPressDelay, fControlsOn; object player; Func<string, float, bool> held;

        /// <summary>What the HUD shows.</summary>
        public Show State => !usable ? Show.None : Time.time < failUntil ? Show.Fail : !on ? Show.Off : standby ? Show.Standby : core.FlyUp ? Show.FlyUp : Show.On;

        void Awake()
        {
            try { Bind(); }
            catch (Exception e) { usable = false; Debug.LogWarning("A-55B TFR: not available: " + e.Message); }
        }

        void Bind()
        {
            if (bound) return;
            bound = true;
            aircraft = GetComponent("Aircraft"); if (!aircraft) throw new Exception("no aircraft");
            var t = aircraft.GetType(); var asm = t.Assembly;
#if A55B_RELEASE
            A55BOwnFilter.Put(aircraft);
#endif
            core = new A55BTfrCore(aircraft); fDisabled = A55BTfrCore.Need(t, "disabled"); fEjected = A55BTfrCore.Need(t, "ejected");
            cockpitPart = A55BTfrCore.Need(t, "cockpit").GetValue(aircraft) as Component;
            var gm = asm.GetType("GameManager", true);
            fPlayer = gm.GetField("playerInput", Static) ?? throw new Exception("GameManager.playerInput not found");
            fControlsOn = gm.GetField("flightControlsEnabled", Static);
            fPressDelay = asm.GetType("PlayerSettings", true).GetField("pressDelay", Static) ?? throw new Exception("PlayerSettings.pressDelay not found");
            usable = true;
        }

        // ---------------------------------------------------------------- the switch
        void Update()
        {
            if (!usable || !aircraft) return;
            if (FastRead.Bool(fDisabled, aircraft) || Detached()) { SwitchOff(null); usable = false; return; }
            if (on && core.GearDown) { SwitchOff("TFR <b>Disabled</b>: gear down"); Say(1); }
            SayStandby();
            var p = FastRead.Object(fPlayer, null);
            if (p == null) return;
            if (!ReferenceEquals(p, player))
            {
                player = p; held = null;
                var m = p.GetType().GetMethod("GetButtonTimedPressDown", new[] { typeof(string), typeof(float) });
                if (m == null) { usable = false; Debug.LogWarning("A-55B TFR: not available: the game's key reading was not found"); return; }
                held = (Func<string, float, bool>)Delegate.CreateDelegate(typeof(Func<string, float, bool>), p, m);
            }
            if (held == null || !FastRead.Bool(fControlsOn, null, true)) return;
            if (held("Flight Assist", FastRead.Float(fPressDelay, null, .3f))) Toggle();
        }
        bool Detached() => cockpitPart && A55BCompat.PartDetached(cockpitPart);

        void Toggle()
        {
            if (on) { SwitchOff("TFR <b>Disabled</b>"); Say(1); return; }
            var body = GetComponent<Rigidbody>(); float speed = body ? body.velocity.magnitude : 0f;
            string no = core.GearDown ? "gear down" : !core.RadarWorks() ? "radar failed" : !core.FlyByWireOn() ? "fly-by-wire off"
                      : speed < EngageSpeed ? "too slow" : core.RadarAltitude > EngageHeight ? "too high" : null;
            if (no != null) { Report("TFR unavailable: " + no); return; }
            on = true; Active = this; failUntil = -1f; standby = false; stickAt = -99f; core.Reset();
            Report("TFR <b>Enabled</b> " + ClearanceMetres.ToString("0") + " m"); Say(0); saidStandby = false; changedAt = Time.time;
        }
        void SwitchOff(string message)
        {
            if (Active == this) Active = null;
            if (!on) return;
            on = false; standby = false; core.Reset();
            if (message != null) Report(message);
        }
        void Fail(string why) { SwitchOff("TFR <b>Failed</b>: " + why); failUntil = Time.time + FailShown; Beeps(); }
        void OnDestroy() { if (Active == this) Active = null; if (beeps) Destroy(beeps); }

        // ---------------------------------------------------------------- the pitch command, before the fly-by-wire (A55BControlsFilter)
        internal void Steer(object inputs, Rigidbody body)
        {
            if (!on || inputs == null || !body || !aircraft) return;
            if (FastRead.Bool(fEjected, aircraft)) { SwitchOff(null); return; }     // the crew has left (A55BCrewless switches the fly-by-wire off): not a failure
            try { Fly(inputs, body); }
            catch (Exception e) { usable = false; SwitchOff("TFR <b>Failed</b>"); Debug.LogWarning("A-55B TFR: stopped: " + e.Message); }
        }

        void Fly(object inputs, Rigidbody body)
        {
            if (body.velocity.magnitude < LeastSpeed) { Fail("too slow"); return; }
            if (!core.RadarWorks()) { Fail("radar lost"); return; }
            if (!core.FlyByWireOn()) { Fail("fly-by-wire off"); return; }
            core.Look(body, ClearanceMetres);
            // the stick has it, or the bank is too steep: the pilot's own pitch stands
            if (Mathf.Abs(FastRead.Float(core.Pitch, inputs)) > StickTaken) stickAt = Time.fixedTime;
            standby = Time.fixedTime - stickAt < StickReleased || transform.up.y < SteepBank;
            if (!standby) core.WritePitch(inputs);
        }

        // ---------------------------------------------------------------- for the terrain radar page (A55BTfrPage.cs)
        internal float RadarAltitude => core == null ? 0f : core.RadarAltitude;
        internal bool Slice(float bearing, float[] heights, out float own)
        {
            own = 0f; if (!usable || !aircraft) return false;
            core.Slice(bearing, heights, out own); return true;
        }
        internal void DrawProfile(A55BTfrPicture picture) { if (core != null) core.DrawProfile(picture, ClearanceMetres); }

        // ---------------------------------------------------------------- messages: the game's own action text, and three beeps on a failure
        void Report(string text)
        {
            try
            {
                var asm = aircraft.GetType().Assembly; var type = asm.GetType("AircraftActionsReport", false);
                var at = type == null ? null : asm.GetType("SceneSingleton`1", false)?.MakeGenericType(type).GetField("i", Static)?.GetValue(null);
                if (at is UnityEngine.Object o && o) type.GetMethod("ReportText", Any, null, new[] { typeof(string), typeof(float) }, null)?.Invoke(at, new object[] { text, 5f });
            }
            catch (Exception) { }   // the HUD label still shows the state
        }
        // pilot, 2026-12-30: "use a voice that sounds like [the stock engine fire] to say TFR on, TFR [off], TFR standby" (before: "no voice"), "add option config to turn off TFR voice". Standby only once it has lasted, so a touch of the stick
        // says nothing; then "TFR on" when it flies again. A failure keeps its beeps
        const float StandbyLasts = 1f; float changedAt; bool wasStandby, saidStandby;
        void SayStandby()
        {
            if (!on) { wasStandby = false; return; }
            if (standby != wasStandby) { wasStandby = standby; changedAt = Time.time; }
            if (standby == saidStandby || Time.time - changedAt < StandbyLasts) return;
            saidStandby = standby; Say(standby ? 2 : 0);
        }
        public static bool Voice = true;      // the plugin's setting
        void Say(int which)
        {
            if (!Voice) return;
            var voice = TryGetComponent<A55BScreens>(out var screens) ? screens.tfrVoice : null;
            if (voice != null && which < voice.Length && voice[which]) Play(voice[which]);
        }
        void Play(AudioClip clip)      // where the game plays its own warnings
        {
            try
            {
                var m = aircraft.GetType().Assembly.GetType("SoundManager", false)?.GetMethod("PlayInterfaceOneShot", Static | BindingFlags.Instance, null, new[] { typeof(AudioClip) }, null);
                if (m != null && m.IsStatic) m.Invoke(null, new object[] { clip });
            }
            catch (Exception) { }
        }
        AudioClip beeps;
        void Beeps()
        {
            try
            {
                if (!beeps)
                {
                    const int rate = 44100; int beep = (int)(rate * .11f), gap = (int)(rate * .07f); var data = new float[(beep + gap) * 3];
                    for (int b = 0; b < 3; b++) for (int i = 0; i < beep; i++)
                        data[b * (beep + gap) + i] = .45f * Mathf.Min(1f, Mathf.Min(i, beep - 1 - i) / (rate * .004f)) * Mathf.Sin(2f * Mathf.PI * 1100f * i / rate);
                    beeps = AudioClip.Create("A55B TFR fail", data.Length, 1, rate, false); beeps.SetData(data, 0);
                }
                Play(beeps);
            }
            catch (Exception) { }
        }
    }
}

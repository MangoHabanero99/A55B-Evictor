// The AI flies the A-55B fast and low (pilot, 2026-12-21). The game's own AI still chooses targets, weapons, evasion and the way there;
// while it is under way, pitch and roll come from the terrain following instead of its autopilot. The 0.35 autopilot cannot hold a low
// height: AutopilotPlane.AutoAim looks ahead with Autopilot.TerrainWaypoint, which lifts its aim point by 30 m x 1, 4, 9 ... until the
// straight line to it is clear. (The SB-3's attempts steered through that autopilot's height and did not hold it: WIP SB-3 AI.md.)
// Heights and exceptions are A55BAiLowLaw's. The throttle is the game's, less the reheat once it is fast
// (A55BAiLowLaw.Throttle). Taxi, takeoff and landing are the game's own, and so is everything with the gear down, slow, with the radar or the
// fly-by-wire lost, or at a player's hand. Runs only where the aircraft is simulated (the host), from A55BControlsFilter.
// Added to every A-55B by A55BAirframe.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BAiLow : MonoBehaviour
    {
        const float LeastSpeed = 130f;      // m/s; under this the game flies it
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static readonly Dictionary<object, A55BAiLow> ByFilter = new Dictionary<object, A55BAiLow>(new Same());     // read by A55BControlsFilter
        sealed class Same : IEqualityComparer<object>      // the object itself, without Unity's own comparison
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
        static bool broken;

        // the game's members, looked up once
        static bool bound; static Type combat;
        static FieldInfo fPilots, fState, fAutopilot, fDisabled, fRadarAlt, fAttack, fEvade, fFollow, fTarget, fObscured, fDistance, fWeapon, fRoll, fYaw,
                         fMissile, fBomb, fGlide, fLaser, fHorizon, fRollRate, fRollSpeed, fThrottle;
        static Func<object, Vector3> destination; static Func<object, float> maxRange, alignment;

        Component aircraft; A55BTfrCore core; object pilot, autopilot; float low, height; bool flying, extending, dash = true; Vector3 wayWas;

        internal static void Bind(Assembly asm)
        {
            if (bound) return;
            FieldInfo Need(Type o, string n) => A55BTfrCore.Need(o, n);
            var t = asm.GetType("Aircraft", true); var weapon = asm.GetType("WeaponInfo", true); combat = asm.GetType("AIPilotCombatModes", true);
            fPilots = Need(t, "pilots"); fState = Need(asm.GetType("Pilot", true), "currentState"); fAutopilot = Need(t, "autopilot"); fDisabled = Need(t, "disabled"); fRadarAlt = Need(t, "radarAlt");
            fAttack = Need(combat, "attackMode"); fEvade = Need(combat, "evadeMode"); fFollow = Need(combat, "followTerrain"); fTarget = Need(combat, "currentTarget");
            fObscured = Need(combat, "targetObscured"); fDistance = Need(combat, "targetDist"); fWeapon = Need(combat, "currentWeaponInfo");
            // the numbers A55BAiLowLaw works with
            string modes = string.Join(" ", Enum.GetNames(fAttack.FieldType)) + " / " + string.Join(" ", Enum.GetNames(fEvade.FieldType));
            if (modes != Modes) throw new Exception("the AI's modes have changed: " + modes);
            var inputs = Need(t, "controlInputs").FieldType; fRoll = Need(inputs, "roll"); fYaw = Need(inputs, "yaw"); fThrottle = Need(inputs, "throttle");
            fMissile = Need(weapon, "missile"); fBomb = Need(weapon, "bomb"); fGlide = Need(weapon, "glideBomb"); fLaser = Need(weapon, "laserGuided"); fHorizon = Need(weapon, "overHorizon");
            var fbw = Need(asm.GetType("ControlsFilter", true), "flyByWire").FieldType; fRollRate = Need(fbw, "maxRollAngularVel"); fRollSpeed = Need(fbw, "maxRollSpeed");
            var o = Expression.Parameter(typeof(object)); var need = Need(weapon, "targetRequirements");
            Func<object, float> Number(string n) => Expression.Lambda<Func<object, float>>(Expression.Field(Expression.Field(Expression.Convert(o, weapon), need), Need(need.FieldType, n)), o).Compile();
            maxRange = Number("maxRange"); alignment = Number("minAlignment");
            var pilotType = asm.GetType("Autopilot", true); var to = Need(pilotType, "destination");
            var local = asm.GetType("GlobalPositionExtensions", true).GetMethod("ToLocalPosition", Any, null, new[] { to.FieldType }, null) ?? throw new Exception("GlobalPositionExtensions.ToLocalPosition not found");
            destination = Expression.Lambda<Func<object, Vector3>>(Expression.Call(local, Expression.Field(Expression.Convert(o, pilotType), to)), o).Compile();
            bound = true;
        }
        const string Modes = "FlyingToTarget BreakOffAttack RetreatStandoff NoTarget Bombing GlideBombing Jammer EnergyWeapon LongRangeLaser UsingMissiles UsingLaserGuided UsingFixedGuns / None IR Radar";

        void Start()
        {
            if (broken) { enabled = false; return; }
            try
            {
                aircraft = GetComponent("Aircraft"); if (!aircraft) { enabled = false; return; }
                try
                {
                    Bind(aircraft.GetType().Assembly);
#if A55B_RELEASE
                    A55BOwnFilter.Put(aircraft);
#endif
                }
                catch (Exception e) { Stop(e); return; }        // the game has changed: none of them can
                core = new A55BTfrCore(aircraft); autopilot = fAutopilot.GetValue(aircraft);
                pilot = fPilots.GetValue(aircraft) is Array p && p.Length > 0 ? p.GetValue(0) : null;
                if (autopilot == null || pilot == null) { enabled = false; return; }
                low = A55BAiLowLaw.Low + A55BAiLowLaw.Slot * (made++ % A55BAiLowLaw.Slots);     // in turn: a formation spreads over all of them
                ByFilter[core.Filter] = this;
            }
            catch (Exception e)                                 // this one only (until the bug check of 2026-12-21, one switched off all)
            {
                enabled = false; if (!warned) { warned = true; Debug.LogWarning("A-55B AI: one aircraft flies as the game's own: " + e.Message); }
            }
        }
        static bool warned; static int made; int errors;
        void Stop(Exception e) { broken = true; enabled = false; ByFilter.Clear(); Debug.LogWarning("A-55B AI: flies as the game's own from here: " + e.Message); }
        void OnDestroy() { if (core != null && ByFilter.TryGetValue(core.Filter, out var me) && ReferenceEquals(me, this)) ByFilter.Remove(core.Filter); }

        // before the fly-by-wire, after the game's autopilot has written its stick (A55BControlsFilter)
        internal void Steer(object inputs, Rigidbody body)
        {
            if (!aircraft || inputs == null || !body) return;
            try { if (!Fly(inputs, body)) flying = false; }
            catch (Exception e)
            {
                flying = false; if (++errors >= 5 && core != null) ByFilter.Remove(core.Filter);      // the game's autopilot flies this step; for good after five errors
                if (!warned) { warned = true; Debug.LogWarning("A-55B AI: one aircraft flies as the game's own from here: " + e.Message); }
            }
        }

        bool Fly(object inputs, Rigidbody body)
        {
            var state = FastRead.Object(fState, pilot);
            if (state == null || !combat.IsInstanceOfType(state)) return false;     // a player, or taxi, takeoff, landing
            if (body.velocity.sqrMagnitude < LeastSpeed * LeastSpeed || core.GearDown || FastRead.Bool(fDisabled, aircraft) || !core.FlyByWireOn() || !core.RadarWorks()) return false;
            var task = Task(state); float wanted = A55BAiLowLaw.Height(task, low), asked = FastRead.Float(fThrottle, inputs), throttle = A55BAiLowLaw.Throttle(asked, body.velocity.magnitude, task.Evade, ref dash);
            if (throttle != asked) A55BFast.WriteFloat(fThrottle, inputs, throttle);
            if (wanted <= 0f) return false;
            if (!flying) { flying = true; extending = false; core.Reset(); height = Mathf.Clamp(core.RadarAltitude, low, Mathf.Max(low, wanted)); }
            height = Mathf.MoveTowards(height, wanted, A55BAiLowLaw.HeightRate * Time.fixedDeltaTime);

            var right = transform.right; float bank = Mathf.Atan2(-right.y, transform.up.y);
            core.Look(body, height + A55BAiLowLaw.WingRoom(bank));

            var way = destination(autopilot) - transform.position; way.y = 0f;
            float off = Mathf.DeltaAngle(core.Heading * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            // a destination that keeps its distance as we fly rides along with us (also an exclusion zone's way out, 10 km ahead every step)
            bool rides = A55BAiLowLaw.Rides(task.Attack) || (way - wayWas).sqrMagnitude < .09f * core.Speed * core.Speed * Time.fixedDeltaTime * Time.fixedDeltaTime; wayWas = way;
            off = A55BAiLowLaw.Turn(off, way.magnitude, core.Speed, rides, ref extending);
            float turn = A55BAiLowLaw.RollRate(A55BAiLowLaw.Bank(off, core.Speed, core.Accel, core.AvailableG, core.FlyUp), bank);
            // the roll rate of a full stick in FlyByWire.Filter (0.35 IL); a positive roll input is right wing down
            var fbw = core.Fbw; float full = FastRead.Float(fRollRate, fbw, 7f) * Mathf.Clamp(core.Q / Mathf.Max(.01f, FastRead.Float(fRollSpeed, fbw, 250f)), .5f, 1f);
            A55BFast.WriteFloat(fRoll, inputs, Mathf.Clamp(turn / Mathf.Max(.1f, full), -1f, 1f)); A55BFast.WriteFloat(fYaw, inputs, 0f);
            if (Mathf.Abs(bank) < 1.75f) core.WritePitch(inputs);
            else A55BFast.WriteFloat(core.Pitch, inputs, 0f);       // taken over upside down: roll upright first
            return true;
        }

        static AiTask Task(object state)
        {
            var t = new AiTask { Attack = FastRead.Int(fAttack, state), Evade = FastRead.Int(fEvade, state), FollowTerrain = FastRead.Bool(fFollow, state), Obscured = FastRead.Bool(fObscured, state), TargetDistance = FastRead.Float(fDistance, state) };
            if (FastRead.Object(fTarget, state) is Component target && target) { t.HasTarget = true; t.TargetHeight = FastRead.Float(fRadarAlt, target); }
            var w = FastRead.Object(fWeapon, state);
            if (w is UnityEngine.Object o && o)
            {
                t.Missile = FastRead.Bool(fMissile, w); t.Bomb = FastRead.Bool(fBomb, w); t.GlideBomb = FastRead.Bool(fGlide, w); t.LaserGuided = FastRead.Bool(fLaser, w);
                t.OverHorizon = FastRead.Bool(fHorizon, w); t.MaxRange = maxRange(w); t.Alignment = alignment(w);
            }
            return t;
        }
    }
}

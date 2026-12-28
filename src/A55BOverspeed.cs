// A-55B overspeed (pilot, 2026-12-21: "anything above mach 1.5 at sea level should also give overspeed warning and start shaking the
// plane a bit"). The limit is an air pressure: Mach 1.5 at sea level (510 m/s, the game's speed of sound there is 340), and higher up
// the speed that presses as hard, 510 / sqrt(density over sea level density). The warning is the game's own: its speed gauges flash
// OVERSPEED, turn red and speak while Unit.speed is over their overspeedThreshold. Ours come with the AB-4's HUD extras (580 m/s on
// the physical HUD, 2500, so never, on the legacy one); ours is written over it (pilot, 2026-12-27: "the overspeed warning is just always
// on when ur flying high": the fixed 580 m/s is under Mach 2 at 9 km, where our limit is about 830).
// The shake is the game's too (Aircraft.ShakeAircraft, as at the sound barrier): the cockpit view only, nothing pushes the aircraft.
// Added by A55BScreens on the local pilot's aircraft. Nothing is searched for below WatchShare of the sea level limit (408 m/s, before 580).
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BOverspeed : MonoBehaviour
    {
        const float LimitMach = 1.5f, WatchShare = .8f, LookEvery = 1f;
        const float FullOver = .1f;                                     // over the limit by this share: full shake
        const float LowStart = .06f, LowFull = .35f, HighStart = .3f, HighFull = .9f;   // the shake kept up, of the game's 0..1
        const float LowFade = 5f, HighFade = 4f;                        // how fast the game lets it fade, 1/s (CameraCockpitState.FixedUpdateState)
        static readonly string[] GaugeTypes = { "SpeedGauge", "NuclearOption.PhysicalHUD.PhysicalSpeedGauge" };

        sealed class Gauge { public Component gauge; public FieldInfo limit; public float stock; }
        readonly List<Gauge> gauges = new List<Gauge>();
        Component aircraft; FieldInfo fSpeed, fDensity; Action<float, float> shake; Type[] types; float limitSea, densitySea, nextLook;

        /// <summary>The limit at an air density (m/s).</summary>
        public static float Limit(float seaLimit, float seaDensity, float density) => seaLimit * Mathf.Sqrt(seaDensity / Mathf.Clamp(density, .01f, seaDensity));

        void Start()
        {
            try
            {
                aircraft = GetComponent("Aircraft"); var t = aircraft.GetType(); var asm = t.Assembly;
                const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                fSpeed = A55BTfrCore.Need(t, "speed"); fDensity = A55BTfrCore.Need(t, "airDensity");
                shake = (Action<float, float>)Delegate.CreateDelegate(typeof(Action<float, float>), aircraft, t.GetMethod("ShakeAircraft", Any, null, new[] { typeof(float), typeof(float) }, null) ?? throw new Exception("ShakeAircraft not found"));
                var level = asm.GetType("LevelInfo", true); var one = new[] { typeof(float) };
                limitSea = LimitMach * (float)level.GetMethod("GetSpeedOfSound", Static, null, one, null).Invoke(null, new object[] { 0f });
                densitySea = (float)level.GetMethod("GetAirDensity", Static, null, one, null).Invoke(null, new object[] { 0f });
                if (!(limitSea > 0f) || !(densitySea > 0f)) throw new Exception("no sea level air");
                var found = new List<Type>(); foreach (var n in GaugeTypes) if (asm.GetType(n, false) is Type g) found.Add(g); types = found.ToArray();
            }
            catch (Exception e) { enabled = false; Debug.LogWarning("A-55B overspeed: not available: " + e.Message); }
        }

        void FixedUpdate()
        {
            if (!aircraft) return;
            float speed = FastRead.Float(fSpeed, aircraft), limit = Limit(limitSea, densitySea, FastRead.Float(fDensity, aircraft));
            // always, not only near the limit: a gauge would keep the low limit of the height it was last written at (last code check, 2026-12-21)
            for (int i = gauges.Count - 1; i >= 0; i--)
            {
                var g = gauges[i]; if (!g.gauge) { gauges.RemoveAt(i); continue; }
                A55BFast.WriteFloat(g.limit, g.gauge, limit);
            }
            if (speed < limitSea * WatchShare) return;
            if (Time.time >= nextLook) { nextLook = Time.time + LookEvery; Look(); }
            if (speed <= limit) return;
            float over = Mathf.Clamp01((speed / limit - 1f) / FullOver), dt = Time.fixedDeltaTime;
            shake(Mathf.Lerp(LowStart, LowFull, over) * LowFade * dt, Mathf.Lerp(HighStart, HighFull, over) * HighFade * dt);
        }

        // this aircraft's gauges on the HUD in use (the other HUD's are inactive, and are found once the player changes over)
        void Look()
        {
            foreach (var g in gauges) if (g.gauge.gameObject.activeInHierarchy) return;
            foreach (var type in types)
                foreach (var hud in A55BHudExtras.Live) foreach (var c in hud.GetComponentsInChildren(type))
                {
                    if (gauges.Exists(g => g.gauge == c)) continue;
                    if (!(FastRead.Up(type, "aircraft")?.GetValue(c) is Component of) || of != aircraft) continue;
                    var limit = FastRead.Up(type, "overspeedThreshold"); if (limit != null) gauges.Add(new Gauge { gauge = c, limit = limit, stock = FastRead.Float(limit, c) });
                }
        }
        void OnDestroy() { foreach (var g in gauges) if (g.gauge) A55BFast.WriteFloat(g.limit, g.gauge, g.stock); }
    }
}

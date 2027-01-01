// A-55B crewless airframe (pilot, 2026-12-08: "I still have control of the plane when the pilot ejects or cockpit breaks off which
// shoudlnt happen"). A port of the SB-3's Systems.UpdateCrewlessAirframe (1.0.3, 1.2.1).
// The game never expects the cockpit to leave the aircraft: once it is detached it stops reading the stick and throttle but still
// runs the fly-by-wire, and PilotPlayerState.PlayerControls keeps writing throttle and brake every frame; after an ejection the
// controls stay live too. So once the cockpit part is detached (UnitPart.IsDetached(); 0.34.6 detachedFromUnit) or the crew has ejected
// (Aircraft.ejected), the airframe is a wreck nobody flies: the fly-by-wire is switched off and pitch, roll, yaw, throttle and
// brake are held at their values from that moment, written in FixedUpdate and again in LateUpdate (after the game's Update).
// An AI crew is told to eject (server or authority copy only). The aircraft is never disabled here: the game disables it once
// itself (SB-3 1.2.1: a second disable made a second kill report).
// Serialized fields: Unity objects and primitives only. Game types by reflection; per-frame reads through FastRead / A55BFast.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BCrewless : MonoBehaviour
    {
        public Component cockpitPart;   // the UnitPart that carries the crew

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft; FieldInfo fEjected, fInputs, fPitch, fRoll, fYaw, fThrottle, fBrake;
        bool bound, wrecked; float pitch, roll, yaw, throttle, brake;
        public bool Wrecked => wrecked;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        void Bind()
        {
            bound = true;
            aircraft = GetComponent("Aircraft");
            if (!aircraft || !cockpitPart) { Debug.LogError("A-55B crewless airframe: could not bind the aircraft or its cockpit part."); return; }
            fEjected = Up(aircraft.GetType(), "ejected");
            fInputs = Up(aircraft.GetType(), "controlInputs");
            var it = fInputs?.FieldType;
            if (it != null) { fPitch = it.GetField("pitch", Any); fRoll = it.GetField("roll", Any); fYaw = it.GetField("yaw", Any); fThrottle = it.GetField("throttle", Any); fBrake = it.GetField("brake", Any); }
        }

        bool Crewless() =>
            (cockpitPart && A55BCompat.PartDetached(cockpitPart)) || FastRead.Bool(fEjected, aircraft);

        void OnDestroy() { if (Application.isPlaying && aircraft) A55BCameraRescue.AircraftGone(aircraft, cockpitPart); }
        // On a machine that only watches the plane (not its pilot's, not the server) one look a frame is enough until it is a wreck: its inputs come over the network
        bool looked, watching;
        void FixedUpdate() { if (!watching || wrecked) Step(); }
        void LateUpdate() { Step(); if (!looked && A55BView.Remote(aircraft)) { looked = true; watching = aircraft.GetType().GetProperty("IsServer", Any)?.GetValue(aircraft, null) is false; } if (wrecked && !seatsFailed) try { HideStockSeat(); } catch (Exception e) { seatsFailed = true; Debug.LogWarning("A-55B: the stock seat left by the pilot stays in the cockpit: " + e.Message); } }

        // Pilot, 2026-12-23: "why does the stock ejection seat show up after I eject from cockpit on land?" Game 0.35 (IL): landed (below 5 m and 2.5 m/s) the game leaves the
        // escape capsule alone and spawns its one stock pilot, who bails out; so does he once the capsule is down. He is built with a stock ejection seat, which
        // PilotDismounted.Setup leaves behind on the cockpit's body (EjectionSeat.BailOut: SetParent), through our own seat. It is switched off in the frame it
        // arrives. A seat that is fired never hangs there. Looked at only once the crew has left, and searched only when the body's children change.
        FieldInfo fCockpit, fBody; Transform seatOn; int seatChildren; bool seatsFailed;
        void HideStockSeat()
        {
            fCockpit = fCockpit ?? Up(aircraft.GetType(), "cockpit"); var part = FastRead.Object(fCockpit, aircraft) as Component; if (!part) return;
            fBody = fBody ?? Up(part.GetType(), "rb"); var body = FastRead.Object(fBody, part) as Component; if (!body) return;
            var on = body.transform; int n = on.childCount;
            if (on == seatOn && n == seatChildren) return;
            seatOn = on; seatChildren = n;
            for (int i = n - 1; i >= 0; i--) { var c = on.GetChild(i); if (c.gameObject.activeSelf && c.GetComponent("EjectionSeat")) c.gameObject.SetActive(false); }
        }

        // Pilot, 2026-12-11: "plane sometimes shows as 2 deaths on the killscreen". In game 0.34.6 Aircraft.ServerDisableUnit reported
        // the kill on every call, and Pilot.ApplyDamage disabled again, without checking, when pilot 0 died in the escape capsule; so
        // from 2026-12-11 the crew were marked Pilot.ejected once the aircraft was disabled, which made them unhurtable.
        // 2026-12-18 (code review, pilot: ejected and capsule crew stay vulnerable): game 0.35 IL. Unit.ServerDisableUnit sets
        // `disabled` and calls ServerAfterDisableUnit (Aircraft: ReportKilled) only when `disabled` was false, and the other kill
        // reports (UnitPart.TakeDamage, WaterBlock) check it too. The second disable is a no-op in 0.35, so the crew were unsealed.
        // Same day, the pilot in game: "when I eject the pilot pops out of the capsule momentarily". The seal did a second job:
        // Pilot_OnAeroInputsApplied returns at once for an ejected pilot, and otherwise turns the capsule body's velocity change into
        // Pilot.accel every physics step, unfiltered (which throws the pilot's figure about), and above 20 g calls TakeGForceDamage
        // (accel squared): the capsule's own rocket kick hurt or killed its crew. So the crew are sealed again once the aircraft is
        // disabled (the ejection), and stay unhurtable from then on, as before the review.
        // 2026-12-22: only the damage half of that was right. Nothing draws the figure by Pilot.accel (0.35: the G indicators read it); the
        // figure left the capsule because A55BRigidDraw held the shell back (see Launched there). The seal stays for the rocket kick's damage.
        bool crewSealed; FieldInfo fDisabled, fPilots, fPilotEjected;
        void SealCrew()
        {
            fDisabled = fDisabled ?? Up(aircraft.GetType(), "disabled");
            if (!FastRead.Bool(fDisabled, aircraft)) return;
            crewSealed = true;
            fPilots = fPilots ?? Up(aircraft.GetType(), "pilots");
            if (!(fPilots?.GetValue(aircraft) is System.Collections.IEnumerable list)) return;
            foreach (var p in list)
            {
                if (p == null) continue;
                fPilotEjected = fPilotEjected ?? Up(p.GetType(), "ejected");
                fPilotEjected?.SetValue(p, true);
            }
        }

        public void Step()
        {
            if (!Application.isPlaying) return;
            if (!bound) Bind();
            if (aircraft && !crewSealed) SealCrew();
            if (!aircraft || fInputs == null) return;
            if (!wrecked)
            {
                if (!Crewless()) return;
                wrecked = true; if (TryGetComponent<A55BEjectHandle>(out var handle)) handle.Wake(); A55BCameraRescue.Watch(cockpitPart); Wreck();
            }
            Hold();
        }

        static float F(FieldInfo f, object o) => f != null && o != null && f.GetValue(o) is float v ? v : 0f;

        void Wreck()
        {
            var t = aircraft.GetType();
            var filter = Up(t, "controlsFilter")?.GetValue(aircraft);
            var fbw = filter != null ? Up(filter.GetType(), "flyByWire")?.GetValue(filter) : null;
            if (fbw != null) Up(fbw.GetType(), "Enabled")?.SetValue(fbw, false);
            var inputs = fInputs.GetValue(aircraft);
            pitch = F(fPitch, inputs); roll = F(fRoll, inputs); yaw = F(fYaw, inputs); throttle = F(fThrottle, inputs); brake = F(fBrake, inputs);
            bool server = t.GetProperty("IsServer", Any)?.GetValue(aircraft, null) is bool s && s;
            bool authority = t.GetProperty("HasAuthority", Any)?.GetValue(aircraft, null) is bool a && a;
            if (!server && !authority) return;
            if (Up(t, "disabled")?.GetValue(aircraft) is bool already && already) return;
            object player = null;
            try { player = t.GetProperty("Player", Any)?.GetValue(aircraft, null); } catch { }
            bool hasPlayer = player is UnityEngine.Object up ? (bool)up : player != null;
            if (!hasPlayer && !FastRead.Bool(fEjected, aircraft)) t.GetMethod("StartEjectionSequence", Any)?.Invoke(aircraft, null);
        }

        void Hold()
        {
            var inputs = FastRead.Object(fInputs, aircraft);
            if (inputs == null) return;
            A55BFast.WriteFloat(fPitch, inputs, pitch); A55BFast.WriteFloat(fRoll, inputs, roll); A55BFast.WriteFloat(fYaw, inputs, yaw);
            A55BFast.WriteFloat(fThrottle, inputs, throttle); A55BFast.WriteFloat(fBrake, inputs, brake);
        }
    }
}

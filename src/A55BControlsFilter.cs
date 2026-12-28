// The A-55B's own controls filter (2026-12-24, stock setup audit): the terrain following and the AI's low flight steer here.
// The game's way, as its helicopters' HeloControlsFilter: Aircraft.FilterInputs calls the filter the aircraft names, once each physics
// step between reading the stick and the fly-by-wire. Only our aircraft have it, no game method is patched. It took the place of the
// Harmony patch of 2026-12-21.
// A55BOwnFilter.Put gives it to one aircraft at its spawn, with the values of the game's own filter, which stays where it is, unused. The type is
// asked for by name: if a game update changes the method, only this fails and the aircraft flies as the game's own.
// 2026-12-28: with flight assist on, some roll comes off at high speed (A55BRollEase).
// Game copy only (A55B_RELEASE): it is compiled against the game's Assembly-CSharp.
#if A55B_RELEASE
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BControlsFilter : ControlsFilter
    {
        internal Component plane; static FieldInfo density;
        public override void Filter(ControlInputs inputs, Vector3 rawInputs, Rigidbody rb, float gForce, bool flightAssist)
        {
            var tfr = A55BTfr.Active;
            if ((object)tfr != null && ReferenceEquals(tfr.Filter, this)) tfr.Steer(inputs, rb);
            else if (A55BAiLow.ByFilter.TryGetValue(this, out var ai)) ai.Steer(inputs, rb);
            base.Filter(inputs, rawInputs, rb, gForce, flightAssist);
            if (flightAssist && plane && rb) inputs.roll *= A55BRollEase.Share(rb.linearVelocity.magnitude, FastRead.Float(density ??= A55BTfrCore.Need(plane.GetType(), "airDensity"), plane));
        }
    }

    internal static class A55BOwnFilter
    {
        internal static void Put(Component aircraft)
        {
            var ours = typeof(A55BOwnFilter).Assembly.GetType("A55BEvictor.A55BControlsFilter", true); var at = A55BTfrCore.Need(aircraft.GetType(), "controlsFilter");
            if (!(at.GetValue(aircraft) is Component stock) || !stock) throw new Exception("no controls filter");
            if (stock.GetType() == ours) return;
            if (stock.GetType() != ours.BaseType) throw new Exception("another mod's controls filter: " + stock.GetType());
            var mine = stock.gameObject.AddComponent(ours); Copy(stock, mine); ((A55BControlsFilter)mine).plane = aircraft; at.SetValue(aircraft, mine);
        }
        internal static void Copy(object from, object to)
        {
            foreach (var f in from.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) f.SetValue(to, f.GetValue(from));
        }
    }
}
#endif

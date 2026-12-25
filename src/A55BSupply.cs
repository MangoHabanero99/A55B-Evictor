// The A-55B shares the SFB-81's stock (pilot, 2026-12-21: "ADD ability for A-55B to get stockpile by SFB-81 factories; they should
// "share" the pool of aircraft available"). In 0.35 a faction's stock is FactionHQ.AircraftSupply, a count for each type, which the
// server changes and every player's game receives: a factory adds one of its type (Factory.Produce), and a player's reserve, an AI
// launch or a landing takes or returns one of the type flown. So on the server the two counts are kept equal (A55BSharedPool): an
// SFB-81 built is one more of either, an aircraft taken is one fewer of both. A mission's own starting stock of either type goes into
// the pool. The AI can launch A-55Bs from it, as it can SFB-81s. No game method is patched. Called every frame by the plugin; it does
// nothing on a client.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BSupply
    {
        const string Ours = "A55BEvictor_Local", Theirs = "Darkreach";      // jsonKeys; the SFB-81's is Darkreach
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        // an error while a mission loads or ends must not part the stocks for good (2026-12-21: the SB-3 lost its pool with the A-19 that way): it
        // is tried again after RetrySeconds, and given up only after MostFailures in a row
        const int MostFailures = 20; const float RetrySeconds = 1f, Every = .1f; static int failures;
        // the player's setting (evictor.a55b.cfg; pilot, 2026-12-21: "add config option for sharing aircraft pool with SFB-81"). Taken when a
        // mission begins: changed under way, both types would keep the whole pool, or have it added up twice. The host's setting counts
        internal static bool Share = true; static bool sharing;
        static float nextLook, nextTry;
        static readonly UnityEngine.Object[] types = new UnityEngine.Object[2];
        static readonly Dictionary<object, A55BSharedPool> pools = new Dictionary<object, A55BSharedPool>();
        static readonly List<object> gone = new List<object>(); static readonly Stock stock = new Stock();

        // the game's members, compiled once
        internal static Func<IEnumerable> factions; internal static Func<object, bool> isServer; internal static Func<object, object, int> count;
        internal static Func<object, object, bool> has; internal static Action<object, object, int> modify, add; internal static FieldInfo requests; static FieldInfo wanted; static Func<object> mission; static object missionWas;

        sealed class Stock : IStock
        {
            internal object hq;
            public bool Has(int t) => has(hq, types[t]);
            public int Count(int t) => count(hq, types[t]);
            public void Modify(int t, int change) => modify(hq, types[t], change);
            public void Deliver(int t) => add(hq, types[t], 1);
            public bool Wanted(int t)
            {
                if (!(requests.GetValue(hq) is IDictionary line) || line.Count == 0) return false;
                foreach (var r in line.Values)
                {
                    wanted ??= r.GetType().GetField("aircraftDefinition", Any) ?? throw new Exception("ReserveRequest.aircraftDefinition not found");
                    if (wanted.GetValue(r) is UnityEngine.Object o && o == types[t]) return true;
                }
                return false;
            }
        }

        internal static void Bind()
        {
            var asm = Type.GetType("FactionHQ, Assembly-CSharp", true).Assembly; var hq = asm.GetType("FactionHQ", true);
            var unit = asm.GetType("UnitDefinition", true); var aircraft = asm.GetType("AircraftDefinition", true);
            MethodInfo Need(Type t, string n, params Type[] p) => t.GetMethod(n, Any, null, p, null) ?? throw new Exception(t.Name + "." + n + " not found");
            var h = Expression.Parameter(typeof(object)); var d = Expression.Parameter(typeof(object)); var n = Expression.Parameter(typeof(int));
            var H = Expression.Convert(h, hq); var U = Expression.Convert(d, unit);
            count = Expression.Lambda<Func<object, object, int>>(Expression.Call(H, Need(hq, "GetUnitSupply", unit), U), h, d).Compile();
            modify = Expression.Lambda<Action<object, object, int>>(Expression.Call(H, Need(hq, "ModifyUnitSupply", unit, typeof(int)), U, n), h, d, n).Compile();
            add = Expression.Lambda<Action<object, object, int>>(Expression.Call(H, Need(hq, "AddSupplyUnit", unit, typeof(int)), U, n), h, d, n).Compile();
            var supply = FastRead.Up(hq, "AircraftSupply") ?? throw new Exception("FactionHQ.AircraftSupply not found");
            has = Expression.Lambda<Func<object, object, bool>>(Expression.Call(Expression.Field(H, supply), Need(supply.FieldType, "ContainsKey", aircraft), Expression.Convert(d, aircraft)), h, d).Compile();
            isServer = Expression.Lambda<Func<object, bool>>(Expression.Property(H, hq.GetProperty("IsServer", Any | BindingFlags.FlattenHierarchy) ?? throw new Exception("FactionHQ.IsServer not found")), h).Compile();
            requests = FastRead.Up(hq, "reserveRequests") ?? throw new Exception("FactionHQ.reserveRequests not found");
            var current = asm.GetType("MissionManager", true).GetProperty("CurrentMission", Any)?.GetGetMethod(true) ?? throw new Exception("MissionManager.CurrentMission not found");
            mission = Expression.Lambda<Func<object>>(Expression.Convert(Expression.Call(current), typeof(object))).Compile();
            var all = Need(asm.GetType("FactionRegistry", true), "GetAllHQs");
            factions = Expression.Lambda<Func<IEnumerable>>(Expression.Convert(Expression.Call(all), typeof(IEnumerable))).Compile();
        }

        internal static void Step()
        {
            if (failures >= MostFailures || Time.unscaledTime < nextTry) return;
            nextTry = Time.unscaledTime + Every;     // (the pool works from differences: nothing is lost in between)
            try
            {
                if (count == null) Bind();
                // a mission set anew on the same factions (the mission editor) has refilled their stocks: they begin again
                var now = mission(); if (now == null) return; if (!ReferenceEquals(now, missionWas)) { missionWas = now; pools.Clear(); sharing = Share; }
                if (!sharing) return;
                if (!types[0] || !types[1])
                {
                    if (Time.unscaledTime < nextLook) return;
                    nextLook = Time.unscaledTime + 2f;      // (the pools stay: begun again on equal counts, they would add the two up)
                    types[0] = A55BCompat.AircraftBy("jsonKey", Ours); types[1] = A55BCompat.AircraftBy("jsonKey", Theirs);
                    if (!types[0] || !types[1]) return;      // the aircraft are not loaded yet
                }
                foreach (var hq in factions())
                {
                    if (!(hq is UnityEngine.Object o) || !o || !isServer(hq)) continue;
                    if (!pools.TryGetValue(hq, out var pool)) { Forget(); pools[hq] = pool = new A55BSharedPool(); }
                    stock.hq = hq; pool.Step(stock);
                }
                failures = 0;
            }
            catch (Exception e)
            {
                nextTry = Time.unscaledTime + RetrySeconds;
                if (++failures == MostFailures) Debug.LogWarning("A-55B: its stock is no longer shared with the SFB-81's: " + (e.InnerException ?? e).Message);
            }
        }
        static void Forget()     // factions of missions that have ended
        {
            gone.Clear(); foreach (var k in pools.Keys) if (!(k is UnityEngine.Object o) || !o) gone.Add(k);
            foreach (var k in gone) pools.Remove(k);
        }
    }
}

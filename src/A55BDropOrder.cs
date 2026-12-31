// The order rounds of one kind leave the aircraft (pilot, 2026-12-29: "The wing munitions should always be dispensed first and the bomb bay munitions last ... in the order of
// outermost to then innermost on the wing pylons ... consistent across all the other munitions of the same type").
// The game keeps every round of a kind in one list (WeaponStation.Weapons) and fires it from the front. It sorts the list once, when the stores are hung: outermost first, but only
// where the mount hung first (a bay's) says sortWeapons; a rotary's says no, and then the wing's rounds were mixed in by the rotary's own numbers. (0.35 IL: WeaponManager.RegisterWeapon,
// OrganizeWeaponStations, WeaponStation.SortWeapons, LaunchMount.) This puts each new list in one order, before anything has left it:
//   pylons before bays; outer pylon to glove; left and right in turn; on a rack its own order (lowest first where bombs hang over bombs); bays keep the game's order among themselves.
// On the aircraft's root (A55BBuilder). Looks four times a second for a list it has not seen; sorts it once.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BDropOrder : MonoBehaviour
    {
        public float pollSeconds = .25f;
        readonly Dictionary<object, int> done = new Dictionary<object, int>();   // station -> rounds in it when it was put in order
        Component aircraft, manager; FieldInfo fStations, fWeapons, fIndex; float next; readonly A55BTries tries = new A55BTries();

        void Update()
        {
            if (tries.Resting || Time.unscaledTime < next) return;
            next = Time.unscaledTime + pollSeconds;
            try { Look(); tries.Worked(); } catch (Exception e) { done.Clear(); tries.Failed("A55BDropOrder: rounds leave in the game's own order: " + e.Message); }
        }

        void Look()
        {
            if (!aircraft)
            {
                aircraft = GetComponent(Type.GetType("Aircraft, Assembly-CSharp", true));
                fStations = Need(aircraft.GetType(), "weaponStations"); var st = Type.GetType("WeaponStation, Assembly-CSharp", true); fWeapons = Need(st, "Weapons"); fIndex = Need(st, "weaponIndex");
            }
            // through the aircraft's own field: its parts, the manager's among them, leave the root when their physics start (B61: a search of the children found nothing in game)
            if (!manager) manager = Need(aircraft.GetType(), "weaponManager").GetValue(aircraft) as Component;
            if (!manager || !(FastRead.Object(fStations, aircraft) is IList stations)) return;
            if (stations.Count == 0) { if (done.Count > 0) done.Clear(); return; }
            for (int i = 0; i < stations.Count; i++)
            {
                var s = stations[i]; if (s == null || !(FastRead.Object(fWeapons, s) is IList w)) continue;
                if (done.TryGetValue(s, out int n) && n == w.Count) continue;
                done[s] = w.Count; int gone = FastRead.Int(fIndex, s); if (w.Count - gone < 2) continue;
                var left = w.Cast<object>().Skip(gone).ToList(); Sort(left, manager, transform); for (int k = 0; k < left.Count; k++) w[gone + k] = left[k];
            }
        }

        static FieldInfo Need(Type t, string name) => A55BCompat.Fld(t, name) ?? throw new Exception(t.Name + " has no " + name);

        /// <summary>Puts one station's rounds in order, in place.</summary>
        public static void Sort(IList weapons, Component manager, Transform aircraft)
        {
            var places = new List<(Transform at, bool bay, float out_, float side)>();
            foreach (var set in (IEnumerable)Need(manager.GetType(), "hardpointSets").GetValue(manager))
            {
                bool bay = ((string)Need(set.GetType(), "name").GetValue(set)).Contains("Bay");
                foreach (var h in (IEnumerable)Need(set.GetType(), "hardpoints").GetValue(set))
                    if (Need(h.GetType(), "transform").GetValue(h) is Transform t && t) { float x = aircraft.InverseTransformPoint(t.position).x; places.Add((t, bay, Mathf.Abs(x), Mathf.Abs(x) < .1f ? 0f : Mathf.Sign(x))); }
            }
            var fPriority = Need(Type.GetType("Weapon, Assembly-CSharp", true), "priority");
            var rounds = weapons.Cast<object>().Select((o, i) =>
            {
                var c = o as Component; int p = c ? places.FindIndex(q => c.transform.IsChildOf(q.at)) : -1;
                // in its pylon's own frame, outwards and ahead: the wing bends and sweeps differently in every player's game, a rack does not (review of 2026-12-30)
                var x = p < 0 ? Vector3.zero : Quaternion.Inverse(places[p].at.rotation) * (c.transform.position - places[p].at.position); if (p >= 0) x.x = places[p].side == 0f ? Mathf.Abs(x.x) : x.x * places[p].side;      // on the middle line there is no outer side
                return (o, i, p, bay: p < 0 || places[p].bay, own: c ? (int)fPriority.GetValue(c) : 0, far: x.x, ahead: x.z);
            }).ToList();
            // pylons as far out as each other are one step (left and right are not to the millimetre the same)
            var tier = new Dictionary<int, int>(); float last = float.MaxValue; int step = 0;
            foreach (var p in rounds.Where(r => !r.bay).Select(r => r.p).Distinct().OrderByDescending(p => places[p].out_)) { if (last - places[p].out_ > .3f) step++; last = places[p].out_; tier[p] = step; }
            // a round's turn on its own pylon: the rack's number, then the outer ones, then the front ones
            var turn = new Dictionary<int, int>();
            foreach (var g in rounds.Where(r => !r.bay).GroupBy(r => r.p)) { int k = 0; foreach (var r in g.OrderBy(r => r.own).ThenByDescending(r => Mathf.Round(r.far * 20f)).ThenByDescending(r => r.ahead)) turn[r.i] = k++; }
            var order = rounds.Where(r => !r.bay).OrderBy(r => tier[r.p]).ThenBy(r => turn[r.i]).ThenBy(r => r.p).Concat(rounds.Where(r => r.bay).OrderBy(r => r.i)).Select(r => r.o).ToArray();
            for (int i = 0; i < order.Length; i++) weapons[i] = order[i];
        }
    }
}

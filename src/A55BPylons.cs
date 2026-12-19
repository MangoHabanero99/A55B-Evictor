// A-55B pylon RCS (pilot, second v.132 flight: "Each pylon should also add RCS equal to what the AB4 pylon RCS adds when equipped, or
// maybe half that since its a smaller pylon"). The game draws a pylon only while its hardpoint carries a store (Hardpoint.ShowPylon,
// from HardpointSet.SpawnMounts / RemoveMounts); a mount's own RCS counts its store, and nothing counts the pylon. Once a second
// this adds pylonRcs to the aircraft (the game's Unit.ModifyRCS, as Hardpoint.ModifyRCS does) for each of its hardpoints that has
// a mount, and takes it back when the mount goes (rearm to nothing). 2026-12-18 (code review, game 0.35 IL): a lost wing section
// does not take it back: only WeaponManager (RemoveWeapons, LoadHardpointSet -> Hardpoint.RemoveMount) clears a hardpoint's mount,
// so the debris keeps its mount, and with it the pylon term, as it keeps the store's own RCS (stock behaviour).
// Pilot, 2026-12-10: "Sometimes the RCS value doesnt update when things are equipped and unequipped". The loadout menu writes
// Unit.RCS into its RCS line once per change (AircraftSelectionMenu.DelayedUpdateStats -> UpdateReadouts), and our pylon term came
// up to a second later, so the line showed the value without it until the next change. On the menu's preview aircraft
// (Unit.networked false) the check now runs every frame, and after any change of ours the menu's line is written again
// (UpdateReadouts, the game's own method).
// Serialized fields: Unity objects and primitives only. Game types by reflection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BPylons : MonoBehaviour
    {
        public Transform[] hardpoints = new Transform[0];   // the hardpoints' transforms (our storeMount nodes)
        public float pylonRcs = .001f;
        public UnityEngine.Object[] bareMounts = new UnityEngine.Object[0];   // mounts hung on the skin with no pylon drawn: no pylon RCS

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft; MethodInfo modifyRcs; FieldInfo fMount;
        readonly List<object> hps = new List<object>(); bool[] added; float next;
        bool? preview; Component menu; FieldInfo fPreview; MethodInfo mReadouts; float menuNext; bool menuFailed;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        bool Bind()
        {
            aircraft = GetComponent("Aircraft"); if (!aircraft) return false;
            modifyRcs = aircraft.GetType().GetMethod("ModifyRCS", Any, null, new[] { typeof(float) }, null);
            var wm = Up(aircraft.GetType(), "weaponManager")?.GetValue(aircraft);
            if (wm == null || modifyRcs == null) return false;
            var sets = Up(wm.GetType(), "hardpointSets")?.GetValue(wm) as IEnumerable;
            if (sets == null) return false;
            var mine = new HashSet<Transform>(hardpoints);
            foreach (var set in sets)
            {
                var list = set == null ? null : Up(set.GetType(), "hardpoints")?.GetValue(set) as IEnumerable;
                if (list == null) continue;
                foreach (var hp in list)
                {
                    if (hp == null) continue;
                    var tr = Up(hp.GetType(), "transform")?.GetValue(hp) as Transform;
                    if (tr && mine.Contains(tr)) { hps.Add(hp); if (fMount == null) fMount = Up(hp.GetType(), "mount"); }
                }
            }
            added = new bool[hps.Count];
            if (preview == null && Up(aircraft.GetType(), "networked")?.GetValue(aircraft) is bool net) preview = !net;
            return hps.Count > 0 && fMount != null;
        }

        void Update()
        {
            // the menu's preview every frame (its RCS line is written once per change), a flying aircraft once a second
            if (preview != true && Time.time < next) return;
            next = Time.time + 1f;
            if (added == null || added.Length == 0) { hps.Clear(); added = null; if (!Bind()) { added = null; return; } }   // until the weapon manager is up
            bool changed = false;
            for (int i = 0; i < hps.Count; i++)
            {
                var m = A55BCompat.MountOf(fMount.GetValue(hps[i]));   // 0.35: a Loadout.Mount struct holding the WeaponMount
                bool loaded = m && Array.IndexOf(bareMounts, m) < 0;
                if (loaded == added[i]) continue;
                modifyRcs.Invoke(aircraft, new object[] { loaded ? pylonRcs : -pylonRcs });
                added[i] = loaded; changed = true;
            }
            if (changed && preview == true) MenuRefresh();
        }

        // the loadout menu writes its RCS line again (only while it shows this aircraft)
        void MenuRefresh()
        {
            if (menuFailed) return;
            try
            {
                if (!menu)
                {
                    if (Time.time < menuNext) return; menuNext = Time.time + .5f;
                    var t = aircraft.GetType().Assembly.GetType("AircraftSelectionMenu"); if (t == null) { menuFailed = true; return; }
                    menu = FindObjectOfType(t) as Component; if (!menu) return;
                    fPreview = Up(t, "previewAircraft"); mReadouts = t.GetMethod("UpdateReadouts", Any, null, Type.EmptyTypes, null);
                    if (fPreview == null || mReadouts == null) { menuFailed = true; return; }
                }
                if (ReferenceEquals(fPreview.GetValue(menu), aircraft)) mReadouts.Invoke(menu, null);
            }
            catch (Exception e) { menuFailed = true; Debug.LogWarning("A55BPylons: loadout menu RCS line not refreshed: " + e.Message); }
        }
    }
}

// A-55B wing sweep limit with wing stores (pilot, 2026-12-09: "Should we do what the real life F111 did where if you use the outermost
// pylon you cant sweep the wings fully back?", "I'm down to try the wing sweep limitation", then "It feels too strict right now and the
// wings dont sweep back after all munitions are gone", then 2026-12-10: "Sweeping limiter is too strict, I see plenty of space between
// munitions. Push it to the limit").
// The pylons swivel with the sweep, so the stores stay parallel to the fuselage while their stations close up. The builder
// (A55BBuilder.SweepLimit) recorded each wing station's path through the sweep (`path`: its position in the aircraft's frame at
// `samples` steps from spread to full) and, for every store each station offers, the shape of each round and of what stays on the
// station while the store hangs (a pod's body, a silo's shell): short fore-aft slices of the drawn triangles, each its own box in
// the aircraft's frame (x, height, z), so staggered or stacked rounds pass each other where their real outlines do.
// Twice a second this looks at what still hangs on each station: the rounds left on its store (MountedMissile children of
// Hardpoint.spawnedPrefab, matched to the builder's rounds by their place in the store; the game keeps an emptied rack and its
// WeaponMount on the hardpoint, so an empty rack's rails count for nothing) plus the store's lasting body. The allowed sweep is found by
// walking the paths from spread and stopping at the first step at which two stations' pieces on one side come within `clearance`,
// refined between steps; pieces already touching at spread are left out. A store the tables don't know is measured from its meshes'
// bounds instead.
// The cap: the wing follows the game's own command (auto by Mach, or the pilot's) and stops at the allowed angle. The controller turns
// the wing to Lerp(minAngle, maxAngle, InverseLerp(axisRemapLower, axisRemapUpper, command)) and changes the wing's area and drag by
// swingArea/DragChange x (angle moved / (maxAngle - minAngle)) (IL). So each rotator's maxAngle and the remap's upper end are scaled
// by the allowed share, which gives min(command, share) of the full sweep, and the area and drag changes by the same share, which keeps
// the change per degree what it was; displayAngleMax too, so the game's HUD gauge reads the real angle.
// Serialized fields: Unity objects, primitives and arrays of them. Game types by reflection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BSweepLimit : MonoBehaviour
    {
        public Component swingWing;                          // the game's SwingWingController
        public Transform[] stations = new Transform[0];     // the wing stations' hardpoint transforms
        public int[] stationSide = new int[0];              // 0 port, 1 starboard
        public int samples = 56;                            // sweep steps 0 .. samples-1, spread to full
        public Vector3[] path = new Vector3[0];             // station s at step k: path[s * samples + k], aircraft frame
        public float clearance = .005f;
        // shape tables: one entry per (station, store it offers)
        public string[] entryMount = new string[0];         // the WeaponMount's name
        public int[] entryStation = new int[0];
        public int[] entryRounds = new int[0];              // entry e's rounds: entryRounds[e] .. entryRounds[e + 1] - 1 (entries + 1 long)
        public int[] entryBody = new int[0];                // the round index of what stays on the station while the store hangs, or -1
        public Vector3[] roundAt = new Vector3[0];          // each round's place in its store (the store root's local frame)
        public int[] roundSlices = new int[0];              // round r's slices: roundSlices[r] .. roundSlices[r + 1] - 1 (rounds + 1 long)
        public Vector3[] sliceMin = new Vector3[0], sliceMax = new Vector3[0];   // from the station, aircraft frame

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const float RoundMatch = .1f;   // a live round is the builder's round within this (store units)
        const int Refine = 10;          // halvings between two steps
        bool bound; float next, share = 1f;
        object[] hps; FieldInfo fSpawned, fMount, fHpPart; Type tRound;
        object[] rotators; FieldInfo fMin, fMax, fAeroList, fArea, fDrag, fLower, fUpper, fDispMin, fDispMax;
        float[] maxFull; readonly List<(object prop, float area, float drag)> aeroFull = new List<(object, float, float)>();
        float upperFull, dispMaxFull;
        readonly Dictionary<GameObject, bool> hadRounds = new Dictionary<GameObject, bool>();
        int[] lastCount; GameObject[] lastStore;

        struct Group { public int st, first, count; public Vector3 min, max; }
        readonly List<Group> groups = new List<Group>();
        readonly List<Vector3> gMin = new List<Vector3>(), gMax = new List<Vector3>();
        readonly HashSet<long> touching = new HashSet<long>();
        Vector3[] pos = new Vector3[0];

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        /// <summary>True while wing stores hold the sweep short of full (A55BScreens shows the limit on the HUD and in the loadout menu).</summary>
        public bool Limited => bound && share < .999f;
        /// <summary>The leading-edge sweep at full sweep (the controller's display range before the limit).</summary>
        public float FullDisplayAngle => bound ? dispMaxFull : swingWing && Up(swingWing.GetType(), "displayAngleMax") is FieldInfo f ? FastRead.Float(f, swingWing) : 0f;     // the HUD asks before Bind (2026-12-27: it kept a 0, so the arrow stood still and there was no arc)
        /// <summary>The command at which the wing reaches full sweep with nothing limiting it (the controller's axisRemapUpper before the limit).</summary>
        public float FullRemapUpper => bound ? upperFull : 1f;
        /// <summary>The leading-edge sweep the stores allow now (FullDisplayAngle when nothing limits it).</summary>
        public float AllowedDisplayAngle => bound && fDispMin != null ? FastRead.Float(fDispMin, swingWing) + share * (dispMaxFull - FastRead.Float(fDispMin, swingWing)) : dispMaxFull;

        bool Bind()
        {
            var aircraft = GetComponent("Aircraft"); if (!aircraft || !swingWing) return false;
            var st = swingWing.GetType();
            fLower = Up(st, "axisRemapLower"); fUpper = Up(st, "axisRemapUpper"); fDispMin = Up(st, "displayAngleMin"); fDispMax = Up(st, "displayAngleMax");
            if (!(Up(st, "rotators")?.GetValue(swingWing) is Array rs) || rs.Length == 0 || fLower == null || fUpper == null || fDispMax == null) return false;
            rotators = new object[rs.Length]; maxFull = new float[rs.Length];
            for (int i = 0; i < rs.Length; i++)
            {
                rotators[i] = rs.GetValue(i); var rt = rotators[i].GetType();
                if (fMin == null) { fMin = Up(rt, "minAngle"); fMax = Up(rt, "maxAngle"); fAeroList = Up(rt, "sweepAeroProperties"); }
                maxFull[i] = (float)fMax.GetValue(rotators[i]);
                if (fAeroList?.GetValue(rotators[i]) is Array props)
                    foreach (var p in props)
                    {
                        if (p == null) continue;
                        if (fArea == null) { fArea = Up(p.GetType(), "swingAreaChange"); fDrag = Up(p.GetType(), "swingDragChange"); }
                        aeroFull.Add((p, (float)fArea.GetValue(p), (float)fDrag.GetValue(p)));
                    }
            }
            upperFull = (float)fUpper.GetValue(swingWing); dispMaxFull = (float)fDispMax.GetValue(swingWing);
            var wm = Up(aircraft.GetType(), "weaponManager")?.GetValue(aircraft);
            var sets = wm == null ? null : Up(wm.GetType(), "hardpointSets")?.GetValue(wm) as IEnumerable;
            if (sets == null) return false;
            hps = new object[stations.Length];
            foreach (var set in sets)
            {
                var list = set == null ? null : Up(set.GetType(), "hardpoints")?.GetValue(set) as IEnumerable;
                if (list == null) continue;
                foreach (var hp in list)
                {
                    var tr = hp == null ? null : Up(hp.GetType(), "transform")?.GetValue(hp) as Transform;
                    int i = tr ? Array.IndexOf(stations, tr) : -1;
                    if (i >= 0) { hps[i] = hp; if (fSpawned == null) { fSpawned = Up(hp.GetType(), "spawnedPrefab"); fMount = Up(hp.GetType(), "mount"); fHpPart = Up(hp.GetType(), "part"); } }
                }
            }
            tRound = aircraft.GetType().Assembly.GetType("MountedMissile");
            lastCount = new int[stations.Length]; lastStore = new GameObject[stations.Length]; pos = new Vector3[stations.Length];
            for (int i = 0; i < lastCount.Length; i++) lastCount[i] = -1;
            return fSpawned != null && tRound != null;
        }

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + .5f;
            if (!bound) { bound = Bind(); if (!bound) return; }
            Stations();
            if (!menuFailed) try { MenuLines(); } catch (Exception e) { menuFailed = true; MenuClear(); Debug.LogWarning("A55BSweepLimit: loadout menu sweep lines off: " + e.Message); }
        }
        // performance pass (2026-12-12): the rounds on a store counted through one reused list (was a new array per station every
        // 0.5 s on every A-55B)
        readonly List<Component> roundScratch = new List<Component>(64);
        int Rounds(GameObject store)
        {
            store.GetComponentsInChildren(false, roundScratch);
            int n = 0; foreach (var c in roundScratch) if (c && tRound.IsInstanceOfType(c)) n++;
            roundScratch.Clear(); return n;
        }
        // 2026-12-28 (pilot: "the wings randomly "jump around" when dropping munitions"). A fired round stays on its store while it runs down its rail, and
        // a rotary turns the rest to new places (MountedMissile.RailLaunch, RotaryIncrement). Measured in the middle of that, a round is not where the tables have
        // it and counted as one big box: the limit tightened, the wing came forward, and at the next look it went back. Now a drop is measured once the
        // stores have been quiet for Settle, which makes one move of a salvo, and can only free the wing; a store hung or reloaded counts at once
        const float Settle = 1f; const int Looks = 5;
        float settleAt = -1f; int looks; bool astray;     // astray: a round was not at one of its store's places, so it is still moving
        void Stations()
        {
            // anything changed on the stations (a store hung or dropped, a round fired)?
            bool more = false, fewer = false;
            for (int s = 0; s < stations.Length; s++)
            {
                var store = hps[s] == null ? null : FastRead.Object(fSpawned, hps[s]) as GameObject;
                if (!store) store = null;
                // 2026-12-18 (code review): a station whose section has left the aircraft (a wing shot off) limits nothing; the game
                // keeps its mount and store on the debris (only WeaponManager clears a hardpoint), and the limit is one share for
                // both wings, so the lost wing's stores would hold the other wing short
                if (store && fHpPart != null && FastRead.Object(fHpPart, hps[s]) is Component hpPart && hpPart && A55BCompat.PartDetached(hpPart)) store = null;
                int n = store ? Rounds(store) : 0;
                if (store != lastStore[s] || n != lastCount[s]) { if (store && (store != lastStore[s] || n > lastCount[s])) more = true; else fewer = true; lastStore[s] = store; lastCount[s] = n; }
            }
            if (more) settleAt = -1f;
            else
            {
                if (fewer) { settleAt = Time.time + Settle; looks = Looks; }
                if (settleAt < 0f || Time.time < settleAt) return;
            }
            Measure();
            float s1 = AllowedShare();
            if (!more) { s1 = Mathf.Max(s1, share); settleAt = astray && --looks > 0 ? Time.time + Settle : -1f; }
            if (Mathf.Abs(s1 - share) < 1e-4f) return;
            share = s1; Apply();
        }

        // ---------------------------------------------------------------- what hangs now
        int Entry(int s, string mount)
        {
            if (string.IsNullOrEmpty(mount)) return -1;
            for (int e = 0; e < entryMount.Length; e++) if (entryStation[e] == s && entryMount[e] == mount) return e;
            return -1;
        }
        string MountName(int s)
        {
            var m = fMount == null ? null : A55BCompat.MountOf(fMount.GetValue(hps[s]));   // 0.35: a Loadout.Mount struct
            return m ? m.name.Replace("(Clone)", "").Trim() : null;
        }
        readonly List<GameObject> hadGone = new List<GameObject>();
        void Measure()
        {
            groups.Clear(); gMin.Clear(); gMax.Clear(); astray = false;
            // 2026-12-18 (code review): forget the stores no longer hung (dropped, destroyed, rearmed), so hadRounds stays small
            foreach (var k in hadRounds.Keys) if (!k || Array.IndexOf(lastStore, k) < 0) hadGone.Add(k);
            foreach (var k in hadGone) hadRounds.Remove(k);
            hadGone.Clear();
            for (int s = 0; s < stations.Length; s++)
            {
                var store = lastStore[s]; if (!store || !stations[s]) continue;
                var rounds = store.GetComponentsInChildren(tRound, false);
                if (!hadRounds.TryGetValue(store, out bool had)) { had = rounds.Length > 0; hadRounds[store] = had; }
                int e = Entry(s, MountName(s));
                if (e >= 0)
                {
                    if (entryBody[e] >= 0) AddRound(s, entryBody[e]);
                    foreach (var r in rounds)
                    {
                        int k = Nearest(e, store.transform.InverseTransformPoint(r.transform.position));
                        if (k >= 0) AddRound(s, k); else { AddBounds(s, r.transform); astray = true; }
                    }
                }
                else if (rounds.Length > 0) foreach (var r in rounds) AddBounds(s, r.transform);
                else if (!had) AddBounds(s, store.transform);   // a pod or gun the tables don't know: the whole store
            }
        }
        int Nearest(int e, Vector3 at)
        {
            int best = -1; float bd = RoundMatch * RoundMatch;
            for (int r = entryRounds[e]; r < entryRounds[e + 1]; r++)
            {
                if (r == entryBody[e]) continue;
                float d = (roundAt[r] - at).sqrMagnitude; if (d < bd) { bd = d; best = r; }
            }
            return best;
        }
        void AddRound(int s, int r)
        {
            int a = roundSlices[r], b = roundSlices[r + 1]; if (b <= a) return;
            var g = new Group { st = s, first = gMin.Count, count = b - a, min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue };
            for (int i = a; i < b; i++) { gMin.Add(sliceMin[i]); gMax.Add(sliceMax[i]); g.min = Vector3.Min(g.min, sliceMin[i]); g.max = Vector3.Max(g.max, sliceMax[i]); }
            groups.Add(g);
        }
        // a store the tables don't know: its meshes' bounds, as one box from its station
        void AddBounds(int s, Transform piece)
        {
            var root = transform; var at = root.InverseTransformPoint(stations[s].position);
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue; bool any = false;
            foreach (var f in piece.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = f.GetComponent<MeshRenderer>(); if (!f.sharedMesh || !r || !r.enabled) continue;
                var mb = f.sharedMesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(f.transform.TransformPoint(c)) - at;
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); any = true;
                }
            }
            if (!any) return;
            groups.Add(new Group { st = s, first = gMin.Count, count = 1, min = lo, max = hi }); gMin.Add(lo); gMax.Add(hi);
        }

        // ---------------------------------------------------------------- the sweep they allow
        void Positions(float u)
        {
            int k0 = Mathf.Clamp((int)u, 0, samples - 2); float f = u - k0;
            for (int s = 0; s < stations.Length; s++) pos[s] = Vector3.LerpUnclamped(path[s * samples + k0], path[s * samples + k0 + 1], f);
        }
        bool Near(Vector3 amin, Vector3 amax, Vector3 bmin, Vector3 bmax, Vector3 d)
        {
            float c = clearance;
            return amin.x < bmax.x + d.x + c && bmin.x + d.x < amax.x + c && amin.y < bmax.y + d.y + c && bmin.y + d.y < amax.y + c &&
                   amin.z < bmax.z + d.z + c && bmin.z + d.z < amax.z + c;
        }
        bool PairNear(int a, int b)
        {
            var ga = groups[a]; var gb = groups[b]; var d = pos[gb.st] - pos[ga.st];
            if (!Near(ga.min, ga.max, gb.min, gb.max, d)) return false;
            for (int i = ga.first; i < ga.first + ga.count; i++)
                for (int j = gb.first; j < gb.first + gb.count; j++)
                    if (Near(gMin[i], gMax[i], gMin[j], gMax[j], d)) return true;
            return false;
        }
        bool Paired(int a, int b) => groups[a].st != groups[b].st && stationSide[groups[a].st] == stationSide[groups[b].st];
        bool AnyNear(float u)
        {
            Positions(u);
            for (int a = 0; a < groups.Count; a++)
                for (int b = a + 1; b < groups.Count; b++)
                    if (Paired(a, b) && !touching.Contains(((long)a << 32) | (uint)b) && PairNear(a, b)) return true;
            return false;
        }
        float AllowedShare()
        {
            if (groups.Count < 2 || samples < 2 || path.Length < stations.Length * samples) return 1f;
            // pieces already together at spread (a rack's own rounds never pair; these are neighbours' fins that overlap as built) don't limit
            touching.Clear(); Positions(0f);
            for (int a = 0; a < groups.Count; a++) for (int b = a + 1; b < groups.Count; b++) if (Paired(a, b) && PairNear(a, b)) touching.Add(((long)a << 32) | (uint)b);
            for (int k = 1; k < samples; k++)
            {
                if (!AnyNear(k)) continue;
                float lo = k - 1, hi = k;
                for (int i = 0; i < Refine; i++) { float mid = (lo + hi) * .5f; if (AnyNear(mid)) hi = mid; else lo = mid; }
                return Mathf.Max(lo / (samples - 1), .001f);     // never 0: the game divides by the hinge's travel
            }
            return 1f;
        }

        /// <summary>The builder's estimate: the share of full sweep that a store on each station (by WeaponMount name, null for none) allows
        /// with every round still on.</summary>
        public float EstimateShare(string[] mountPerStation)
        {
            if (pos.Length != stations.Length) pos = new Vector3[stations.Length];
            groups.Clear(); gMin.Clear(); gMax.Clear();
            for (int s = 0; s < stations.Length && s < mountPerStation.Length; s++)
            {
                int e = Entry(s, mountPerStation[s]); if (e < 0) continue;
                for (int r = entryRounds[e]; r < entryRounds[e + 1]; r++) AddRound(s, r);
            }
            return AllowedShare();
        }

        // ---------------------------------------------------------------- the loadout menu's lines
        // pilot, 2026-12-10: "in the bottom right of the screen where you click fly, add a line for max wing sweep. If it drops below 69
        // degrees, add a line saying "Max wing sweep limited until wing munitions are used"". The game's AircraftSelectionMenu shows its
        // preview aircraft (Unit.networked false); its stats panel (RightPanel, a fixed 300-unit box in a bottom-aligned row) lists
        // Value .. RCS from the top with the FLY button pinned to its bottom. The new lines are copies of the RCS line (label with its
        // value child) under it, MenuRow apart, and the panel grows upward by their height, so FLY stays where it is. Removed again when
        // the preview goes (another type picked, FLY).
        public const string MenuLimitedText = "Max wing sweep limited until wing munitions are used";
        const float MenuRow = 30f, MenuWarnHeight = 36f, MenuWarnGap = 4f;
        static readonly Color MenuWarnColour = new Color(1f, .75f, .2f);
        Component menu, menuValue; RectTransform menuRow, menuWarn, menuPanel; float menuPanelH0, menuNext; bool menuFailed;
        FieldInfo fNetworked, fPreview, fRcs;
        static void Prop(object o, string n, object v) { var p = o?.GetType().GetProperty(n); if (p != null && p.CanWrite) p.SetValue(o, v, null); }
        static object PropGet(object o, string n) => o?.GetType().GetProperty(n)?.GetValue(o, null);
        void MenuLines()
        {
            var aircraft = GetComponent("Aircraft"); if (!aircraft) return;
            if (fNetworked == null) { fNetworked = Up(aircraft.GetType(), "networked"); if (fNetworked == null) { menuFailed = true; return; } }
            if (fNetworked.GetValue(aircraft) is bool n && n) return;   // a flying aircraft: no menu
            if (!menu)
            {
                if (Time.time < menuNext) return; menuNext = Time.time + 1f;
                var t = aircraft.GetType().Assembly.GetType("AircraftSelectionMenu"); if (t == null) { menuFailed = true; return; }
                menu = FindObjectOfType(t) as Component; if (!menu) return;
                fPreview = Up(t, "previewAircraft"); fRcs = Up(t, "RCS");
            }
            if (!ReferenceEquals(fPreview?.GetValue(menu), aircraft)) { MenuClear(); return; }
            if (!menuRow && !MenuBuild()) return;
            bool lim = Limited;
            Prop(menuValue, "text", $"{AllowedDisplayAngle:0}°\n");
            if (menuWarn.gameObject.activeSelf != lim) menuWarn.gameObject.SetActive(lim);
            if (menuPanel)
            {
                float h = menuPanelH0 + MenuRow + (lim ? MenuWarnHeight + MenuWarnGap : 0f);
                if (Mathf.Abs(menuPanel.sizeDelta.y - h) > .01f) menuPanel.sizeDelta = new Vector2(menuPanel.sizeDelta.x, h);
            }
        }
        bool MenuBuild()
        {
            var rcs = fRcs?.GetValue(menu) as Component; if (!rcs) return false;
            var label = rcs.transform.parent as RectTransform; if (!label || !label.parent) return false;   // "RCS :" with its value child
            var tText = rcs.GetType();
            menuRow = (RectTransform)Instantiate(label.gameObject, label.parent, false).transform; menuRow.name = "A55B Max Sweep";
            menuRow.anchoredPosition = label.anchoredPosition + new Vector2(0f, -MenuRow);
            Prop(menuRow.GetComponent(tText), "text", "Max sweep :\n\n");
            foreach (var c in menuRow.GetComponentsInChildren(tText, true)) if (c.transform != menuRow) { menuValue = c; break; }
            menuWarn = (RectTransform)Instantiate(label.gameObject, label.parent, false).transform; menuWarn.name = "A55B Sweep Limited";
            for (int i = menuWarn.childCount - 1; i >= 0; i--) Destroy(menuWarn.GetChild(i).gameObject);
            menuWarn.anchoredPosition = label.anchoredPosition + new Vector2(0f, -MenuRow - label.rect.height / 2f - MenuWarnGap - MenuWarnHeight / 2f);
            menuWarn.sizeDelta = new Vector2(menuWarn.sizeDelta.x, MenuWarnHeight);
            var warn = menuWarn.GetComponent(tText);
            Prop(warn, "text", MenuLimitedText); Prop(warn, "enableWordWrapping", true); Prop(warn, "color", MenuWarnColour);
            if (PropGet(warn, "fontSize") is float fs) Prop(warn, "fontSize", fs * .8f);
            menuWarn.gameObject.SetActive(false);
            // the stats panel: the label's ancestor "RightPanel" (without it the lines still show, over the FLY button's margin)
            for (var t = label.parent; t; t = t.parent) if (t.name == "RightPanel") { menuPanel = t as RectTransform; break; }
            if (menuPanel) menuPanelH0 = menuPanel.sizeDelta.y;
            return true;
        }
        void MenuClear()
        {
            if (menuRow) Destroy(menuRow.gameObject);
            if (menuWarn) Destroy(menuWarn.gameObject);
            if (menuPanel) menuPanel.sizeDelta = new Vector2(menuPanel.sizeDelta.x, menuPanelH0);
            menuRow = menuWarn = menuPanel = null; menuValue = null;
        }
        void OnDestroy() { if (menuRow || menuWarn || menuPanel) MenuClear(); }

        void Apply()
        {
            for (int i = 0; i < rotators.Length; i++)
            {
                float min = (float)fMin.GetValue(rotators[i]);
                fMax.SetValue(rotators[i], min + share * (maxFull[i] - min));
            }
            foreach (var (p, area, drag) in aeroFull) { fArea.SetValue(p, area * share); fDrag.SetValue(p, drag * share); }
            float lower = (float)fLower.GetValue(swingWing), dmin = (float)fDispMin.GetValue(swingWing);
            fUpper.SetValue(swingWing, lower + share * (upperFull - lower));
            fDispMax.SetValue(swingWing, dmin + share * (dispMaxFull - dmin));
        }
    }
}

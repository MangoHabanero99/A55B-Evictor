// A-55B gear bay doors tear off on ground contact (pilot, 2026-12-17: "make the landing gear bay doors break off if they hit the
// ground like they do on stock planes"). Ported from the SB-3's GearDoorBreakaway (1.0.3).
//
// Game 0.35 IL: the game itself never frees a gear door (LandingGear.gearDoors only animates; BreakWheel frees the gearHinge, the
// leg, alone), and our doors carry no collider, so they passed through the ground in a belly landing or a wing-low scrape. Each
// door's mesh bounds are probed under its lowest corners (rays from ProbeHeight above, the aircraft's own colliders skipped); a
// corner at or below the surface while the door moves at BreakSpeed or more against it tears the door off: it leaves the gear
// clip (A55BGearClip.Release, or it would be posed where the door was) and the aircraft's LOD groups, is re-parented to the
// game's floating origin (Datum.origin) keeping its world pose, gets a box collider (its mesh bounds, at least MinThickness
// thick) and a DoorMass rigidbody with the section's point velocity, ignores its aircraft's colliders, and is destroyed after
// DebrisLifetime. With the gear down the open doors hang 1.05 m (main lower) and 1.17 m (nose) above the tyre contact (v.202,
// frame 0), so no landing reaches them. Visual debris on every copy; attached doors are probed only below CheckRadarAlt, doors
// on a detached section always. Added at runtime by A55BGearClip; no serialized field.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BGearDoors : MonoBehaviour
    {
        // one line per door node (a mesh; its children, the dark backings, go with it)
        static readonly string[] DoorNames =
        {
            "noseGearBayDoor_L", "noseGearBayDoor_R",
            "mainGearUpperDoor_L", "mainGearUpperDoor_R",
            "mainGearLowerDoor_L", "mainGearLowerDoor_R",
        };
        const float BreakSpeed = 3f;        // m/s of the door against the surface it touches
        const float ProbeHeight = 1.5f;     // rays start this far above each corner
        const float ContactSkin = .02f;     // a corner within this of the surface counts as touching
        const float CheckRadarAlt = 8f;     // attached doors are probed only below this radar altitude
        const float DoorMass = 30f;         // kg, a light alloy panel
        const float MinThickness = .02f;    // m, the debris box's least thickness
        const float DebrisLifetime = 60f;   // s
        const float OwnRefresh = 2f;        // s between rebuilding the aircraft's collider set while it is needed

        // part: the door's section (its nearest UnitPart). 2026-12-18 (code review): attached = that section has not left the
        // aircraft (A55BCompat.PartDetached); the old test (under the aircraft root) failed for every door in Complex Physics, where
        // the sections leave the root at spawn, so every door was probed every step at any height
        sealed class Door { public Transform node, home; public Rigidbody body; public Bounds bounds; public bool loose; public Component part; }
        readonly List<Door> doors = new List<Door>();
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Vector3[] corners = new Vector3[8];
        readonly HashSet<Collider> own = new HashSet<Collider>();
        Component aircraft; A55BGearClip clip; FieldInfo fRadarAlt, fParts; float ownAt = -99f; bool failed;

        void Start()
        {
            aircraft = GetComponent("Aircraft"); clip = GetComponent<A55BGearClip>();
            if (aircraft) { fRadarAlt = Up(aircraft.GetType(), "radarAlt"); fParts = Up(aircraft.GetType(), "partLookup"); }
            var partType = aircraft ? aircraft.GetType().Assembly.GetType("UnitPart") : null;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            // 2026-12-18 (code review): in Complex Physics the sections may already be off the root here; look under the game's
            // part list and the gear clip's own nodes too
            if (fParts != null && fParts.GetValue(aircraft) is System.Collections.IEnumerable parts)
                foreach (var p in parts) if (p is Component pc && pc) foreach (var t in pc.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            if (clip) foreach (var t in clip.nodes) if (t && !byName.ContainsKey(t.name)) byName[t.name] = t;
            foreach (var n in DoorNames)
            {
                if (!byName.TryGetValue(n, out var node)) continue;
                var mf = node.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                doors.Add(new Door { node = node, home = node.parent, bounds = mf.sharedMesh.bounds, part = partType != null ? node.GetComponentInParent(partType) : null });
            }
            if (doors.Count == 0) enabled = false;
        }

        static FieldInfo Up(Type t, string n)
        {
            for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        void FixedUpdate()
        {
            if (failed) return;
            try
            {
                float radarAlt = aircraft ? FastRead.Float(fRadarAlt, aircraft) : 0f;
                bool any = false;
                foreach (var d in doors)
                {
                    if (d.loose || !d.node || d.node.parent != d.home) continue;
                    any = true;
                    bool attached = d.part ? !A55BCompat.PartDetached(d.part) : d.node.IsChildOf(transform);
                    if (attached && radarAlt > CheckRadarAlt) continue;
                    if (!d.body || !d.node.IsChildOf(d.body.transform)) d.body = d.node.GetComponentInParent<Rigidbody>();
                    if (!d.body || !CanReachBreakSpeed(d)) continue;
                    if (Touching(d, out float speed) && speed >= BreakSpeed) TearOff(d);
                }
                if (!any) enabled = false;
            }
            catch (Exception e) { failed = true; Debug.LogWarning("A55BGearDoors: stopped: " + e.Message); }
        }

        // the most any door point can move: the body's speed plus its spin times the door's farthest reach from its centre of mass;
        // a body at rest (a wreck) is never probed
        bool CanReachBreakSpeed(Door d)
        {
            var b = d.body; if (b.IsSleeping()) return false;
            float reach = Vector3.Distance(d.node.TransformPoint(d.bounds.center), b.worldCenterOfMass) + .5f * d.node.TransformVector(d.bounds.size).magnitude;
            return b.velocity.magnitude + b.angularVelocity.magnitude * reach >= BreakSpeed;
        }

        // the aircraft's colliders, from the game's part list (sections off the root included), rebuilt at most every OwnRefresh s
        HashSet<Collider> Own()
        {
            if (Time.time - ownAt < OwnRefresh) return own;
            ownAt = Time.time; own.Clear();
            foreach (var c in GetComponentsInChildren<Collider>(true)) own.Add(c);
            if (fParts?.GetValue(aircraft) is System.Collections.IEnumerable parts)
                foreach (var p in parts) if (p is Component pc && pc) foreach (var c in pc.GetComponentsInChildren<Collider>(true)) own.Add(c);
            return own;
        }

        bool Touching(Door d, out float speed)
        {
            speed = 0f;
            var b = d.bounds; var m = d.node.localToWorldMatrix; int k = 0;
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++)
                corners[k++] = m.MultiplyPoint3x4(new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z));
            Array.Sort(corners, (p, q) => p.y.CompareTo(q.y));
            bool touching = false; HashSet<Collider> mine = null;
            for (int i = 0; i < 4; i++)
            {
                int n = Physics.RaycastNonAlloc(corners[i] + Vector3.up * ProbeHeight, Vector3.down, hits, ProbeHeight + ContactSkin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < n; h++)
                {
                    var hit = hits[h]; if (!hit.collider) continue;
                    mine ??= Own(); if (mine.Contains(hit.collider)) continue;
                    touching = true;
                    var rel = d.body.GetPointVelocity(corners[i]) - (hit.rigidbody ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero);
                    speed = Mathf.Max(speed, rel.magnitude);
                }
            }
            return touching;
        }

        void TearOff(Door d)
        {
            d.loose = true;
            var node = d.node; var body = d.body;
            var velocity = body.GetPointVelocity(node.position); var spin = body.angularVelocity;
            if (clip) clip.Release(node);
            var rends = node.GetComponentsInChildren<Renderer>(true);
            foreach (var lg in node.GetComponentsInParent<LODGroup>(true)) RemoveFromLods(lg, rends);
            if (GetComponentInParent<LODGroup>(true) is LODGroup ours && ours) RemoveFromLods(ours, rends);     // the root's: the section is off the root in complex physics
            node.SetParent(FloatingOrigin(), true);
            var box = node.gameObject.AddComponent<BoxCollider>();
            var size = d.bounds.size; var scale = node.lossyScale;
            for (int i = 0; i < 3; i++) size[i] = Mathf.Max(size[i], MinThickness / Mathf.Max(Mathf.Abs(scale[i]), 1e-6f));
            box.center = d.bounds.center; box.size = size;
            foreach (var c in Own()) if (c && c != box) Physics.IgnoreCollision(box, c, true);
            var rb = node.gameObject.AddComponent<Rigidbody>();
            rb.mass = DoorMass; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.velocity = velocity; rb.angularVelocity = spin + UnityEngine.Random.insideUnitSphere * 4f;
            Destroy(node.gameObject, DebrisLifetime);
        }

        // the door's renderers out of the aircraft's LOD group (released before anything else could take them; the SB-3's rule)
        static void RemoveFromLods(LODGroup lg, Renderer[] rends)
        {
            var set = new HashSet<Renderer>(rends); var lods = lg.GetLODs(); bool changed = false;
            for (int i = 0; i < lods.Length; i++)
            {
                var keep = new List<Renderer>();
                foreach (var r in lods[i].renderers) { if (r && set.Contains(r)) changed = true; else keep.Add(r); }
                lods[i].renderers = keep.ToArray();
            }
            if (changed) lg.SetLODs(lods);
        }

        // read at each tear-off: the floating origin belongs to the scene
        static Transform FloatingOrigin()
        {
            try
            {
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "Assembly-CSharp") return a.GetType("Datum")?.GetProperty("origin", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null) as Transform;
            }
            catch (Exception) { }
            return null;
        }
    }
}
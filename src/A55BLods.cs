// A-55B level of detail (performance pass, 2026-12-12). As stock aircraft, the A-55B has one LODGroup on its root (built by
// A55BBuilderPerf): LOD0 = the full aircraft, LOD1 = a low-poly airframe (one convex piece per section, on the shared intact
// skin), then culled. A section that breaks off is debris with its own body: its renderers would stay in the aircraft's group and
// switch with the aircraft's distance. So, as the SB-3 (Systems.FlushDetachedLods), every 0.5 s each newly detached section's
// renderers (those whose nearest AeroPart is that section) leave the aircraft's group and get a LODGroup of their own on the
// section, same heights, its LOD1 piece in LOD1. Unity refuses a renderer a second group while the first still holds it, so the
// old group lets go first (SetLODs), then the new one takes them.
// Serialized fields: Unity objects, primitives and arrays only.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BLods : MonoBehaviour
    {
        public LODGroup group;                              // the aircraft's (root)
        public Component[] parts = new Component[0];        // every AeroPart but the core
        public Renderer[] lod1 = new Renderer[0];           // the LOD1 pieces
        public int[] lod1Part = new int[0];                 // each piece's index in parts (-1: the core's)
        public float pollSeconds = .5f;

        bool[] moved; float next; Type aeroType; bool failed;
        readonly List<Renderer> scratch = new List<Renderer>(128);
        readonly List<(Component part, Renderer[] near, Renderer[] far)> batch = new List<(Component, Renderer[], Renderer[])>(16);
        readonly HashSet<Renderer> gone = new HashSet<Renderer>();

        void Update()
        {
            if (failed || !group || Time.time < next) return;
            next = Time.time + pollSeconds;
            if (moved == null || moved.Length != parts.Length) moved = new bool[parts.Length];
            try
            {
                batch.Clear();
                gone.Clear();
                for (int p = 0; p < parts.Length; p++)
                {
                    var part = parts[p]; if (moved[p] || !part) continue;
                    if (aeroType == null) aeroType = part.GetType();
                    if (!A55BCompat.PartDetached(part)) continue;
                    moved[p] = true;
                    Collect(p, part);
                }
                if (batch.Count == 0) return;
                // batch-release every detached renderer from the aircraft's LODGroup in a single SetLODs call
                // (avoids 30-40 sequential native LODGroup rebuilds on a crash frame)
                var lods = group.GetLODs();
                for (int l = 0; l < lods.Length; l++)
                {
                    var keep = new List<Renderer>(lods[l].renderers.Length);
                    foreach (var r in lods[l].renderers) if (r && !gone.Contains(r)) keep.Add(r);
                    lods[l].renderers = keep.ToArray();
                }
                // SetLODs measures anew, and a torn-off gear leg still on this list can be a kilometre away: the group may shrink, never grow (2026-12-31)
                float size = group.size; var middle = group.localReferencePoint; group.SetLODs(lods); if (group.size > size) { group.size = size; group.localReferencePoint = middle; }
                for (int b = 0; b < batch.Count; b++)
                {
                    var item = batch[b];
                    var own = item.part.TryGetComponent<LODGroup>(out var had) ? had : item.part.gameObject.AddComponent<LODGroup>();
                    var mine = new LOD[lods.Length];
                    for (int l = 0; l < lods.Length; l++) mine[l] = new LOD(lods[l].screenRelativeTransitionHeight, l == 0 ? item.near : l == 1 ? item.far : new Renderer[0]);
                    own.fadeMode = group.fadeMode;
                    own.SetLODs(mine);
                    own.RecalculateBounds();
                }
                batch.Clear();
                gone.Clear();
            }
            catch (Exception e) { failed = true; Debug.LogWarning("A55BLods: detached sections stay in the aircraft's LOD group: " + e.Message); }
        }

        // A bomb, missile or pod brings a LODGroup of its own (the game's), and that one keeps it: taking its renderers into the section's
        // group registered them twice, 26 ms and hundreds of Unity warnings in the frame a loaded aircraft broke up, against 2 ms
        // without them (measured 2026-12-22; pilot: "Crashes causes serious lag spike")
        bool OwnGroup(Renderer r, Component part)
        {
            var g = r.GetComponentInParent<LODGroup>(true);
            return g && g != group && g.transform != part.transform;
        }

        void Collect(int p, Component part)
        {
            var near = new List<Renderer>(16);
            var far = new List<Renderer>(4);
            part.GetComponentsInChildren(true, scratch);
            // effects stay out, as in the root group: a fire trail would make the section as large as its smoke, drawn in full from far off (2026-12-31)
            foreach (var r in scratch) if (r && (r is MeshRenderer || r is SkinnedMeshRenderer) && r.GetComponentInParent(aeroType) == part && !OwnGroup(r, part)) near.Add(r);
            scratch.Clear();
            for (int i = 0; i < lod1.Length && i < lod1Part.Length; i++) if (lod1Part[i] == p && lod1[i]) { far.Add(lod1[i]); near.Remove(lod1[i]); }
            if (near.Count == 0 && far.Count == 0) return;
            foreach (var r in near) gone.Add(r);
            foreach (var r in far) gone.Add(r);
            batch.Add((part, near.ToArray(), far.ToArray()));
        }
    }
}

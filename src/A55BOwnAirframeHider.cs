// A-55B: our own airframe is not drawn by the targeting camera (pilot, 2026-12-10: "Parts of the plane are visible as well on the
// targetting screen, make sure it shuts off all of my plane rendering on it"). As the SB-3's OwnAirframeHider (0.11.41): the game's
// TargetCam (Aircraft.targetCam: its camera `cam`, its mode `currentMode`: 0 forward, 1 rear, 2 landing) sees from mounts on the
// airframe with a 2 m near clip, so wings, stores and plumes came into the picture. Every renderer of the aircraft is switched off
// for that camera only (forceRenderingOff between RenderPipelineManager begin/endCameraRendering). Since 2026-12-19 in the landing
// mode too (pilot, screenshot of the LANDING CAM filled by grey structure: "Fix landing cam in A-55b, it's showing part of the
// plane"): until then the landing view was left as the game draws it, and from its mount it looked into our own airframe. The A-55B's sections are bodies of their own, off the root's hierarchy once the aircraft is spawned, so
// the renderers come from the root and from every part in Unit.partLookup still on the aircraft, gathered again every RefreshSeconds
// while the camera is in use (stores come and go, sections are lost).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace A55BEvictor
{
    internal sealed class A55BOwnAirframeHider
    {
        public const float RefreshSeconds = 2f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        readonly Component aircraft;
        FieldInfo fTargetCam, fCam, fParts; bool looked;
        Camera camera; bool active, hooked;
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly HashSet<Renderer> gather = new HashSet<Renderer>();
        float refreshAt = -1f;

        public A55BOwnAirframeHider(Component aircraft) { this.aircraft = aircraft; }
        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        // every frame (LateUpdate): which camera (every mode: forward, rear and landing)
        public void Update()
        {
            if (!aircraft) { Dispose(); return; }
            if (!looked) { looked = true; fTargetCam = Up(aircraft.GetType(), "targetCam"); fParts = Up(aircraft.GetType(), "partLookup"); }
            // cached IL reads (FastRead), no reflection boxing per frame (2026-12-18 review)
            var tc = FastRead.Object(fTargetCam, aircraft) as Component;
            Camera cam = null;
            if (tc)
            {
                if (fCam == null) fCam = Up(tc.GetType(), "cam");
                cam = FastRead.Object(fCam, tc) as Camera;
            }
            camera = cam; active = cam && cam.enabled;
            if (active && !hooked) { RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; hooked = true; }
            if (active && Time.time >= refreshAt) { refreshAt = Time.time + RefreshSeconds; Gather(); }
        }

        // performance pass (2026-12-12): gathered into reused lists (no arrays every refresh); disabled renderers too, as a
        // plume or lamp may switch on between refreshes
        readonly List<Renderer> scratch = new List<Renderer>(256), kept = new List<Renderer>(512);
        void Gather()
        {
            gather.Clear();
            aircraft.GetComponentsInChildren(false, scratch); foreach (var r in scratch) gather.Add(r);
            if (fParts?.GetValue(aircraft) is IEnumerable parts)
                foreach (var p in parts)
                {
                    if (!(p is Component c) || !c) continue;
                    if (A55BCompat.PartDetached(c)) continue;   // debris is no longer the aircraft
                    c.GetComponentsInChildren(false, scratch); foreach (var r in scratch) gather.Add(r);
                }
            kept.Clear(); kept.AddRange(gather); gather.Clear(); scratch.Clear();
        }

        void Begin(ScriptableRenderContext context, Camera cam)
        {
            if (!active || cam != camera) return;
            hidden.Clear();
            foreach (var r in kept) if (r && !r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        }

        void End(ScriptableRenderContext context, Camera cam)
        {
            if (hidden.Count == 0 || cam != camera) return;
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }

        public void Dispose()
        {
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
            if (!hooked) return;
            RenderPipelineManager.beginCameraRendering -= Begin; RenderPipelineManager.endCameraRendering -= End; hooked = false;
        }
    }
}

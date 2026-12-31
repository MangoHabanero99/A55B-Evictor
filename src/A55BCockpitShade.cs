// No screen-space ambient occlusion while looking from this cockpit (pilot, 2026-12-22: "cockpit lighting seems to change a lot when i
// look around, pls fix"). The game's main renderer darkens every surface by what stands within 2.5 m of it on the screen. This cockpit is
// drawn by the main camera and is 0.8 m wide, so the same spot of wall came out anywhere from 77 % down to 33 % of its brightness, by the
// direction of the camera alone (outputs/a55b-view-test). The renderer feature is switched off on entering the cockpit view and on again
// on leaving it, as A55BCockpitShadows does with the shadow cascades; a feature that was off already stays off.
// Reached by reflection, no patch; nothing is logged but one line if the renderer's list is not there.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace A55BEvictor
{
    internal static class A55BCockpitShade
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Effect = "ScreenSpaceAmbientOcclusion";
        static object owner; static readonly A55BTries tries = new A55BTries(); static RenderPipelineAsset seen;
        static readonly List<UnityEngine.Object> switched = new List<UnityEngine.Object>(); static MethodInfo setActive; static PropertyInfo isActive;

        internal static void Keep(object who, bool inCockpit)
        {
            if (!inCockpit) { Release(who); return; }
            if (tries.Resting) return;
            var asset = GraphicsSettings.currentRenderPipeline; if (!asset) return;
            if (owner != null && ReferenceEquals(asset, seen)) { owner = who; return; }
            try
            {
                if (owner != null) Back();       // the graphics menu changed the pipeline
                seen = asset; owner = who;
                var list = FastRead.Up(asset.GetType(), "m_RendererDataList")?.GetValue(asset) as IList ?? throw new Exception("no renderer list");
                foreach (var data in list)
                {
                    if (!(data is UnityEngine.Object o) || !o || !(FastRead.Up(o.GetType(), "m_RendererFeatures")?.GetValue(o) is IList features)) continue;
                    foreach (var f in features)
                    {
                        var feature = f as UnityEngine.Object; if (!feature || feature.GetType().Name != Effect) continue;
                        if (setActive == null) { setActive = feature.GetType().GetMethod("SetActive", Any, null, new[] { typeof(bool) }, null) ?? throw new Exception("no SetActive"); isActive = feature.GetType().GetProperty("isActive", Any) ?? throw new Exception("no isActive"); }
                        if (!(bool)isActive.GetValue(feature, null) || switched.Contains(feature)) continue;
                        setActive.Invoke(feature, new object[] { false }); switched.Add(feature);
                    }
                }
            }
            catch (Exception e) { Back(); owner = null; tries.Failed("A-55B: the cockpit keeps the game's screen shading: " + e.Message); }
        }

        internal static void Release(object who) { if (owner == null || !ReferenceEquals(owner, who)) return; owner = null; Back(); }

        static void Back()
        {
            foreach (var f in switched) if (f) try { setActive.Invoke(f, new object[] { true }); } catch (Exception) { }
            switched.Clear();
        }
    }
}

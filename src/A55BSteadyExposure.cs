// A steady picture while looking round in this cockpit (pilot, 2026-12-22: "cockpit lighting seems to change a lot when i look around,
// pls fix"). The game (0.35, ExposureController.UpdateExposure, once a frame) lowers the whole picture's exposure while the sun is within
// 60 degrees of where the camera looks, and takes up to four seconds to raise it again. While the player sits in this cockpit the
// exposure is held at what the game sets for the daylight alone (the same formula without the sun in view), so turning the head changes
// nothing. Any other bright light alive (explosions, LightAnimation) leaves the game's own exposure as it is, so a nuclear flash still
// dims the picture. Read and written by reflection, no patch; outside this cockpit the game carries on from the value that stands.
// Nothing is logged but one line if the game's members are not there.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BSteadyExposure
    {
        const float SettleSeconds = .6f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool looked; static readonly A55BTries tries = new A55BTries(); static FieldInfo fAdjust, fLights, fPost, fMin, fMax, fSense; static MethodInfo mAmbient; static Type tCamera, tLevel;
        static object parameter; static Func<float> get; static Action<float> set; static Func<float> ambient; static UnityEngine.Object camera, level;
        static float held, speed, nextFind; static bool holding;

        internal static void Keep(bool inCockpit)
        {
            if (tries.Resting) return;
            if (!inCockpit) { holding = false; return; }
            try
            {
                if (!looked) Look();
                if (!Bind()) { holding = false; return; }
                if (OtherLights()) { holding = false; return; }        // an explosion: the game's own exposure
                float lo = FastRead.Float(fMin, camera), hi = FastRead.Float(fMax, camera), sense = FastRead.Float(fSense, camera, 1f);
                if (sense <= 0f) return;
                float target = Mathf.LerpUnclamped(hi, lo, ambient() / sense);
                if (float.IsNaN(target)) return;
                if (!holding) { holding = true; held = get(); speed = 0f; }
                held = Mathf.SmoothDamp(held, target, ref speed, SettleSeconds, 10f, Time.unscaledDeltaTime);
                set(held); tries.Worked();
            }
            catch (Exception e) { looked = holding = false; tries.Failed("A-55B: the cockpit picture's exposure stays the game's: " + e.Message); }
        }

        static void Look()
        {
            looked = true;
            var t = Type.GetType("ExposureController, Assembly-CSharp") ?? throw new Exception("no ExposureController");
            fAdjust = t.GetField("colorAdjustments", Any) ?? throw new Exception("no colorAdjustments"); fLights = t.GetField("brightLights", Any) ?? throw new Exception("no brightLights");
            tCamera = Type.GetType("CameraStateManager, Assembly-CSharp") ?? throw new Exception("no CameraStateManager"); tLevel = Type.GetType("LevelInfo, Assembly-CSharp") ?? throw new Exception("no LevelInfo");
            fMin = FastRead.Up(tCamera, "minExposure"); fMax = FastRead.Up(tCamera, "maxExposure"); fSense = FastRead.Up(tCamera, "lightSensitivity"); mAmbient = tLevel.GetMethod("GetAmbientLight", Any, null, Type.EmptyTypes, null);
            if (fMin == null || fMax == null || fSense == null || mAmbient == null) throw new Exception("the exposure's settings were not found");
        }

        // the scene's own objects: found again after a scene change
        static bool Bind()
        {
            var adjust = fAdjust.GetValue(null) as UnityEngine.Object; if (!adjust) return false;
            if (fPost == null) fPost = FastRead.Up(adjust.GetType(), "postExposure") ?? throw new Exception("no postExposure");
            var p = FastRead.Object(fPost, adjust); if (p == null) return false;
            if (!ReferenceEquals(p, parameter))
            {
                var v = p.GetType().GetProperty("value", Any | BindingFlags.FlattenHierarchy) ?? throw new Exception("no value");
                get = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), p, v.GetGetMethod(true)); set = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), p, v.GetSetMethod(true)); parameter = p; holding = false;
            }
            if (!camera || !level)
            {
                if (Time.unscaledTime < nextFind) return false;
                nextFind = Time.unscaledTime + 1f; camera = A55BCompat.Single(tCamera); level = A55BCompat.Single(tLevel);
                if (level) ambient = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), level, mAmbient);
            }
            return camera && level && ambient != null;
        }

        static bool OtherLights()
        {
            if (!(FastRead.Object(fLights, null) is IList all)) return false;
            for (int i = 0; i < all.Count; i++) if (all[i] is Light l && l && l.type != LightType.Directional && l.isActiveAndEnabled && l.intensity > 0f) return true;
            return false;
        }
    }
}

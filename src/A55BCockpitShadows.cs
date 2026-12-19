// A-55B daytime cockpit shadow flicker fix (2026-12-15, ported from SB-3's SuperBuccaneerViewFixes.CockpitShadows).
// Our cockpit is drawn by the main camera (stock cockpits use the separate cockpit camera), so its sun shadows come from
// the main camera's cascades: URP shadow distance 2000 m, 3 cascades, first split 5 % (~100 m first cascade -> ~10 cm
// texels with normal bias 0), causing sun shadow edges and self-shadowing in the cockpit to crawl and flicker in daylight.
// While the main camera is in this cockpit, a NearCascadeMetres (4 m) first cascade is inserted ahead of the player's
// cascades (giving ~4 mm texels in the cockpit), and the player's values are restored on leaving (unless the game changed
// them in the meantime).
// 2026-12-18 (code review, pilot approved): what we applied is recognised by cascade count and splits only, never by the
// shadow distance: the game's chase and orbit views rewrite URP shadowDistance on entering (CameraChaseState /
// CameraOrbitState.EnterState) and set 2000 back on leaving, so a distance test made the restore fail and the next cockpit
// entry saved our own near cascade as the player's. The player's values are restored whenever this aircraft applied them and
// they still stand; values that are our own are never saved as the player's. Only the graphics menu (GraphicsHelper
// .SetShadowDistance) writes count and splits, and a change from there is taken as the player's new values.
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace A55BEvictor
{
    internal static class A55BCockpitShadows
    {
        public const float NearCascadeMetres = 4f;
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static bool lookupDone;
        static FieldInfo fCount, f2, f3, f4;
        static PropertyInfo pDistance;
        static object owner;
        static bool haveSaved;
        static int savedCount;
        static float saved2;
        static Vector2 saved3;
        static Vector3 saved4;
        static int appliedCount;
        static Vector3 appliedSplits;

        static UnityEngine.Object Asset()
        {
            var asset = GraphicsSettings.currentRenderPipeline;
            if (!asset) return null;
            if (!lookupDone)
            {
                lookupDone = true;
                var t = asset.GetType();
                fCount = t.GetField("m_ShadowCascadeCount", Inst);
                f2 = t.GetField("m_Cascade2Split", Inst);
                f3 = t.GetField("m_Cascade3Split", Inst);
                f4 = t.GetField("m_Cascade4Split", Inst);
                pDistance = t.GetProperty("shadowDistance");
                if (fCount == null || f2 == null || f3 == null || f4 == null)
                    Debug.LogWarning("[A-55B] cockpit shadows: URP cascade fields not found; near cascade inactive.");
            }
            return fCount == null || f2 == null || f3 == null || f4 == null ? null : asset;
        }

        static float Distance(UnityEngine.Object asset) =>
            pDistance?.GetValue(asset, null) is float d ? d : 0f;

        static Vector3 Splits(UnityEngine.Object a, int count) =>
            count == 2 ? new Vector3((float)f2.GetValue(a), 0, 0) :
            count == 3 ? (Vector3)(Vector2)f3.GetValue(a) :
            count == 4 ? (Vector3)f4.GetValue(a) : Vector3.zero;

        // our near cascade is in place (count and splits as we wrote them; the distance is not compared)
        static bool IsApplied(UnityEngine.Object a)
        {
            if (appliedCount == 0) return false;
            int count = (int)fCount.GetValue(a);
            return count == appliedCount && Splits(a, count) == appliedSplits;
        }

        public static void Keep(object who, bool inCockpit)
        {
            if (!inCockpit) { Release(who); return; }
            var a = Asset();
            if (!a) return;
            if (IsApplied(a))
            {
                // ours stand (this aircraft's, another A-55B's, or left over from a restore that could not run): keep them and
                // the saved player's values; never save our own values as the player's
                if (haveSaved) { owner = who; return; }
            }
            float d = Distance(a);
            if (d <= NearCascadeMetres * 4f) return;
            if (!IsApplied(a))
            {
                // the values standing now are the player's (we always restore ours, or the graphics menu changed them)
                savedCount = (int)fCount.GetValue(a);
                saved2 = (float)f2.GetValue(a);
                saved3 = (Vector2)f3.GetValue(a);
                saved4 = (Vector3)f4.GetValue(a);
                haveSaved = true;
            }
            float x = NearCascadeMetres / d;
            int count;
            Vector3 s;
            switch (savedCount)
            {
                case 1: count = 2; s = new Vector3(x, 0, 0); break;
                case 2: count = 3; s = new Vector3(x, Mathf.Max(saved2, x * 1.5f), 0); break;
                case 3: count = 4; s = new Vector3(x, Mathf.Max(saved3.x, x * 1.5f), Mathf.Max(saved3.y, x * 2.25f)); break;
                default: count = 4; s = new Vector3(x, Mathf.Max(saved4.y, x * 1.5f), Mathf.Max(saved4.z, x * 2.25f)); break;
            }
            fCount.SetValue(a, count);
            if (count == 2) f2.SetValue(a, s.x);
            else if (count == 3) f3.SetValue(a, new Vector2(s.x, s.y));
            else f4.SetValue(a, s);
            appliedCount = count;
            appliedSplits = count == 2 ? new Vector3(s.x, 0, 0) : count == 3 ? new Vector3(s.x, s.y, 0) : s;
            owner = who;
        }

        public static void Release(object who)
        {
            if (owner == null || !ReferenceEquals(owner, who)) return;
            owner = null;
            var a = Asset();
            if (!a || !haveSaved || !IsApplied(a)) return;   // the graphics menu replaced ours: its values stay
            fCount.SetValue(a, savedCount);
            f2.SetValue(a, saved2);
            f3.SetValue(a, saved3);
            f4.SetValue(a, saved4);
        }
    }
}

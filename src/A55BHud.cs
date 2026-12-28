// The A-55B's own HUD (pilot, 2026-12-24: "Ensure our HUD is coded like stock planes are but for our own plane, along with the added wing
// sweep icon and TFR indicator"). Players sometimes saw the AB-4's wing-sweep icon: our parameters pointed at the AB-4's HUD extras, and
// A55BScreens put our art over its gauge after looking for it in the scene, for 20 s at a time and among active objects only. A HUD hidden
// for that long (map open, outside camera, a long wait before the throttle) kept the AB-4's art.
//
// Stock (0.35 IL): each aircraft's AircraftParameters name two HUD prefabs of its own, HUDExtras (flat HUD) and physicalHUDExtras (3D HUD).
// Aircraft.SetupLocalPlayerAndUI instantiates both for the local pilot. Ours does the same now: at load, before any spawn, the plugin makes
// the A-55B a prefab of each kind and names them in its parameters; the game does the rest. Nothing is searched for.
//  - They are copies, made in the player's game, of the AB-4's extras (the stock HUD of a swing-wing aircraft with reheat), so nothing of the
//    game's is shipped and a game update to its HUD reaches ours. The AB-4's own prefabs are not touched.
//  - Flat: our wing and body sprites are in the prefab's gauge. 3D: its art takes a property block, which a prefab cannot keep, so the
//    AB-4's art is off in ours from the moment it exists (stockArt) and A55BScreens draws ours on the gauge the first frame it shows.
//  - The stall warning's angle is set in the prefab (StallDeg).
//  - The fuel number waits for the tanks (pilot, 2026-12-24: "Why does fuel gauge show 0% briefly before going to the right amount?"). A tank wakes empty
//    and is filled at the end of the spawn, and the gauge reads 4 times a second (3D; the flat one once), its number later still: the 3D gauge
//    notes a level it was not allowed to write yet, and then writes nothing until the level changes.
//  - The live parts (actual sweep, MAX, limit sector, TFR line) are A55BScreens' (HudFrame), which gets the gauge from Live below.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    // On the root of each of our HUD prefabs, and so on every HUD the game makes from them. Added at run time only (never in the bundle).
    [DefaultExecutionOrder(90)]   // after the game's gauges (HUDAppManager.Update, PhysicalHUDAppManager.LateUpdate at 4)
    public sealed class A55BHudExtras : MonoBehaviour
    {
        public Component gauge;            // the prefab's wing gauge: WingAngleGauge or PhysicalWingAngleGauge
        public bool physical;              // the 3D HUD's
        public MeshRenderer[] stockArt;    // 3D: the AB-4's art on that gauge, never drawn on ours
        public Component fuelGauge, fuelReading;   // FuelGauge or PhysicalFuelGauge and its number (TextMeshPro)
        [NonSerialized] internal bool taken;   // A55BScreens has put our live parts on it
        const float FuelWait = 3f;         // s of HUD time at most: then the number shows whatever it says
        float waited; FieldInfo fShown, fRead, fRatio; Func<float> level; PropertyInfo text;
        internal static readonly List<A55BHudExtras> Live = new List<A55BHudExtras>();

        void Awake()
        {
            Live.Add(this);
            if (stockArt != null) foreach (var r in stockArt) if (r) r.forceRenderingOff = true;
            HideFuel(true);
        }
        void HideFuel(bool hide)
        {
            if (!fuelReading) return;
            if (physical) { var r = fuelReading.GetComponent<MeshRenderer>(); if (r) r.forceRenderingOff = hide; }
            else { var c = fuelReading.GetComponent("CanvasRenderer"); if (c) c.GetType().GetMethod("SetAlpha").Invoke(c, new object[] { hide ? 0f : 1f }); }      // the UI module is not among our references
        }
        // runs while the HUD shows, until the number agrees with the tanks: has the gauge read again each frame, then lets the number be seen
        void LateUpdate()
        {
            bool done; try { done = FuelShown(); } catch (Exception) { done = true; }
            if (!done && (waited += Time.unscaledDeltaTime) < FuelWait) { HideFuel(true); return; }
            HideFuel(false); enabled = false;
        }
        bool FuelShown()
        {
            if (!fuelGauge || !fuelReading) return true;
            var gt = fuelGauge.GetType();
            if (level == null)
            {
                if (!(A55BCompat.Fld(gt, "aircraft")?.GetValue(fuelGauge) is Component of) || !of) return false;   // the game has not set it up yet
                level = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), of, of.GetType().GetMethod("GetFuelLevel", Type.EmptyTypes));
                fRead = A55BCompat.Fld(gt, physical ? "lastReadingTime" : "lastReading"); fRatio = physical ? A55BCompat.Fld(gt, "lastFuelRatio") : null; fShown = physical ? A55BCompat.Fld(gt, "lastFuelPercent") : null;
                text = fuelReading.GetType().GetProperty("text");
            }
            float now = level(); if (now <= 0f) return false;
            int shown = physical ? (int)fShown.GetValue(fuelGauge) : int.TryParse(((string)text.GetValue(fuelReading)).TrimEnd('%'), out int n) ? n : -1;
            if (Mathf.Abs(shown - now * 100f) <= 1f) return true;
            fRead.SetValue(fuelGauge, -100f); fRatio?.SetValue(fuelGauge, -1f);
            return false;
        }
        void OnDestroy() => Live.Remove(this);
    }

    public static class A55BHud
    {
        // the two HUD prefabs, one line each: the AircraftParameters field, the wing gauge's, the angle-of-attack display's and the fuel gauge's types, 3D or flat
        static readonly (string field, string gauge, string aoa, string fuel, bool physical)[] Kinds =
        {
            ("HUDExtras", "WingAngleGauge", "AoADisplay", "FuelGauge", false),
            ("physicalHUDExtras", "NuclearOption.PhysicalHUD.PhysicalWingAngleGauge", "NuclearOption.PhysicalHUD.PhysicalAoADisplay", "NuclearOption.PhysicalHUD.PhysicalFuelGauge", true),
        };

        // Stall warning (pilot, 2026-12-17: "I think the stall warning triggers too easily on turns?"). The HUD's angle-of-attack display sounds
        // the horn and flashes STALL above its hornThreshold, a number on the HUD prefab: 15 deg on the AB-4's, as on every stock bomber and
        // trainer; the fighters have 30. Our wing's lift peaks at 17 deg (CLmax 1.30) and a hard turn near corner speed rides at 15-17 deg, so
        // ours warns just past the peak. The number's red end (gradientMax) sits there too.
        public const float StallDeg = 18f;

        // where prefabs made at run time are kept: inactive, so nothing on it wakes or draws, and kept through scene changes (A55BPackStacks uses it too)
        static Transform holder;
        internal static Transform Shelf()
        {
            if (holder) return holder;
            var h = new GameObject("A-55B prefabs"); h.SetActive(false); holder = h.transform;
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(h);
            return holder;
        }
        static readonly Dictionary<GameObject, GameObject> made = new Dictionary<GameObject, GameObject>();   // stock prefab -> ours

        /// <summary>Gives the A-55B's parameters its own HUD prefabs; true when there is nothing left to do (a plugin job, before any spawn).</summary>
        internal static bool GiveOwn()
        {
            if (!A55BCompat.FillPhysicalHudExtras()) return false;   // our parameters name no 3D HUD: the source is found here
            var definition = A55BCompat.AircraftBy("jsonKey", A55BCompat.JsonKey);
            var parameters = Value(definition, "aircraftParameters"); var prefab = Value(definition, "unitPrefab") as GameObject;
            if (!(parameters is UnityEngine.Object p) || !p || !prefab) return false;
            var screens = prefab.GetComponentInChildren<A55BScreens>(true); if (!screens) throw new Exception("the aircraft has no A55BScreens");
            bool all = true;
            foreach (var k in Kinds)
            {
                var field = A55BCompat.Fld(parameters.GetType(), k.field); if (field == null) continue;   // not in this game version
                var stock = field.GetValue(parameters) as GameObject;
                if (!stock) { all &= k.physical; continue; }   // flat: not patched in yet; 3D: none found (logged there)
                if (stock.GetComponent<A55BHudExtras>()) continue;
                if (!made.TryGetValue(stock, out var ours) || !ours) made[stock] = ours = Make(stock, k.physical, screens, SweepAngle(prefab, "displayAngleMin"), SweepAngle(prefab, "displayAngleMax"));
                field.SetValue(parameters, ours);
            }
            return all;
        }

        /// <summary>Our prefab of one kind, from the stock extras.</summary>
        public static GameObject Make(GameObject stock, bool physical, A55BScreens screens, float spreadAngle, float sweptAngle)
        {
            var kind = Kinds.First(k => k.physical == physical);
            var ours = UnityEngine.Object.Instantiate(stock, Shelf(), false);
            try
            {
                ours.name = physical ? "A55B_PhysicalHUDExtras" : "A55B_HUDExtras";
                var gauge = ours.GetComponentInChildren(GameType(kind.gauge), true); if (!gauge) throw new Exception(stock.name + " has no " + kind.gauge);
                var mark = ours.AddComponent<A55BHudExtras>(); mark.gauge = gauge; mark.physical = physical;
                if (physical) mark.stockArt = gauge.GetComponentsInChildren<MeshRenderer>(true).Where(r => !A55BScreens.IsText(r)).ToArray();
                else if (!screens.GaugeArt(gauge, spreadAngle, sweptAngle)) throw new Exception(kind.gauge + " is not laid out as expected");
                mark.fuelGauge = ours.GetComponentInChildren(GameType(kind.fuel), true); if (mark.fuelGauge) mark.fuelReading = Value(mark.fuelGauge, "fuelReading") as Component;
                foreach (var aoa in ours.GetComponentsInChildren(GameType(kind.aoa), true))
                    foreach (var n in new[] { "hornThreshold", "gradientMax" })
                        if (A55BCompat.Fld(aoa.GetType(), n) is FieldInfo f && f.FieldType == typeof(float)) f.SetValue(aoa, StallDeg);
                return ours;
            }
            catch
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(ours); else UnityEngine.Object.DestroyImmediate(ours);
                throw;
            }
        }

        static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp") ?? throw new Exception("the game has no " + name);
        static object Value(object o, string field) => o == null ? null : A55BCompat.Fld(o.GetType(), field)?.GetValue(o);
        // the leading edge's sweep, wings spread (our wing art is drawn that way, and the gauge turns it by the whole angle) or swept
        static float SweepAngle(GameObject prefab, string which)
        {
            var wing = prefab.GetComponentInChildren(GameType("SwingWingController"), true);
            return wing && Value(wing, which) is float a ? a : throw new Exception("the aircraft has no swing wing");
        }
    }
}

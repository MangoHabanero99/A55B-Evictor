// Puts the sharp pages (A55BPanels.cs) over the big screens once they are bound, and reads the game for them. The canvas screens stay
// underneath, working: they show through while the game boots, and again if the pages cannot be drawn. The pages hide outside the
// cockpit view, during the boot and once the nose has failed (the game's blue screen); the radar's also behind the camera picture.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        // where each page lies: the glass's centre, just over it (+x the reader's right, +y up, +z into the dash), and the glass's size (m); the builder
        public Transform centreAnchor, enginesAnchor, healthAnchor, mapAnchor; public Vector2 centreSize, enginesSize, healthSize, mapSize;

        const float PageWordsEvery = .05f, DialGlide = 18f;      // as the SB-3's master page
        // the drawing's fills on the health screen (the drawing itself is unchanged), as the SB-3's: dim green, then amber to red; red from 30 HP
        static readonly Color PartSound = new Color(.07f, .24f, .13f), PartLight = new Color(.42f, .33f, .07f), PartWorse = new Color(.85f, .55f, .1f), PartSevere = new Color(.9f, .1f, .08f);
        A55BEnginePanel enginePanel; A55BStoresPanel storesPanel; A55BRadarPanel radarPanel; readonly List<A55BPage> pages = new List<A55BPage>(); int pagesTheme; float nextPageWords;
        readonly Func<string>[] readThrust = new Func<string>[2], readRpm = new Func<string>[2], readState = new Func<string>[2]; System.Reflection.FieldInfo fThrottleInput; object throttleInputs;

        /// <summary>The player's setting (evictor.a55b.cfg, "Cockpit / Display look"): true leaves the big screens in the default look. Taken at once.</summary>
        public static bool DefaultLook;
        bool pagesDefault;

        // The pilot has ejected: the game has taken its tac screen away and nothing feeds the screens any more. The pages stay as they were
        // last drawn, in the cockpit view only, until the aircraft goes (OnDestroy) or a new tac screen is set up (PagesSetup).
        bool lost;
        // The game's own panels on our canvas outlive its tac screen: switched off, so none goes on reading the wreck (pilot, 2026-12-25: errors
        // flooded the log while they stayed in the cockpit after ejecting; the log of that flight was gone, so the source is not proven)
        void FreezeGameParts()
        {
            if (!canvasGo) return;
            foreach (var b in canvasGo.GetComponentsInChildren<MonoBehaviour>(true)) if (b && b.GetType().Assembly.GetName().Name == "Assembly-CSharp") b.enabled = false;
        }
        void LostFrame()
        {
            bool inCockpit = aircraft && A55BView.CockpitView(aircraft);
            if (ourCam && ourCam.enabled != inCockpit) ourCam.enabled = inCockpit;
            foreach (var p in pages) if (p.root) { bool show = inCockpit && !broken; if (p.root.gameObject.activeSelf != show) p.root.gameObject.SetActive(show); }
        }

        void PagesSetup()
        {
            PagesOff();     // set up again after the game made its tac screen anew
            lost = false; pagesDefault = DefaultLook; if (DefaultLook) return;     // the player's setting: the screens' own look underneath
            try
            {
                var look = GetComponent<A55BTelemetry>(); if (!look || !centreAnchor || !enginesAnchor || !healthAnchor) throw new Exception("not wired");
                Material text = look.textMaterial, line = look.lineMaterial;
                // the engines' numbers, as the game writes them on its own panels
                var tele = new List<Component>(); foreach (var c in canvasGo.GetComponentsInChildren<Component>(true)) if (c && c.GetType().Name == "EngineTelemetry") tele.Add(c);
                foreach (var c in tele)
                {
                    int e = Get(c, "engineName") as string == "engine1" ? 0 : Get(c, "engineName") as string == "engine2" ? 1 : -1; if (e < 0) continue;
                    readThrust[e] = Getter<string>(Get(Get(c, "thrustGauge"), "reading"), "text"); readRpm[e] = Getter<string>(Get(Get(c, "rpmGauge"), "reading"), "text"); readState[e] = Getter<string>(Get(c, "statusDisplay"), "text");
                }
                for (int e = 0; e < 2; e++) if (readThrust[e] == null || readRpm[e] == null || readState[e] == null) throw new Exception("engine " + (e + 1) + "'s readings not found");
                throttleInputs = Get(aircraft, "controlInputs"); fThrottleInput = throttleInputs == null ? null : Up(throttleInputs.GetType(), "throttle"); if (fThrottleInput == null) throw new Exception("throttle not found");
                enginePanel = new A55BEnginePanel(enginesAnchor, enginesSize, text, line, ReheatFrom()); pages.Add(enginePanel.page);
                storesPanel = new A55BStoresPanel(healthAnchor, healthSize, text, line, HealthDrawing, StoresFrame, hardpointMarks, stationOf, stationNames); pages.Add(storesPanel.page);
                // the radar's rings lie on the game's own scale: its contact layer's edge is 40 km (tac screen prefab: four rings, 10 km apart)
                var radar = Named(regCentre, "Radar"); var icons = radar ? Named(radar, "IconLayer") as RectTransform : null; if (!icons) throw new Exception("the radar's contact layer not found");
                Vector2 mid = regCentre.InverseTransformPoint(icons.TransformPoint(icons.rect.center)), edge = regCentre.InverseTransformPoint(icons.TransformPoint(new Vector3(icons.rect.xMax, icons.rect.center.y)));
                float mm = centreSize.x * 1000f / regCentre.sizeDelta.x;
                radarPanel = new A55BRadarPanel(centreAnchor, centreSize, text, line, new Vector2(mid.x, -mid.y) * mm, (edge - mid).magnitude * mm); pages.Add(radarPanel.page);
                if (mapAnchor && mapSize.y > 0f) pages.Add(new A55BLowerFrame(mapAnchor, mapSize, look.size.y, text, line).page);
                foreach (var p in pages) p.root.gameObject.SetActive(false);
                PlainRadar(radar);
            }
            catch (Exception e) { PagesOff(); Debug.LogWarning("A55BScreens: the new pages are not drawn, the screens keep their old look: " + e.Message); }
        }
        // the throttle at which the first reheat stage lights (Afterburner.throttleStart)
        float ReheatFrom()
        {
            float from = 1f;      // the aircraft's own list: the engines leave the root when their physics start
            if (aircraft && Get(aircraft, "nozzles") is Component[] all) foreach (var n in all) if (n && Get(n, "afterburners") is Array stages) foreach (var s in stages) if (Get(s, "throttleStart") is float t && t > .1f) from = Mathf.Min(from, t);
            return from < 1f ? from : .9f;
        }
        // the game's ring picture and range numbers off: drawn sharp on our page
        readonly List<Action> radarBack = new List<Action>();       // gives them back when the pages go (PagesOff)
        void PlainRadar(Transform radar)
        {
            var mask = radar.GetComponent("Mask");
            foreach (var c in radar.GetComponents<Component>()) if (c is Behaviour b && c.GetType().Name == "Image") { if (mask) { SetRaw(mask, "showMaskGraphic", false); radarBack.Add(() => { if (mask) SetRaw(mask, "showMaskGraphic", true); }); } else Off(b); }
            foreach (Transform t in radar) if (t.name.StartsWith("range", StringComparison.Ordinal)) foreach (var c in t.GetComponents<Component>()) if (c is Behaviour b && c.GetType().Name.StartsWith("Text", StringComparison.Ordinal)) Off(b);
            void Off(Behaviour b) { if (!b.enabled) return; b.enabled = false; radarBack.Add(() => { if (b) b.enabled = true; }); }
        }
        void PagesOff() { foreach (var back in radarBack) back(); radarBack.Clear(); foreach (var p in pages) { if (p.root) Destroy(p.root.gameObject); p.Destroy(); } pages.Clear(); enginePanel = null; storesPanel = null; radarPanel = null; }

        static float Read(Func<string> read) => float.TryParse(read().Replace("%", ""), NumberStyles.Float, CultureInfo.CurrentCulture, out float v) ? v : 0f;
        void PagesFrame(bool inCockpit, bool camera)
        {
            if (pages.Count == 0) return;
            try
            {
                bool on = inCockpit && !broken && A55BBoot.Phase(aircraft) == A55BBoot.Ready;
                foreach (var p in pages) { bool show = on && !(camera && p == radarPanel.page); if (p.root.gameObject.activeSelf != show) { p.root.gameObject.SetActive(show); nextPageWords = 0f; } }
                if (!on) return;
                if (pagesTheme != A55BTheme.Version) { pagesTheme = A55BTheme.Version; foreach (var p in pages) p.Repaint(); }
                bool words = Time.time >= nextPageWords; var g = enginePanel;
                g.throttle = FastRead.Float(fThrottleInput, throttleInputs); g.heatShare = EngineHeat(); g.heat = heatNow; g.power = power && getCharge != null ? Mathf.Clamp01(getCharge()) : 0f;
                if (words)
                {
                    nextPageWords = Time.time + PageWordsEvery;
                    for (int e = 0; e < 2; e++) { g.thrust[e] = Read(readThrust[e]); g.thrustShare[e] = Mathf.Clamp01(g.thrust[e] * 1000f / Mathf.Max(1f, engineMaxThrust)); g.rpm[e] = Read(readRpm[e]) / 100f; g.state[e] = readState[e]() ?? "--"; }
                }
                g.Draw(1f - Mathf.Exp(-Time.deltaTime * DialGlide), words);
            }
            catch (Exception e) { PagesOff(); Debug.LogWarning("A55BScreens: the new pages stopped, the screens keep their old look: " + e.Message); }
        }
    }
}

// A-55B cockpit screens (pilot, 2026-12-09: "1. Radar AND Targeting Cam, just like stock. Its a radar when no target select, then
// the targeting cam when one is. 2. [engines, fuel, power] match stock look. 3. Game's map only, always show the map. 4. [health
// and stores] yep. 5. [weapon strip] let's also add the lased target count ... Ensure the screens are all anti-glare").
// Second pass (pilot, first flight of v.140): "left screen of engine info should have ENG 1 horizontal, ENG 2 horizontal below it.
// Then move the fuel and throttle to fit correctly and remove the FUEL: % and TIME as its duplicate and instead add a third bar for
// POWER. Middle screen needs to be resized to fit perfectly. Also targetting camera for middle screen needs rework to fit correctly.
// Right screen is not showing the map. it should be the icon of the plane centered on the screen and the map of the game like when
// you press M" ... "a version of it [the A-55B outline] for the damage panel, and each part that takes damage should be reflect".
//
// Everything is drawn into one texture of ours (a canvas of ours, its own camera), one region per face; the faces show their region.
// The game's own widgets are moved into it from its TacScreen (the AB-4's, spawned by the game's Cockpit for the local pilot):
//   centre:  the game's radar circle (MainPanel/centerArea/Radar, moved whole, so the game keeps drawing contacts on it), fitted to
//            the face's height; the game's target / landing camera windows over it while the game shows them, the whole picture
//            at its own shape (cameraCrop 0) or filling the face and cropped at the sides (1)
//   map:     the game's map (what M shows): its map image, with every map icon the game shows copied at the same place, colour and
//            heading, north up, centred on our aircraft, mapRangeMetres from top to bottom
//   engines: the game's engine panel, one row per engine (title, THRUST, RPM), then three bars: the game's FUEL and THROTTLE and
//            a POWER bar (a copy of the fuel bar, the battery's charge)
//   health:  the damage panel's art (A55BStatus.cs): one fill per damage part over the airframe outline, coloured by hit points,
//            over the game's weapon station list
//   strip:   one long screen under the glare shield (cockpit v.40): FLARES | WEAPON | AMMO | LASER (lased / max)
// Every face is drawn emissive with smoothness and metallic 0 (property block over our "Screen Live" material): no glare.
// Game types by reflection; serialized fields: Unity objects, primitives, Unity structs and arrays only (SB-3 0.11.15).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens : MonoBehaviour
    {
        // Third pass (pilot, second in-game look): map heading-up with our plane fixed pointing forward; engine dials scaled to our
        // thrust; the top strip as three SB-3-style screens (flares | weapon and ammo | laser); the camera picture fills the centre
        // face; the health face's hardpoint squares and stores list; the game's blue screen (GameAssets.BSOD, as its TargetCam shows
        // when its part breaks off) on every face once the nose is gone or below bsodNoseHp; the HUD wing-sweep icon drawn from ours.
        public Renderer centreFace, mapFace, enginesFace, healthFace, stripFace;
        public float centreAspect = 1.11f, mapAspect = .77f, enginesAspect = .77f, healthAspect = 1.07f, stripAspect = 18f;   // face width / height
        // the top screen (master v.98AN, pilot: "make the bottom of the screen flat instead of rounded like the top"): flat bottom, arched
        // top; its UVs are straight in the dash plane, so the lettering lies in the band of this share of the face's height (from the
        // bottom) that the screen fills over its whole width (the builder measures it); above it, under the arch, the glass stays black
        public float stripBand = 1f;
        public float engineMaxThrust = 140000f;              // N, one engine's full reheat: the thrust dials' full scale
        public Vector4[] hardpointMarks = new Vector4[0];    // the health art (0..1 from its top-left): x, y, hardpoint set index, size share (0 = full)
        public Component nosePart; public float bsodNoseHp = 30f;
        public Sprite sweepBody, sweepWing;                  // HUD wing-sweep icon: our port body half and swing wing (line art)
        public Vector4 sweepBodyGeo, sweepWingGeo;           // each: w, h, hinge x, hinge y (px, from the top-left)
        public Vector4 sweepWingTip;                         // the wing art's tip: x, its leading edge's y, its trailing edge's y (px, from the top-left)
        public float sweepPpm = 10f, sweepUnitsPerMetre = 5.4f;   // the art's px per metre; the gauge's units per metre
        public Component cockpit;                            // the game's Cockpit (its tacScreen appears at runtime)
        public Component[] parts = new Component[0];         // the damage parts of the health picture
        public Sprite[] partSprites = new Sprite[0];         // their fills (the damage panel's)
        public Vector4[] partRects = new Vector4[0];         // their rectangles in the square art, 0..1 from its top-left: x0, y0, x1, y1
        public Sprite outline;                               // the airframe outline (the damage panel's)
        public float textEvery = .25f, mapEvery = .05f;      // mapEvery: the map's icons (the map itself follows us every frame)
        public float emission = 1.1f;                        // the faces' glow once they have a picture (the material is dark)
        public float mapRangeMetres = 40000f;                // the map face, top to bottom
        public float mapOwnIcon = .085f;                     // our icon's size, share of the map face's height
        public float cameraCrop = 1f;                        // camera window: 0 = the whole picture (bands), 1 = the face filled (sides cropped)
        public UnityEngine.Object bootVideo;                 // 0.35 boot: our wireframe turntable (a VideoClip, a55b_boot_video.py), set by the builder

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int Size = 2048;                               // our texture, square
        public const int ScreenDepthBits = 16;
        float firstTry = -1f;
        // boxes in our texture (x, y from the top-left, w, h); each region is the largest rectangle of its face's shape in its box
        static readonly Rect BoxCentre = new Rect(0, 0, 1024, 1024), BoxMap = new Rect(1024, 0, 1024, 1024), BoxEng = new Rect(0, 1024, 800, 1024),
                             BoxHealth = new Rect(800, 1024, 1248, 700), BoxStrip = new Rect(800, 1724, 1248, 324);
        // the long top screen: (left, right as shares of its width, title, value)
        static readonly (float x0, float x1, string title, string value)[] StripFields =
            { (.02f, .17f, "FLARES", "flares"), (.20f, .58f, "WEAPON", "weapon"), (.61f, .75f, "AMMO", "ammo"), (.78f, .98f, "LASER", "lased") };
        static readonly Color Green = new Color(.27f, .96f, .53f), Amber = new Color(1f, .75f, .18f), Lost = new Color(.7f, 0f, .25f, .9f);
        // the SB-3's LED screens (draw_overhead_textures.ps1): near-black green glass, bright LED green, dim green titles
        // 2026-12-21: true black and the SB-3 pages' two greens (A55BPage)
        static readonly Color LedGlass = Color.black, LedOn = A55BPage.Bright, LedTitle = A55BPage.Label;
        static readonly Color MarkLoaded = new Color(.27f, .96f, .53f, .95f), MarkEmpty = new Color(1f, .3f, .2f, .95f), MarkNone = new Color(.45f, .5f, .48f, .7f);
        static readonly Color Healthy = new Color(.27f, .96f, .53f, .16f), OutlineTint = A55BPage.Bright;
        const float RedThreshold = 30f;                      // as the damage panel (the stock panels' red at 30 HP)

        bool ready, failed; float nextTry, nextText, nextMap;
        Component tac; Camera tacCam; RenderTexture ourRT; Camera ourCam; GameObject canvasGo;
        GameObject camWindow, landWindow; Component camBackdrop;
        Rect rCentre, rMap, rEng, rHealth, rStrip;
        RectTransform regCentre, regMap;
        MaterialPropertyBlock block;
        Component textTemplate, imageTemplate;
        Component tWpn, tAmmo, tFlr, tFlrTitle, tLsr, tLsrState, tWpnIcon; UnityEngine.Object wpnIconShown;
        // the weapon picture's box: the left WeaponIconShare of the WEAPON field on the name's row (the name takes the rest), the
        // picture inside WeaponIconPad of its edges (shares of the field's width)
        const float WeaponIconShare = .3f, WeaponIconPad = .03f;
        readonly List<Component> markImages = new List<Component>(), markTexts = new List<Component>(), rowLeft = new List<Component>(), rowRight = new List<Component>();
        bool broken; Material bsod;
        readonly List<Component> partImages = new List<Component>();
        Component aircraft, weaponManager, laser, power; Component[] flares = new Component[0];
        FieldInfo fFuelLevel, fLased, fMaxTargets, fHp, fCharge, fMaxCharge; MethodInfo mFlareAmmo;
        RectTransform powerLevel; float powerThickness = 25f; Gradient barGradient;

        static FieldInfo Up(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }
        static FieldInfo UpStatic(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, AnyStatic | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }
        // review fixes (2026-12-18): Get and SetProp look each member up once per type (they walked the type chain on every call);
        // reference fields are read through FastRead. The hot paths use the typed reads and delegates below instead
        static readonly Dictionary<(Type, string), FieldInfo> fieldCache = new Dictionary<(Type, string), FieldInfo>();
        static readonly Dictionary<(Type, string), PropertyInfo> propCache = new Dictionary<(Type, string), PropertyInfo>();
        static FieldInfo CachedField(Type t, string n)
        {
            if (t == null) return null;
            if (!fieldCache.TryGetValue((t, n), out var f)) fieldCache[(t, n)] = f = Up(t, n);
            return f;
        }
        static PropertyInfo CachedProp(Type t, string n)
        {
            if (t == null) return null;
            if (!propCache.TryGetValue((t, n), out var p)) propCache[(t, n)] = p = t.GetProperty(n, Any);
            return p;
        }
        static object Get(object o, string n) { if (o == null) return null; var f = CachedField(o.GetType(), n); if (f != null) return FastRead.Object(f, o); var p = CachedProp(o.GetType(), n); return p?.GetValue(o, null); }
        // (colours on our canvas go on in the player's HUD colour: A55BScreensTheme.cs)
        static void SetProp(object o, string n, object v) => SetRaw(o, n, n == "color" ? Painted(o, v) : v);
        static void SetRaw(object o, string n, object v) { var p = CachedProp(o?.GetType(), n); if (p != null && p.CanWrite) p.SetValue(o, v, null); else CachedField(o?.GetType(), n)?.SetValue(o, v); }
        // typed field reads (no boxing): a reference field, an int field
        static object Ref(object o, string n) => o == null ? null : FastRead.Object(CachedField(o.GetType(), n), o);
        static int IntOf(object o, string n, int fallback = 0) => o == null ? fallback : FastRead.Int(CachedField(o.GetType(), n), o, fallback);
        // a property's getter or setter, or a parameterless method, as a delegate on one object (made once, called every frame)
        static Func<T> Getter<T>(object o, string n)
        {
            var g = CachedProp(o?.GetType(), n)?.GetGetMethod(true);
            if (g == null || g.ReturnType != typeof(T)) return null;
            try { return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), o, g); } catch (Exception) { return null; }
        }
        static Action<T> Setter<T>(object o, string n)
        {
            var s = CachedProp(o?.GetType(), n)?.GetSetMethod(true);
            if (s == null || s.GetParameters().Length != 1 || s.GetParameters()[0].ParameterType != typeof(T)) return null;
            try { return (Action<T>)Delegate.CreateDelegate(typeof(Action<T>), o, s); } catch (Exception) { return null; }
        }
        static Func<T> Call<T>(object o, MethodInfo m)
        {
            if (o == null || m == null || m.GetParameters().Length != 0 || !typeof(T).IsAssignableFrom(m.ReturnType)) return null;
            try { return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), o, m); } catch (Exception) { return null; }
        }
        // whole-degree labels, made once per value ("WING 45°", "MAX 52°")
        static readonly Dictionary<int, string> wingTexts = new Dictionary<int, string>(), maxTexts = new Dictionary<int, string>();
        static int Degrees(float a) => (int)Math.Round(a, MidpointRounding.AwayFromZero);
        static string WingText(int a) { if (!wingTexts.TryGetValue(a, out var s)) wingTexts[a] = s = $"WING {a}°"; return s; }
        static string MaxText(int a) { if (!maxTexts.TryGetValue(a, out var s)) maxTexts[a] = s = $"MAX {a}°"; return s; }
        static Transform Named(Transform root, string n) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
        static Transform Child(Transform t, string n) { foreach (Transform c in t) if (c.name == n) return c; return null; }
        static Component ComponentNamed(Component c, string typeName) { foreach (var x in c.GetComponentsInChildren<Component>(true)) if (x && x.GetType().Name == typeName) return x; return null; }

        void LateUpdate()
        {
            if (!hudLate) { hudLate = gameObject.AddComponent<A55BHudLate>(); hudLate.screens = this; }
            if (bootGate) try { BootGate(); } catch (Exception e) { bootGate = null; Debug.LogWarning("A55BScreens: boot gate stopped: " + e.Message); }
            if (throttleListener != null) try { ThrottleKick(); } catch (Exception e) { StopListeningForThrottle(); Debug.LogWarning("A55BScreens: throttle start stopped: " + e.Message); }
            if (terminals != null) try { BootTerminals(); } catch (Exception e) { terminals = null; Debug.LogWarning("A55BScreens: boot terminals stopped: " + e.Message); }
            if (failed) { if (!blanked) Blank(); return; }
            // Performance pass (2026-12-12): an aircraft that is not the local pilot's never gets the tac screen, so after the first
            // seconds it is looked at every 2 s (was every 0.5 s, re-blanking each time), and blanked once
            // a failed setup takes its camera and texture down and gives the stock tac screen back what it had moved (UndoSetup)
            if (!ready) { if (Time.time >= nextTry) { nextTry = Time.time + (Time.timeSinceLevelLoad - firstTry > 10f ? 2f : .5f); if (firstTry < 0f) firstTry = Time.timeSinceLevelLoad; if (!blanked) Blank(); try { Setup(); } catch (Exception e) { failed = true; UndoSetup(); Debug.LogWarning("A55BScreens: setup failed, screens stay dark: " + e.Message); } } if (lost && !ready) LostFrame(); return; }
            ThemeFrame();
            // our screen camera draws only while the pilot looks from the cockpit (the screens are cockpit renderers, off outside it)
            bool inCockpit = aircraft && A55BView.CockpitView(aircraft);
            if (ourCam && ourCam.enabled != inCockpit) ourCam.enabled = inCockpit;   // also once the nose has failed: it draws the strip
            if (aircraft && !hiderFailed)
                try { (ownHider ??= new A55BOwnAirframeHider(aircraft)).Update(); }
                catch (Exception e) { hiderFailed = true; ownHider?.Dispose(); Debug.LogWarning("A55BScreens: own airframe stays in the targeting camera: " + e.Message); }
            // the game takes its tac screen away once the pilot has ejected (and with the aircraft): the screens keep their last picture
            // (pilot, 2026-12-22: "When I eject, the cockpit switches back to the default look": the pages went and the old look under them showed)
            if (!tacCam || !ourRT) { if (!ourRT) PagesOff(); ready = false; lost = true; LostFrame(); return; }
            if (ourRT.width != ScreensTextureSize()) ResizeScreensTexture();
            // pilot, 2026-12-18: "All screen except the flare/weapon screen at the top should be affected if the nose breaks off or is
            // severly damaged like in stock": once the nose has failed the four big screens keep the blue screen (Break) and the strip
            // carries on
            if (!broken && NoseFailed()) Break();
            if (!broken)
            {
                Show(centreFace, ourRT, Uv(rCentre)); Show(mapFace, ourRT, Uv(rMap));
                Show(enginesFace, ourRT, Uv(rEng)); Show(healthFace, ourRT, Uv(rHealth));
            }
            Show(stripFace, ourRT, Uv(rStrip));
            // the HUD patches: each scene scan (FindObjectsOfType) runs only until its patch is applied, at most HudScanSeconds after
            // it was armed (at setup, on a HUD mode change, or when a patched target has gone: ArmHudScans)
            if (Time.time >= nextTargetCheck) { nextTargetCheck = Time.time + .5f; CheckPatchedTargets(); }
            // the boot hides the physical HUD, and a scan does not find what is hidden: what is still pending gets its time again after it
            bool booting = aircraft && A55BBoot.Phase(aircraft) != A55BBoot.Ready;
            if (hudBooting && !booting && (sweepPending || hornPending || physHornPending || wingPending)) hudScanUntil = Time.time + HudScanSeconds;
            hudBooting = booting;
            bool scanning = Time.time < hudScanUntil;
            if (!sweepDone && sweepPending && scanning && Time.time >= nextSweep) { nextSweep = Time.time + 1f; try { SweepIcon(); } catch (Exception e) { sweepDone = true; Debug.LogWarning("A55BScreens: wing-sweep icon not replaced: " + e.Message); } }
            if (!hornDone && hornPending && scanning && Time.time >= nextHorn) { nextHorn = Time.time + 1f; try { StallHorn(); } catch (Exception e) { hornDone = true; Debug.LogWarning("A55BScreens: stall warning keeps the game's angle: " + e.Message); } }
            if (!physHudDone && Time.time >= nextPhysHud) { nextPhysHud = Time.time + .5f; try { PhysicalHud(); } catch (Exception e) { physHudDone = true; Debug.LogWarning("A55BScreens: physical HUD keeps the game's apps: " + e.Message); } }
            wingFrameDue = physWings.Count > 0;
            if (!physHornDone && physHornPending && scanning && Time.time >= nextPhysHorn) { nextPhysHorn = Time.time + 1f; try { PhysicalStallHorn(); } catch (Exception e) { physHornDone = true; Debug.LogWarning("A55BScreens: physical HUD stall warning keeps the game's angle: " + e.Message); } }
            bool tgt = !broken && camWindow && camWindow.activeInHierarchy, land = !broken && landWindow && landWindow.activeInHierarchy;
            if ((tgt || land) && !camTexFailed) try { CameraTexture(); } catch (Exception e) { camTexFailed = true; Debug.LogWarning("A55BScreens: target camera keeps the game's texture: " + e.Message); }
            if (tgt) FitCameraWindow(camWindow);
            if (land) FitCameraWindow(landWindow);
            if (camBackdrop && camBackdrop.gameObject.activeSelf != (tgt || land)) camBackdrop.gameObject.SetActive(tgt || land);
            // review fixes (2026-12-18): the map, the strip, the readouts and the HEAT dial feed only our canvas, which only our screen
            // camera draws, in the cockpit view; outside it they wait, and are brought up to date at once on entering it
            if (inCockpit && !readoutsViewed) { nextMap = nextStrip = nextText = nextHeatText = 0f; }
            readoutsViewed = inCockpit;
            if (pagesDefault != DefaultLook) PagesSetup();     // the player changed the setting
            PagesFrame(inCockpit, tgt || land);
            if (!inCockpit) return;
            if (Time.time >= nextStrip) { nextStrip = Time.time + StripEvery; StripReadout(); }
            if (broken) return;   // the big screens show the blue screen: nothing to draw on them
            if (!TfrPage())   // the terrain radar takes the map's place while the terrain following is on
            try { if (Time.time >= nextMap) { nextMap = Time.time + mapEvery; MapUpdate(); } else MapFrame(); }
            catch (Exception e) { mapFailed = true; Debug.LogWarning("A55BScreens: map stopped: " + e.Message); }
            if (Time.time >= nextText) { nextText = Time.time + textEvery; Readouts(); }
            if (heatNeedle) UpdateHeat();
        }
        bool readoutsViewed;

        // ---- HUD scan arming
        const float HudScanSeconds = 20f;
        float hudScanUntil, nextTargetCheck; bool hudBooting, sweepPending, hornPending, physHornPending, appsPending, wingPending;
        void ArmHudScans()
        {
            hudScanUntil = Time.time + HudScanSeconds;
            sweepPending = hornPending = physHornPending = appsPending = wingPending = true;
            nextSweep = nextHorn = nextPhysHorn = 0f;
        }

        // ---------------------------------------------------------------- setup (once the game has spawned the local tac screen)
        void Setup()
        {
            if (!cockpit) { failed = true; return; }
            tac = Get(cockpit, "tacScreen") as Component;
            if (!tac) return;                                // not the local pilot's aircraft (yet)
            tacCam = Get(tac, "cam") as Camera;
            var canvas = Get(tac, "canvas") as Component;
            camWindow = Get(tac, "targetCamDisplay") as GameObject; landWindow = Get(tac, "landingCamDisplay") as GameObject;
            if (!tacCam || !canvas) throw new Exception("the game's tac screen has no camera or canvas");
            var ct = canvas.transform; var radar = Named(ct, "Radar");
            // the regions' clipping: RectMask2D from the game's own UI assembly (by name it was not found in game, so nothing clipped:
            // pilot, "map is leaking out the screen": the turned map ran into the centre screen's region)
            foreach (var c in ct.GetComponentsInChildren<Component>(true))
                if (c && c.GetType().Namespace == "UnityEngine.UI") { rectMask = c.GetType().Assembly.GetType("UnityEngine.UI.RectMask2D"); if (rectMask != null) break; }
            if (radar && !Named(radar, "center")) radar = null;  // the radar circle, not the system status line "Radar"
            if (!radar) { var main = Named(ct, "MainPanel"); radar = main ? Named(main, "Radar") : null; }
            if (!radar) throw new Exception("the game's tac screen has no radar circle");

            // our texture, camera and canvas (on the tac screen's UI layer; a camera-space canvas draws only through its own camera)
            // performance pass: a 16-bit depth buffer (was 24: depth plus stencil, 4 bytes a texel); the screens are one camera-space
            // UI canvas, clipped by RectMask2D (no stencil)
            ourRT = NewScreensTexture();
            var camGo = new GameObject("A55B screens camera"); camGo.transform.SetParent(transform, false); camGo.transform.position = new Vector3(0, -5000, 0);
            ourCam = camGo.AddComponent<Camera>();
            ourCam.orthographic = true; ourCam.orthographicSize = Size / 2f; ourCam.clearFlags = CameraClearFlags.SolidColor; ourCam.backgroundColor = Color.black;
            ourCam.cullingMask = 1 << canvas.gameObject.layer; ourCam.nearClipPlane = .1f; ourCam.farClipPlane = 50f; ourCam.targetTexture = ourRT;
            ourCam.allowHDR = false; ourCam.allowMSAA = false; ourCam.depth = tacCam.depth - 1;
            // 0.35: the game's UI renderer, not the full one (its volumetric clouds took this camera's 2048 size and the main view
            // went black; A55BCompat.UseUiRenderer)
            if (!A55BCompat.UseUiRenderer(ourCam, tacCam)) Debug.LogWarning("A55BScreens: URP camera data not found; the screens camera keeps the default renderer.");
            canvasGo = new GameObject("A55B screens canvas"); canvasGo.layer = canvas.gameObject.layer; canvasGo.transform.SetParent(camGo.transform, false); painted.Clear(); paintRoot = canvasGo.transform;
            var cv = canvasGo.AddComponent(canvas.GetType()); ourCanvas = cv;
            SetProp(cv, "renderMode", Enum.ToObject(Get(canvas, "renderMode").GetType(), 1));   // ScreenSpaceCamera
            SetProp(cv, "worldCamera", ourCam); SetProp(cv, "planeDistance", 10f);
            SetProp(cv, "scaleFactor", ourRT.width / (float)Size);   // the layout stays in Size units whatever the texture's pixels
            var croot = (RectTransform)canvasGo.transform;

            rCentre = Fit(BoxCentre, centreAspect); rMap = Fit(BoxMap, mapAspect); rEng = Fit(BoxEng, enginesAspect); rHealth = Fit(BoxHealth, healthAspect); rStrip = Fit(BoxStrip, stripAspect);
            regCentre = Region(croot, "centre", rCentre); regMap = Region(croot, "map", rMap);
            var regEng = Region(croot, "engines", rEng); var regHealth = Region(croot, "health", rHealth); var regStrip = Region(croot, "strip", rStrip);
            textTemplate = FindLeaf(ct, "TextMeshProUGUI"); imageTemplate = FindLeaf(ct, "Image");

            // centre: the radar circle, as tall as the face; the camera windows over it (fitted when shown)
            Keep(radar); Place(radar, regCentre, new Rect(0, 0, 1, 1), .99f);
            camBackdrop = Picture(regCentre, "camera backdrop", null, Vector2.zero, regCentre.sizeDelta, Color.black);   // hides the radar round the picture
            if (camBackdrop) camBackdrop.gameObject.SetActive(false);
            foreach (var w in new[] { camWindow, landWindow }) if (w) { var r = (RectTransform)w.transform; Keep(r); r.SetParent(regCentre, false); SetLayer(r, regCentre.gameObject.layer); r.SetAsLastSibling(); }
            // engines
            bool eng = EnginesPage(ct, regEng);
            // health: the parts picture (its hardpoint squares and the stores boxes come once the weapon manager is found, below)
            var picture = HealthDrawing;
            PartsPicture(regHealth, picture);
            // the top screen (pilot, 2026-12-11: "For the flare, weapon/ammo screen, laser screen, combine it all into one long black
            // screen at the top of the dash that has the same curve as the glare shield"; cockpit v.40): one face, four fields side by
            // side (StripFields), dim rules between them. The face's UVs run along its arch, so the lettering follows the curve
            LedGlassBack(regStrip);
            foreach (var (x0, x1, title, value) in StripFields)
            {
                bool lsr = value == "lased";   // the laser field's title shares its line with the laser state
                var ttl = Title(regStrip, Band(new Rect(x0, .04f, (x1 - x0) * (lsr ? .5f : 1f), .32f)), title);
                if (value == "flares") tFlrTitle = ttl;
                // the WEAPON field's name sits right of the weapon's picture (WeaponIconShare of the field, pilot's sketch)
                float lx0 = value == "weapon" ? x0 + (x1 - x0) * WeaponIconShare : x0;
                var led = Led(regStrip, Band(new Rect(lx0, .34f, x1 - lx0, .62f)), "--");
                if (value == "flares") tFlr = led; else if (value == "weapon") tWpn = led; else if (value == "ammo") tAmmo = led;
                else if (lsr) { tLsr = led; tLsrState = Title(regStrip, Band(new Rect(x0 + (x1 - x0) * .5f, .04f, (x1 - x0) * .5f, .32f)), "--"); }
            }
            // the selected weapon's picture (pilot, 2026-12-17: "find a spot on our weapon / ammo dash to show the image of the weapon
            // (the same image used on the aircraft menu select)"; then, sketched on the strip: picture at the left of the WEAPON field,
            // the name right of it): the menu's picture (WeaponInfo.weaponIcon, as AircraftSelectionMenu.DisplayInfo shows it) in the
            // left WeaponIconShare of the WEAPON field, on the name's row, in the LED green (the menu tints its white silhouettes
            // too), its own shape kept inside WeaponIconPad of the box's edges
            {
                var wf = Array.Find(StripFields, sf => sf.value == "weapon");
                float fw = wf.x1 - wf.x0, pad = WeaponIconPad;
                var box = Band(new Rect(wf.x0 + fw * pad, .34f + .62f * pad * 2f, fw * (WeaponIconShare - 2f * pad), .62f * (1f - pad * 4f)));
                float H = regStrip.sizeDelta.y, Wd = regStrip.sizeDelta.x;
                tWpnIcon = Picture(regStrip, "weapon picture", null, new Vector2(box.x * Wd, -box.y * H), new Vector2(box.width * Wd, box.height * H), LedOn);
                if (tWpnIcon) { SetProp(tWpnIcon, "preserveAspect", true); tWpnIcon.gameObject.SetActive(false); }
            }
            for (int i = 1; i < StripFields.Length; i++)
            {
                float x = (StripFields[i - 1].x1 + StripFields[i].x0) / 2f * regStrip.sizeDelta.x;
                var rr = Band(new Rect(0, .12f, 0, .76f));
                Picture(regStrip, "strip rule", null, new Vector2(x - 1.5f, -regStrip.sizeDelta.y * rr.y), new Vector2(3f, regStrip.sizeDelta.y * rr.height), new Color(LedTitle.r, LedTitle.g, LedTitle.b, .45f));
            }
            // map
            MapSetup();

            // what the readouts read
            aircraft = cockpit ? Get(cockpit, "aircraft") as Component : null; if (!aircraft) aircraft = GetComponent("Aircraft");
            weaponManager = aircraft ? Get(aircraft, "weaponManager") as Component : null; if (!weaponManager) weaponManager = ComponentNamed(this, "WeaponManager");
            var fl = new List<Component>(); foreach (var c in GetComponentsInChildren<Component>(true)) if (c && c.GetType().Name == "FlareEjector") fl.Add(c); flares = fl.ToArray();
            laser = aircraft ? Get(aircraft, "laserDesignator") as Component : null;
            power = aircraft ? Get(aircraft, "powerSupply") as Component : null;
            if (power) { fCharge = Up(power.GetType(), "charge"); fMaxCharge = Up(power.GetType(), "maxCharge"); }
            if (aircraft) fFuelLevel = Up(aircraft.GetType(), "fuelLevel");
            if (flares.Length > 0) mFlareAmmo = flares[0].GetType().GetMethod("GetAmmo", Any, null, Type.EmptyTypes, null);
            flareAmmo = new Func<int>[flares.Length];
            for (int i = 0; i < flares.Length; i++) flareAmmo[i] = Call<int>(flares[i], mFlareAmmo);
            if (power) getCharge = Call<float>(power, power.GetType().GetMethod("GetCharge", Any, null, Type.EmptyTypes, null));
            Stations();
            HardpointSquares(regHealth, picture);
            StoresList(regHealth, StoresFrame);
            ThrustScale(ct);
            string boot;
            try { boot = BootSetup(croot, new[] { regCentre, regMap, regEng, regHealth, regStrip }, regEng); }   // the log on the left (engines) face
            catch (Exception e) { boot = "failed (" + e.Message + ")"; Debug.LogWarning("A55BScreens: 0.35 boot-up " + boot); }   // the success line left in the release log audit (2026-12-18)
            moved.Clear(); layoutsOff.Clear(); madeInStock.Clear();   // set up: nothing to give back
            TfrSetup();
            PagesSetup();
            ArmHudScans();
            ready = true;
            Debug.Log("A55BScreens: bound to the game's tac screen" + (eng ? "" : ", no engine rows") + (masksMissing ? ", regions not clipped" : ""));
        }

        // ---- a failed setup: what it had moved off the game's tac screen goes back, and our camera and texture go
        sealed class Moved { public RectTransform t; public Transform parent; public int sibling; public Vector2 aMin, aMax, pivot, pos, size; public Vector3 scale; public Quaternion rot; public bool active; }
        readonly List<Moved> moved = new List<Moved>(); readonly List<Behaviour> layoutsOff = new List<Behaviour>(); readonly List<GameObject> madeInStock = new List<GameObject>();
        void Keep(Transform t)
        {
            if (!(t is RectTransform r)) return;
            foreach (var m in moved) if (m.t == r) return;
            moved.Add(new Moved { t = r, parent = r.parent, sibling = r.GetSiblingIndex(), aMin = r.anchorMin, aMax = r.anchorMax, pivot = r.pivot, pos = r.anchoredPosition,
                                  size = r.sizeDelta, scale = r.localScale, rot = r.localRotation, active = r.gameObject.activeSelf });
        }
        void UndoSetup()
        {
            try
            {
                for (int i = moved.Count - 1; i >= 0; i--)
                {
                    var m = moved[i]; if (!m.t) continue;
                    if (m.parent) m.t.SetParent(m.parent, false);
                    m.t.anchorMin = m.aMin; m.t.anchorMax = m.aMax; m.t.pivot = m.pivot; m.t.anchoredPosition = m.pos; m.t.sizeDelta = m.size;
                    m.t.localScale = m.scale; m.t.localRotation = m.rot; m.t.SetSiblingIndex(m.sibling);
                    if (m.t.gameObject.activeSelf != m.active) m.t.gameObject.SetActive(m.active);
                }
                foreach (var b in layoutsOff) if (b) b.enabled = true;
                foreach (var go in madeInStock) if (go) Destroy(go);
            }
            catch (Exception) { }
            moved.Clear(); layoutsOff.Clear(); madeInStock.Clear();
            if (ourCam) { ourCam.enabled = false; Destroy(ourCam.gameObject); }   // the canvas is its child
            ourCam = null; canvasGo = null; ourCanvas = null;
            if (ourRT) { ourRT.Release(); Destroy(ourRT); }
            ourRT = null;
        }

        // ---------------------------------------------------------------- 0.35 boot-up (A55BBoot)
        // The game's BootHandler, its UI on our canvas, in the stock Ifrit's style (2026-12-17): a black bar over the centre face with
        // the white title in a thin white box, our wireframe video above, white bottom-anchored text, all inactive until the handler
        // shows them; its boot screens are our five faces (a CanvasGroup on each region, faded and pulsed on by the handler). The
        // AB-4 tac screen's own handler is taken over when it has one (its sounds kept, its video hidden: ours replaces it);
        // otherwise one is added, with a TacScreenAudioSource if none is registered.
        // Its Start (next frame for one we add) decides whether this spawn boots at all (local, landed, cockpit camera).
        // layout, third pass (pilot, 2026-12-17: "the main screen is just the digital model made bigger and centered and the screen on
        // the left has the text lines as it boots up"): the centre face shows only the wireframe, as large as fits; the left (engines)
        // face carries the title box at its top and the boot log under it. Shares of the left face (x, y from its top-left).
        static readonly Rect BootTitleBox = new Rect(.04f, .03f, .92f, .065f);
        static readonly Rect BootLogBox = new Rect(.05f, .12f, .90f, .85f);
        const float BootLineShare = .0022f;               // the title box's line, share of the face height (at least 1.5 px)
        const float BootTitleEm = .031f, BootTextEm = .040f, BootTextMaxH = .030f;   // font sizes: shares of the left face's width (text also capped by its height)
        const float BootVideoMargin = .03f;              // the video's margin inside the centre face
        // a thin rectangle outline (fractions of a W x H parent from its top-left), four images
        void Outline(RectTransform parent, string name, Rect r, float W, float H, float rule, Color colour)
        {
            float x = W * r.x, y = H * r.y, w = W * r.width, h = H * r.height;
            Picture(parent, name + " top", null, new Vector2(x, -y), new Vector2(w, rule), colour);
            Picture(parent, name + " bottom", null, new Vector2(x, -(y + h - rule)), new Vector2(w, rule), colour);
            Picture(parent, name + " left", null, new Vector2(x, -y), new Vector2(rule, h), colour);
            Picture(parent, name + " right", null, new Vector2(x + w - rule, -y), new Vector2(rule, h), colour);
        }
        const int BootVideoW = 1024, BootVideoH = 896;   // a55b_boot_video.py WIDTH x HEIGHT (near the centre face's shape)
        RectTransform NewRect(RectTransform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1); r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }
        string BootSetup(RectTransform croot, RectTransform[] faces, RectTransform logFace)
        {
            var asm = tac.GetType().Assembly;
            var tBoot = asm.GetType("BootHandler", false); var tSeq = asm.GetType("BootSequence", false);
            var tAudio = asm.GetType("TacScreenAudioSource", false);
            if (tBoot == null || tSeq == null) return "not in this game version";
            if (!textTemplate || !imageTemplate) return "skipped: no text or image template on the tac screen";
            var handler = tac.GetComponentInChildren(tBoot, true);
            bool took = handler, started = handler && Get(handler, "processedBootSequence") != null;
            var oldObjects = handler ? Get(handler, "bootObjects") as IList : null;
            var oldSeq = handler ? Get(handler, "bootSequence") as ScriptableObject : null;
            var oldPlayer = handler ? Get(handler, "bootVideoPlayer") as Component : null;
            var oldImage = handler ? Get(handler, "bootVideoImage") as Component : null;
            // pilot, 2026-12-17: "just make the boot sequence match the time length that stock planes do": the text and video times
            // are the stock tac screen's own (the AB-4's handler, read before it is replaced), else the game's defaults (0.35 IL,
            // BootHandler..ctor: 7 s text, 5 s video)
            bootTextSeconds = handler && Get(handler, "bootSequenceTime") is float st && st > 0f ? st : A55BBoot.StockTextSeconds;
            bootVideoSeconds = handler && Get(handler, "bootVideoTime") is float sv && sv > 0f ? sv : A55BBoot.StockVideoSeconds;


            // the boot UI, last so it draws over everything: an opaque black bar over the centre face (hidden by the handler at the
            // end), the left face's black backing, title box, title and log as the bar's children (hidden with it), the video over
            // the bar on the centre face
            var rc = regCentre; var lf = logFace ? logFace : regCentre;
            var bootGo = new GameObject("A55B boot", typeof(RectTransform)); bootGo.layer = croot.gameObject.layer;
            var br = (RectTransform)bootGo.transform; br.SetParent(croot, false);
            br.anchorMin = br.anchorMax = new Vector2(0, 1); br.pivot = new Vector2(0, 1); br.anchoredPosition = rc.anchoredPosition; br.sizeDelta = rc.sizeDelta;
            br.SetAsLastSibling();
            float W = rc.sizeDelta.x, H = rc.sizeDelta.y;
            var bar = Picture(br, "boot title bar", null, Vector2.zero, new Vector2(W, H), Color.black);
            var barR = (RectTransform)bar.transform;
            float LW = lf.sizeDelta.x, LH = lf.sizeDelta.y, rule = Mathf.Max(1.5f, LH * BootLineShare);
            var left = lf == rc ? barR : NewRect(barR, "A55B boot log face", lf.anchoredPosition - rc.anchoredPosition, lf.sizeDelta);
            if (left != barR) Picture(left, "boot log backing", null, Vector2.zero, new Vector2(LW, LH), Color.black);
            Rect box = BootTitleBox;
            Picture(left, "boot title box fill", null, new Vector2(LW * box.x, -LH * box.y), new Vector2(LW * box.width, LH * box.height), Color.black);
            Outline(left, "boot title box", box, LW, LH, rule, Color.white);

            // the video: our own wireframe turntable (bootVideo, a VideoClip in the bundle) on a BootVideoW x BootVideoH texture, alone on the centre face;
            // the AB-4's own video image is hidden. Without a clip, a clipless player on a tiny texture (the handler releases the
            // player's target texture at the end, so it must have one).
            if (oldImage) oldImage.gameObject.SetActive(false);
            Component vImage = null, vPlayer = null;
            var tRaw = imageTemplate.GetType().Assembly.GetType("UnityEngine.UI.RawImage", false);
            var vgo = new GameObject("A55B boot video", typeof(RectTransform)); vgo.layer = br.gameObject.layer; vgo.transform.SetParent(br, false);
            var vrt = (RectTransform)vgo.transform; vrt.anchorMin = vrt.anchorMax = new Vector2(0, 1); vrt.pivot = new Vector2(.5f, .5f);
            // as large as fits in the centre face at the clip's own shape, centred (pilot: "made bigger and centered")
            float aw = W * (1f - 2f * BootVideoMargin), ah = H * (1f - 2f * BootVideoMargin), vw = Mathf.Min(aw, ah * BootVideoW / BootVideoH), vh = vw * BootVideoH / BootVideoW;
            vrt.sizeDelta = new Vector2(vw, vh); vrt.anchoredPosition = new Vector2(W * .5f, -H * .5f);
            vImage = tRaw != null ? vgo.AddComponent(tRaw) : null;
            if (vImage) SetProp(vImage, "raycastTarget", false);
            var tVideo = Type.GetType("UnityEngine.Video.VideoPlayer, UnityEngine.VideoModule", false);
            string video = "no video";
            if (tVideo != null)
            {
                vPlayer = vgo.AddComponent(tVideo);
                // play on awake: the game's BootHandler never calls Play(), it only switches the player's object on (0.35 IL, ShowBootSequenceInner);
                // the object is inactive until then, so the clip starts exactly when the boot text does
                SetProp(vPlayer, "playOnAwake", true); SetProp(vPlayer, "isLooping", false);
                var vt = bootVideo ? new RenderTexture(BootVideoW, BootVideoH, 0, RenderTextureFormat.ARGB32) { name = "A55B boot video" } : new RenderTexture(16, 16, 0) { name = "A55B boot video" };
                vt.Create();
                var mode = Get(vPlayer, "renderMode"); if (mode != null) SetProp(vPlayer, "renderMode", Enum.ToObject(mode.GetType(), 2));   // RenderTexture
                var audio = Get(vPlayer, "audioOutputMode"); if (audio != null) SetProp(vPlayer, "audioOutputMode", Enum.ToObject(audio.GetType(), 0));   // None
                SetProp(vPlayer, "targetTexture", vt);
                if (vImage) SetProp(vImage, "texture", vt);
                if (bootVideo)
                {
                    var src = Get(vPlayer, "source"); if (src != null) SetProp(vPlayer, "source", Enum.ToObject(src.GetType(), 0));   // VideoClip
                    SetProp(vPlayer, "clip", bootVideo);
                    // the clip plays over the stock video time (its own length / that time)
                    if (Get(bootVideo, "length") is double len && len > 0 && bootVideoSeconds > 0f) SetProp(vPlayer, "playbackSpeed", (float)(len / bootVideoSeconds));
                    video = "video " + bootVideo.name;
                }
            }


            var title = BootText(left, new Rect(box.x + .02f, box.y, box.width - .03f, box.height), 513, Color.white, LW * BootTitleEm);   // MidlineLeft
            // the log: bottom-anchored text in a RectMask2D box. Overflow, not Truncate: TMP's Truncate hides EVERYTHING after the
            // first character past the edge, and the game's 100-em-dash rule under each header always runs past it (pilot,
            // 2026-12-17: "no text lines past this bottom one generate"); the mask clips the rule at the edge and old lines leave
            // through the top
            var lb = BootLogBox;
            var clip = NewRect(left, "A55B boot log", new Vector2(LW * lb.x, -LH * lb.y), new Vector2(LW * lb.width, LH * lb.height));
            if (rectMask != null) clip.gameObject.AddComponent(rectMask);
            var text = BootText(clip, new Rect(0f, 0f, 1f, 1f), 1025, Color.white, Mathf.Min(LW * BootTextEm, LH * BootTextMaxH));   // BottomLeft
            if (text) { var om = Get(text, "overflowMode"); if (om is Enum) SetProp(text, "overflowMode", Enum.ToObject(om.GetType(), 0)); }   // Overflow
            foreach (var t in new[] { title, text }) if (t) SetProp(t, "richText", true);
            // the other three screens' own terminal text (A55BBootTerminals), under the bar as the log is
            try { TerminalSetup(barR, rc, faces[1], faces[3], faces[4]); }
            catch (Exception e) { terminals = null; Debug.LogWarning("A55BScreens: boot terminals left out: " + e.Message); }
            foreach (var c in new Component[] { bar, title, text, vImage }) if (c) c.gameObject.SetActive(false);

            // the sequence: our lines, the AB-4's sounds when it has them
            var seq = ScriptableObject.CreateInstance(tSeq); seq.name = "A55B boot sequence";
            Up(tSeq, "bootTitleText")?.SetValue(seq, A55BBoot.Title);
            if (oldSeq) foreach (var n in new[] { "bootSequenceAudio", "bootEndAudio" }) Up(tSeq, n)?.SetValue(seq, Up(tSeq, n).GetValue(oldSeq));
            var fList = Up(tSeq, "sequence"); var list = (IList)Activator.CreateInstance(fList.FieldType);
            var tEl = fList.FieldType.GetGenericArguments()[0]; var fType = Up(tEl, "type");
            foreach (var (type, weight, line) in A55BBoot.BootLines)
            {
                var el = Activator.CreateInstance(tEl);
                fType.SetValue(el, Enum.ToObject(fType.FieldType, type)); Up(tEl, "duration").SetValue(el, weight); Up(tEl, "text").SetValue(el, line);
                list.Add(el);
            }
            fList.SetValue(seq, list);

            // the boot screens: our faces, each with a CanvasGroup
            var objects = new List<GameObject>();
            var tGroup = Type.GetType("UnityEngine.CanvasGroup, UnityEngine.UIModule", false);   // (a module this DLL does not reference)
            foreach (var f in faces) { if (!f) continue; if (tGroup != null && !f.GetComponent(tGroup)) f.gameObject.AddComponent(tGroup); objects.Add(f.gameObject); }
            void Alpha(GameObject g, float a) { var cg = g && tGroup != null ? g.GetComponent(tGroup) : null; if (cg) SetProp(cg, "alpha", a); }

            // 2026-12-17 (pilot: "screens are all on as soon as I spawn in and no animation happens"; the log showed the AB-4 handler
            // taken over, not started). BootHandler.Start runs once, at whatever moment the tac screen appeared, and returns silently
            // unless the aircraft is the local one, landed (radar alt < 5 m, speed < 2.5 m/s), the camera is in the cockpit state, a
            // TacScreenAudioSource is registered (one static slot, set in Awake and cleared by any tac screen's OnDestroy, e.g. the
            // previous aircraft's) and the pilot has a PilotPlayerState. A handler that has not booted is replaced by a fresh one of
            // ours, held disabled (no Start) until BootGate sees every condition hold; then enabling it runs Start.
            bool gated = false;
            if (handler && !started)
            {
                try { Up(tBoot, "bootVideoPlayer")?.SetValue(handler, vPlayer); DestroyImmediate(handler); } catch (Exception) { }   // its OnDestroy releases the player's texture
                handler = null;
            }
            if (!handler)
            {
                gated = true;
                if (tAudio != null && !(tAudio.GetMethod("TryGetLocalAudioSource", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, new object[] { null }) is bool has && has)
                    && !tac.GetComponentInChildren(tAudio, true))
                {
                    var src = tac.gameObject.AddComponent<AudioSource>(); src.playOnAwake = false; src.spatialBlend = 0f; src.volume = .6f;
                    foreach (var s in aircraft ? aircraft.GetComponentsInChildren<AudioSource>(true) : new AudioSource[0])
                        if (s && s.outputAudioMixerGroup && s.outputAudioMixerGroup.name.Contains("Effects")) { src.outputAudioMixerGroup = s.outputAudioMixerGroup; break; }
                    var tas = tac.gameObject.AddComponent(tAudio); Up(tAudio, "source")?.SetValue(tas, src);
                }
                handler = tac.gameObject.AddComponent(tBoot);
                ((Behaviour)handler).enabled = false;   // no Start until BootGate opens it
                bootGate = handler; bootGateUntil = Time.time + BootGateSeconds; bootGateFrom = Time.time;
            }
            bootHandler = handler;
            void Field(string n, object v) => Up(tBoot, n)?.SetValue(handler, v);
            Field("bootText", text); Field("bootTitle", title); Field("bootTitleBar", bar); Field("bootVideoImage", vImage); Field("bootVideoPlayer", vPlayer);
            Field("bootSequence", seq); Field("bootSequenceTime", bootTextSeconds); Field("bootVideoTime", bootVideoSeconds);
            var fObjects = Up(tBoot, "bootObjects"); var objList = (IList)Activator.CreateInstance(fObjects.FieldType); foreach (var o in objects) objList.Add(o); fObjects.SetValue(handler, objList);

            if (started)
            {
                // the AB-4's handler had already started (its panels faded out, its own text shown): give its panels back (they are
                // drawn on our faces now), redo its text with our sequence and, if the boot is still waiting, show it on our UI
                if (oldObjects != null) foreach (var o in oldObjects) if (o is GameObject g) Alpha(g, 1f);
                foreach (var m in new[] { "ProcessBootTitle", "ProcessBootSequence" }) tBoot.GetMethod(m, Any)?.Invoke(handler, null);
                bool booting = tBoot.GetField("IsBooting", AnyStatic)?.GetValue(null) is bool b && b;
                if (booting)
                {
                    SetProp(title, "text", Get(handler, "processedBootTitle") as string ?? "A-55B");
                    SetProp(text, "text", "> WAITING FOR THROTTLE INPUT");
                    foreach (var c in new Component[] { bar, title, text }) if (c) c.gameObject.SetActive(true);
                    foreach (var g in objects) Alpha(g, 0f);
                }
            }
            return (started ? "took over the AB-4 tac screen's BootHandler (already started)" : (took ? "replaced the AB-4 tac screen's BootHandler" : "added a BootHandler") + ", started when its conditions hold") +
                   $": {A55BBoot.BootLines.Length} lines over {bootTextSeconds} s (video {bootVideoSeconds} s, stock), {objects.Count} screens, {video}" + (oldSeq ? ", the AB-4's sounds" : "");
        }

        // ---- the boot gate: our BootHandler is enabled (so Unity runs its Start) once every condition its Start checks holds, looked
        // at every 0.1 s for BootGateSeconds after setup. A tac screen's own TacScreenAudioSource is put back in the static slot when
        // another screen's OnDestroy has emptied it.
        const float BootGateSeconds = 20f;
        float bootTextSeconds = A55BBoot.StockTextSeconds, bootVideoSeconds = A55BBoot.StockVideoSeconds;
        Component bootGate; float bootGateUntil, bootGateFrom, bootGateNext;
        void BootGate()
        {
            if (Time.time < bootGateNext) return;
            bootGateNext = Time.time + .1f;
            var asm = bootGate.GetType().Assembly;
            object Static(string type, string member, params object[] args)
            {
                var t = asm.GetType(type, false); if (t == null) return null;
                var m = t.GetMethod(member, AnyStatic); return m?.Invoke(null, args);
            }
            var outArg = new object[1];
            bool local = Static("GameManager", "GetLocalAircraft", outArg) is bool lb && lb && ReferenceEquals(outArg[0], aircraft);
            bool landed = aircraft && aircraft.GetType().GetMethod("IsLanded", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null) is bool ib && ib;
            bool cockpitCam = false;
            var tCam = asm.GetType("CameraStateManager", false); object cam = null;
            for (var t = tCam; t != null && cam == null; t = t.BaseType) cam = t.GetField("i", AnyStatic)?.GetValue(null);
            if (cam != null) cockpitCam = Equals(Get(cam, "currentState"), Get(cam, "cockpitState"));
            var tAudio = asm.GetType("TacScreenAudioSource", false); bool audio = false;
            if (tAudio != null)
            {
                audio = tAudio.GetMethod("TryGetLocalAudioSource", AnyStatic)?.Invoke(null, new object[1]) is bool ab && ab;
                var own = audio ? null : tac ? tac.GetComponentInChildren(tAudio, true) : null;
                if (own) { tAudio.GetField("registeredAudioSource", AnyStatic)?.SetValue(null, own); audio = true; }
            }
            var psArg = new object[1];
            bool pilotState = aircraft && aircraft.GetType().GetMethod("TryGetPilotPlayerState", Any)?.Invoke(aircraft, psArg) is bool pb && pb;
            // (the boot-timing log lines were removed in the 2026-12-18 review: no diagnostics in releases)
            if (local && landed && cockpitCam && audio && pilotState) { ListenForThrottle(psArg[0]); ((Behaviour)bootGate).enabled = true; bootGate = null; }
            else if (Time.time > bootGateUntil) bootGate = null;
        }
        // ---- the throttle start. The stock BootHandler waits for PilotPlayerState.OnFirstThrottleUse. The game raises it once per
        // pilot state, the first time the throttle reads above zero (or Toggle Engine is pressed), and nothing replays it.
        // BootHandler.Start subscribes OnThrottleInit to it, but our handler is enabled only once BootGate's conditions hold, so a
        // throttle already above zero before then fires into nobody: its latch stays set and the boot waits for an input that is
        // not repeated (2026-12-21, pilot: "plane doesnt start up if you spawn with throttle above 0"). From the gate we listen to
        // the event ourselves. An event that comes before the handler is booting, or a latch that was already set when we began
        // listening, starts the boot once the handler is booting, with the ignition off (the stock start turns it off).
        const float ThrottleListenSeconds = 30f;
        Component bootHandler; Action<bool> throttleListener; object throttlePilot; bool throttlePending;
        const float IgnitionOffSeconds = 3f; float throttleListenUntil, throttleNext, throttleBootingAt; FieldInfo fThrottleLatch, fBootingStatic, fIgnitionField;

        void ListenForThrottle(object pilotState)
        {
            var t = pilotState?.GetType(); if (t == null) return;
            var add = t.GetMethod("add_OnFirstThrottleUse", Any);
            if (add == null) return;
            fThrottleLatch = fThrottleLatch ?? t.GetField("hasUsedThrottle", Any);
            throttlePending = fThrottleLatch?.GetValue(pilotState) is bool latched && latched;
            throttlePilot = pilotState;
            throttleListener = ThrottleUsed;
            add.Invoke(pilotState, new object[] { throttleListener });
            throttleListenUntil = Time.time + ThrottleListenSeconds; throttleNext = 0f; throttleBootingAt = -1f;
        }
        void ThrottleUsed(bool ignitionHandled)
        {
            if (!BootingNow()) throttlePending = true;   // the handler has not started its boot, so it cannot have taken this event
        }
        bool BootingNow()
        {
            fBootingStatic = fBootingStatic ?? bootHandler?.GetType().GetField("IsBooting", AnyStatic);
            return fBootingStatic != null && fBootingStatic.GetValue(null) is bool b && b;
        }
        bool IgnitionOn()
        {
            fIgnitionField = fIgnitionField ?? (aircraft ? FastRead.Up(aircraft.GetType(), "Ignition") : null);
            return fIgnitionField != null && fIgnitionField.GetValue(aircraft) is bool on && on;
        }
        void ThrottleKick()
        {
            if (Time.time < throttleNext) return;
            throttleNext = Time.time + .1f;
            if (BootingNow())
            {
                // OnThrottleInit(false) is what the event itself calls: it turns the ignition on, so it is only called with it off.
                // On another player's server the stock start's switch-off goes there and back first (a SyncVar): wait for it; if it
                // has not come after IgnitionOffSeconds the ignition stays as it is and only the boot runs (true: no toggle)
                if (throttleBootingAt < 0f) throttleBootingAt = Time.time;
                bool ignition = IgnitionOn();
                if (throttlePending && bootHandler && ignition && Time.time - throttleBootingAt < IgnitionOffSeconds) return;
                if (throttlePending && bootHandler)
                    bootHandler.GetType().GetMethod("OnThrottleInit", Any)?.Invoke(bootHandler, new object[] { ignition });
                StopListeningForThrottle();
                return;
            }
            if (Time.time > throttleListenUntil) StopListeningForThrottle();
        }
        void StopListeningForThrottle()
        {
            if (throttleListener != null && throttlePilot != null)
                throttlePilot.GetType().GetMethod("remove_OnFirstThrottleUse", Any)?.Invoke(throttlePilot, new object[] { throttleListener });
            throttleListener = null; throttlePilot = null; throttlePending = false;
        }

        // a boot text line: a copy of the tac screen's text, fixed size, no wrapping, aligned (TextAlignmentOptions value)
        Component BootText(RectTransform parent, Rect frac, int align, Color colour, float size)
        {
            var t = Text(parent, frac, "", 1f); if (!t) return null;
            SetProp(t, "enableAutoSizing", false); SetProp(t, "fontSize", size);
            var al = Get(t, "alignment"); if (al != null) SetProp(t, "alignment", Enum.ToObject(al.GetType(), align));
            SetProp(t, "color", colour); SetProp(t, "overflowMode", Get(t, "overflowMode") is Enum om ? Enum.ToObject(om.GetType(), 3) : null);   // Truncate
            return t;
        }

        // a rectangle of the strip's lettering band (fractions from its top-left) as fractions of the whole strip region
        Rect Band(Rect r) { float b = Mathf.Clamp(stripBand, .05f, 1f); return new Rect(r.x, 1f - b + r.y * b, r.width, r.height * b); }
        static Rect Fit(Rect box, float aspect)
        {
            float w = box.width, h = w / aspect; if (h > box.height) { h = box.height; w = h * aspect; }
            return new Rect(box.x + (box.width - w) / 2, box.y + (box.height - h) / 2, w, h);
        }
        // Game 0.35 (Unity 6, 2026-12-17, A55BRenderProbe): URP sizes its scaled render textures from the largest camera that has
        // rendered (the RTHandle reference size grows, it never shrinks). A 2048 x 2048 screens texture on a 2560 x 1600 screen made
        // the volumetric clouds' quarter texture 640 x 512 against the main view's 640 x 400, every main-camera frame failed its
        // render pass and the view went black (third person and cockpit). So our texture is never larger than the game window in
        // either direction (2048 at most) and is re-made when the window changes; the canvas keeps its layout in Size units through
        // its scale factor, so every region and face UV is unchanged.
        Component ourCanvas;
        static int ScreensTextureSize() => Mathf.Clamp(Mathf.Min(Screen.width, Screen.height), 256, Size);
        static RenderTexture NewScreensTexture()
        {
            int n = ScreensTextureSize();
            var rt = new RenderTexture(n, n, ScreenDepthBits, RenderTextureFormat.ARGB32) { name = "A55B screens", useMipMap = false, antiAliasing = 1 };
            rt.Create();
            return rt;
        }
        void ResizeScreensTexture()
        {
            var old = ourRT;
            ourRT = NewScreensTexture();
            if (ourCam) ourCam.targetTexture = ourRT;
            if (ourCanvas) SetProp(ourCanvas, "scaleFactor", ourRT.width / (float)Size);
            if (old) { old.Release(); Destroy(old); }
        }
        static Vector4 Uv(Rect r) => new Vector4(r.width / Size, r.height / Size, r.x / Size, 1f - (r.y + r.height) / Size);
        RectTransform Region(RectTransform root, string name, Rect r)
        {
            var go = new GameObject("A55B " + name, typeof(RectTransform)); go.layer = root.gameObject.layer;
            var t = (RectTransform)go.transform; t.SetParent(root, false);
            t.anchorMin = t.anchorMax = new Vector2(0, 1); t.pivot = new Vector2(0, 1); t.anchoredPosition = new Vector2(r.x, -r.y); t.sizeDelta = r.size;
            if (rectMask != null) go.AddComponent(rectMask); else masksMissing = true;
            return t;
        }
        Type rectMask; bool masksMissing;
        static void SetLayer(Transform t, int layer) { foreach (var x in t.GetComponentsInChildren<Transform>(true)) x.gameObject.layer = layer; }
        // a stock panel scaled to fit a part of a region (fractions of the region, from its top-left), keeping its shape
        static void Place(Transform t, RectTransform region, Rect frac, float fill)
        {
            var r = (RectTransform)t; var size = r.rect.size; if (size.x < 1 || size.y < 1) size = new Vector2(200, 200);
            r.SetParent(region, false); SetLayer(r, region.gameObject.layer);
            var area = new Vector2(region.sizeDelta.x * frac.width, region.sizeDelta.y * frac.height);
            float s = Mathf.Min(area.x / size.x, area.y / size.y) * fill;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f); r.localRotation = Quaternion.identity;
            r.localScale = new Vector3(s, s, 1);
            r.anchoredPosition = new Vector2(region.sizeDelta.x * (frac.x + frac.width / 2), -region.sizeDelta.y * (frac.y + frac.height / 2));
        }
        // an element at a point of its parent (from the parent's top-left, y down), centred on its pivot, at a scale
        static void PutAt(Transform t, float x, float y, float s)
        {
            var r = (RectTransform)t;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f); r.localRotation = Quaternion.identity;
            r.localScale = new Vector3(s, s, 1); r.anchoredPosition = new Vector2(x, -y);
        }
        // the game's layout components would put the children back where they were
        void NoLayout(Transform t)
        {
            foreach (var c in t.GetComponents<Component>())
                if (c is Behaviour b && b.enabled && (c.GetType().Name.Contains("LayoutGroup") || c.GetType().Name == "ContentSizeFitter")) { b.enabled = false; layoutsOff.Add(b); }
        }
        static Component FindLeaf(Transform root, string typeName)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true)) if (c && c.GetType().Name == typeName && c.transform.childCount == 0) return c;
            return null;
        }
        Component Text(RectTransform region, Rect frac, string text, float scale)
        {
            if (!textTemplate) return null;
            var go = Instantiate(textTemplate.gameObject, region, false); go.name = "A55B text " + text; go.SetActive(true); SetLayer(go.transform, region.gameObject.layer);
            var r = (RectTransform)go.transform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f); r.localScale = Vector3.one; r.localRotation = Quaternion.identity;
            r.sizeDelta = new Vector2(region.sizeDelta.x * frac.width * .94f, region.sizeDelta.y * frac.height);
            r.anchoredPosition = new Vector2(region.sizeDelta.x * (frac.x + frac.width / 2), -region.sizeDelta.y * (frac.y + frac.height / 2));
            var t = go.GetComponent(textTemplate.GetType());
            SetProp(t, "enableAutoSizing", true); SetProp(t, "fontSizeMax", r.sizeDelta.y * .7f * scale / 1.6f); SetProp(t, "fontSizeMin", 6f);
            SetProp(t, "enableWordWrapping", false);
            var al = Get(t, "alignment"); if (al != null) SetProp(t, "alignment", Enum.ToObject(al.GetType(), 514));   // TextAlignmentOptions.Center
            SetProp(t, "text", text);
            return t;
        }
        Component Picture(RectTransform parent, string name, Sprite sprite, Vector2 pos, Vector2 size, Color colour)
        {
            if (!imageTemplate) return null;
            var go = Instantiate(imageTemplate.gameObject, parent, false); go.name = "A55B " + name; go.SetActive(true); SetLayer(go.transform, parent.gameObject.layer);
            foreach (Transform c in go.transform) Destroy(c.gameObject);
            var r = (RectTransform)go.transform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1); r.localScale = Vector3.one; r.localRotation = Quaternion.identity;
            r.anchoredPosition = pos; r.sizeDelta = size;
            var img = go.GetComponent(imageTemplate.GetType());
            SetProp(img, "sprite", sprite); SetProp(img, "type", Enum.ToObject(Get(img, "type").GetType(), 0)); SetProp(img, "preserveAspect", false);
            SetProp(img, "material", null); SetProp(img, "raycastTarget", false); SetProp(img, "color", colour);
            return img;
        }

        // ---------------------------------------------------------------- engines: a row per engine, then FUEL, THROTTLE, POWER
        // extents of the game's widgets in their own units (tacScreen prefab): title block (the title and its status line) 191 x 65,
        // its middle 17.5 below the title's pivot; a dial with its reading and name 112 x 116, middle 5.75 below its pivot; a bar
        // with its name 96 x 242, middle 13.25 above its pivot
        bool EnginesPage(Transform ct, RectTransform reg)
        {
            float W = reg.sizeDelta.x, H = reg.sizeDelta.y, pad = W * .02f;
            float rowsH = H * .6f, rowH = rowsH / 2f;
            var panel = Named(ct, "Engine Panel1");
            bool rows = false;
            if (panel)
            {
                var pr = (RectTransform)panel; Keep(pr); pr.SetParent(reg, false); SetLayer(pr, reg.gameObject.layer); NoLayout(pr);
                pr.anchorMin = pr.anchorMax = new Vector2(0, 1); pr.pivot = new Vector2(0, 1); pr.localScale = Vector3.one; pr.localRotation = Quaternion.identity;
                pr.anchoredPosition = Vector2.zero; pr.sizeDelta = new Vector2(W, rowsH);
                int i = 0;
                foreach (var name in new[] { "eng1", "eng2" })
                {
                    var e = Child(panel, name) as RectTransform; if (!e) continue;
                    Keep(e); NoLayout(e);
                    e.anchorMin = e.anchorMax = new Vector2(0, 1); e.pivot = new Vector2(0, 1); e.localScale = Vector3.one; e.localRotation = Quaternion.identity;
                    float rw = W - 2 * pad, rh = rowH - 2 * pad;
                    e.anchoredPosition = new Vector2(pad, -(i * rowH + pad)); e.sizeDelta = new Vector2(rw, rh);
                    var title = Child(e, "Title"); var thrust = Child(e, "ThrustGauge1"); var rpm = Child(e, "RPMGauge1");
                    float tw = rw * .28f, gw = rw * .36f;
                    float sT = Mathf.Min(tw * .92f / 191f, rh * .5f / 65f), sG = Mathf.Min(gw * .95f / 112f, rh * .92f / 116f);
                    if (title) { Keep(title); PutAt(title, tw / 2, rh / 2 - 17.5f * sT, sT); }
                    if (thrust) { Keep(thrust); PutAt(thrust, tw + gw / 2, rh / 2 - 5.75f * sG, sG); }
                    if (rpm) { Keep(rpm); PutAt(rpm, tw + gw * 1.5f, rh / 2 - 5.75f * sG, sG); }
                    rows |= title && thrust && rpm; i++;
                }
            }
            // the bars: the game's fuel and throttle, and a copy of the fuel bar for the battery
            var status = Named(ct, "StatusGauges");
            var fuel = status ? Child(status, "Fuel") : null; var thr = status ? Child(status, "Throttle") : null;
            // Pilot, 2026-12-11: "Replace the FUEL bar on the left screen with an engine heat bar that shows how the engines are running",
            // then "Change the heat to be like the circle indicators stock planes use": HEAT is a copy of the game's own RPM dial of
            // engine 1 (its ring, needle and reading), retitled, where FUEL was; our UpdateHeat turns its needle as the game turns its
            // dials (EngineTelemetry.Gauge: localEulerAngles = forward x value x -300). The game's fuel bar is switched off (it still
            // updates it); POWER is a copy of the fuel bar (the battery's charge)
            Transform pwr = null, heat = null;
            if (fuel)
            {
                pwr = Instantiate(fuel.gameObject, fuel.parent, false).transform; pwr.name = "A55B Power"; pwr.gameObject.SetActive(true); madeInStock.Add(pwr.gameObject);
                var tt = Named(pwr, "Title Fuel"); var tc = tt ? ComponentNamed(tt, "TextMeshProUGUI") : null; if (tc) SetProp(tc, "text", "POWER");
                powerLevel = Named(pwr, "Level") as RectTransform; if (powerLevel) powerThickness = powerLevel.sizeDelta.x;
                if (status) barGradient = UpStatic(ComponentNamed(status, "StatusGauges")?.GetType(), "redToGreenGradient")?.GetValue(null) as Gradient;
                Keep(fuel); fuel.gameObject.SetActive(false);
            }
            var e1 = panel ? Child(panel, "eng1") : null; var rpmSrc = e1 ? Child(e1, "RPMGauge1") : null;
            object srcGauge = null;
            if (rpmSrc)
                foreach (var c in panel.GetComponentsInChildren<Component>(true))
                    if (c && c.GetType().Name == "EngineTelemetry" && Get(c, "rpmGauge") is object g && Get(g, "needle") is Transform nd && nd.IsChildOf(rpmSrc)) { srcGauge = g; break; }
            if (srcGauge != null)
            {
                string Path(Transform x) { var s = ""; for (; x && x != rpmSrc; x = x.parent) s = "/" + x.name + s; return s; }
                Transform At(Transform root, string path) { var x = root; foreach (var n in path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) { x = x ? Child(x, n) : null; } return x; }
                heat = Instantiate(rpmSrc.gameObject, reg, false).transform; heat.name = "A55B Heat"; heat.gameObject.SetActive(true);
                heatNeedle = At(heat, Path((Get(srcGauge, "needle") as Transform)));
                var rd = Get(srcGauge, "reading") as Component; heatReading = rd ? At(heat, Path(rd.transform))?.GetComponent(rd.GetType()) : null;
                var tl = Get(srcGauge, "title") as Component; var title = tl ? At(heat, Path(tl.transform))?.GetComponent(tl.GetType()) : null;
                if (title) SetProp(title, "text", "HEAT");
                // Pilot, 2026-12-15: "HEAT indicator in cockpit still missing the red indicator like it does in stock plane". The
                // stock HEAT dial is StatusGauges' irLevelGauge (IRGauge: ring, Title IR, IRReading, IRNeedle and IRCircle, the same
                // ring sprite as the RPM dial); its IRCircle is a Radial 360 fill the game sets to 0.84 x share, coloured
                // redToGreenGradient(1 - share) (IL, StatusGauges.Gauge.Update). The RPM dial we copied has no such circle: the
                // screen's own IRCircle is copied into the HEAT dial at its place in IRGauge (last, over the needle), and UpdateHeat
                // drives it as the game does
                var irCircle = Named(ct, "IRCircle"); var irGauge = irCircle ? irCircle.parent : null;
                if (irCircle && irGauge)
                {
                    var c = (RectTransform)Instantiate(irCircle.gameObject, heat, false).transform; c.name = "A55B Heat Circle"; c.gameObject.SetActive(true);
                    var src = (RectTransform)irCircle; var gs = ((RectTransform)irGauge).rect.size; var hs = ((RectTransform)heat).rect.size;
                    c.anchorMin = src.anchorMin; c.anchorMax = src.anchorMax; c.pivot = src.pivot; c.localRotation = src.localRotation;
                    var ks = new Vector2(gs.x > 0 ? hs.x / gs.x : 1f, gs.y > 0 ? hs.y / gs.y : 1f);
                    c.anchoredPosition = Vector2.Scale(src.anchoredPosition, ks); c.sizeDelta = Vector2.Scale(src.sizeDelta, ks); c.localScale = src.localScale;
                    c.SetAsLastSibling();
                    heatCircle = ComponentNamed(c, "Image");
                    if (heatCircle)
                    {
                        pCircleFill = heatCircle.GetType().GetProperty("fillAmount"); pCircleColor = heatCircle.GetType().GetProperty("color");
                        if (pCircleFill == null || pCircleColor == null) heatCircle = null; else pCircleFill.SetValue(heatCircle, 0f);
                        setCircleFill = Setter<float>(heatCircle, "fillAmount"); setCircleColour = Setter<Color>(heatCircle, "color");
                    }
                }
            }
            float bTop = rowsH + pad, bH = H - bTop - pad, cw = W / 3f;
            float sB = Mathf.Min(cw * .9f / 96f, bH * .95f / 242f), sD = Mathf.Min(cw * .95f / 112f, bH * .9f / 116f);
            if (heat) { SetLayer(heat, reg.gameObject.layer); PutAt(heat, cw * .5f, bTop + bH / 2 - 5.75f * sD, sD); }
            int k = 1;
            foreach (var b in new[] { thr, pwr })
            {
                if (b) { if (b == thr) Keep(b); b.SetParent(reg, false); SetLayer(b, reg.gameObject.layer); PutAt(b, cw * (k + .5f), bTop + bH / 2 + 13.25f * sB, sB); }
                k++;
            }            return rows;
        }

        // ---------------------------------------------------------------- centre: the game's camera picture, undistorted
        // pilot: "target camera screen still clipping a bunch", then (2026-12-09) "targetting cam screen size needs to be resize to fit
        // on the screen": the game's labels (weapon name, range, GRID / MODE / Mag) keep their size in the window's units, so a window
        // resized to the face left them overflowing its edges and the face's. The window keeps the game's own height in its units, takes
        // the face's shape, and is scaled down as a whole to CameraInset of the face: labels and picture shrink together.
        // Pilot, 2026-12-10 (screenshot: the picture at 84 % of the face, "Class Corvette" and GRID / MODE / Mag cut at its sides):
        // "targetting screen still too small, fill it up and check the dimensions". The game lays its labels out for its own window
        // (424 x 240 units), across its whole width; a window of the face's shape at the game's height was only about 265 units wide,
        // so the labels ran past its sides and its mask cut them. The window now has the face's shape but never less than the game's
        // own size either way (w >= w0, h >= h0), so the game's layout fits inside it, and fills CameraInset of the face; the picture
        // is the middle of the camera's at the face's shape (cropped at the sides, never stretched)
        const float CameraInset = .985f;
        readonly Dictionary<RectTransform, Vector2> camSize = new Dictionary<RectTransform, Vector2>();

        // Pilot, 2026-12-10, the fifth report ("Target screen is STILL MESSED UP ... pls analyze closer"; screenshot: the picture fills
        // the face but a red label is cut to "ets" at the top left and GRID to "GR" at the right). The labels are not in the tac
        // screen's window at all: the game's TargetScreenUI draws them (TargetScreenCanvas: Screen Space - Camera on the target
        // camera's UICam, CanvasScaler at 360 x 240 matching width) into the same picture as the camera, the stock TargetWindowRender
        // (360 x 240), anchored to its corners: type and RNG / ALT / SPD top left, HDG / REL top right, GRID / MODE / Mag bottom
        // right. Cropping that picture's sides to the face's shape cut them, whatever the window's size. Both cameras (cam, UICam) now
        // draw into a texture of ours at the face's shape, the stock width (360 px: the canvas keeps scale 1, since TargetScreenUI
        // places its target boxes at WorldToScreenPoint pixels, scaleVector (1, 1)), so every label is laid out inside the picture and
        // nothing is cropped. The game never sets these cameras' textures or the windows' RawImage textures after their prefabs.
        RenderTexture camTex; RenderTexture stockCamTex; Camera tgtCam, tgtUiCam; bool camTexFailed;
        // Game 0.35 (Unity 6): from 2026-12-17 to 12-19 this was skipped on Unity 6, on round 3's guess that a target-camera texture
        // of another size caused the "RenderPass ... (640 x 512) vs (640 x 400)" errors and the black view. Round 4 showed the errors
        // come with the camera left alone, and round 6-8 found their cause (the volumetric cloud texture sized by our 2048 screens
        // camera). With the skip the game's 360 x 240 picture was cropped to the nearly square face and its labels cut at the sides
        // (pilot, 2026-12-19, screenshot: "2km", GRID / MODE / Ma cut: "fix the size of the targetting cam, its not matching the
        // proportions"). The SB-3 has drawn the same native target camera and its UI camera into a 424 x 240 texture of its own on
        // 0.35 since 1.3.3. Unity 6 rules kept: a depth buffer on the output (the render graph refuses one without), never larger than
        // the game window (360 px wide). Fail-safe: if render-pass or depth errors arrive while our texture is in use, the cameras go
        // back to the game's texture (cropped, as before) for the rest of the flight.
        const int CamTexFailErrors = 20;
        int camTexErrors, camTexLastFrame; bool camTexWatching;
        void CamTexLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            if (Time.frameCount - camTexLastFrame > 2) return;   // only while our texture is being drawn
            if (message.IndexOf("RenderPass", StringComparison.Ordinal) >= 0 || message.IndexOf("depth buffer", StringComparison.Ordinal) >= 0) camTexErrors++;
        }
        void CamTexBack()
        {
            camTexFailed = true;
            if (camTexWatching) { Application.logMessageReceived -= CamTexLog; camTexWatching = false; }
            if (tgtCam && tgtCam.targetTexture == camTex) { tgtCam.targetTexture = stockCamTex; tgtCam.ResetAspect(); }
            if (tgtUiCam && tgtUiCam.targetTexture == camTex) { tgtUiCam.targetTexture = stockCamTex; tgtUiCam.ResetAspect(); }
            foreach (var w in new[] { camWindow, landWindow })
            {
                var raw = w ? ComponentNamed(w.transform, "RawImage") : null;
                if (raw && ReferenceEquals(Get(raw, "texture"), camTex)) SetProp(raw, "texture", stockCamTex);
            }
            Debug.LogWarning($"A55BScreens: {camTexErrors} render errors with the target camera at the face's shape; back to the game's texture (picture cropped at the sides).");
        }
        void CameraTexture()
        {
            if (camTexWatching && camTexErrors >= CamTexFailErrors) { CamTexBack(); return; }
            if (!tgtCam)
            {
                var tc = aircraft ? Get(aircraft, "targetCam") as Component : null;
                tgtCam = tc ? Get(tc, "cam") as Camera : null; tgtUiCam = tc ? Get(tc, "UICam") as Camera : null;
                if (!tgtCam) return;
            }
            if (!camTex)
            {
                stockCamTex = tgtCam.targetTexture; if (!stockCamTex) return;
                float a = regCentre.sizeDelta.x / regCentre.sizeDelta.y;
                var d = stockCamTex.descriptor; d.height = Mathf.Max(16, Mathf.RoundToInt(d.width / a));
                if (d.depthBufferBits == 0) d.depthBufferBits = 24;   // Unity 6 render graph: a camera output needs a depth buffer
                camTex = new RenderTexture(d) { name = "A55B target camera", filterMode = stockCamTex.filterMode, wrapMode = stockCamTex.wrapMode };
                camTex.Create();
                Debug.Log("A55BScreens: target camera draws at the face's shape");
            }
            if (!camTexWatching) { Application.logMessageReceived += CamTexLog; camTexWatching = true; }
            camTexLastFrame = Time.frameCount;
            if (tgtCam.targetTexture != camTex) { tgtCam.targetTexture = camTex; tgtCam.ResetAspect(); }
            if (tgtUiCam && tgtUiCam.targetTexture == stockCamTex) { tgtUiCam.targetTexture = camTex; tgtUiCam.ResetAspect(); }
            foreach (var w in new[] { camWindow, landWindow })
            {
                var cw = w ? Window(w) : null; if (cw == null || !cw.raw) continue;
                if (!ReferenceEquals(cw.tex != null ? cw.tex() : Get(cw.raw, "texture"), camTex)) SetProp(cw.raw, "texture", camTex);
            }
        }
        // each window's RawImage and its texture / uvRect getters, found once (review fixes, 2026-12-18: they were searched for and
        // read by reflection every frame)
        sealed class CamWin { public Component raw; public Func<Texture> tex; public Func<Rect> uv; }
        readonly Dictionary<GameObject, CamWin> camWins = new Dictionary<GameObject, CamWin>();
        CamWin Window(GameObject window)
        {
            if (camWins.TryGetValue(window, out var cw) && (ReferenceEquals(cw.raw, null) || cw.raw)) return cw;
            var found = ComponentNamed(window.transform, "RawImage");     // new, or its image destroyed
            return camWins[window] = new CamWin { raw = found, tex = Getter<Texture>(found, "texture"), uv = Getter<Rect>(found, "uvRect") };
        }
        void FitCameraWindow(GameObject window)
        {
            var r = (RectTransform)window.transform;
            if (!camSize.TryGetValue(r, out var s0)) { s0 = new Vector2(r.rect.width > 1f ? r.rect.width : 424f, r.rect.height > 1f ? r.rect.height : 240f); camSize[r] = s0; }
            float h0 = s0.y;
            var cw = Window(window);
            var raw = cw.raw; var tex = !raw ? null : cw.tex != null ? cw.tex() : Get(raw, "texture") as Texture;
            float ta = tex && tex.height > 0 ? (float)tex.width / tex.height : 424f / 240f;
            float W = regCentre.sizeDelta.x * CameraInset, H = regCentre.sizeDelta.y * CameraInset, a = W / H;
            Vector2 size; Rect uv;
            if (cameraCrop >= .5f)
            {
                // the window has the face's shape and holds the game's own window size; its picture is the middle of the camera's, at its shape
                size = a >= s0.x / s0.y ? new Vector2(s0.y * a, s0.y) : new Vector2(s0.x, s0.x / a);
                uv = ta > a ? new Rect((1 - a / ta) / 2, 0, a / ta, 1) : new Rect(0, (1 - ta / a) / 2, 1, ta / a);
            }
            else { float w = Mathf.Min(h0 * a, h0 * ta); size = new Vector2(w, w / ta); uv = new Rect(0, 0, 1, 1); }
            float s = Mathf.Min(W / size.x, H / size.y);
            if (raw && !((cw.uv != null ? cw.uv() : Get(raw, "uvRect") is Rect g ? g : default) == uv)) SetProp(raw, "uvRect", uv);
            if (r.sizeDelta == size && r.anchorMin == new Vector2(.5f, .5f) && Mathf.Abs(r.localScale.x - s) < 1e-4f) return;
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.pivot = new Vector2(.5f, .5f); r.localScale = new Vector3(s, s, 1f); r.localRotation = Quaternion.identity;
            r.anchoredPosition = Vector2.zero; r.sizeDelta = size;
        }

        // ---------------------------------------------------------------- the top screens (SB-3 LED style)
        void LedGlassBack(RectTransform reg) => Picture(reg, "led glass", null, Vector2.zero, reg.sizeDelta, LedGlass);
        Component Title(RectTransform reg, Rect frac, string text) { var t = Text(reg, frac, text, 1.1f); SetProp(t, "color", LedTitle); return t; }
        Component Led(RectTransform reg, Rect frac, string text) { var t = Text(reg, frac, text, 1.6f); SetProp(t, "color", LedOn); return t; }

        // ---------------------------------------------------------------- health: hardpoint squares (as the game's stores profile) and stores list
        float markSize;
        void HardpointSquares(RectTransform region, Rect frac)
        {
            float bw = region.sizeDelta.x * frac.width, bh = region.sizeDelta.y * frac.height, s = Mathf.Min(bw, bh);
            float x0 = region.sizeDelta.x * frac.x + (bw - s) / 2, y0 = region.sizeDelta.y * frac.y + (bh - s) / 2;
            markSize = s * .05f;
            foreach (var m in hardpointMarks)
            {
                int station = (int)m.z < stationOf.Length ? stationOf[(int)m.z] : (int)m.z;
                float sz = markSize * (m.w > 0f ? m.w : 1f);   // w: the square's size share (A55BStatus.SplitMarks), 0 = full
                var pos = new Vector2(x0 + m.x * s - sz / 2, -(y0 + m.y * s - sz / 2));
                markImages.Add(Picture(region, "hardpoint " + (int)m.z, null, pos, new Vector2(sz, sz), MarkNone));
                var t = Text(region, new Rect((x0 + m.x * s - sz / 2) / region.sizeDelta.x, (y0 + m.y * s - sz / 2) / region.sizeDelta.y, sz / region.sizeDelta.x / .94f, sz / region.sizeDelta.y),
                             (station + 1).ToString(), 1.5f * (m.w > 0f ? m.w : 1f));
                SetProp(t, "color", Color.black); markTexts.Add(t);
            }
        }
        // stations: one per hardpoint set of the game, under its own name. The outer left and right pylons are two sets that can carry
        // different stores, so each has its own box (pilot, 2026-12-21: "if different outer wing pylon loads are equipped then the
        // display is incorrect"); the other pairs are one set, always loaded alike
        IList sets; int[] stationOf = new int[0]; readonly List<List<int>> stations = new List<List<int>>(); readonly List<string> stationNames = new List<string>();
        void Stations()
        {
            sets = weaponManager ? Get(weaponManager, "hardpointSets") as IList : null;
            int n = sets?.Count ?? 0; stationOf = new int[n];
            for (int i = 0; i < n; i++)
            {
                string nm = Get(sets[i], "name") as string; stations.Add(new List<int> { i }); stationNames.Add(string.IsNullOrEmpty(nm) ? "STATION " + stations.Count : nm); stationOf[i] = stations.Count - 1;
            }
        }
        // the stock tac screen boxes each station (weaponStationPanel: a faint green panel with an outline); ours: two columns of
        // boxes, the station's number and name over its store and rounds
        static readonly Color BoxFill = new Color(0f, 1f, 0f, .05f), BoxLine = new Color(.27f, .96f, .53f, .55f);
        // the stores boxes on the health face (fractions of its region), 7 % in from each side
        static readonly Rect HealthDrawing = new Rect(.02f, .0f, .96f, .57f);     // the aircraft drawing's box, above them
        static readonly Rect StoresFrame = new Rect(.07f, .585f, .86f, .41f);     // the screen's frame covers 11.0 of its 185 mm on each side (pilot, 2026-12-21: "the left border of this screen is hiding"): the boxes start 14.5 mm in
        int StoresList(RectTransform region, Rect frac)
        {
            int n = stations.Count; if (n == 0) return 0;
            int rowsN = (n + 1) / 2; float cw = frac.width / 2, rh = frac.height / rowsN, gap = .008f;
            for (int i = 0; i < n; i++)
            {
                float x = frac.x + (i % 2) * cw, y = frac.y + (i / 2) * rh;
                var box = new Rect(x + gap, y + gap, cw - 2 * gap, rh - 2 * gap);
                Vector2 P(float fx, float fy) => new Vector2(region.sizeDelta.x * fx, -region.sizeDelta.y * fy);
                Vector2 S(float fw, float fh) => new Vector2(region.sizeDelta.x * fw, region.sizeDelta.y * fh);
                Picture(region, "station box", null, P(box.x, box.y), S(box.width, box.height), BoxFill);
                float lw = 2f / region.sizeDelta.x, lh = 2f / region.sizeDelta.y;
                Picture(region, "box line", null, P(box.x, box.y), S(box.width, lh), BoxLine); Picture(region, "box line", null, P(box.x, box.yMax - lh), S(box.width, lh), BoxLine);
                Picture(region, "box line", null, P(box.x, box.y), S(lw, box.height), BoxLine); Picture(region, "box line", null, P(box.xMax - lw, box.y), S(lw, box.height), BoxLine);
                var l = Text(region, new Rect(box.x + .01f, box.y + box.height * .06f, box.width - .02f, box.height * .4f), "", 1.3f);
                var r = Text(region, new Rect(box.x + .01f, box.y + box.height * .48f, box.width - .02f, box.height * .46f), "", 1.5f);
                var al = Get(l, "alignment"); if (al != null) { SetProp(l, "alignment", Enum.ToObject(al.GetType(), 513)); SetProp(r, "alignment", Enum.ToObject(al.GetType(), 513)); }   // MidlineLeft
                // pilot: "hp / weapon info screen is clipping outside of the screen size", then "still clipping a bit on the right side":
                // Text() already shrinks a line to its box (auto size down to 6); a line that still does not fit ends in "..." inside its
                // box instead of running off the face (TMP overflow mode Ellipsis)
                foreach (var t in new[] { l, r })
                    if (Get(t, "overflowMode") is Enum om) SetProp(t, "overflowMode", Enum.ToObject(om.GetType(), 1));
                SetProp(l, "color", LedTitle);
                rowLeft.Add(l); rowRight.Add(r);
            }
            return n;
        }
        // a set's store (its mount's name) and rounds left: the game's weapons listed under its hardpoints' index, only those that hang on
        // that very hardpoint (all our wing pylons share one index, so the index alone gave every pylon the whole wing's rounds)
        // a mount whose prefab holds no Weapon (the Pave Spike pod) has no rounds to count: its name alone, never as spent
        readonly Dictionary<UnityEngine.Object, bool> armedMounts = new Dictionary<UnityEngine.Object, bool>();
        bool Armed(UnityEngine.Object mount)
        {
            if (armedMounts.TryGetValue(mount, out var armed)) return armed;
            var weapon = mount.GetType().Assembly.GetType("Weapon", false); var prefab = Get(mount, "prefab") as GameObject;
            return armedMounts[mount] = weapon == null || !prefab || prefab.GetComponentInChildren(weapon, true);
        }
        (string store, int ammo, bool mounted, bool armed) SetState(object set)
        {
            var mount = A55BCompat.MountOf(Get(set, "mount") ?? Get(set, "weaponMount"));   // 0.35: Loadout.Mount; 0.34.6: WeaponMount
            if (!mount) return ("EMPTY", 0, false, true);
            string name = Get(mount, "mountName") as string; var info = Get(mount, "info") as UnityEngine.Object;
            if (info && Get(info, "shortName") is string sn && sn.Length > 0) name = sn;
            int ammo = 0; var byIndex = Get(weaponManager, "HardpointsIndexes") as IDictionary;
            if (Get(set, "hardpoints") is IList hps && byIndex != null)
                foreach (var hp in hps)
                    if (Get(hp, "HardpointIndex") is int idx && byIndex.Contains(idx) && byIndex[idx] is IList ws)
                        foreach (var w in ws) if (w is UnityEngine.Object wo && wo && ReferenceEquals(Get(w, "hardpoint"), hp) && Get(w, "ammo") is int a) ammo += a;
            return (string.IsNullOrEmpty(name) ? "STORE" : name, ammo, true, Armed(mount));
        }

        // ---------------------------------------------------------------- engines: the thrust dials at our full thrust
        int ThrustScale(Transform ct)
        {
            int n = 0; var panel = Named(ct, "Engine Panel1"); if (!panel) panel = Named(canvasGo.transform, "Engine Panel1");
            if (!panel) return 0;
            foreach (var c in panel.GetComponentsInChildren<Component>(true))
                if (c && c.GetType().Name == "EngineTelemetry" && Get(c, "thrustGauge") is object g && g != null) { SetProp(g, "maxValue", engineMaxThrust); n++; }
            return n;
        }

        // ---------------------------------------------------------------- the game's blue screen once the nose has failed
        bool NoseFailed()
        {
            if (ReferenceEquals(nosePart, null)) return false;   // not given
            if (!nosePart) return true;                          // given and destroyed (the nose gone with its debris)
            if (A55BCompat.PartDetached(nosePart)) return true;
            return fHp != null && FastRead.Float(fHp, nosePart, 100f) < bsodNoseHp;
        }
        void Break()
        {
            broken = true;
            // pilot, 2026-12-18 ("All screen except the flare/weapon screen at the top should be affected ... like in stock"): the four
            // big screens take the game's blue screen; the strip (flares, weapon, ammo, lased targets) keeps working and our screen
            // camera keeps drawing it (until then the strip went blue too). The HUD patches (wing gauge, stall angle) carry on, and
            // since 2026-12-19 the game's HUD weapon and countermeasure apps show throughout (A55BPhysicalHud.HiddenApps is empty).
            var ga = Type.GetType("GameAssets, Assembly-CSharp");
            var inst = ga?.GetProperty("i", AnyStatic)?.GetValue(null, null) ?? UpStatic(ga, "i")?.GetValue(null);
            bsod = inst != null ? Get(inst, "BSOD") as Material : null;
            foreach (var r in new[] { centreFace, mapFace, enginesFace, healthFace })
            {
                if (!r) continue;
                r.SetPropertyBlock(null);
                if (bsod) r.sharedMaterial = bsod; else Show(r, Texture2D.blackTexture, new Vector4(1, 1, 0, 0));
            }
            if (camBackdrop) camBackdrop.gameObject.SetActive(false);
            // the radar fails with the nose (0.35 IL: the game's Radar, on the nose part, switches off only on a damage event that
            // says detached or 0 HP; a nose lost with the section it hangs from, or shot below bsodNoseHp, sends neither): switched off
            // as the game does it, TargetDetector.DisableTargetDetector
            bool radarOff = false;
            try
            {
                var radarType = Type.GetType("Radar, Assembly-CSharp", false);
                var radar = radarType == null ? null : (nosePart ? nosePart.GetComponent(radarType) : null) ?? (aircraft ? aircraft.GetComponentInChildren(radarType, true) : null);
                var off = radar ? FindMethod(radar.GetType(), "DisableTargetDetector") : null;
                if (off != null) { off.Invoke(radar, null); radarOff = true; }
            }
            catch (Exception e) { Debug.LogWarning("A55BScreens: radar not switched off after the nose failed: " + e.Message); }
            if (!radarOff) Debug.LogWarning("A55BScreens: the nose failed but no radar was found to switch off");   // fail-safe only (release log audit, 2026-12-18)
        }
        static MethodInfo FindMethod(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { var m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null); if (m != null) return m; }
            return null;
        }

        // ---------------------------------------------------------------- HUD wing-sweep icon: our body half and wing in the game's gauge
        bool sweepDone; float nextSweep; readonly HashSet<int> sweepPatched = new HashSet<int>();
        sealed class SweepGauge
        {
            public Component label, gauge, arcImg, maxLabel, limitSrc; public object wing; public RectTransform wingImg, arc, maxRect, body; public A55BSweepLimit limit;
            // made once at patch time (review fixes, 2026-12-18): the wing's angle and limit, the labels' text and colour, the sector's fill
            public Func<float> wingAngle, upperLimit; public Action<string> setLabel, setMax; public Func<Color> labelColour; public Action<Color> setMaxColour, setArcColour; public int shown = int.MinValue;
            public Action<float> setArcFill; public int maxShown = int.MinValue; public TfrLabel tfr;
        }
        readonly List<SweepGauge> sweepLabels = new List<SweepGauge>();
        FieldInfo fGaugeOpacity; readonly Vector3[] wingCorners = new Vector3[4];
        // pilot, 2026-12-09: "Can we add it [the max wing sweep] to the player HUD? Like next to the wing sweep?", then "we could make it
        // red on the HUD where its limited and have that red area disappear as munitions are used"; 2026-12-10: "move the MAX degree
        // indicator on the HUD to the opposite side of the plane diagram, so on the right of where the WING degree indicator is". While
        // wing stores limit the sweep (A55BSweepLimit), a copy of the gauge's label right of the body art shows the allowed leading-edge
        // sweep (the controller's upper limit, which the limiter sets), in the WING label's colour and fade, and a red sector (a radially
        // filled disc, centred on the wing's hinge, the wing's length in radius) covers the sweep from that limit to full sweep: the range
        // the wing may not enter. It shrinks as rounds come off and the limit moves back.
        static readonly Color LimitArcColour = new Color(1f, .16f, .12f, .42f);
        const float MaxLabelGap = .15f;   // between the body art and the MAX label, in label heights
        readonly Vector3[] labelCorners = new Vector3[4];
        // the actual leading-edge sweep in each patched gauge's label, after the game's Refresh has written the commanded one
        void SweepLabels()
        {
            for (int i = sweepLabels.Count - 1; i >= 0; i--)
            {
                var sg = sweepLabels[i]; var l = sg.label; var w = sg.wing;
                if (!l || w == null || (w is UnityEngine.Object uo && !uo)) { sweepLabels.RemoveAt(i); ArmHudScans(); continue; }   // gone: look for its successor
                if (sg.wingAngle == null) continue;
                float a = sg.wingAngle();
                bool limited = sg.limit && sg.limit.Limited && sg.upperLimit != null;
                float m = limited ? sg.upperLimit() : 0f;
                var text = WingText(Steady(a, ref sg.shown));   // written each frame over the commanded angle the game's Refresh writes
                if (sg.setLabel != null) sg.setLabel(text); else SetProp(l, "text", text);
                TfrFrame(sg.tfr);
                if (fGaugeOpacity == null && sg.gauge) fGaugeOpacity = sg.gauge.GetType().GetField("opacity", Any);
                float op = sg.gauge && fGaugeOpacity != null ? FastRead.Float(fGaugeOpacity, sg.gauge, 1f) : 1f;
                // the MAX label: right of the body art, level with the WING label, its colour and visibility
                if (sg.maxLabel && sg.maxRect)
                {
                    bool lit = limited && l is Behaviour lb && lb.enabled && lb.gameObject.activeInHierarchy;
                    if (sg.maxRect.gameObject.activeSelf != limited) sg.maxRect.gameObject.SetActive(limited);
                    if (limited)
                    {
                        int md = Degrees(m);
                        if (md != sg.maxShown) { sg.maxShown = md; if (sg.setMax != null) sg.setMax(MaxText(md)); else SetProp(sg.maxLabel, "text", MaxText(md)); }
                        if (sg.maxLabel is Behaviour mb) mb.enabled = lit;
                        if (sg.labelColour != null && sg.setMaxColour != null) sg.setMaxColour(sg.labelColour());
                        else if (Get(l, "color") is Color lc) SetProp(sg.maxLabel, "color", lc);
                        var lr = (RectTransform)l.transform; lr.GetWorldCorners(labelCorners);
                        float right = float.MinValue;
                        if (sg.body) { sg.body.GetWorldCorners(wingCorners); foreach (var c in wingCorners) right = Mathf.Max(right, c.x); }
                        else right = labelCorners[2].x;
                        float h = Mathf.Abs(labelCorners[1].y - labelCorners[0].y);
                        sg.maxRect.position = new Vector3(right + MaxLabelGap * h + sg.maxRect.pivot.x * Mathf.Abs(labelCorners[2].x - labelCorners[0].x), lr.position.y, lr.position.z);
                    }
                }
                var arc = sg.arc; var arcImg = sg.arcImg; var wingImg = sg.wingImg;
                if (!arc || !arcImg || !wingImg) continue;
                bool show = limited && op > .01f && sg.limit.FullDisplayAngle > m;
                if (arc.gameObject.activeSelf != show) arc.gameObject.SetActive(show);
                if (!show) continue;
                // the wing's span now: hinge (its pivot) to its farthest corner, in the sector's parent's units; the game turns the wing
                // by +sweep about z (counter-clockwise), so the limit's direction is that turned by (limit - now)
                var parent = (RectTransform)arc.parent; wingImg.GetWorldCorners(wingCorners);
                Vector3 hinge = wingImg.position, far = wingCorners[0];
                foreach (var c in wingCorners) if ((c - hinge).sqrMagnitude > (far - hinge).sqrMagnitude) far = c;
                var v = parent.InverseTransformVector(far - hinge); float r = new Vector2(v.x, v.y).magnitude;
                float start = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg + (m - a);
                arc.localPosition = parent.InverseTransformPoint(hinge); arc.localEulerAngles = new Vector3(0, 0, start);
                arc.sizeDelta = new Vector2(2 * r, 2 * r);
                float fill = Mathf.Clamp01((sg.limit.FullDisplayAngle - m) / 360f);
                if (sg.setArcFill != null) sg.setArcFill(fill); else SetProp(arcImg, "fillAmount", fill);
                var col = LimitArcColour; col.a *= op;
                if (sg.setArcColour != null) sg.setArcColour(col); else SetProp(arcImg, "color", col);
            }
        }        // a white disc for the sector (filled radially by the game's UI Image)
        static Sprite discSprite;
        static Sprite Disc()
        {
            if (discSprite) return discSprite;
            const int n = 128; var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x + .5f - n / 2f, y + .5f - n / 2f).magnitude / (n / 2f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((1f - d) * n / 4f)));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return discSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f);
        }
        // Stall warning (pilot, 2026-12-17: "I think the stall warning triggers too easily on turns?"). The game's HUD AoADisplay
        // sounds the horn and flashes STALL above its hornThreshold, a number on the HUD extras prefab: ours is the AB-4's
        // (a stock placeholder, patched in at load), 15 deg, as on every stock bomber and trainer; the fighters have 30. Our wing's
        // lift peaks at 17 deg (CLmax 1.30), and a hard turn near corner speed rides at 15-17 deg, so the horn sounded through every
        // max-rate turn while the wing was still short of its peak. The horn and the AoA number's red end now sit StallHornDeg,
        // just past the peak, on the displays showing this aircraft only. Checked every second: each spawn builds a new HUD
        const float StallHornDeg = 18f, StallHornMaxDeg = 60f;
        bool hornDone; float nextHorn; readonly HashSet<int> hornPatched = new HashSet<int>();
        void StallHorn()
        {
            var dt = Type.GetType("AoADisplay, Assembly-CSharp"); if (dt == null) { hornDone = true; return; }
            foreach (var o in FindObjectsOfType(dt))
            {
                if (!(o is Component d) || !d || hornPatched.Contains(d.GetInstanceID())) continue;
                if (!ReferenceEquals(Get(d, "aircraft"), aircraft)) continue;   // not yet initialised, or another aircraft's
                var fh = Up(dt, "hornThreshold"); var fg = Up(dt, "gradientMax");
                if (fh == null || !(fh.GetValue(d) is float was) || was <= 0f || was >= StallHornMaxDeg) { hornDone = true; return; }
                fh.SetValue(d, StallHornDeg);
                if (fg != null && fg.GetValue(d) is float) fg.SetValue(d, StallHornDeg);
                hornPatched.Add(d.GetInstanceID());
                patchedTargets.Add(d); hornPending = false;   // applied: no more scans until re-armed
            }
        }
        // Game 0.35 (pilot, 2026-12-17: "why do i still get stall warning when turning on the A-55B at speeds 500+kph?"): the new
        // physical HUD has its own NuclearOption.PhysicalHUD.PhysicalAoADisplay, whose hornThreshold and gradientMax come from the
        // game's HUD prefab (15 deg by default) and never from the aircraft (0.35 IL: only its constructor writes them), so the patch
        // above, on the legacy AoADisplay, never reached it. The same StallHornDeg is set while the display shows this aircraft, and
        // the game's values go back when it shows another aircraft or this component goes (the physical HUD outlives the aircraft).
        bool physHornDone; float nextPhysHorn;
        readonly Dictionary<Component, (float horn, float grad)> physHorn = new Dictionary<Component, (float, float)>();
        static Type physAoaType; static FieldInfo fPhysHorn, fPhysGrad;
        void PhysicalStallHorn()
        {
            if (physAoaType == null)
            {
                physAoaType = Type.GetType("NuclearOption.PhysicalHUD.PhysicalAoADisplay, Assembly-CSharp");
                if (physAoaType == null) { physHornDone = true; return; }   // no physical HUD in this game version
                fPhysHorn = Up(physAoaType, "hornThreshold"); fPhysGrad = Up(physAoaType, "gradientMax");
            }
            if (fPhysHorn == null) { physHornDone = true; return; }
            foreach (var o in FindObjectsOfType(physAoaType))
            {
                if (!(o is Component d) || !d) continue;
                bool ours = aircraft && ReferenceEquals(Get(d, "aircraft"), aircraft), patched = physHorn.TryGetValue(d, out var was);
                if (ours && !patched && fPhysHorn.GetValue(d) is float h && h > 0f && h < StallHornMaxDeg)
                {
                    physHorn[d] = (h, fPhysGrad?.GetValue(d) is float g ? g : float.NaN);
                    fPhysHorn.SetValue(d, StallHornDeg);
                    if (fPhysGrad != null) fPhysGrad.SetValue(d, StallHornDeg);
                    patchedTargets.Add(d); physHornPending = false;   // applied: no more scans until re-armed
                }
                else if (!ours && patched) { RestorePhysicalHorn(d, was); physHorn.Remove(d); }
            }
        }
        void RestorePhysicalHorn(Component d, (float horn, float grad) was)
        {
            if (!d || fPhysHorn == null) return;
            fPhysHorn.SetValue(d, was.horn);
            if (fPhysGrad != null && !float.IsNaN(was.grad)) fPhysGrad.SetValue(d, was.grad);
        }        // every live wing gauge in the AB-4's layout (scaler / pivotOffset / wingPivot / wingIcon, the body image "fuselage" beside
        // them): the first pass patched whichever gauge FindObjectOfType returned (another mod's, "body no") and the pilot still saw
        // the AB-4's. Checked every second: the game builds a new HUD with each spawn
        void SweepIcon()
        {
            if (!sweepBody || !sweepWing) { sweepDone = true; return; }
            var gt = Type.GetType("WingAngleGauge, Assembly-CSharp"); if (gt == null) { sweepDone = true; return; }
            foreach (var o in FindObjectsOfType(gt))
                if (o is Component g && g && !sweepPatched.Contains(g.GetInstanceID()) && PatchGauge(g))
                { sweepPatched.Add(g.GetInstanceID()); patchedTargets.Add(g); sweepPending = false; }   // applied: no more scans until re-armed
        }
        // every HUD component a scan has patched; one that has gone re-arms the scans (CheckPatchedTargets, every 0.5 s)
        readonly List<Component> patchedTargets = new List<Component>();
        void CheckPatchedTargets()
        {
            bool gone = false;
            for (int i = patchedTargets.Count - 1; i >= 0; i--) if (!patchedTargets[i]) { patchedTargets.RemoveAt(i); gone = true; }
            if (gone) ArmHudScans();
            // the boot handler goes on listening for the game's pause after its boot, and its sound source can be gone by then: each pause and resume
            // threw, and whatever the game had to tell after it was not told (2026-12-22, Player.log). It gets a silent one.
            if (bootHandler && !BootingNow())
            {
                fBootSound = fBootSound ?? bootHandler.GetType().GetField("bootSequenceAudioSource", Any);
                if (fBootSound != null && !(fBootSound.GetValue(bootHandler) is AudioSource had && had)) { var silent = bootHandler.gameObject.AddComponent<AudioSource>(); silent.playOnAwake = false; fBootSound.SetValue(bootHandler, silent); }
            }
        }
        FieldInfo fBootSound;
        bool PatchGauge(Component gauge)
        {
            // the gauge's "wingIcon" field is the turning wingPivot (stock prefab); the wing image is its child "wingIcon"
            var pivot = Get(gauge, "wingIcon") as RectTransform; if (!pivot) return false;
            var wing = Child(pivot, "wingIcon") as RectTransform; if (!wing) return false;
            var offset = pivot.parent as RectTransform; var scaler = offset ? offset.parent : null;
            var body = scaler ? Child(scaler, "fuselage") as RectTransform : null;
            if (!body) return false;   // not the AB-4's gauge layout: leave it
            float k = sweepUnitsPerMetre / Mathf.Max(1e-3f, sweepPpm);   // gauge units per art px
            var wImg = wing.GetComponent(imageTemplate ? imageTemplate.GetType() : typeof(Behaviour));
            if (wImg) { SetProp(wImg, "sprite", sweepWing); SetProp(wImg, "preserveAspect", false); }
            float ps = pivot ? Mathf.Max(1e-3f, pivot.localScale.x) : 1f;
            wing.localScale = Vector3.one; wing.sizeDelta = new Vector2(sweepWingGeo.x, sweepWingGeo.y) * k / ps;
            wing.pivot = new Vector2(sweepWingGeo.z / sweepWingGeo.x, 1f - sweepWingGeo.w / sweepWingGeo.y);
            // pilot: "the wing sweep graphic doesnt match the actual wing sweep". The gauge turns the pivot by the leading edge's sweep
            // (SwingWingController.displayAngleMin..Max, the builder's SpreadLeSweep..+SweepMax); our art is drawn spread, already at
            // displayAngleMin, so the image is turned back by that much. The label the game writes is the commanded sweep (the sweep
            // input, customAxis1); LateUpdate writes the actual one over it (sweepLabels)
            var wingIf = Get(gauge, "wingAngleInterface");
            float aMin = wingIf != null && Get(wingIf, "displayAngleMin") is float m0 ? m0 : 0f;
            wing.localRotation = Quaternion.Euler(0, 0, -aMin);
            if (wingIf != null && Get(gauge, "label") is Component lbl)
            {
                // the limit's red sector: a radially filled UI Image behind the wing, driven by SweepLabels only
                RectTransform arc = null; Component arcImg = null;
                var it = imageTemplate ? imageTemplate.GetType() : null;
                if (it != null)
                {
                    var go = new GameObject("wingLimitArc", typeof(RectTransform)); go.layer = pivot.gameObject.layer;
                    arc = (RectTransform)go.transform; arc.SetParent(pivot.parent, false); arc.SetSiblingIndex(pivot.GetSiblingIndex());
                    arc.anchorMin = arc.anchorMax = new Vector2(.5f, .5f); arc.pivot = new Vector2(.5f, .5f);
                    arcImg = go.AddComponent(it);
                    SetProp(arcImg, "sprite", Disc()); SetProp(arcImg, "raycastTarget", false);
                    void SetEnum(string n, int v) { var p = it.GetProperty(n); if (p != null && p.CanWrite) p.SetValue(arcImg, Enum.ToObject(p.PropertyType, v), null); }
                    SetEnum("type", 3); SetEnum("fillMethod", 4); SetProp(arcImg, "fillOrigin", 1); SetProp(arcImg, "fillClockwise", false);   // Filled, Radial360, from the right, counter-clockwise
                    SetProp(arcImg, "fillAmount", 0f); SetProp(arcImg, "color", LimitArcColour);
                    go.SetActive(false);
                }
                A55BSweepLimit lim = null;   // the limiter driving this gauge's wing (matched by its controller, wherever it sits)
                foreach (var sl in FindObjectsOfType<A55BSweepLimit>()) if (sl && ReferenceEquals(sl.swingWing, wingIf)) { lim = sl; break; }
                // the MAX label: a copy of the gauge's label, left-aligned, placed right of the body art each frame (SweepLabels)
                var mx = Instantiate(lbl.gameObject, lbl.transform.parent, false); mx.name = "wingLimitLabel";
                var mxLabel = mx.GetComponent(lbl.GetType());
                var ap = lbl.GetType().GetProperty("alignment");
                if (mxLabel && ap != null && ap.CanWrite && ap.GetValue(lbl, null) is Enum al)
                {
                    string n = al.ToString(), v = Array.Find(new[] { "Top", "Bottom", "Baseline", "Midline", "Capline" }, n.StartsWith) ?? "";
                    try { ap.SetValue(mxLabel, Enum.Parse(ap.PropertyType, v + "Left"), null); } catch { }
                }
                mx.SetActive(false);
                sweepLabels.Add(new SweepGauge { tfr = MakeTfrLabel(lbl), label = lbl, wing = wingIf, gauge = gauge, wingImg = wing, arc = arc, arcImg = arcImg, limit = lim,
                                                 maxLabel = mxLabel, maxRect = mx.transform as RectTransform, body = body,
                                                 wingAngle = Call<float>(wingIf, wingIf.GetType().GetMethod("GetWingAngle", Any, null, Type.EmptyTypes, null)),
                                                 upperLimit = Call<float>(wingIf, wingIf.GetType().GetMethod("GetUpperAngleLimit", Any, null, Type.EmptyTypes, null)),
                                                 setLabel = Setter<string>(lbl, "text"), setMax = Setter<string>(mxLabel, "text"),
                                                 labelColour = Getter<Color>(lbl, "color"), setMaxColour = Setter<Color>(mxLabel, "color"),
                                                 setArcFill = Setter<float>(arcImg, "fillAmount"), setArcColour = Setter<Color>(arcImg, "color") });
            }
            if (body && offset)
            {
                var bImg = body.GetComponent(imageTemplate ? imageTemplate.GetType() : typeof(Behaviour));
                if (bImg) { SetProp(bImg, "sprite", sweepBody); SetProp(bImg, "preserveAspect", false); }
                body.localScale = Vector3.one; body.localRotation = Quaternion.identity;
                body.sizeDelta = new Vector2(sweepBodyGeo.x, sweepBodyGeo.y) * k;
                body.pivot = new Vector2(sweepBodyGeo.z / sweepBodyGeo.x, 1f - sweepBodyGeo.w / sweepBodyGeo.y);
                body.anchorMin = body.anchorMax = offset.anchorMin; body.anchoredPosition = offset.anchoredPosition + (pivot ? pivot.anchoredPosition : Vector2.zero) + wing.anchoredPosition * ps;
            }
            ClearLabel(gauge.transform);
            Debug.Log($"A55BScreens: HUD wing-sweep icon is the A-55B's ({gauge.gameObject.name})");
            return true;
        }
        // pilot, 2026-12-09: "the word WING is clipping the altimeter HUD": the gauge's "label" is moved down until its box is
        // LabelMargin under the altitude readout's box wherever the two overlap across
        const float LabelMargin = 4f;
        void ClearLabel(Transform gauge)
        {
            var label = Child(gauge, "label") as RectTransform; if (!label) return;
            var root = gauge.root;
            Rect Box(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
            var lb = Box(label);
            foreach (var t in root.GetComponentsInChildren<RectTransform>(true))
            {
                if (t.name != "Altitude" || t.IsChildOf(gauge)) continue;
                var ab = Box(t);
                if (ab.xMax <= lb.xMin || ab.xMin >= lb.xMax || lb.yMax + lb.height <= ab.yMin - LabelMargin * label.lossyScale.y) continue;
                float down = lb.yMax + lb.height - (ab.yMin - LabelMargin * label.lossyScale.y);   // a label's height left free for the TFR text over WING
                if (down <= 0) continue;
                label.position -= new Vector3(0, down, 0);
                lb = Box(label);
            }
        }

        // ---------------------------------------------------------------- health: the damage panel's outline and fills
        void PartsPicture(RectTransform region, Rect frac)
        {
            float bw = region.sizeDelta.x * frac.width, bh = region.sizeDelta.y * frac.height, s = Mathf.Min(bw, bh);
            float x0 = region.sizeDelta.x * frac.x + (bw - s) / 2, y0 = region.sizeDelta.y * frac.y + (bh - s) / 2;
            for (int i = 0; i < parts.Length && i < partRects.Length && i < partSprites.Length; i++)
            {
                var q = partRects[i];
                partImages.Add(Picture(region, "part " + i, partSprites[i], new Vector2(x0 + q.x * s, -(y0 + q.y * s)), new Vector2((q.z - q.x) * s, (q.w - q.y) * s), Healthy));
            }
            if (outline) Picture(region, "outline", outline, new Vector2(x0, -y0), new Vector2(s, s), OutlineTint);
            if (parts.Length > 0 && parts[0]) { fHp = Up(parts[0].GetType(), "hitPoints"); }
        }

        // ---------------------------------------------------------------- map: the game's map, north up, centred on us
        Component dynMap; RectTransform mapRT, mapTerrain, mapIcons, mapRotor; float mapFactor; bool mapFailed;
        Transform iconFrame; MethodInfo mToGlobal, mAsVector3; Func<Vector3, Vector3> toGlobal;
        // our position in the game's global frame (GlobalPositionExtensions.ToGlobalPosition(p).AsVector3())
        Vector3 GlobalOf(Vector3 p) => toGlobal != null ? toGlobal(p) : (Vector3)mAsVector3.Invoke(mToGlobal.Invoke(null, new object[] { p }), null);
        readonly List<Component> iconPool = new List<Component>();
        void MapSetup()
        {
            var dmType = Type.GetType("DynamicMap, Assembly-CSharp");
            dynMap = dmType != null ? UpStatic(dmType, "i")?.GetValue(null) as Component : null;
            if (!dynMap && dmType != null) foreach (var o in Resources.FindObjectsOfTypeAll(dmType)) if (o is Component c && c.gameObject.scene.IsValid()) { dynMap = c; break; }
            var mapGo = dynMap ? Get(dynMap, "mapImage") as GameObject : null;
            if (!mapGo || !imageTemplate) { Debug.LogWarning("A55BScreens: the game's map was not found, the map face stays dark"); return; }
            mapRT = (RectTransform)mapGo.transform;
            var srcImg = mapGo.GetComponent(imageTemplate.GetType());
            var sprite = srcImg ? Get(srcImg, "sprite") as Sprite : null;
            mapFactor = Get(dynMap, "mapDisplayFactor") is float f ? f : 0f;
            var bg = Get(dynMap, "mapBackground") as Component;
            Color bgc = bg && Get(bg, "color") is Color c0 ? c0 : Color.black; bgc.a = 1f;
            Picture(regMap, "map background", null, Vector2.zero, regMap.sizeDelta, bgc);
            // heading up (pilot: "the map should have the plane fixed forward and the map rotate depending on my trajectory"): the map
            // and its icons on a rotor at the face's middle, turned by our heading
            var rg = new GameObject("A55B map rotor", typeof(RectTransform)); rg.layer = regMap.gameObject.layer;
            mapRotor = (RectTransform)rg.transform; mapRotor.SetParent(regMap, false);
            mapRotor.anchorMin = mapRotor.anchorMax = new Vector2(0, 1); mapRotor.pivot = new Vector2(.5f, .5f); mapRotor.sizeDelta = Vector2.zero;
            mapRotor.anchoredPosition = new Vector2(regMap.sizeDelta.x / 2, -regMap.sizeDelta.y / 2);
            var tc = srcImg && Get(srcImg, "color") is Color c1 ? c1 : Color.white;
            var terrain = Picture(mapRotor, "map", sprite, Vector2.zero, mapRT.sizeDelta, tc);
            mapTerrain = (RectTransform)terrain.transform; mapTerrain.pivot = mapRT.pivot;
            var ig = new GameObject("A55B map icons", typeof(RectTransform)); ig.layer = regMap.gameObject.layer;
            mapIcons = (RectTransform)ig.transform; mapIcons.SetParent(mapRotor, false);
            mapIcons.anchorMin = mapIcons.anchorMax = new Vector2(0, 1); mapIcons.pivot = new Vector2(0, 1); mapIcons.anchoredPosition = Vector2.zero; mapIcons.sizeDelta = Vector2.zero;
            var gpx = Type.GetType("GlobalPositionExtensions, Assembly-CSharp");
            mToGlobal = gpx?.GetMethod("ToGlobalPosition", AnyStatic, null, new[] { typeof(Vector3) }, null);
            mAsVector3 = mToGlobal?.ReturnType.GetMethod("AsVector3", Any, null, Type.EmptyTypes, null);
            // the two calls as one compiled delegate (review fixes, 2026-12-18: MapFrame boxed through Invoke every frame)
            if (mToGlobal != null && mAsVector3 != null && mAsVector3.ReturnType == typeof(Vector3))
                try
                {
                    var p = System.Linq.Expressions.Expression.Parameter(typeof(Vector3), "p");
                    var body = System.Linq.Expressions.Expression.Call(System.Linq.Expressions.Expression.Call(mToGlobal, p), mAsVector3);
                    toGlobal = System.Linq.Expressions.Expression.Lambda<Func<Vector3, Vector3>>(body, p).Compile();
                }
                catch (Exception) { toGlobal = null; }
            if (!sprite || mapFactor <= 0) Debug.LogWarning($"A55BScreens: the game's map has {(sprite ? "" : "no image, ")}scale {mapFactor}");
        }

        // a point of the map icons' frame (the game puts an icon at its unit's global position x mapDisplayFactor in its parent) in
        // the game's map image space
        Vector2 MapLocal(Transform frame, Vector3 local) => frame && mapRT ? (Vector2)mapRT.InverseTransformPoint(frame.TransformPoint(local)) : (Vector2)local;

        void MapUpdate()
        {
            if (mapFailed || !mapTerrain || !mapRT || !aircraft) return;
            float W = regMap.sizeDelta.x, H = regMap.sizeDelta.y;
            var list = Get(dynMap, "mapIcons") as IList;
            Component own = null;
            if (list != null) foreach (var o in list) if (o is Component ic && ic && Get(ic, "unit") as Component == aircraft) { own = ic; break; }
            var ownImg = own ? Get(own, "iconImage") as Component : null;
            if (ownImg && !iconFrame) iconFrame = ownImg.transform.parent;
            // where we are on the game's map, now (the icons move at the map's own pace)
            Vector2 here;
            if (mToGlobal != null && mAsVector3 != null && iconFrame && mapFactor > 0)
            {
                var gp = GlobalOf(aircraft.transform.position);
                here = MapLocal(iconFrame, new Vector3(gp.x * mapFactor, gp.z * mapFactor, 0));
            }
            else if (ownImg) here = mapRT.InverseTransformPoint(ownImg.transform.position);
            else return;
            float z = mapFactor > 0 ? H / (mapRangeMetres * mapFactor) : 1f;
            mapTerrain.localScale = new Vector3(z, z, 1);
            // the icons lie in map coordinates (x z) on a sheet that slides with the map, so the map can follow us every frame
            // (MapFrame) while the icons are refreshed at mapEvery; the rotor's centre is the face's
            mapHere = here; mapZoom = z; mapPlaced = true;
            float reach = Mathf.Sqrt(W * W + H * H) / 2;
            // the icons: the game's, where the game shows them (stale while the game's map is not updating, as the game's own)
            float mapLossy = Mathf.Abs(mapRT.lossyScale.x) > 1e-9f ? mapRT.lossyScale.x : 1f;
            float SizeOf(Component img) { var r = (RectTransform)img.transform; return Mathf.Max(r.rect.width, r.rect.height) * Mathf.Abs(r.lossyScale.x / mapLossy); }
            float unit = ownImg ? SizeOf(ownImg) : 0f;
            float k = unit > 1e-6f ? mapOwnIcon * H / unit : 0f;
            int used = 0; Component ownCopy = null;
            if (list != null)
                foreach (var o in list)
                {
                    if (!(o is Component ic) || !ic || !ic.gameObject.activeInHierarchy) continue;
                    var img = Get(ic, "iconImage") as Component; if (!img || !(img is Behaviour ib) || !ib.isActiveAndEnabled) continue;
                    var col = Get(img, "color") is Color cc ? cc : Color.white; if (col.a < .02f) continue;
                    bool mine = ic == own;
                    Vector2 p = mine ? here : (Vector2)mapRT.InverseTransformPoint(img.transform.position);
                    var at = p * z;
                    float sz = k > 0 ? SizeOf(img) * k : mapOwnIcon * H * .8f;
                    if (((p - here) * z).magnitude > reach + sz) continue;
                    var copy = Pooled(used++);
                    var r = (RectTransform)copy.transform;
                    var ir = (RectTransform)img.transform; float aspect = ir.rect.height > 1e-6f ? ir.rect.width / ir.rect.height : 1f;
                    r.sizeDelta = aspect >= 1 ? new Vector2(sz, sz / aspect) : new Vector2(sz * aspect, sz);
                    r.anchoredPosition = at;
                    float rot = mine ? -aircraft.transform.eulerAngles.y : img.transform.eulerAngles.z - mapRT.eulerAngles.z;
                    r.localRotation = Quaternion.Euler(0, 0, rot);
                    SetProp(copy, "sprite", Get(img, "sprite")); SetRaw(copy, "color", col);
                    if (mine) ownCopy = copy;
                }
            for (int i = used; i < iconPool.Count; i++) if (iconPool[i]) iconPool[i].gameObject.SetActive(false);
            if (ownCopy) ownCopy.transform.SetAsLastSibling();   // ours over the rest
            mapOwnCopy = ownCopy ? (RectTransform)ownCopy.transform : null;
            MapFrame();
        }

        // Pilot, 2026-12-18: "Increase the refresh rate of the minimap on the cockpit dash". The map used to move, turn and
        // redraw its icons together every mapEvery (0.1 s), so it stepped ten times a second in a turn. Now our own position
        // and heading move the map, the icon sheet and our own icon every frame (one position lookup), and the other icons
        // are refreshed every mapEvery (0.05 s, was 0.1), both only while the pilot looks from the cockpit
        Vector2 mapHere; float mapZoom = 1f; bool mapPlaced; RectTransform mapOwnCopy;
        void MapFrame()
        {
            if (mapFailed || !mapPlaced || !mapTerrain || !mapRotor || !mapIcons || !aircraft) return;
            if (mToGlobal != null && mAsVector3 != null && iconFrame && mapFactor > 0)
            {
                var gp = GlobalOf(aircraft.transform.position);
                mapHere = MapLocal(iconFrame, new Vector3(gp.x * mapFactor, gp.z * mapFactor, 0));
            }
            var shift = -mapHere * mapZoom;
            mapTerrain.anchoredPosition = shift; mapIcons.anchoredPosition = shift;
            float yaw = aircraft.transform.eulerAngles.y;         // compass heading (world +z north, clockwise)
            mapRotor.localRotation = Quaternion.Euler(0, 0, yaw);
            if (mapOwnCopy) { mapOwnCopy.anchoredPosition = mapHere * mapZoom; mapOwnCopy.localRotation = Quaternion.Euler(0, 0, -yaw); }
        }
        Component Pooled(int i)
        {
            while (iconPool.Count <= i)
            {
                var img = Picture(mapIcons, "icon", null, Vector2.zero, new Vector2(10, 10), Color.white);
                var r = (RectTransform)img.transform; r.pivot = new Vector2(.5f, .5f);
                iconPool.Add(img);
            }
            var c = iconPool[i]; if (!c.gameObject.activeSelf) c.gameObject.SetActive(true);
            return c;
        }

        // no tac screen (not the local pilot's aircraft, or not bound yet): the faces dark, not the material's plain glow
        bool blanked;
        void Blank() { blanked = true; var o = new Vector4(1, 1, 0, 0); foreach (var r in new[] { centreFace, mapFace, enginesFace, healthFace, stripFace }) Show(r, Texture2D.blackTexture, o); }

        void Show(Renderer r, Texture tex, Vector4 st)
        {
            if (!r || !tex) return;
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetTexture("_BaseMap", tex); block.SetTexture("_EmissionMap", tex); block.SetVector("_BaseMap_ST", st);
            block.SetFloat("_Smoothness", 0f); block.SetFloat("_Metallic", 1f);   // metallic: black reflects nothing (at 0 it kept a 4 % veil; pilot, 2026-12-21: no green background)
            float e = tex == Texture2D.blackTexture ? 0f : emission; block.SetColor("_EmissionColor", new Color(e, e, e));
            r.SetPropertyBlock(block);
        }

        Component heatCircle; PropertyInfo pCircleFill, pCircleColor; float circleLevel = -1f;
        Transform heatNeedle; Component heatReading; Component[] jetNozzles; FieldInfo fIrSource, fIrIntensity; MethodInfo mIrMax;
        // HEAT: the engines' IR glow as the game's missiles see it (JetNozzle.irSource.intensity against the nozzle's full-reheat GetIRMax),
        // the mean of the engines, on the copied dial: needle every frame, reading with the text
        // the reading is the heat number itself, the engines' summed IR intensity, as the stock heat readouts (pilot, 2026-12-13:
        // "should behave exactly like the stock ones that shows you the HEAT number instead of a percent"); the needle its share
        // of the summed full-reheat IR
        float heatNow;
        void UpdateHeat()
        {
            float level = EngineHeat();
            heatNeedle.localEulerAngles = Vector3.forward * level * -300f;
            if (heatCircle && Mathf.Abs(level - circleLevel) > .001f)
            {
                circleLevel = level;
                // as StatusGauges.Gauge.Update: 0.84 x value / maxValue
                if (setCircleFill != null) setCircleFill(.84f * level); else pCircleFill.SetValue(heatCircle, .84f * level);
                if (barGradient != null) { var c = A55BTheme.Tint(barGradient.Evaluate(1f - level)); if (setCircleColour != null) setCircleColour(c); else pCircleColor.SetValue(heatCircle, c); }
            }
            if (heatReading && Time.time >= nextHeatText)
            {
                nextHeatText = Time.time + textEvery;
                int tenths = Mathf.RoundToInt(heatNow * 10f);   // the reading's text is made only when its one decimal changes
                if (tenths != heatShown) { heatShown = tenths; SetProp(heatReading, "text", $"{heatNow:F1}"); }
            }
        }
        float nextHeatText, nextNozzleScan; int heatShown = int.MinValue; Action<float> setCircleFill; Action<Color> setCircleColour; Func<float>[] irMaxOf;
        float EngineHeat()
        {
            // the aircraft's own nozzles by the game's JetNozzle.aircraft (2026-12-13, pilot: "HEAT indicator in the cabin still not
            // working": a search under the root found none, as the A-55B's sections leave the root at spawn); looked for again every
            // 2 s until found
            if ((jetNozzles == null || jetNozzles.Length == 0) && Time.time >= nextNozzleScan)
            {
                nextNozzleScan = Time.time + 2f;
                var list = new List<Component>(); var t = Type.GetType("JetNozzle, Assembly-CSharp");
                if (t != null && aircraft)
                    foreach (var o in UnityEngine.Object.FindObjectsOfType(t))
                        if (o is Component c && ReferenceEquals(Get(c, "aircraft"), aircraft)) list.Add(c);
                jetNozzles = list.ToArray();
                // each nozzle's GetIRMax as a delegate, made once (it was Invoked, boxed, every frame)
                irMaxOf = new Func<float>[jetNozzles.Length];
                for (int i = 0; i < jetNozzles.Length; i++)
                {
                    mIrMax = mIrMax ?? jetNozzles[i].GetType().GetMethod("GetIRMax", Any, null, Type.EmptyTypes, null);
                    irMaxOf[i] = Call<float>(jetNozzles[i], mIrMax);
                }
            }
            heatNow = 0f;
            if (jetNozzles == null) return 0f;
            float sum = 0f, sumMax = 0f;
            for (int i = 0; i < jetNozzles.Length; i++)
            {
                var nz = jetNozzles[i]; if (!nz) continue;
                fIrSource = fIrSource ?? Up(nz.GetType(), "irSource");
                var src = FastRead.Object(fIrSource, nz); if (src == null || mIrMax == null) continue;
                fIrIntensity = fIrIntensity ?? Up(src.GetType(), "intensity");
                float max = i < irMaxOf.Length && irMaxOf[i] != null ? irMaxOf[i]() : mIrMax.Invoke(nz, null) is float m ? m : 0f;
                if (max <= 0f || fIrIntensity == null) continue;
                sum += FastRead.Float(fIrIntensity, src); sumMax += max;
            }
            heatNow = sum;
            return sumMax > 0f ? Mathf.Clamp01(sum / sumMax) : 0f;
        }

        // ---------------------------------------------------------------- the strip: weapon, ammo, flares, lased targets
        // pilot, 2026-12-17: "the ammo / flare / weapon select screen needs to refresh much faster since that's the source of truth now
        // for flares and ammo": every StripEvery (was the 0.25 s readout rate); a text is written only when it changes
        const float StripEvery = .05f;
        float nextStrip;
        readonly Dictionary<Component, (string text, Color colour)> stripShown = new Dictionary<Component, (string, Color)>();
        void SetStrip(Component t, string text, Color colour)
        {
            if (!t || stripShown.TryGetValue(t, out var was) && was.text == text && was.colour == colour) return;
            stripShown[t] = (text, colour); Set(t, text, colour);
        }
        // 2026-12-18 (pilot: "Have flares alternate to POWER if the jammer countermeasure is selected and show it as X%"): the
        // 12-17 switch never showed the jammer, because the manager was held as a Component and 0.35's CountermeasureManager is
        // a plain object (base System.Object), so the cast gave null and the strip stayed on FLARES
        // review fixes (2026-12-18): the strip reads the game through FastRead and delegates made once, and makes its texts only
        // when a number changes (it ran 20 times a second with reflection and new strings each time)
        Func<object> activeCm; object cmManager; Func<int>[] flareAmmo; Func<float> getCharge; Type cmType; bool cmIsFlare;
        object ActiveCountermeasure()
        {
            if (cmManager == null && aircraft)
            {
                cmManager = Get(aircraft, "countermeasureManager");
                activeCm = Call<object>(cmManager, cmManager?.GetType().GetMethod("GetActiveCountermeasure", Any, null, Type.EmptyTypes, null));
            }
            if (cmManager == null || activeCm == null) return null;
            var cm = activeCm();
            return cm is UnityEngine.Object uo && !uo ? null : cm;
        }
        // whole numbers as text, made once per value
        static readonly Dictionary<int, string> numberTexts = new Dictionary<int, string>(), percentTexts = new Dictionary<int, string>();
        static string Number(int n) { if (!numberTexts.TryGetValue(n, out var s)) numberTexts[n] = s = n.ToString(); return s; }
        static string Percent(int n) { if (!percentTexts.TryGetValue(n, out var s)) percentTexts[n] = s = n + "%"; return s; }
        int lasedShown = int.MinValue, maxShown = int.MinValue; string lasedText = "--";
        void StripReadout()
        {
            var station = weaponManager ? Ref(weaponManager, "currentWeaponStation") : null;
            var info = Ref(station, "WeaponInfo"); string wname = Ref(info, "shortName") as string;
            int ammo = station != null ? IntOf(station, "Ammo") : 0;
            int fl = 0;
            if (flareAmmo != null) for (int i = 0; i < flares.Length && i < flareAmmo.Length; i++) if (flares[i] && flareAmmo[i] != null) fl += flareAmmo[i]();
            int lased = 0, max = 0;
            if (!laser && aircraft) laser = Get(aircraft, "laserDesignator") as Component;
            if (laser) { if (fLased == null) { fLased = Up(laser.GetType(), "lasedTargets"); fMaxTargets = Up(laser.GetType(), "maxTargets"); }
                         if (FastRead.Object(fLased, laser) is ICollection lc) lased = lc.Count; max = FastRead.Int(fMaxTargets, laser); }
            SetStrip(tWpn, string.IsNullOrEmpty(wname) ? "--" : wname, LedOn);
            if (tWpnIcon)
            {
                var icon = Ref(info, "weaponIcon") as UnityEngine.Object;   // the aircraft menu's picture of the selected weapon
                if (!ReferenceEquals(icon, wpnIconShown))
                {
                    wpnIconShown = icon;
                    SetProp(tWpnIcon, "sprite", icon);
                    tWpnIcon.gameObject.SetActive(icon);
                }
            }
            SetStrip(tAmmo, station != null ? Number(ammo) : "--", station != null && ammo == 0 ? Amber : LedOn);
            // pilot, 2026-12-17: "make FLARE and POWER in the cockpit display screen switch based on what's selected; JAMMER should be
            // shown as X%". As the game's own countermeasure readout (0.35 IL, PhysicalCounterMeasureIndicator.Refresh): the selected
            // countermeasure (CountermeasureManager.GetActiveCountermeasure) is the flare ejector -> FLARES and rounds, anything else
            // -> JAMMER and the battery's charge, PowerSupply.GetCharge() x 100, rounded and clamped to 0-100 %, alert below 1 %
            var cm = ActiveCountermeasure();
            if (cm != null && cm.GetType() != cmType) { cmType = cm.GetType(); cmIsFlare = cmType.Name == "FlareEjector"; }
            if (cm != null && !cmIsFlare)
            {
                float charge = power && getCharge != null ? getCharge() : 0f;
                SetStrip(tFlrTitle, "POWER", LedTitle);
                SetStrip(tFlr, Percent(Mathf.Clamp(Mathf.RoundToInt(charge * 100f), 0, 100)), charge < .01f ? Amber : LedOn);
            }
            else
            {
                SetStrip(tFlrTitle, "FLARES", LedTitle);
                SetStrip(tFlr, Number(fl), fl == 0 ? Amber : LedOn);
            }
            if (lased != lasedShown || max != maxShown) { lasedShown = lased; maxShown = max; lasedText = $"{lased}/{max}"; }
            SetStrip(tLsr, laser ? lasedText : "--", lased > 0 ? LedOn : LedTitle);
            SetStrip(tLsrState, !laser ? "NONE" : lased > 0 ? "LASING" : "STBY", lased > 0 ? LedOn : LedTitle);
        }

        // ---------------------------------------------------------------- readouts (a few times a second)
        void Readouts()
        {
            // stores: each set's store and rounds; its squares green with rounds, red empty, grey with nothing mounted
            if (sets != null)
                for (int g = 0; g < stations.Count; g++)
                {
                    string store = "EMPTY"; int rounds = 0; bool mounted = false, armed = true;
                    foreach (int i in stations[g]) { var st = SetState(sets[i]); if (st.mounted) { mounted = true; store = st.store; rounds += st.ammo; armed = st.armed; } }
                    storesPanel?.Show(g, new A55BStoresPanel.Load { store = store, rounds = rounds, mounted = mounted, unarmed = !armed });
                    if (g < rowLeft.Count) Set(rowLeft[g], $"{g + 1}  {stationNames[g].ToUpperInvariant()}", LedTitle);
                    if (g < rowRight.Count) Set(rowRight[g], mounted ? store.ToUpperInvariant() + (armed ? $"  x{rounds}" : "") : "EMPTY", mounted ? (rounds > 0 || !armed ? LedOn : Amber) : LedTitle);
                    var col = !mounted ? MarkNone : rounds > 0 || !armed ? MarkLoaded : MarkEmpty;
                    for (int j = 0; j < hardpointMarks.Length && j < markImages.Count; j++)
                        if ((int)hardpointMarks[j].z < stationOf.Length && stationOf[(int)hardpointMarks[j].z] == g && markImages[j]) SetProp(markImages[j], "color", col);
                }
            // power: the battery's charge on the copied bar, as the game draws its fuel bar (height 200 x level, its gradient)
            if (powerLevel)
            {
                float ch = power ? FastRead.Float(fCharge, power) : 0f, mc = power ? FastRead.Float(fMaxCharge, power) : 0f;
                float level = mc > 0 ? Mathf.Clamp01(ch / mc) : 0f;
                powerLevel.sizeDelta = new Vector2(powerThickness, 200f * level);
                var img = powerLevel.GetComponent(imageTemplate ? imageTemplate.GetType() : typeof(Behaviour));
                if (img && barGradient != null) SetProp(img, "color", barGradient.Evaluate(level));
            }
            // parts: healthy faint green; damaged yellow -> red as the damage panel (red at 30 HP); off: the panel's dark red
            for (int i = 0; i < partImages.Count && i < parts.Length; i++)
            {
                var img = partImages[i]; if (!img) continue; var p = parts[i];
                bool lost = !p || A55BCompat.PartDetached(p);
                float hp = !lost ? FastRead.Float(fHp, p) : 0f;
                Color c;
                if (storesPanel != null) c = lost ? Color.black : hp >= 99.5f ? PartSound : hp >= 60f ? PartLight : hp >= RedThreshold ? PartWorse : PartSevere;
                else if (lost) c = Lost;
                else if (hp >= 99.5f) c = Healthy;
                else { float cond = Mathf.Max(0f, (hp - RedThreshold) / (100f - RedThreshold)); c = new Color(1f, Mathf.Min(cond * 2f, 1f), 0f, Mathf.Lerp(.95f, .55f, cond)); }
                SetProp(img, "color", c);
            }
        }
        Color? baseColour;
        void Set(Component t, string text, Color? colour)
        {
            if (!t) return;
            if (baseColour == null && Get(t, "color") is Color c0) baseColour = painted.TryGetValue(t, out var d0) ? d0 : c0;
            SetProp(t, "text", text); SetProp(t, "color", colour ?? baseColour ?? Color.white);
        }

        A55BOwnAirframeHider ownHider; bool hiderFailed;
        void OnDestroy()
        {
            foreach (var kv in physHorn) RestorePhysicalHorn(kv.Key, kv.Value);   // the physical HUD outlives this aircraft
            physHorn.Clear();
            DestroyTfrPage();
            PagesOff();
            RestorePhysicalHud();   // our wing art off the game's HUD and its flare / weapon apps back on
            ownHider?.Dispose(); if (ourRT) { ourRT.Release(); Destroy(ourRT); }
            if (camTexWatching) { Application.logMessageReceived -= CamTexLog; camTexWatching = false; }
            if (camTex)
            {
                if (tgtCam && tgtCam.targetTexture == camTex) tgtCam.targetTexture = stockCamTex;
                if (tgtUiCam && tgtUiCam.targetTexture == camTex) tgtUiCam.targetTexture = stockCamTex;
                camTex.Release(); Destroy(camTex);
            }
        }
    }
}

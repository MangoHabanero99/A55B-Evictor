// A-55B on the game's 0.35 HUD (pilot, 2026-12-17, physical-HUD screenshot: "Remove the flare/power and weapon select from the green
// HUD, we already have it on the plane panels" and "Our graphic for our plane swept indicator was lost. Replace it and ensure the MAX
// degree is also there just like it was before").
//
// Game 0.35 IL:
//  - The physical HUD is a set of PhysicalHUDApp components under PhysicalHUDAppManager (GetComponentsInChildren(true)), refreshed in
//    its LateUpdate when isActiveAndEnabled. The legacy HUD's apps (HUDApp) show only where no physical app of their type is active
//    (HUDAppManager.EvaluateGranularFallback, run at Start, on a HUD mode change and when the physical manager initialises).
//  - The flare / jammer readout is PhysicalCounterMeasureIndicator (legacy CountermeasureIndicator), the weapon select
//    PhysicalWeaponIndicator (legacy WeaponIndicator). Each has a field "aircraft". Their Show(bool) is called from Refresh and from
//    weapon-manager events, so they are hidden by switching their GameObject off (what the game itself does to a legacy app) while
//    they show this aircraft, and switched back on when they show another one or this component goes (the physical HUD outlives
//    the aircraft). A legacy app is switched back on only in the legacy HUD mode, where the game would show it.
//  - The wing gauge is PhysicalWingAngleGauge: "wingIcon" (a Transform the game turns to (0, 0, GetWingAngle()) each frame),
//    "inputPivot" (the commanded-sweep pointer and its arc, turned to the commanded angle), "label" (a TextMeshPro, "WING {0}°" of
//    the commanded angle), "fadeRenderers" with "fadeAlphas" (MeshRenderers the game fades after 5 s without a change, colour through
//    HUDMeshRendererHelper's property block, alpha = fadeAlphas[i] x opacity) and "opacity". Its art is the AB-4's (our physical HUD
//    extras are the AB-4's, A55BCompat.FillPhysicalHudExtras), drawn on MeshRenderers whose material takes _BaseMap and
//    _BaseMap_ST from a property block (PhysicalWeaponIndicator.UpdateIcon sets a sprite this way).
// Our wing art (sweepBody / sweepWing, the same sprites as the legacy gauge's) goes on two quads of ours in the stock renderers'
// material and layer: the wing a child of wingIcon (so the game turns it), the body beside it with its hinge on wingIcon's origin.
// They take the stock art's place in fadeRenderers (so the game fades them as it did its own); the stock art renderers are switched
// off. The scale: PhysicalArtScale of the AB-4 wing quad's reach. The side the port wing lies on, and so whether x runs mirrored, is
// read from the stock wing's own extent. As on the legacy gauge: the label shows the actual sweep, a MAX label right of the body art
// while wing stores limit the sweep (A55BSweepLimit), and a red sector over the range the wing may not enter (a fan mesh of ours in
// the same material, white texture). Since 2026-12-18 the pointer, its arc and a red max mark are ours too, about our hinge (Dial).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        bool physHudDone; float nextPhysHud;
        // pilot, 2026-12-17 (screenshot: our art twice the AB-4 graphic's height, "way too big"): the AB-4's wing quad is padded, so
        // fitting our wing to its reach drew the A-55B (long fuselage, short swing wing) about 520 px tall where the AB-4's graphic
        // is about 255 px at the same HUD scale; the art is drawn at this share of that fit
        const float PhysicalArtScale = .5f;
        const string BodyArtName = "(?i)fuselage|body|plane|aircraft";   // the AB-4's own fuselage art among the gauge's renderers
        // HUD apps switched off while they show this aircraft, one type name a line. Pilot, 2026-12-19: "Add back on flares/jammer and
        // weapon select to visual HUD like stock planes have": the list is empty, so the game's weapon and countermeasure apps show as
        // on any stock aircraft (the cockpit strip shows them as well). Were: the physical and legacy CounterMeasure / Weapon indicators
        // ("NuclearOption.PhysicalHUD.PhysicalCounterMeasureIndicator", "NuclearOption.PhysicalHUD.PhysicalWeaponIndicator",
        // "CountermeasureIndicator", "WeaponIndicator").
        static readonly string[] HiddenApps = { };
        static Type[] hiddenAppTypes; static Type physWingGaugeType, hudModeManagerType;
        readonly List<(GameObject go, Component app, bool legacy)> hudHidden = new List<(GameObject, Component, bool)>();

        sealed class PhysWing
        {
            public Component gauge, label, maxLabel; public object wingIf; public Transform pivot, frame;
            public MeshRenderer wing, body, sector; public Mesh sectorMesh, wingMesh, bodyMesh;
            public MeshRenderer[] stockFade, stockOff; public float[] stockAlphas;
            public A55BSweepLimit limit; public float side, reach, aMin; public Vector2 bodyX; public float lastM = float.NaN;
            public Transform labelT; public Vector3 labelBase; public PropertyInfo textBounds; public Vector3 hingeF;
            // our pointer, arc and max mark (2026-12-18), all turned about the wing's hinge
            public Transform input, command, dial, pointerT, tickT; public float angleMin0, angleMax0; public bool anglesSet;
            public MeshRenderer arc, redArc, pointer, tick; public Mesh arcMesh, redArcMesh, pointerMesh, tickMesh;
            public float tipR, tipAngle0, trailOffset, arcR, full, remapLower, remapUpper = 1f;
            // made once at patch time (review fixes, 2026-12-18): the wing's angle and limit, the labels' text and colour, the
            // label's letter bounds
            public Func<float> wingAngle, upperLimit; public Action<string> setLabel, setMax; public Func<Color> labelColour;
            public Func<float> labelSize; public Action<float> setMaxSize; public Action<Color> setMaxColour; public Func<Bounds> textBoundsOf; public int maxShown = int.MinValue, wingShown = int.MinValue; public float maxSize; public TfrLabel tfr;
        }
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // 2026-12-22 (pilot: "TFR and wing area is flickering a lot during flight"): the game refreshes its wing gauge in PhysicalHUDAppManager.LateUpdate
        // (execution order 4), after ours (0). Whenever the commanded sweep passed a degree its label stood there for one frame, ours came back in the
        // next, and the TFR line over it moved with it. Our labels are written after the game's now (A55BHudLate, order 100).
        A55BHudLate hudLate; bool wingFrameDue;
        internal void HudAfterGame()
        {
            if (sweepLabels.Count > 0) try { SweepLabels(); } catch (Exception e) { sweepLabels.Clear(); Debug.LogWarning("A55BScreens: HUD wing label and sweep limit stopped: " + e.Message); }
            if (!wingFrameDue) return;
            wingFrameDue = false;
            try { PhysicalWingFrame(); } catch (Exception e) { RestorePhysicalHud(); physHudDone = true; Debug.LogWarning("A55BScreens: physical HUD wing art stopped: " + e.Message); }
        }
        // the whole degree shown: it changes only once the angle is well past the half, so an angle at rest there does not flip
        static int Steady(float a, ref int shown) { if (shown == int.MinValue || Mathf.Abs(a - shown) > .6f) shown = Degrees(a); return shown; }
        // Pilot, 2026-12-18: "tweak the position of the swept wing slightly on the HUD indicator to match where the arrow is and to
        // match how max sweep looks on the plane. Right now, I think its sweeping too much vs the actual amount. You're also missing
        // the red area indicator of where the max sweep is". The wing art already turns by the real hinge angle (checked against the
        // model at full sweep); what did not fit it was the game's pointer and arc, which are the AB-4's: they turn about the arc's
        // own centre, not our hinge, and by the AB-4's angles, so the arrow never sat on our wing. They are switched off and drawn
        // again as ours, about our hinge:
        //  - a green arc ArcRadius x the wing's length from the hinge, from the spread wing's tip to the tip at the allowed sweep;
        //  - the arrow rides outside the arc and points at where the wing tip will be for the commanded sweep (the game's own
        //    command, Lerp through the controller's axis remap, held at the allowed sweep), so arrow and tip meet when the wing
        //    has arrived;
        //  - a red mark across the arc at the most the wing may sweep now, always shown; while wing stores hold the sweep short of
        //    full, the arc from there to full sweep is red and the red sector covers the range the wing may not enter.
        const float ArcRadius = 1.09f, ArcWidth = .022f, RedArcWidth = .04f;      // shares of the wing's length (hinge to tip)
        const float PointerGap = .02f, PointerLength = .11f, PointerHalfWidth = .05f, TickHalfLength = .075f, TickWidth = .035f;
        static readonly Color LimitMarkColour = new Color(1f, .16f, .12f, .95f), LimitSectorColour = new Color(1f, .16f, .12f, .5f);
        static FieldInfo fPwAngleMin, fPwAngleMax;
        readonly Dictionary<Component, PhysWing> physWings = new Dictionary<Component, PhysWing>();
        MaterialPropertyBlock physBlock;
        static FieldInfo fPwIcon, fPwInput, fPwLabel, fPwFade, fPwAlphas, fPwOpacity, fPwWingIf, fPwAircraft;

        static FieldInfo fHudModeI; static PropertyInfo pIsPhysical;
        bool PhysicalMode()
        {
            hudModeManagerType ??= Type.GetType("NuclearOption.PhysicalHUD.HUDModeManager, Assembly-CSharp");
            if (hudModeManagerType == null) return false;
            fHudModeI ??= UpStatic(hudModeManagerType, "i"); pIsPhysical ??= hudModeManagerType.GetProperty("IsPhysical3D", Any);
            var mgr = FastRead.Object(fHudModeI, null) as Component;
            return mgr && pIsPhysical?.GetValue(mgr, null) is bool b && b;
        }

        // Every 0.5 s while the local pilot's screens run. Review fixes (2026-12-18): the scene scans (FindObjectsOfType) run only
        // while a patch is still to be applied and the scans are armed (A55BScreens.ArmHudScans: at setup, on a HUD mode change, or
        // when a patched target has gone); keeping the hidden apps off and giving back gauges that left this aircraft run always,
        // on what was already found
        static bool hudHideLogged;   // the "HUD app off" line: once a session
        int hudModeSeen = -1;
        readonly List<Component> physWingDrop = new List<Component>();
        void PhysicalHud()
        {
            if (hiddenAppTypes == null)
            {
                hiddenAppTypes = HiddenApps.Select(n => Type.GetType(n + ", Assembly-CSharp")).Where(t => t != null).ToArray();
                physWingGaugeType = Type.GetType("NuclearOption.PhysicalHUD.PhysicalWingAngleGauge, Assembly-CSharp");
            }
            bool physical = PhysicalMode();
            // a HUD mode change switches the game's apps on and off: look again
            int mode = physical ? 1 : 0;
            if (hudModeSeen >= 0 && mode != hudModeSeen) ArmHudScans();
            hudModeSeen = mode;
            bool scanning = Time.time < hudScanUntil;
            // the flare / jammer and weapon readouts: off while they show this aircraft
            if (appsPending && scanning)
            {
                foreach (var t in hiddenAppTypes)
                    foreach (var o in FindObjectsOfType(t))
                    {
                        if (!(o is Component app) || !app || !aircraft || !ReferenceEquals(Get(app, "aircraft"), aircraft) || !app.gameObject.activeSelf) continue;
                        app.gameObject.SetActive(false);
                        bool known = false; foreach (var h in hudHidden) if (h.app == app) { known = true; break; }
                        if (known) continue;   // the game switched it back on (a HUD mode change): off again
                        hudHidden.Add((app.gameObject, app, t.Namespace != "NuclearOption.PhysicalHUD"));
                        if (!hudHideLogged) { hudHideLogged = true; Debug.Log("A55BScreens: HUD weapon and countermeasure apps off (the cockpit strip shows them)"); }
                    }
                if (hudHidden.Count >= hiddenAppTypes.Length / 2) appsPending = false;   // one app a type in this HUD mode (physical or legacy)
            }
            for (int i = hudHidden.Count - 1; i >= 0; i--)
            {
                var (go, app, legacy) = hudHidden[i];
                if (!go || !app) { hudHidden.RemoveAt(i); continue; }
                if (ReferenceEquals(Get(app, "aircraft"), aircraft) && aircraft) { if (go.activeSelf) go.SetActive(false); continue; }
                if (!legacy || !physical) go.SetActive(true);
                hudHidden.RemoveAt(i);
            }
            // the wing gauge
            if (physWingGaugeType == null || !sweepBody || !sweepWing) return;
            if (wingPending && scanning)
                foreach (var o in FindObjectsOfType(physWingGaugeType))
                {
                    if (!(o is Component g) || !g || physWings.ContainsKey(g)) continue;
                    if (!aircraft || !ReferenceEquals(Get(g, "aircraft"), aircraft)) continue;
                    var pw = PatchPhysicalWing(g);
                    physWings[g] = pw;   // null: tried and left as the game's (logged)
                    wingPending = false;
                }
            physWingDrop.Clear();
            foreach (var kv in physWings) if (!kv.Key || !ReferenceEquals(Get(kv.Key, "aircraft"), aircraft)) physWingDrop.Add(kv.Key);
            foreach (var g in physWingDrop) { RestoreWing(physWings[g]); physWings.Remove(g); }
            if (physWingDrop.Count > 0) ArmHudScans();   // the gauge went or shows another aircraft: look for this aircraft's again
        }

        static bool IsText(Component c) => c && c.GetComponents<Component>().Any(x => x && x.GetType().Name.Contains("TextMeshPro"));

        PhysWing PatchPhysicalWing(Component g)
        {
            var t = g.GetType();
            fPwIcon ??= Up(t, "wingIcon"); fPwInput ??= Up(t, "inputPivot"); fPwLabel ??= Up(t, "label"); fPwFade ??= Up(t, "fadeRenderers");
            fPwAlphas ??= Up(t, "fadeAlphas"); fPwOpacity ??= Up(t, "opacity"); fPwWingIf ??= Up(t, "wingAngleInterface");
            var pivot = fPwIcon?.GetValue(g) as Transform; var input = fPwInput?.GetValue(g) as Transform;
            var wingIf = fPwWingIf?.GetValue(g);
            if (!pivot || !pivot.parent || wingIf == null) { Debug.LogWarning("A55BScreens: physical wing gauge has no wing icon or wing; left as the game's"); return null; }
            var frame = pivot.parent;
            bool Under(Component c, Transform root) => root && c.transform.IsChildOf(root);
            var fade = (fPwFade?.GetValue(g) as MeshRenderer[]) ?? new MeshRenderer[0];
            var stockWing = pivot.GetComponentsInChildren<MeshRenderer>(true).Where(r => r && !IsText(r) && !Under(r, input)).ToArray();
            var others = fade.Where(r => r && !IsText(r) && !Under(r, pivot) && !Under(r, input)).ToArray();
            // pilot, 2026-12-17 (screenshot: our art without the curved green sweep line and without the angle label): the other fade
            // renderers are not all the AB-4's fuselage art; the arc the pointer runs on is one of them. Only the fuselage art
            // (by name, BodyArtName) goes; the rest stays and is scaled about the hinge with our art. Without a name match, the
            // largest of them is taken for the art
            var stockBody = others.Where(r => System.Text.RegularExpressions.Regex.IsMatch(r.gameObject.name, BodyArtName)).ToArray();
            if (stockBody.Length == 0 && others.Length > 0) stockBody = new[] { others.OrderByDescending(r => r.bounds.size.sqrMagnitude).First() };
            // 2026-12-18: the rest of the gauge's drawing (the AB-4's arc, InputCircle) and its pointer (everything drawn under
            // inputPivot) go too; ours take their place (Dial, below)
            var deco = others.Except(stockBody).ToArray();
            var stockPointer = input ? input.GetComponentsInChildren<MeshRenderer>(true).Where(r => r && !IsText(r)).ToArray() : new MeshRenderer[0];
            if (stockWing.Length == 0) { Debug.LogWarning("A55BScreens: physical wing gauge has no wing renderer; left as the game's"); return null; }

            // the stock wing's reach and side, in the frame (the frame's x/y is the gauge plane: the game turns wingIcon about its z)
            Vector3 hingeF = pivot.localPosition; float reach = 0f, farX = 0f;
            foreach (var r in stockWing)
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                var b = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var p = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                    var f = frame.InverseTransformPoint(r.transform.TransformPoint(p)) - hingeF;
                    float d = new Vector2(f.x, f.y).magnitude;
                    if (d > reach) { reach = d; farX = f.x; }
                }
            }
            if (reach <= 1e-5f) { Debug.LogWarning("A55BScreens: physical wing gauge's wing has no size; left as the game's"); return null; }
            // our art: the port half, the wing hinge at (z, w) px from the top-left; its farthest corner from the hinge
            float wx = sweepWingGeo.x, wy = sweepWingGeo.y, hx = sweepWingGeo.z, hy = sweepWingGeo.w, ours = 0f;
            foreach (var cpx in new[] { new Vector2(0, 0), new Vector2(wx, 0), new Vector2(0, wy), new Vector2(wx, wy) }) ours = Mathf.Max(ours, (cpx - new Vector2(hx, hy)).magnitude);
            float k = reach / Mathf.Max(1f, ours) * PhysicalArtScale;   // frame units per art px
            float side = farX <= 0f ? 1f : -1f;                         // 1: the port wing lies on -x, as in our art; -1: mirrored
            var tmpl = stockWing[0]; var mat = tmpl.sharedMaterial;
            if (!mat) { Debug.LogWarning("A55BScreens: physical wing gauge's wing has no material; left as the game's"); return null; }
            physBlock ??= new MaterialPropertyBlock();
            tmpl.GetPropertyBlock(physBlock);
            int baseColorId = Shader.PropertyToID("_BaseColor"), baseMapId = Shader.PropertyToID("_BaseMap"), stId = Shader.PropertyToID("_BaseMap_ST");
            Color colour = physBlock.isEmpty || !physBlock.HasColor(baseColorId) ? (mat.HasProperty(baseColorId) ? mat.GetColor(baseColorId) : Color.green) : physBlock.GetColor(baseColorId);

            var pw = new PhysWing { gauge = g, wingIf = wingIf, pivot = pivot, frame = frame, side = side, reach = reach, stockFade = fade, stockAlphas = fPwAlphas?.GetValue(g) as float[] };
            pw.aMin = Get(wingIf, "displayAngleMin") is float m0 ? m0 : 0f;
            float ps = Mathf.Max(1e-4f, Mathf.Abs(pivot.localScale.x));
            // the wing: a child of wingIcon, hinge on its origin, turned back by displayAngleMin (the art is drawn spread)
            pw.wingMesh = ArtQuad(sweepWingGeo, k / ps, side, out _);
            pw.wing = ArtRenderer("A55B wing art", pivot, Vector3.zero, Quaternion.Euler(0, 0, -side * pw.aMin), pw.wingMesh, mat, tmpl.gameObject.layer, sweepWing, colour);
            // the body: beside wingIcon in the frame, its hinge point on wingIcon's origin, unturned
            pw.bodyMesh = ArtQuad(sweepBodyGeo, k, side, out pw.bodyX);
            pw.body = ArtRenderer("A55B body art", frame, hingeF, Quaternion.identity, pw.bodyMesh, mat, tmpl.gameObject.layer, sweepBody, colour);
            pw.body.transform.SetSiblingIndex(pivot.GetSiblingIndex());
            // the wing art's tip (the outer end, mid chord) and its trailing corner, from the hinge, in the frame, wings spread
            float tipX = sweepWingTip.x, tipLe = sweepWingTip.y, tipTe = sweepWingTip.z;
            if (tipTe <= tipLe) { tipX = wx * .014f; tipLe = wy * .57f; tipTe = wy * .88f; }   // no measured tip: the art's outer end
            Vector2 TipF(float py) => new Vector2(side * (tipX - hx) * k, (hy - py) * k);
            Vector2 tipC = TipF((tipLe + tipTe) * .5f), tipT = TipF(tipTe);
            pw.tipR = tipC.magnitude; pw.tipAngle0 = Mathf.Atan2(tipC.y, tipC.x) * Mathf.Rad2Deg;
            pw.trailOffset = Mathf.DeltaAngle(pw.tipAngle0, Mathf.Atan2(tipT.y, tipT.x) * Mathf.Rad2Deg);
            pw.arcR = pw.tipR * ArcRadius;
            pw.hingeF = hingeF;
            foreach (var sl in FindObjectsOfType<A55BSweepLimit>()) if (sl && ReferenceEquals(sl.swingWing, wingIf)) { pw.limit = sl; break; }
            Dial(pw, g, input, mat, tmpl.gameObject.layer, colour);
            // the game fades ours in place of its art; its art goes off
            var off = stockWing.Concat(stockBody).Concat(deco).Concat(stockPointer).Distinct().ToArray();
            var keep = fade.Where(r => r && !off.Contains(r)).ToList();
            var newFade = new List<MeshRenderer> { pw.body, pw.wing, pw.arc, pw.pointer }; newFade.AddRange(keep);
            float Alpha(MeshRenderer r) => r && r.sharedMaterial && r.sharedMaterial.HasProperty(baseColorId) ? r.sharedMaterial.GetColor(baseColorId).a : 1f;
            fPwFade?.SetValue(g, newFade.ToArray());
            fPwAlphas?.SetValue(g, newFade.Select(Alpha).ToArray());
            foreach (var r in off) r.enabled = false;
            pw.stockOff = off;
            // the label and the limit: as the legacy gauge (SweepLabels)
            pw.label = fPwLabel?.GetValue(g) as Component;
            if (pw.label) { pw.labelT = pw.label.transform; pw.labelBase = pw.labelT.localPosition; pw.textBounds = pw.label.GetType().GetProperty("textBounds"); }
            if (pw.label)
            {
                var mx = Instantiate(pw.label.gameObject, pw.label.transform.parent, false); mx.name = "A55B wing limit label";
                pw.maxLabel = mx.GetComponent(pw.label.GetType());
                var ap = pw.label.GetType().GetProperty("alignment");
                if (pw.maxLabel && ap != null && ap.CanWrite && ap.GetValue(pw.label, null) is Enum al)
                {
                    string n = al.ToString(), v = Array.Find(new[] { "Top", "Bottom", "Baseline", "Midline", "Capline" }, n.StartsWith) ?? "";
                    try { ap.SetValue(pw.maxLabel, Enum.Parse(ap.PropertyType, v + (side > 0 ? "Left" : "Right")), null); } catch { }
                }
                mx.SetActive(false);
            }
            pw.sectorMesh = new Mesh { name = "A55B wing limit sector" }; pw.sectorMesh.MarkDynamic();
            pw.sector = Plain("A55B wing limit sector", pw.dial, pw.sectorMesh, mat, tmpl.gameObject.layer, Color.clear);
            pw.sector.gameObject.SetActive(false);
            var wt = wingIf.GetType();
            pw.wingAngle = Call<float>(wingIf, wt.GetMethod("GetWingAngle", Any, null, Type.EmptyTypes, null));
            pw.upperLimit = Call<float>(wingIf, wt.GetMethod("GetUpperAngleLimit", Any, null, Type.EmptyTypes, null));
            pw.setLabel = Setter<string>(pw.label, "text"); pw.setMax = Setter<string>(pw.maxLabel, "text");
            pw.labelColour = Getter<Color>(pw.label, "color"); pw.setMaxColour = Setter<Color>(pw.maxLabel, "color"); pw.labelSize = Getter<float>(pw.label, "fontSize"); pw.setMaxSize = Setter<float>(pw.maxLabel, "fontSize"); pw.maxSize = float.NaN;
            pw.textBoundsOf = Getter<Bounds>(pw.label, "textBounds");
            pw.tfr = MakeTfrLabel(pw.label);
            Debug.Log("A55BScreens: physical HUD wing gauge is the A-55B's");
            return pw;
        }

        // a plain-coloured mesh of ours in the gauge's material (white texture), a child of `parent` at its origin
        MeshRenderer Plain(string name, Transform parent, Mesh mesh, Material mat, int layer, Color colour)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.layer = layer;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.GetPropertyBlock(physBlock);
            physBlock.SetTexture(Shader.PropertyToID("_BaseMap"), Texture2D.whiteTexture); physBlock.SetVector(Shader.PropertyToID("_BaseMap_ST"), new Vector4(1, 1, 0, 0));
            physBlock.SetColor(Shader.PropertyToID("_BaseColor"), colour);
            r.SetPropertyBlock(physBlock);
            return r;
        }
        static Mesh Flat(string name, Vector3[] v, int[] tri)
        {
            // both sides, as the art quads
            var t2 = new int[tri.Length * 2];
            for (int i = 0; i < tri.Length; i += 3) { t2[i * 2] = tri[i]; t2[i * 2 + 1] = tri[i + 1]; t2[i * 2 + 2] = tri[i + 2]; t2[i * 2 + 3] = tri[i]; t2[i * 2 + 4] = tri[i + 2]; t2[i * 2 + 5] = tri[i + 1]; }
            var m = new Mesh { name = name }; m.vertices = v; m.uv = v.Select(_ => new Vector2(.5f, .5f)).ToArray(); m.triangles = t2; m.RecalculateBounds();
            return m;
        }
        // a ring's part: radii r0..r1, from startDeg through spanDeg (a sliver when the span is nothing)
        static void RingMesh(Mesh m, float r0, float r1, float startDeg, float spanDeg)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(spanDeg) / 2f), 1, 180);
            var v = new Vector3[(n + 1) * 2]; var uv = new Vector2[v.Length]; var tri = new int[n * 12];
            for (int i = 0; i <= n; i++)
            {
                float t = (startDeg + spanDeg * i / n) * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f);
                v[i * 2] = d * r0; v[i * 2 + 1] = d * r1; uv[i * 2] = uv[i * 2 + 1] = new Vector2(.5f, .5f);
            }
            for (int i = 0; i < n; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, e = a + 3, o = i * 12;
                tri[o] = a; tri[o + 1] = b; tri[o + 2] = e; tri[o + 3] = a; tri[o + 4] = e; tri[o + 5] = c;
                tri[o + 6] = a; tri[o + 7] = e; tri[o + 8] = b; tri[o + 9] = a; tri[o + 10] = c; tri[o + 11] = e;
            }
            m.Clear(); m.vertices = v; m.uv = uv; m.triangles = tri; m.RecalculateBounds();
        }

        // our pointer, arc and max mark on a node at the hinge. The game still turns a transform by the command each frame
        // (PhysicalWingAngleGauge.Refresh: inputPivot.localEulerAngles = (0, 0, Lerp(angleMin, angleMax, inputs.customAxis1))): it
        // is given a node of ours with the range 0-90, so the command is read back from it as z / 90, without reflection each frame
        void Dial(PhysWing pw, Component g, Transform input, Material mat, int layer, Color colour)
        {
            var dgo = new GameObject("A55B wing dial"); dgo.layer = layer;
            pw.dial = dgo.transform; pw.dial.SetParent(pw.frame, false); pw.dial.localPosition = pw.hingeF;
            pw.dial.SetSiblingIndex(pw.pivot.GetSiblingIndex());
            pw.full = pw.limit ? pw.limit.FullDisplayAngle : Get(pw.wingIf, "displayAngleMax") is float dm ? dm : pw.aMin;
            float R = pw.arcR, L = pw.tipR;
            pw.arcMesh = new Mesh { name = "A55B wing arc" }; pw.arcMesh.MarkDynamic();
            pw.arc = Plain("A55B wing arc", pw.dial, pw.arcMesh, mat, layer, colour);
            pw.redArcMesh = new Mesh { name = "A55B wing arc, not allowed" }; pw.redArcMesh.MarkDynamic();
            pw.redArc = Plain("A55B wing arc, not allowed", pw.dial, pw.redArcMesh, mat, layer, Color.clear);
            // the arrow: its point just outside the arc, its base farther out; along its node's +x
            float p0 = R + (PointerGap + ArcWidth * .5f) * L, p1 = p0 + PointerLength * L, hw = PointerHalfWidth * L;
            pw.pointerMesh = Flat("A55B wing pointer", new[] { new Vector3(p0, 0, 0), new Vector3(p1, hw, 0), new Vector3(p1, -hw, 0) }, new[] { 0, 1, 2 });
            pw.pointer = Plain("A55B wing pointer", pw.dial, pw.pointerMesh, mat, layer, colour); pw.pointerT = pw.pointer.transform;
            // no max mark bar (pilot 2026-12-18: "remove the floating red line on the HUD"); the red arc and sector show the limit
            // the command
            fPwAngleMin ??= Up(g.GetType(), "angleMin"); fPwAngleMax ??= Up(g.GetType(), "angleMax");
            if (input && fPwAngleMin != null && fPwAngleMax != null && fPwInput != null)
            {
                var cgo = new GameObject("A55B wing command"); cgo.layer = layer;
                pw.command = cgo.transform; pw.command.SetParent(pw.frame, false);
                pw.input = input; pw.angleMin0 = (float)fPwAngleMin.GetValue(g); pw.angleMax0 = (float)fPwAngleMax.GetValue(g); pw.anglesSet = true;
                fPwInput.SetValue(g, pw.command); fPwAngleMin.SetValue(g, 0f); fPwAngleMax.SetValue(g, 90f);
            }
            if (Get(pw.wingIf, "axisRemapLower") is float lo) pw.remapLower = lo;
            pw.remapUpper = pw.limit ? pw.limit.FullRemapUpper : Get(pw.wingIf, "axisRemapUpper") is float up ? up : 1f;
        }
        // the direction of the wing tip from the hinge, in the frame, at a leading-edge sweep (the game turns wingIcon by +sweep)
        static float TipAngle(PhysWing pw, float sweep) => pw.tipAngle0 + (sweep - pw.aMin);

        // a two-sided quad of the art, hinge (geo z, w px from the top-left) at the origin, k units a px; x mirrored when side < 0.
        // xr: its x extent (min, max) in those units
        static Mesh ArtQuad(Vector4 geo, float k, float side, out Vector2 xr)
        {
            float w = geo.x, h = geo.y, hx = geo.z, hy = geo.w;
            Vector3 V(float px, float py) => new Vector3(side * (px - hx) * k, (hy - py) * k, 0f);
            var v = new[] { V(0, h), V(w, h), V(w, 0), V(0, 0) };   // bottom-left, bottom-right, top-right, top-left of the art
            var uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            var m = new Mesh { name = "A55B HUD art" };
            m.vertices = v; m.uv = uv; m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            xr = new Vector2(Mathf.Min(v[0].x, v[1].x), Mathf.Max(v[0].x, v[1].x));
            return m;
        }

        MeshRenderer ArtRenderer(string name, Transform parent, Vector3 localPos, Quaternion localRot, Mesh mesh, Material mat, int layer, Sprite sprite, Color colour)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.layer = layer;
            go.transform.SetParent(parent, false); go.transform.localPosition = localPos; go.transform.localRotation = localRot; go.transform.localScale = Vector3.one;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var tex = sprite.texture; var rc = sprite.textureRect;
            r.GetPropertyBlock(physBlock);
            physBlock.SetTexture(Shader.PropertyToID("_BaseMap"), tex);
            physBlock.SetVector(Shader.PropertyToID("_BaseMap_ST"), new Vector4(rc.width / tex.width, rc.height / tex.height, rc.x / tex.width, rc.y / tex.height));
            physBlock.SetColor(Shader.PropertyToID("_BaseColor"), colour);
            r.SetPropertyBlock(physBlock);
            return r;
        }

        // every frame: the actual sweep in the label, the MAX label and the red sector
        readonly Vector3[] physCorners = new Vector3[4];
        void PhysicalWingFrame()
        {
            foreach (var pw in physWings.Values)
            {
                if (pw == null || !pw.gauge || !pw.wing || pw.wingAngle == null) continue;
                float a = pw.wingAngle();
                bool limited = pw.limit && pw.limit.Limited && pw.upperLimit != null;
                float m = limited ? pw.upperLimit() : 0f;
                float op = FastRead.Float(fPwOpacity, pw.gauge, 1f);
                if (pw.label)
                {
                    var text = WingText(Steady(a, ref pw.wingShown));   // written each frame over the commanded angle the game's Refresh writes
                    if (pw.setLabel != null) pw.setLabel(text); else SetProp(pw.label, "text", text);
                    ClearOfArt(pw);
                    TfrFrame(pw.tfr);
                }
                if (pw.maxLabel)
                {
                    var mx = pw.maxLabel.gameObject;
                    if (mx.activeSelf != limited) mx.SetActive(limited);
                    if (limited)
                    {
                        int md = Degrees(m);
                        if (md != pw.maxShown) { pw.maxShown = md; if (pw.setMax != null) pw.setMax(MaxText(md)); else SetProp(pw.maxLabel, "text", MaxText(md)); }
                        if (pw.labelSize != null && pw.setMaxSize != null) { float size = pw.labelSize(); if (size != pw.maxSize) { pw.maxSize = size; pw.setMaxSize(size); } }     // also after the player changes the HUD's text size
                        if (pw.maxLabel is Behaviour mb) mb.enabled = pw.label is Behaviour lb && lb.enabled;
                        if (pw.labelColour != null && pw.setMaxColour != null) pw.setMaxColour(pw.labelColour());
                        else if (Get(pw.label, "color") is Color lc) SetProp(pw.maxLabel, "color", lc);
                        // its near edge MaxLabelGap label heights past the body art's far side, level with the WING label
                        var mr = mx.transform as RectTransform;
                        if (mr)
                        {
                            mr.GetWorldCorners(physCorners);
                            float h = Mathf.Abs(pw.frame.InverseTransformPoint(physCorners[1]).y - pw.frame.InverseTransformPoint(physCorners[0]).y);
                            float nearX = pw.side > 0 ? float.MaxValue : float.MinValue;
                            for (int c = 0; c < physCorners.Length; c++)
                            {
                                float x = pw.frame.InverseTransformPoint(physCorners[c]).x;
                                nearX = pw.side > 0 ? Mathf.Min(nearX, x) : Mathf.Max(nearX, x);
                            }
                            float bodyFar = pw.frame.InverseTransformPoint(pw.body.transform.position).x + (pw.side > 0 ? pw.bodyX.y : pw.bodyX.x);
                            float target = bodyFar + pw.side * MaxLabelGap * h;
                            var lp = pw.frame.InverseTransformPoint(pw.label.transform.position);
                            var cp = pw.frame.InverseTransformPoint(mr.position);
                            mr.position = pw.frame.TransformPoint(new Vector3(cp.x + (target - nearX), lp.y, lp.z));
                        }
                    }
                }
                // the dial: the most the wing may sweep now (full sweep when nothing limits it)
                if (!pw.dial) continue;
                float allowed = limited ? m : pw.full;
                if (Mathf.Abs(allowed - pw.lastM) > .05f)
                {
                    pw.lastM = allowed;
                    float L = pw.tipR, R = pw.arcR;
                    RingMesh(pw.arcMesh, R - ArcWidth * L * .5f, R + ArcWidth * L * .5f, TipAngle(pw, pw.aMin), allowed - pw.aMin);
                    RingMesh(pw.redArcMesh, R - RedArcWidth * L * .5f, R + RedArcWidth * L * .5f, TipAngle(pw, allowed), Mathf.Max(0f, pw.full - allowed));
                    // the sector: where the wing's trailing corner may not go, from the hinge out to the arc
                    FanMesh(pw.sectorMesh, R, TipAngle(pw, allowed) + pw.trailOffset, Mathf.Max(0f, pw.full - allowed));
                }
                // the arrow: where the tip will be for the game's command (through the controller's remap), held at the allowed sweep
                float want = a;
                if (pw.command)
                {
                    float cmd = Mathf.Clamp01(pw.command.localEulerAngles.z / 90f);
                    want = Mathf.Min(Mathf.Lerp(pw.aMin, pw.full, Mathf.InverseLerp(pw.remapLower, pw.remapUpper, cmd)), allowed);
                }
                pw.pointerT.localEulerAngles = new Vector3(0, 0, TipAngle(pw, want));
                bool lit = op > .01f, red = limited && lit && pw.full > allowed + .05f;
                if (pw.redArc.enabled != red) pw.redArc.enabled = red;
                if (pw.sector.gameObject.activeSelf != red) pw.sector.gameObject.SetActive(red);
                if (!lit) continue;
                int colourId = BaseColorId;
                var mark = LimitMarkColour; mark.a *= op;
                if (!red) continue;
                pw.redArc.GetPropertyBlock(physBlock); physBlock.SetColor(colourId, mark); pw.redArc.SetPropertyBlock(physBlock);
                var col = LimitSectorColour; col.a *= op;
                pw.sector.GetPropertyBlock(physBlock); physBlock.SetColor(colourId, col); pw.sector.SetPropertyBlock(physBlock);
            }
        }

        // pilot, 2026-12-17 (screenshot: "WING 67" running into the art): the WING label is slid away from the body art just enough
        // that its text (TextMeshPro textBounds: the letters, not the label's wider box) ends LabelArtGap of the reach short of the
        // art's near edge; checked each frame, since the number's width changes. Back to the game's place when the HUD shows
        // another aircraft (RestoreWing)
        const float LabelArtGap = .03f;
        void ClearOfArt(PhysWing pw)
        {
            if (!pw.labelT || pw.textBounds == null || !pw.body) return;
            pw.labelT.localPosition = pw.labelBase;
            Bounds tb;
            if (pw.textBoundsOf != null) tb = pw.textBoundsOf();
            else if (pw.textBounds.GetValue(pw.label, null) is Bounds b) tb = b; else return;
            if (tb.size.x <= 0f) return;
            float near = pw.frame.InverseTransformPoint(pw.labelT.TransformPoint(new Vector3(pw.side > 0 ? tb.max.x : tb.min.x, tb.center.y, tb.center.z))).x;
            float artNear = pw.hingeF.x + (pw.side > 0 ? pw.bodyX.x : pw.bodyX.y), gap = LabelArtGap * pw.reach;
            float over = pw.side * (near - (artNear - pw.side * gap));
            if (over > 0f) pw.labelT.position -= pw.frame.TransformVector(new Vector3(pw.side * over, 0f, 0f));
        }

        static void FanMesh(Mesh m, float r, float startDeg, float spanDeg)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(spanDeg) / 3f), 1, 120);
            var v = new Vector3[n + 2]; var uv = new Vector2[n + 2]; var tri = new int[n * 6];
            v[0] = Vector3.zero; uv[0] = new Vector2(.5f, .5f);
            for (int i = 0; i <= n; i++)
            {
                float t = (startDeg + spanDeg * i / n) * Mathf.Deg2Rad;
                v[i + 1] = new Vector3(Mathf.Cos(t) * r, Mathf.Sin(t) * r, 0f); uv[i + 1] = new Vector2(.5f, .5f);
            }
            for (int i = 0; i < n; i++) { tri[i * 6] = 0; tri[i * 6 + 1] = i + 1; tri[i * 6 + 2] = i + 2; tri[i * 6 + 3] = 0; tri[i * 6 + 4] = i + 2; tri[i * 6 + 5] = i + 1; }
            m.Clear(); m.vertices = v; m.uv = uv; m.triangles = tri; m.RecalculateBounds();
        }

        void RestoreWing(PhysWing pw)
        {
            if (pw == null) return;
            if (pw.gauge)
            {
                fPwFade?.SetValue(pw.gauge, pw.stockFade);
                if (pw.stockAlphas != null) fPwAlphas?.SetValue(pw.gauge, pw.stockAlphas);
            }
            if (pw.gauge && pw.anglesSet)
            {
                if (pw.input) fPwInput?.SetValue(pw.gauge, pw.input);
                fPwAngleMin?.SetValue(pw.gauge, pw.angleMin0); fPwAngleMax?.SetValue(pw.gauge, pw.angleMax0);
            }
            if (pw.stockOff != null) foreach (var r in pw.stockOff) if (r) r.enabled = true;
            if (pw.labelT) pw.labelT.localPosition = pw.labelBase;
            foreach (var c in new Component[] { pw.wing, pw.body, pw.maxLabel, pw.dial, pw.command, pw.tfr?.label }) if (c) Destroy(c.gameObject);   // the dial with its arc, pointer, mark and sector
            foreach (var mesh in new[] { pw.wingMesh, pw.bodyMesh, pw.sectorMesh, pw.arcMesh, pw.redArcMesh, pw.pointerMesh, pw.tickMesh }) if (mesh) Destroy(mesh);
        }

        void RestorePhysicalHud()
        {
            foreach (var pw in physWings.Values) RestoreWing(pw);
            physWings.Clear();
            bool physical = false; try { physical = PhysicalMode(); } catch { }
            foreach (var (go, _, legacy) in hudHidden) if (go && (!legacy || !physical)) go.SetActive(true);
            hudHidden.Clear();
        }
    }
}

namespace A55BEvictor
{
    // Added at run time only (never serialized): A55BScreens' HUD labels, written after the game has refreshed its own gauges this frame.
    [UnityEngine.DefaultExecutionOrder(100)]
    sealed class A55BHudLate : UnityEngine.MonoBehaviour
    {
        [System.NonSerialized] internal A55BScreens screens;
        void LateUpdate() { if (screens) screens.HudAfterGame(); }
    }
}
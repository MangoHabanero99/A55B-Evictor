// A-55B on the game's 0.35 HUD (pilot, 2026-12-17, physical-HUD screenshot: "Remove the flare/power and weapon select from the green
// HUD, we already have it on the plane panels" and "Our graphic for our plane swept indicator was lost. Replace it and ensure the MAX
// degree is also there just like it was before").
//
// Game 0.35 IL:
//  - The physical HUD is a set of PhysicalHUDApp components under PhysicalHUDAppManager (GetComponentsInChildren(true)), refreshed in
//    its LateUpdate when isActiveAndEnabled. The legacy HUD's apps (HUDApp) show only where no physical app of their type is active
//    (HUDAppManager.EvaluateGranularFallback, run at Start, on a HUD mode change and when the physical manager initialises).
//  - The wing gauge is PhysicalWingAngleGauge: "wingIcon" (a Transform the game turns to (0, 0, GetWingAngle()) each frame),
//    "inputPivot" (the commanded-sweep pointer and its arc, turned to the commanded angle), "label" (a TextMeshPro, "WING {0}°" of
//    the commanded angle), "fadeRenderers" with "fadeAlphas" (MeshRenderers the game fades after 5 s without a change, colour through
//    HUDMeshRendererHelper's property block, alpha = fadeAlphas[i] x opacity) and "opacity". Our 3D HUD prefab is made from the AB-4's
//    (A55BHud), whose art never draws on ours; art there is drawn on MeshRenderers whose material takes _BaseMap and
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
        float hudRetintAt;   // our 3D art is drawn afresh then, in the player's new HUD colour (0: nothing due)
        // pilot, 2026-12-17 (screenshot: our art twice the AB-4 graphic's height, "way too big"): the AB-4's wing quad is padded, so
        // fitting our wing to its reach drew the A-55B (long fuselage, short swing wing) about 520 px tall where the AB-4's graphic
        // is about 255 px at the same HUD scale; the art is drawn at this share of that fit
        const float PhysicalArtScale = .5f;
        const string BodyArtName = "(?i)fuselage|body|plane|aircraft";   // the AB-4's own fuselage art among the gauge's renderers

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
            public float tipR, tipAngle0, arcR, full, remapLower, remapUpper = 1f;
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
            AimCircle.Step(aircraft);
            if (sweepLabels.Count > 0) try { SweepLabels(); } catch (Exception e) { sweepLabels.Clear(); Debug.LogWarning("A55BScreens: HUD wing label and sweep limit stopped: " + e.Message); }
            if (!wingFrameDue) return;
            wingFrameDue = false;
            try { PhysicalWingFrame(); } catch (Exception e) { ClearPhysicalWings(); Debug.LogWarning("A55BScreens: physical HUD wing art stopped: " + e.Message); }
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

        // Every frame. The game makes the local pilot's HUD from our prefabs (A55BHud), and each announces itself (A55BHudExtras.Live). Our live
        // parts go on a gauge the first time it shows; the flat and the 3D HUD each have theirs, and the player can change over at any time.
        void HudFrame()
        {
            if (hudRetintAt > 0f && Time.time >= hudRetintAt)
            {
                hudRetintAt = 0f; ClearPhysicalWings();
                foreach (var h in A55BHudExtras.Live) if (h.physical) h.taken = false;
            }
            for (int i = 0; i < A55BHudExtras.Live.Count; i++)
            {
                var h = A55BHudExtras.Live[i];
                if (h.taken || !h.gauge || !h.gauge.gameObject.activeInHierarchy) continue;
                if (!(Get(h.gauge, "wingAngleInterface") is Component wing) || !wing) continue;   // the game has not set it up yet
                var mine = aircraft ? aircraft : cockpit ? Get(cockpit, "aircraft") as Component : null;
                if (!mine || wing.gameObject != mine.gameObject) continue;   // another A-55B's
                h.taken = true;
                try { if (h.physical) physWings[h.gauge] = PatchPhysicalWing(h.gauge); else GaugeLive(h.gauge); }
                catch (Exception e) { Debug.LogWarning("A55BScreens: no live wing sweep on the HUD: " + e.Message); }
            }
            wingFrameDue = physWings.Count > 0;
        }

        internal static bool IsText(Component c) => c && c.GetComponents<Component>().Any(x => x && x.GetType().Name.Contains("TextMeshPro"));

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
            // the wing art's tip (the outer end, mid chord), from the hinge, in the frame, wings spread
            float tipX = sweepWingTip.x, tipLe = sweepWingTip.y, tipTe = sweepWingTip.z;
            if (tipTe <= tipLe) { tipX = wx * .014f; tipLe = wy * .57f; tipTe = wy * .88f; }   // no measured tip: the art's outer end
            Vector2 TipF(float py) => new Vector2(side * (tipX - hx) * k, (hy - py) * k);
            Vector2 tipC = TipF((tipLe + tipTe) * .5f);
            pw.tipR = tipC.magnitude; pw.tipAngle0 = Mathf.Atan2(tipC.y, tipC.x) * Mathf.Rad2Deg;
            pw.arcR = pw.tipR * ArcRadius;
            pw.hingeF = hingeF;
            if (wingIf is Component wingC && wingC.GetComponent<A55BSweepLimit>() is A55BSweepLimit sl && sl && ReferenceEquals(sl.swingWing, wingIf)) pw.limit = sl;      // from the wing: `aircraft` is still empty when the HUD comes up before Setup (2026-12-30)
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
                if (pw == null || !pw.gauge || !pw.gauge.gameObject.activeInHierarchy || !pw.wing || pw.wingAngle == null) continue;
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
                if (pw.limit) { pw.full = pw.limit.FullDisplayAngle; pw.remapUpper = pw.limit.FullRemapUpper; }     // the limiter may start after the HUD
                float allowed = limited ? m : pw.full;
                if (!(Mathf.Abs(allowed - pw.lastM) <= .05f))     // written so that the first time (lastM is no number) counts: the arc was never made
                {
                    pw.lastM = allowed;
                    float L = pw.tipR, R = pw.arcR;
                    RingMesh(pw.arcMesh, R - ArcWidth * L * .5f, R + ArcWidth * L * .5f, TipAngle(pw, pw.aMin), allowed - pw.aMin);
                    RingMesh(pw.redArcMesh, R - RedArcWidth * L * .5f, R + RedArcWidth * L * .5f, TipAngle(pw, allowed), Mathf.Max(0f, pw.full - allowed));
                    // the sector: the arc's red part, filled in to the hinge (2026-12-28, pilot: "mismatching the red zone": it was laid out by the tip's
                    // trailing corner, the arc and the arrow by the middle of the tip)
                    FanMesh(pw.sectorMesh, R, TipAngle(pw, allowed), Mathf.Max(0f, pw.full - allowed));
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

        void ClearPhysicalWings()
        {
            foreach (var pw in physWings.Values) RestoreWing(pw);
            physWings.Clear();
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
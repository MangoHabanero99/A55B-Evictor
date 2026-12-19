// A-55B flight telemetry screen (pilot, 2026-12-18, a mock-up of a bezelled green screen on the port cockpit wall between the
// AFTERBURNER panel and the circuit-breaker panel: "ADD a screen to the left area with the telemetry info I added. Make the info
// dynamic that can be made dynamic").
//
// The face (A55B_telemetry_face, plain black from the builder) carries no texture: the page is drawn just over it, its letters as
// quads cut from our own glyph sheet (draw_a55b_telemetry_glyphs.ps1: 16 x 6 cells, ASCII 32..126 and the degree sign, white on
// black, mip-mapped; textMaterial from the builder), its rules, boxes and the CG bar as flat quads in a glowing material.
// Pilot, 2026-12-18, of the first build ("fix its resolution, its blurry right now. Also the background color of the screen
// should be black"): that build drew TextMeshPro texts in whatever font the game had loaded first, which came out as glowing
// white blobs. Nothing here depends on the game's fonts or text shaders now.
// Shown only while the pilot looks from this cockpit; dark with the ignition off, a self-test line while the boot runs.
// Layout: millimetres from the face's top-left (the mock-up's two columns); one line per row in Rows below.
//
// Every value is read from the game (0.35 members, by reflection once; delegates, no boxing per read):
//   DRY / FUEL / MUNITIONS / GROSS  Unit.GetMass() (sum of the parts: structure + fuel + stores), Aircraft.fuelLevel x fuelCapacity,
//                                   WeaponManager.GetCurrentMass() (racks + rounds left); dry = gross - fuel - munitions
//   C.G. POSITION                   Unit.GetCenterOfMass() along the aircraft's length, in % of the mean aerodynamic chord of the
//                                   spread wing (macLeadingEdge, macLength: the builder, measured on the model)
//   FUEL MASS                       Aircraft.GetFuelQuantity() (the tanks now; fuelLevel x fuelCapacity is the spawn setting and does
//                                   not fall in 0.35: the pilot saw 4,500 kg and 0 kg/min in flight, 2026-12-18)
//   FUEL FLOW, ENDURANCE, BINGO     the engines' burn as the game computes it in Turbofan.FixedUpdate, live: per working engine
//                                   Lerp(fuelConsumptionMin, fuelConsumptionMax, spoolRatio) + each nozzle's GetFuelConsumption()
//                                   (reheat), kg/s; time to empty, and to the game's low-fuel share (bingoShare). If those members
//                                   are missing, the fuel mass's fall over the last FlowWindow seconds (the game burns in ~1 s steps)
//   TWR (DRY / AB)                  the working engines' Turbofan.staticThrust and GetMaxThrust() (with full reheat) over weight
//   WING SWEEP                      SwingWingController.GetWingAngle() (leading edge), AUTO / MAN from swingWingMode
//   DRAG INDEX                      the stores' drag as the game counts it: the sum of UnitPart.weaponDrag x 100
//   EXCESS PWR (Ps)                 specific excess power, V x dV/dt / g + climb rate, from the body's own velocity (m/s)
//   STALL MARGIN                    speed over the 1 g stall speed now: V x (1 - sqrt(alpha / (stallAlpha x load factor)))
//   MAX G LIMIT                     the fly-by-wire's limit (FlyByWire.gLimitPositive; the game uses it both ways), OFF when it is off
//   STATUS / STAT                   ENGINE OUT, BINGO FUEL, SWEEP LIMITED (wing stores, A55BSweepLimit), else COMPUTE OK
//   clock                           the mission's time (Time.timeSinceLevelLoad)
// Serialized fields: Unity objects and primitives only. Nothing is logged but one line if the screen cannot be built.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BTelemetry : MonoBehaviour
    {
        public Transform anchor;                    // the face's centre, just over it: +x the reader's right, +y up, +z into the wall
        public Vector2 size = new Vector2(.224f, .156f);   // the face (m)
        public Material lineMaterial;               // the rules, boxes and the CG bar
        public Material textMaterial;               // the glyph sheet (white on black, 16 x 6 cells from ' ')
        public Component swingWing;                 // SwingWingController
        public Component controlsFilter;            // ControlsFilter (its fly-by-wire's G limit)
        public Component[] engines = new Component[0];     // Turbofan
        public float macLeadingEdge, macLength = 1f;       // the mean aerodynamic chord: its leading edge (root z, forward +) and length (m)
        public Vector2 cgBar = new Vector2(10f, 50f);      // % MAC at the CG bar's ends
        public float bingoShare = .15f;             // the game's low-fuel share of the fuel capacity
        public float stallAlpha = 18f;              // the stall warning's angle of attack (A55BScreens.StallHornDeg)
        public float textEvery = .25f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const float Units = 1000f;                  // the page is laid out in millimetres and scaled down
        const float W = 224f, H = 156f;             // the layout's size (mm); stretched to `size`
        const float RowText = 8.6f, FlowWindow = 10f, MetresPerSecondToKnots = 1.943844f;
        // the glyph sheet: its grid, a cell's height over a text's nominal height, and a cell's width over its height
        const int GlyphColumns = 16, GlyphRows = 6, GlyphFirst = 32, GlyphLast = 126, GlyphDegree = 95;
        const float CellPerSize = 1.37f, CellAspect = .376f;
        static readonly Color Bright = new Color(.45f, 1f, .6f), Label = new Color(.3f, .82f, .45f), Head = new Color(.82f, 1f, .88f),
                              Amber = new Color(1f, .75f, .2f), Red = new Color(1f, .32f, .25f);
        // the rows: column (0 left, 1 right), top (mm), label; the values are written by name in Refresh
        static readonly (int col, float y, string label)[] Rows =
        {
            (0, 40f, "DRY MASS"), (0, 52f, "FUEL MASS"), (0, 64f, "MUNITIONS"), (0, 76f, "GROSS MASS"), (0, 88f, "C.G. POSITION"),
            (0, 124f, "FUEL FLOW"), (0, 136f, "ENDURANCE"),
            (1, 40f, "TWR (DRY / AB)"), (1, 55.5f, "WING SWEEP"), (1, 71f, "DRAG INDEX"), (1, 86.5f, "EXCESS PWR (Ps)"),
            (1, 102f, "STALL MARGIN"), (1, 117.5f, "MAX G LIMIT"), (1, 133f, "STATUS"),
        };
        const float Left0 = 8f, Left1 = 106f, Right0 = 118f, Right1 = 216f, BarY = 110f, BarH = 6f;

        Component aircraft; Rigidbody body; Transform page; bool built, failed; float nextText, nextFuel;
        Line[] values; Line title, statText, clock, selfTest; Transform cgMarker;
        MeshRenderer statBox; MaterialPropertyBlock block; GameObject live;
        Func<float> getMass, getStores, getSweep, getFuel; Func<Vector3> getCom; Func<float>[] engineMax; Func<float>[][] nozzleBurn;
        FieldInfo fBurnMin, fBurnMax, fSpool;
        FieldInfo fFuelLevel, fFuelCapacity, fMode, fFbw, fGLimit, fFbwOn, fStatic, fOperable, fParts, fWeaponDrag;
        A55BSweepLimit limit;
        // sampled each physics step: the load factor and specific excess power, smoothed
        Vector3 lastVelocity; bool haveVelocity; float loadFactor = 1f, excessPower;
        readonly Queue<(float t, float kg)> fuelLog = new Queue<(float, float)>();

        void Awake() { aircraft = GetComponent("Aircraft"); body = GetComponent<Rigidbody>(); }

        void FixedUpdate()
        {
            if (!live || !live.activeInHierarchy || !body) { haveVelocity = false; return; }
            var v = body.velocity; float dt = Time.fixedDeltaTime;
            if (haveVelocity && dt > 0f)
            {
                var a = (v - lastVelocity) / dt;
                float k = dt / .6f;   // 0.6 s smoothing
                loadFactor += (Vector3.Dot(a - Physics.gravity, transform.up) / 9.81f - loadFactor) * k;
                excessPower += (Vector3.Dot(a, v) / 9.81f + v.y - excessPower) * k;
            }
            lastVelocity = v; haveVelocity = true;
        }

        void LateUpdate()
        {
            if (failed || !anchor || !aircraft) return;
            bool inCockpit = A55BView.CockpitView(aircraft);
            int boot = inCockpit ? A55BBoot.Phase(aircraft) : A55BBoot.Cold;
            bool on = inCockpit && boot != A55BBoot.Cold;
            if (!built) { if (!on) return; try { Build(); } catch (Exception e) { failed = true; Debug.LogWarning("A55BTelemetry: screen not built: " + e.Message); return; } }
            if (page.gameObject.activeSelf != on) page.gameObject.SetActive(on);
            if (!on) return;
            bool test = boot != A55BBoot.Ready;
            if (live.activeSelf == test) { live.SetActive(!test); selfTest.r.gameObject.SetActive(test); fuelLog.Clear(); nextText = 0f; }
            if (test) { Write(selfTest, Mathf.Repeat(Time.time, .8f) < .5f ? "TELEMETRY COMPUTER SELF TEST" : "", Bright); return; }
            if (Time.time >= nextFuel) { nextFuel = Time.time + 1f; fuelLog.Enqueue((Time.time, Fuel())); while (fuelLog.Count > 1 && Time.time - fuelLog.Peek().t > FlowWindow) fuelLog.Dequeue(); }
            if (Time.time >= nextText) { nextText = Time.time + textEvery; Refresh(); }
        }

        float Fuel() => getFuel != null ? getFuel() : FastRead.Float(fFuelLevel, aircraft) * FastRead.Float(fFuelCapacity, aircraft);

        // kg/s the working engines burn now, as Turbofan.FixedUpdate computes it; -1 when the members were not found
        float EngineBurn()
        {
            if (fBurnMin == null || fBurnMax == null || fSpool == null) return -1f;
            float kg = 0f;
            for (int i = 0; i < engines.Length; i++)
            {
                var e = engines[i]; if (!e) continue;
                if (fOperable != null && !FastRead.Bool(fOperable, e, true)) continue;
                kg += Mathf.Lerp(FastRead.Float(fBurnMin, e), FastRead.Float(fBurnMax, e), FastRead.Float(fSpool, e));
                var nb = nozzleBurn[i];
                if (nb != null) for (int k = 0; k < nb.Length; k++) if (nb[k] != null) kg += nb[k]();
            }
            return kg;
        }
        static string Kg(float kg) => Mathf.RoundToInt(kg).ToString("N0", CultureInfo.InvariantCulture) + " kg";
        static string Clock(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60:00}:{t % 60:00}"; }

        void Refresh()
        {
            float gross = getMass != null ? getMass() : 0f, fuel = Fuel(), stores = getStores != null ? getStores() : 0f;
            int r = 0;
            Value(r++, Kg(Mathf.Max(0f, gross - fuel - stores)), Bright);
            float capacity = FastRead.Float(fFuelCapacity, aircraft), bingo = capacity * bingoShare;
            bool low = fuel <= bingo;
            Value(r++, Kg(fuel), low ? Amber : Bright);
            Value(r++, Kg(stores), Bright);
            Value(r++, Kg(gross), Bright);
            // centre of gravity
            float pct = float.NaN;
            if (getCom != null && macLength > .01f) pct = (macLeadingEdge - transform.InverseTransformPoint(getCom()).z) / macLength * 100f;
            Value(r++, float.IsNaN(pct) ? "--" : pct.ToString("0.0", CultureInfo.InvariantCulture) + "% MAC", Bright);
            if (cgMarker && !float.IsNaN(pct))
                cgMarker.localPosition = new Vector3(Mathf.Lerp(Left0, Left1, Mathf.InverseLerp(cgBar.x, cgBar.y, pct)) - W / 2f, H / 2f - (BarY + BarH / 2f), -.3f);
            // fuel flow: the engines' burn now, else the fuel mass's fall over the log's span
            float flow = EngineBurn();
            if (flow < 0f && fuelLog.Count > 1)
            {
                var first = fuelLog.Peek(); float span = Time.time - first.t;
                if (span >= 2.5f) flow = Mathf.Max(0f, (first.kg - fuel) / span);
            }
            Value(r++, flow < 0f ? "--" : Mathf.RoundToInt(flow * 60f).ToString("N0", CultureInfo.InvariantCulture) + " kg/min", Bright);
            Value(r++, flow < .02f ? "--:--" : Clock(fuel / flow) + (low ? " (BINGO)" : $" (BINGO +{Clock((fuel - bingo) / flow)})"), low ? Amber : Bright);
            // thrust to weight: the working engines
            float dry = 0f, wet = 0f; int dead = 0;
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) { dead++; continue; }
                if (fOperable != null && !FastRead.Bool(fOperable, engines[i], true)) { dead++; continue; }
                dry += FastRead.Float(fStatic, engines[i]); wet += engineMax != null && engineMax[i] != null ? engineMax[i]() : FastRead.Float(fStatic, engines[i]);
            }
            float weight = Mathf.Max(1f, gross * 9.81f);
            Value(r++, $"{(dry / weight).ToString("0.00", CultureInfo.InvariantCulture)} / {(wet / weight).ToString("0.00", CultureInfo.InvariantCulture)}", dead > 0 ? Amber : Bright);
            // wing sweep
            bool limited = limit && limit.Limited;
            float sweep = getSweep != null ? getSweep() : 0f;
            Value(r++, $"{sweep:0}° ({(FastRead.Int(fMode, swingWing) == 0 ? "AUTO" : "MAN")})", Bright);
            // stores drag
            float drag = 0f;
            if (FastRead.Object(fParts, aircraft) is IList parts)
                for (int i = 0; i < parts.Count; i++)
                {
                    var p = parts[i] as Component; if (!p) continue;
                    fWeaponDrag ??= FastRead.Up(p.GetType(), "weaponDrag");
                    drag += FastRead.Float(fWeaponDrag, p);
                }
            Value(r++, "DI " + Mathf.RoundToInt(drag * 100f), Bright);
            // energy and stall
            float speed = body ? body.velocity.magnitude : 0f;
            bool flying = speed > 40f;
            Value(r++, flying ? excessPower.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " m/s" : "--", excessPower < -1f && flying ? Amber : Bright);
            string margin = "--"; var marginColour = Bright;
            if (flying && body)
            {
                var lv = transform.InverseTransformDirection(body.velocity);
                float alpha = Mathf.Max(.3f, Mathf.Atan2(-lv.y, lv.z) * Mathf.Rad2Deg), n = Mathf.Max(.3f, loadFactor);
                float kts = speed * (1f - Mathf.Sqrt(alpha / (stallAlpha * n))) * MetresPerSecondToKnots;
                margin = Mathf.RoundToInt(kts).ToString("+0;-0", CultureInfo.InvariantCulture) + " kts"; if (kts < 20f) marginColour = kts < 0f ? Red : Amber;
            }
            Value(r++, margin, marginColour);
            // G limit
            var fbw = controlsFilter ? FastRead.Object(fFbw, controlsFilter) : null;
            bool fbwOn = fbw != null && FastRead.Bool(fFbwOn, fbw, true);
            float g = fbw != null ? FastRead.Float(fGLimit, fbw) : 0f;
            string gs = g.ToString("0.0", CultureInfo.InvariantCulture);
            Value(r++, fbwOn && g > 0f ? $"+{gs} / -{gs}" : "FBW OFF", fbwOn ? Bright : Amber);
            // status
            string status = dead > 0 ? "ENGINE OUT" : low ? "BINGO FUEL" : limited ? "SWEEP LIMITED" : "COMPUTE OK";
            var statusColour = dead > 0 ? Red : low || limited ? Amber : Bright;
            Value(r++, status, statusColour);
            Write(statText, dead > 0 ? "WARN" : low || limited ? "CAUT" : "NORM", statusColour);
            if (statBox)
            {
                statBox.GetPropertyBlock(block);
                block.SetColor("_BaseColor", statusColour); block.SetColor("_EmissionColor", (statusColour.linear * 1.1f).gamma);
                statBox.SetPropertyBlock(block);
            }
            Write(clock, Clock3(Time.timeSinceLevelLoad), Label);
        }
        static string Clock3(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return $"{t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}"; }

        void Value(int row, string text, Color colour) { if (row < values.Length) Write(values[row], text, colour); }

        // one text: a mesh of `capacity` letter quads, laid out again only when its words change
        sealed class Line
        {
            public Mesh mesh; public MeshRenderer r; public Vector3[] v; public Vector2[] uv;
            public float x, y, w, h, cell, z; public int align, capacity; public string text; public Color colour; public bool coloured;
        }
        void Write(Line l, string text, Color colour)
        {
            if (l == null) return;
            if (!l.coloured || l.colour != colour)
            {
                l.colour = colour; l.coloured = true;
                l.r.GetPropertyBlock(block); block.SetColor("_BaseColor", colour); block.SetColor("_EmissionColor", (colour.linear * 1.1f).gamma); l.r.SetPropertyBlock(block);
            }
            if (l.text == text) return;
            l.text = text;
            int n = Mathf.Min(text.Length, l.capacity);
            float ch = l.cell, cw = ch * CellAspect;
            if (n * cw > l.w) { float k = l.w / (n * cw); ch *= k; cw *= k; }   // too long for its box: smaller, not cut
            float left = l.align == 514 ? l.x + (l.w - n * cw) / 2f : l.align == 516 ? l.x + l.w - n * cw : l.x;
            float top = H / 2f - (l.y + l.h / 2f) + ch / 2f, bottom = top - ch;
            for (int i = 0; i < l.capacity; i++)
            {
                int k = i * 4;
                if (i >= n) { l.v[k] = l.v[k + 1] = l.v[k + 2] = l.v[k + 3] = Vector3.zero; continue; }
                char c = text[i];
                int g = c == '\u00b0' ? GlyphDegree : c >= GlyphFirst && c <= GlyphLast ? c - GlyphFirst : 0;
                float x0 = left + i * cw - W / 2f, x1 = x0 + cw;
                float u0 = (g % GlyphColumns) / (float)GlyphColumns, u1 = u0 + 1f / GlyphColumns, v1 = 1f - (g / GlyphColumns) / (float)GlyphRows, v0 = v1 - 1f / GlyphRows;
                l.v[k] = new Vector3(x0, top, l.z); l.v[k + 1] = new Vector3(x1, top, l.z); l.v[k + 2] = new Vector3(x1, bottom, l.z); l.v[k + 3] = new Vector3(x0, bottom, l.z);
                l.uv[k] = new Vector2(u0, v1); l.uv[k + 1] = new Vector2(u1, v1); l.uv[k + 2] = new Vector2(u1, v0); l.uv[k + 3] = new Vector2(u0, v0);
            }
            l.mesh.vertices = l.v; l.mesh.uv = l.uv;
        }

        // ---------------------------------------------------------------- the page
        void Build()
        {
            if (!textMaterial || !lineMaterial) throw new Exception("no text or line material");
            var pg = new GameObject("A55B telemetry page"); pg.layer = anchor.gameObject.layer;
            page = pg.transform; page.SetParent(anchor, false);
            page.localScale = new Vector3(size.x / W, size.y / H, 1f / Units);
            block = new MaterialPropertyBlock();
            float S(float h) => h;   // a text's nominal height (mm); it shrinks to its box if its words are too long
            title = Text(page, "title", Left0, 5.5f, 124, 12.5f, 513, Bright, "FLIGHT TELEMETRY / MASS", S(11f));
            selfTest = Text(page, "self test", Left0, 70, W - 2 * Left0, 11, 514, Bright, "", S(11f)); selfTest.r.gameObject.SetActive(false);
            var lv = new GameObject("live"); lv.layer = pg.layer; live = lv; lv.transform.SetParent(page, false);
            var root = lv.transform;
            Text(root, "stat label", 136, 8, 24, 8.6f, 516, Label, "STAT:", S(8.6f));
            statText = Text(root, "stat", 163, 8, 22, 8.6f, 514, Bright, "NORM", S(7.6f));
            clock = Text(root, "clock", 188, 8, 28, 8.6f, 516, Label, "00:00:00", S(8.6f));
            Text(root, "left head", Left0, 26.5f, Left1 - Left0, 9.4f, 513, Head, "MASS & FUEL", S(9.4f));
            Text(root, "right head", Right0, 26.5f, Right1 - Right0, 9.4f, 513, Head, "PERFORMANCE & CONFIG", S(9.4f));
            Text(root, "cg label", Left0, 100.5f, Left1 - Left0, 7.4f, 514, Label, "CG", S(7.4f));
            values = new Line[Rows.Length];
            for (int i = 0; i < Rows.Length; i++)
            {
                float x0 = Rows[i].col == 0 ? Left0 : Right0, x1 = Rows[i].col == 0 ? Left1 : Right1, split = x0 + (x1 - x0) * (Rows[i].label == "ENDURANCE" || Rows[i].label == "STATUS" ? .36f : .56f);
                Text(root, Rows[i].label, x0, Rows[i].y, split - x0 - 1, RowText, 513, Label, Rows[i].label, S(RowText));
                values[i] = Text(root, Rows[i].label + " value", split, Rows[i].y, x1 - split, RowText, 516, Bright, "--", S(RowText));
            }
            // rules, the divider, the CG bar's outline and quarter marks: one mesh
            var q = new List<Vector4>();   // x0, y0, x1, y1 (mm from the top-left)
            q.Add(new Vector4(Left0, 21.6f, Right1, 22.1f));
            q.Add(new Vector4(111.75f, 27, 112.25f, 148));
            q.Add(new Vector4(Left0, BarY, Left1, BarY + .5f)); q.Add(new Vector4(Left0, BarY + BarH - .5f, Left1, BarY + BarH));
            for (int i = 0; i <= 4; i++) { float x = Mathf.Lerp(Left0, Left1 - .5f, i / 4f); q.Add(new Vector4(x, BarY, x + .5f, BarY + BarH)); }
            Quads(root, "rules", q, -.7f);
            cgMarker = Quads(root, "cg marker", new List<Vector4> { new Vector4(W / 2f - 1.6f, H / 2f - 4.6f, W / 2f + 1.6f, H / 2f + 4.6f) }, -.5f).transform;
            statBox = Quads(root, "stat box", new List<Vector4> { new Vector4(162, 7.4f, 186, 7.9f), new Vector4(162, 16.7f, 186, 17.2f), new Vector4(162, 7.4f, 162.5f, 17.2f), new Vector4(185.5f, 7.4f, 186, 17.2f) }, -.7f);   // an outline: the word inside takes the colour
            var marker = cgMarker.GetComponent<MeshRenderer>();
            marker.GetPropertyBlock(block); block.SetColor("_BaseColor", Bright); block.SetColor("_EmissionColor", (Bright.linear * 1.1f).gamma); marker.SetPropertyBlock(block);
            // the game's own low-fuel share (AircraftParameters.lowFuelThreshold), if it is one
            try
            {
                var par = aircraft.GetType().GetMethod("GetAircraftParameters", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null);
                if (par != null && FastRead.Up(par.GetType(), "lowFuelThreshold")?.GetValue(par) is float share && share > 0f && share < 1f) bingoShare = share;
            }
            catch (Exception) { }

            var at = aircraft.GetType();
            T MakeCall<T>(object target, string name) where T : Delegate
            {
                var m = target?.GetType().GetMethod(name, Any, null, Type.EmptyTypes, null);
                try { return m != null ? (T)Delegate.CreateDelegate(typeof(T), target, m) : null; } catch (Exception) { return null; }
            }
            getMass = MakeCall<Func<float>>(aircraft, "GetMass"); getCom = MakeCall<Func<Vector3>>(aircraft, "GetCenterOfMass");
            getStores = MakeCall<Func<float>>(FastRead.Up(at, "weaponManager")?.GetValue(aircraft), "GetCurrentMass");
            getFuel = MakeCall<Func<float>>(aircraft, "GetFuelQuantity");
            fFuelLevel = FastRead.Up(at, "fuelLevel"); fFuelCapacity = FastRead.Up(at, "fuelCapacity"); fParts = FastRead.Up(at, "partLookup");
            if (swingWing) { getSweep = MakeCall<Func<float>>(swingWing, "GetWingAngle"); fMode = FastRead.Up(swingWing.GetType(), "swingWingMode"); }
            if (controlsFilter)
            {
                fFbw = FastRead.Up(controlsFilter.GetType(), "flyByWire");
                if (fFbw != null) { fGLimit = FastRead.Up(fFbw.FieldType, "gLimitPositive"); fFbwOn = FastRead.Up(fFbw.FieldType, "Enabled"); }
            }
            engineMax = new Func<float>[engines.Length];
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) continue;
                fStatic ??= FastRead.Up(engines[i].GetType(), "staticThrust"); fOperable ??= FastRead.Up(engines[i].GetType(), "operable");
                engineMax[i] = MakeCall<Func<float>>(engines[i], "GetMaxThrust");
            }
            nozzleBurn = new Func<float>[engines.Length][];
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) continue;
                var et = engines[i].GetType();
                fBurnMin ??= FastRead.Up(et, "fuelConsumptionMin"); fBurnMax ??= FastRead.Up(et, "fuelConsumptionMax"); fSpool ??= FastRead.Up(et, "spoolRatio");
                if (FastRead.Up(et, "nozzles")?.GetValue(engines[i]) is Array nz)
                {
                    nozzleBurn[i] = new Func<float>[nz.Length];
                    for (int k = 0; k < nz.Length; k++) nozzleBurn[i][k] = MakeCall<Func<float>>(nz.GetValue(k), "GetFuelConsumption");
                }
            }
            foreach (var sl in GetComponents<A55BSweepLimit>()) if (sl) { limit = sl; break; }
            built = true;
        }

        // a text box: x, y from the page's top-left, its size (mm); alignment 513 left, 514 centre, 516 right (middle);
        // `size` is the text's nominal height. Letters are opaque cells of the glyph sheet (black round the letter, as the face is)
        Line Text(Transform parent, string name, float x, float y, float w, float h, int align, Color colour, string text, float size, float z = -.5f, int capacity = 30)
        {
            var l = new Line { x = x, y = y, w = w, h = h, align = align, cell = size * CellPerSize, z = z, capacity = capacity, v = new Vector3[capacity * 4], uv = new Vector2[capacity * 4] };
            var n = new Vector3[capacity * 4]; var tri = new int[capacity * 12];
            for (int i = 0; i < capacity; i++)
            {
                int k = i * 4, o = i * 12;
                n[k] = n[k + 1] = n[k + 2] = n[k + 3] = Vector3.back;
                tri[o] = k; tri[o + 1] = k + 1; tri[o + 2] = k + 2; tri[o + 3] = k; tri[o + 4] = k + 2; tri[o + 5] = k + 3;
                tri[o + 6] = k; tri[o + 7] = k + 2; tri[o + 8] = k + 1; tri[o + 9] = k; tri[o + 10] = k + 3; tri[o + 11] = k + 2;
            }
            var m = new Mesh { name = "A55B telemetry " + name }; m.MarkDynamic();
            m.vertices = l.v; m.normals = n; m.uv = l.uv; m.triangles = tri;
            // the box (and a text that stands over it), once: the letters never leave it
            m.bounds = new Bounds(new Vector3(x + w / 2f - W / 2f, H / 2f - (y + h / 2f), z), new Vector3(w, Mathf.Max(h, l.cell), 1f));
            meshes.Add(m); l.mesh = m;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.layer = page.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            l.r = go.GetComponent<MeshRenderer>(); l.r.sharedMaterial = textMaterial;
            l.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.r.receiveShadows = false;
            Write(l, text, colour);
            return l;
        }
        // flat boxes in the line material, seen from both sides
        MeshRenderer Quads(Transform parent, string name, List<Vector4> boxes, float z)
        {
            var v = new Vector3[boxes.Count * 4]; var n = new Vector3[v.Length]; var tri = new int[boxes.Count * 12];
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i]; float x0 = b.x - W / 2f, x1 = b.z - W / 2f, y0 = H / 2f - b.y, y1 = H / 2f - b.w; int k = i * 4, o = i * 12;
                v[k] = new Vector3(x0, y0, z); v[k + 1] = new Vector3(x1, y0, z); v[k + 2] = new Vector3(x1, y1, z); v[k + 3] = new Vector3(x0, y1, z);
                n[k] = n[k + 1] = n[k + 2] = n[k + 3] = Vector3.back;
                tri[o] = k; tri[o + 1] = k + 1; tri[o + 2] = k + 2; tri[o + 3] = k; tri[o + 4] = k + 2; tri[o + 5] = k + 3;
                tri[o + 6] = k; tri[o + 7] = k + 2; tri[o + 8] = k + 1; tri[o + 9] = k; tri[o + 10] = k + 3; tri[o + 11] = k + 2;
            }
            var m = new Mesh { name = "A55B telemetry " + name }; m.vertices = v; m.normals = n; m.triangles = tri; m.RecalculateBounds();
            meshes.Add(m);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.layer = page.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = lineMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }
        readonly List<Mesh> meshes = new List<Mesh>();
        void OnDestroy() { foreach (var m in meshes) if (m) Destroy(m); }
    }
}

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
//   (C.G. POSITION and WING SWEEP removed 2026-12-20, pilot)
//   was C.G. POSITION                   Unit.GetCenterOfMass() along the aircraft's length, in % of the mean aerodynamic chord of the
//                                   spread wing (macLeadingEdge, macLength: the builder, measured on the model)
//   FUEL MASS                       Aircraft.GetFuelQuantity() (the tanks now; fuelLevel x fuelCapacity is the spawn setting and does
//                                   not fall in 0.35: the pilot saw 4,500 kg and 0 kg/min in flight, 2026-12-18)
//   FUEL FLOW, ENDURANCE, BINGO     the engines' burn as the game computes it in Turbofan.FixedUpdate, live: per working engine
//                                   Lerp(fuelConsumptionMin, fuelConsumptionMax, spoolRatio) + each nozzle's GetFuelConsumption()
//                                   (reheat), kg/s; time to empty, and to the game's low-fuel share (bingoShare). If those members
//                                   are missing, the fuel mass's fall over the last FlowWindow seconds (the game burns in ~1 s steps)
//   TWR (DRY / AB)                  the working engines' Turbofan.staticThrust and GetMaxThrust() (with full reheat) over weight
//   WING SWEEP                      SwingWingController.GetWingAngle() (leading edge), AUTO / MAN from swingWingMode
//   DRAG INDEX                      the stores' drag area as the game adds it to their parts, x 100 (StoresDrag; UnitPart.weaponDrag is a dead field in 0.35 and read 0)
//   EXCESS PWR (Ps)                 specific excess power, V x dV/dt / g + climb rate, from the body's own velocity (m/s)
//   STALL MARGIN                    speed over the 1 g stall speed now: V x (1 - sqrt(alpha / (stallAlpha x load factor)))
//   MAX G LIMIT                     the fly-by-wire's limit (FlyByWire.gLimitPositive; the game uses it both ways), OFF when it is off
//   TGT RANGE                       Aircraft.EOTS.visualRange (12 km; 20 km "POD" while an SB-3 Pave Spike hangs on the aircraft)
//   LASER RANGE                     Aircraft.GetLaserDesignator().range (15 km; 20 km "POD" with the Pave Spike); FAIL when gone
//   STATUS / STAT                   ENGINE OUT, BINGO FUEL, SWEEP LIMITED (wing stores, A55BSweepLimit), else COMPUTE OK
//   clock                           the mission's time (MissionManager.MissionTime)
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
        public Component controlsFilter;            // ControlsFilter (unused since the G limit's row went, 2026-12-22; kept: serialized)
        public Component[] engines = new Component[0];     // Turbofan
        public float macLeadingEdge, macLength = 1f;       // the mean aerodynamic chord: its leading edge (root z, forward +) and length (m)
        public Vector2 cgBar = new Vector2(10f, 50f);      // % MAC at the CG bar's ends (unused since the C.G. row went, 2026-12-20; kept: serialized)
        public float bingoShare = .15f;             // the game's low-fuel share of the fuel capacity
        public float stallAlpha = 18f;              // the stall warning's angle of attack (A55BScreens.StallHornDeg)
        public float textEvery = .25f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const float Units = 1000f;                  // the page is laid out in millimetres and scaled down
        const float W = 150f, H = 92f;              // the layout's size (mm), the face's own; stretched to `size`
        const float RowText = 6.4f, FlowWindow = 10f, MetresPerSecondToKnots = 1.943844f;
        // the glyph sheet: its grid, a cell's height over a text's nominal height, and a cell's width over its height
        const int GlyphColumns = 16, GlyphRows = 6, GlyphFirst = 32, GlyphLast = 126, GlyphDegree = 95;
        const float CellPerSize = 1.37f, CellAspect = .376f;
        static readonly Color Rule = new Color(.3f, .82f, .45f);   // the line material's own colour (A55BBuilderCockpit.TelemetryLine)
        static readonly Color Bright = new Color(.45f, 1f, .6f), Label = new Color(.3f, .82f, .45f), Head = new Color(.45f, 1f, .6f),   // 2026-12-21: the SB-3's telemetry page has two greens, no near-white
                             
                              Amber = new Color(1f, .75f, .2f), Red = new Color(1f, .32f, .25f);
        // the rows: column (0 left, 1 right), top (mm), label; the values are written by name in Refresh
        // 2026-12-20 (pilot: "add to the info panel on the left the max targetting range and max laser range"): TGT RANGE under
        // ENDURANCE and LASER RANGE above STATUS (the right column 13.7 mm apart, was 15.5). Same day (pilot: "Remove CG positon and
        // the CG icon and remove wing sweep indicator, move TGT range to the right hand side right above laser range"): the C.G. row,
        // its bar and marker and the WING SWEEP row are gone; fuel flow and endurance follow gross mass. Values are written by row
        // label (Value), so the table's order is free.
        // 2026-12-22 (pilot, of the screen in the middle: "downsize a bit of the text and reduce how tall it is and wide ... rationalize some of
        // the telemetry info so it all fits on one line"; "just do total mass and fuel mass ... keep the info about remaining fuel. Thrust to
        // weight ratio, targeting range, laser range. Drop that status line ... see if you can keep the rest"; "Max glimit is a static line,
        // so let's get rid of that one as well"): five short rows a column. Gone: dry mass, munitions, status and its STAT box, the G limit,
        // the mission clock (the dash has one) and the time to BINGO behind the time left; amber still marks low fuel and a dead engine.
        static readonly (int col, float y, string label)[] Rows =
        {
            (0, 28.8f, "TOTAL"), (0, 39.2f, "FUEL"), (0, 49.6f, "MUNITIONS"), (0, 60.0f, "TIME LEFT"), (0, 70.4f, "FLOW"), (0, 80.8f, "T/W"),
            (1, 28.8f, "TGT RANGE"), (1, 39.2f, "LSR RANGE"), (1, 49.6f, "Ps"), (1, 60.0f, "STALL"), (1, 70.4f, "DRAG"), (1, 80.8f, "STATUS"),   // 2026-12-22, after flying it: "add munitions weight on left side, status on right side at bottom"
        };
        const float Left0 = 5f, Left1 = 71f, Right0 = 79f, Right1 = 145f;

        Component aircraft; Rigidbody body; Transform page; bool built, failed; float nextText, nextFuel;
        Line[] values; Line title, sweep, selfTest;
        MaterialPropertyBlock block; GameObject live; A55BSweepLimit limit;
        Func<float> getMass, getStores, getSweep, getFuel; Func<Vector3> getCom; Func<float>[] engineMax; Func<float>[][] nozzleBurn;
        FieldInfo fBurnMin, fBurnMax, fSpool, fIgnition, fHasFuel, fMass;
        FieldInfo fFuelLevel, fFuelCapacity, fMode, fStatic, fOperable, fParts;
        FieldInfo fEots, fVisual, fLaserRange; Func<object> getLaser;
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
            if (!inCockpit && (!built || !page.gameObject.activeSelf) && A55BView.Rest(this, aircraft)) { haveVelocity = false; return; }
            if (!built) { if (!on) return; try { Build(); } catch (Exception e) { failed = true; Debug.LogWarning("A55BTelemetry: screen not built: " + e.Message); return; } }
            if (page.gameObject.activeSelf != on) page.gameObject.SetActive(on);
            if (!on) return;
            ThemeCheck();
            bool test = boot != A55BBoot.Ready;
            if (live.activeSelf == test) { live.SetActive(!test); selfTest.r.gameObject.SetActive(test); fuelLog.Clear(); nextText = 0f; }
            if (test) { Write(selfTest, Mathf.Repeat(Time.time, .8f) < .5f ? "TELEMETRY COMPUTER SELF TEST" : "", Bright); return; }
            if (Time.time >= nextFuel) { nextFuel = Time.time + 1f; KeyTexts(); fuelLog.Enqueue((Time.time, Fuel())); while (fuelLog.Count > 1 && Time.time - fuelLog.Peek().t > FlowWindow) fuelLog.Dequeue(); }
            if (Time.time >= nextText) { nextText = Time.time + textEvery; try { Refresh(); } catch (Exception e) { failed = true; Debug.LogWarning("A55BTelemetry: stopped, the last figures stay: " + e.Message); } }
        }

        // The stores' drag area (m2). 0.35 (IL): Hardpoint.SpawnMount adds the rack's WeaponMount.emptyDrag to the part it hangs on, and each missile, bomb, booster or
        // cargo on it (drag - emptyDrag) / ammo, taken off again when it goes (WeaponMount.GetDragPerRound); a gun adds nothing. The same sum is made here: the
        // part's own dragArea also moves with the wing sweep. Internal stores have no drag. Looked at once a second (pilot, 2026-12-23: "why is drag index zero?")
        static readonly string[] DragRounds = { "MountedMissile", "MountedJATO", "MountedUnit" };
        readonly List<object> dragPoints = new List<object>(); readonly List<Component> dragParts = new List<Component>(); readonly List<MonoBehaviour> dragScratch = new List<MonoBehaviour>();
        FieldInfo fHpMount, fHpSpawned, fRoundAmmo, fDragFull, fDragEmpty, fDragAmmo; float storesDrag, nextDrag; bool dragLooked;
        float StoresDrag()
        {
            if (Time.time < nextDrag) return storesDrag;
            nextDrag = Time.time + 1f;
            if (!dragLooked)
            {
                dragLooked = true; var wm = FastRead.Up(aircraft.GetType(), "weaponManager")?.GetValue(aircraft);
                if (wm != null && FastRead.Up(wm.GetType(), "hardpointSets")?.GetValue(wm) is IEnumerable sets)
                    foreach (var set in sets)
                        if (set != null && FastRead.Up(set.GetType(), "hardpoints")?.GetValue(set) is IEnumerable list)
                            foreach (var hp in list)
                            {
                                if (hp == null) continue;
                                fHpMount ??= FastRead.Up(hp.GetType(), "mount"); fHpSpawned ??= FastRead.Up(hp.GetType(), "spawnedPrefab");
                                dragPoints.Add(hp); dragParts.Add(FastRead.Up(hp.GetType(), "part")?.GetValue(hp) as Component);
                            }
            }
            float sum = 0f;
            for (int i = 0; i < dragPoints.Count; i++)
            {
                if (!dragParts[i] || A55BCompat.PartDetached(dragParts[i])) continue;
                var store = FastRead.Object(fHpSpawned, dragPoints[i]) as GameObject; if (!store || fHpMount == null) continue;
                var mount = A55BCompat.MountOf(fHpMount.GetValue(dragPoints[i])); if (!mount) continue;
                if (fDragFull == null) { fDragFull = FastRead.Up(mount.GetType(), "drag"); fDragEmpty = FastRead.Up(mount.GetType(), "emptyDrag"); fDragAmmo = FastRead.Up(mount.GetType(), "ammo"); }
                float empty = FastRead.Float(fDragEmpty, mount), full = FastRead.Float(fDragFull, mount); int rounds = FastRead.Int(fDragAmmo, mount, 0);
                sum += empty; if (rounds <= 0 || full == empty) continue;
                store.GetComponentsInChildren(true, dragScratch); int left = 0;
                foreach (var c in dragScratch)
                {
                    if (!c || Array.IndexOf(DragRounds, c.GetType().Name) < 0) continue;
                    fRoundAmmo ??= FastRead.Up(c.GetType(), "ammo"); if (FastRead.Int(fRoundAmmo, c, 0) > 0) left++;
                }
                sum += (full - empty) / rounds * left;
            }
            dragScratch.Clear();
            return storesDrag = sum;
        }

        float Fuel() => getFuel != null ? getFuel() : FastRead.Float(fFuelLevel, aircraft) * FastRead.Float(fFuelCapacity, aircraft);

        // kg/s the working engines burn now, as Turbofan.FixedUpdate computes it; -1 when the members were not found
        float EngineBurn()
        {
            if (fBurnMin == null || fBurnMax == null || fSpool == null) return -1f;
            if (fIgnition != null && !FastRead.Bool(fIgnition, aircraft, true)) return 0f;     // off: the game burns nothing
            float kg = 0f;
            for (int i = 0; i < engines.Length; i++)
            {
                var e = engines[i]; if (!e) continue;
                if (fOperable != null && !FastRead.Bool(fOperable, e, true)) continue;
                if (fHasFuel != null && !FastRead.Bool(fHasFuel, e, true)) continue;
                kg += Mathf.Lerp(FastRead.Float(fBurnMin, e), FastRead.Float(fBurnMax, e), FastRead.Float(fSpool, e));
                var nb = nozzleBurn[i];
                if (nb != null) for (int k = 0; k < nb.Length; k++) if (nb[k] != null) kg += nb[k]();
            }
            return kg;
        }
        static string Km(float m) => (m / 1000f).ToString("0.#", CultureInfo.InvariantCulture);
        static string Kg(float kg) => Mathf.RoundToInt(kg).ToString("N0", CultureInfo.InvariantCulture) + " kg";
        static string Clock(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60:00}:{t % 60:00}"; }

        void Refresh()
        {
            float gross = getMass != null ? getMass() : 0f, fuel = Fuel(), stores = getStores != null ? getStores() : 0f;
            // sections that have broken off stay in the game's sum (Unit.partLookup): their weight and stores' drag come off here
            float drag = StoresDrag();
            if (FastRead.Object(fParts, aircraft) is IList parts)
                for (int i = 0; i < parts.Count; i++)
                {
                    var p = parts[i] as Component; if (!p) continue;
                    if (fMass == null) fMass = FastRead.Up(p.GetType(), "mass");
                    if (!A55BCompat.PartDetached(p)) continue;
                    gross -= FastRead.Float(fMass, p);
                }
            gross = Mathf.Max(0f, gross);
            float capacity = FastRead.Float(fFuelCapacity, aircraft), bingo = capacity * bingoShare;
            bool low = fuel <= bingo;
            Value("FUEL", Kg(fuel), low ? Amber : Bright);
            Value("TOTAL", Kg(gross), Bright); Value("MUNITIONS", Kg(stores), Bright);
            // fuel flow: the engines' burn now, else the fuel mass's fall over the log's span
            float flow = EngineBurn();
            if (flow < 0f && fuelLog.Count > 1)
            {
                var first = fuelLog.Peek(); float span = Time.time - first.t;
                if (span >= 2.5f) flow = Mathf.Max(0f, (first.kg - fuel) / span);
            }
            Value("FLOW", flow < 0f ? "--" : Mathf.RoundToInt(flow * 60f).ToString("N0", CultureInfo.InvariantCulture) + " kg/min", Bright);
            Value("TIME LEFT", flow < .02f ? "--:--" : Clock(fuel / flow), low ? Amber : Bright);
            // targeting range: the visual detector's search radius (Aircraft.EOTS.visualRange: 12 km, 20 km while a Pave Spike hangs
            // on the aircraft, A55BLaserPod); a target is seen only within its own visibility x magnification inside it
            var eots = FastRead.Object(fEots, aircraft) as Component;
            if (eots && fVisual == null) fVisual = FastRead.Up(eots.GetType(), "visualRange");
            float spot = eots && fVisual != null ? FastRead.Float(fVisual, eots) : 0f;
            // thrust to weight: the working engines
            float dry = 0f, wet = 0f; int dead = 0;
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) { dead++; continue; }
                if (fOperable != null && !FastRead.Bool(fOperable, engines[i], true)) { dead++; continue; }
                dry += FastRead.Float(fStatic, engines[i]); wet += engineMax != null && engineMax[i] != null ? engineMax[i]() : FastRead.Float(fStatic, engines[i]);
            }
            float weight = Mathf.Max(1f, gross * 9.81f);
            Value("T/W", $"{(dry / weight).ToString("0.00", CultureInfo.InvariantCulture)} / {(wet / weight).ToString("0.00", CultureInfo.InvariantCulture)}", dead > 0 ? Amber : Bright);
            Write(sweep, limit && limit.Limited ? $"MAX SWEEP {Mathf.FloorToInt(limit.AllowedDisplayAngle)}\u00b0" : "", Amber);
            bool dumping = dump && dump.Dumping, held = limit && limit.Limited;     // status: the worst of what this page watches
            Value("STATUS", dead > 0 ? "ENGINE OUT" : dumping ? "FUEL DUMP" : low ? "BINGO FUEL" : held ? "SWEEP LIMIT" : "NORMAL", dead > 0 ? Red : dumping || low || held ? Amber : Bright);
            // stores drag
            Value("DRAG", "DI " + Mathf.RoundToInt(drag * 100f), Bright);
            // energy and stall
            float speed = body ? body.velocity.magnitude : 0f;
            bool flying = speed > 40f;
            Value("Ps", flying ? excessPower.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " m/s" : "--", excessPower < -1f && flying ? Amber : Bright);
            string margin = "--"; var marginColour = Bright;
            if (flying && body)
            {
                var lv = transform.InverseTransformDirection(body.velocity);
                float alpha = Mathf.Max(.3f, Mathf.Atan2(-lv.y, lv.z) * Mathf.Rad2Deg), n = Mathf.Max(.3f, loadFactor);
                float kts = speed * (1f - Mathf.Sqrt(alpha / (stallAlpha * n))) * MetresPerSecondToKnots;
                margin = Mathf.RoundToInt(kts).ToString("+0;-0", CultureInfo.InvariantCulture) + " kts"; if (kts < 20f) marginColour = kts < 0f ? Red : Amber;
            }
            Value("STALL", margin, marginColour);
            // laser range: LaserDesignator.range (15 km, 20 km with a Pave Spike); FAIL once the designator is gone (nose lost)
            var laser = getLaser != null ? getLaser() as Component : null;
            if (laser && fLaserRange == null) fLaserRange = FastRead.Up(laser.GetType(), "range");
            float lase = laser && fLaserRange != null ? FastRead.Float(fLaserRange, laser) : 0f;
            Value("TGT RANGE", spot > 0f ? Km(spot) + (spot >= A55BLaserPod.SpotRangeMetres - 1f ? " km POD" : " km") : "FAIL", spot > 0f ? Bright : Amber);
            Value("LSR RANGE", lase > 0f ? Km(lase) + (lase >= A55BLaserPod.LaserRangeMetres - 1f ? " km POD" : " km") : "FAIL", lase > 0f ? Bright : Amber);
        }
        void Value(string label, string text, Color colour) { for (int i = 0; i < Rows.Length; i++) if (Rows[i].label == label) { Write(values[i], text, colour); return; } }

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
                var tc = A55BTheme.Tint(colour);   // in the player's HUD colour
                l.r.GetPropertyBlock(block); block.SetColor("_BaseColor", tc); block.SetColor("_EmissionColor", (tc.linear * 1.1f).gamma); l.r.SetPropertyBlock(block);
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

        // ---------------------------------------------------------------- the two lines about keys
        // the game's name of the action, and what holding it does; one line each
        static readonly (string action, string does)[] KeyLines = { ("Flight Assist", "TOGGLE TFR"), ("Toggle Engine", "DUMP FUEL") };
        readonly Line[] keyLines = new Line[KeyLines.Length]; readonly string[] keyNow = new string[KeyLines.Length]; A55BFuelDump dump;
        void KeyTexts() { for (int i = 0; i < KeyLines.Length; i++) if (keyLines[i] != null) Write(keyLines[i], $"HOLD {keyNow[i] = KeyOf(KeyLines[i].action) ?? keyNow[i] ?? KeyLines[i].action.ToUpperInvariant()} TO {KeyLines[i].does}", Label); }
        /// <summary>The key or button set for an action, or two (keyboard and joystick), from the bindings the game's own prompts read (VoteKickUI); null while it has none or the game has the keys switched off.</summary>
        string KeyOf(string action)
        {
            try
            {
                object player = aircraft.GetType().Assembly.GetType("GameManager", false)?.GetField("playerInput", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                object Of(object o, string n) => o?.GetType().GetProperty(n)?.GetValue(o) ?? o?.GetType().GetField(n)?.GetValue(o);
                object maps = Of(Of(player, "controllers"), "maps"); var found = new List<(string device, string key)>();
                if (maps?.GetType().GetMethod("ElementMapsWithAction", new[] { typeof(string), typeof(bool) })?.Invoke(maps, new object[] { action, true }) is IEnumerable all)
                    foreach (var map in all)
                        if (Of(map, "elementIdentifierName") is string key && key.Trim().Length > 0 && !found.Exists(q => q.key == key)) found.Add((Of(Of(map, "controllerMap"), "controllerType")?.ToString(), key));
                if (found.Count == 0) return null;
                int other = found.FindIndex(q => q.device != found[0].device); if (other < 0 && found.Count > 1) other = 1;      // two at most: one a device, else the first two
                string Shown(int k) => "[" + found[k].key.Trim().ToUpperInvariant() + "]";
                return other > 0 ? Shown(0) + " OR " + Shown(other) : Shown(0);
            }
            catch (Exception) { }
            return null;
        }

        // ---------------------------------------------------------------- the page
        void Build()
        {
            TryGetComponent(out dump);
            if (!textMaterial || !lineMaterial) throw new Exception("no text or line material");
            var pg = new GameObject("A55B telemetry page"); pg.layer = anchor.gameObject.layer;
            page = pg.transform; page.SetParent(anchor, false);
            page.localScale = new Vector3(size.x / W, size.y / H, 1f / Units);
            block = new MaterialPropertyBlock();
            Quads(page, "backing", new List<Vector4> { new Vector4(0, 0, W, H) }, 0f, Color.black);   // pilot, 2026-12-21: "get rid of the subtle green background"
            float S(float h) => h;   // a text's nominal height (mm); it shrinks to its box if its words are too long
            // pilot, 2026-12-30: "add a text line ... that says hold flight assist to toggle TFR", "it should sit between the map and the flight info panel"
            // later that day: the fuel dump's under it, and both name the key the player has set ("X would replace depending on the key the player sets it to")
            for (int i = 0; i < KeyLines.Length; i++) keyLines[i] = Text(page, KeyLines[i].action + " key", Left0, 2.2f + 6.3f * i, Right1 - Left0, 6.2f, 514, Label, "", S(5.6f), capacity: 72);
            KeyTexts();
            title = Text(page, "title", Left0, 17.2f, 66, 8f, 513, Bright, "FLIGHT TELEMETRY", S(7.6f));
            selfTest = Text(page, "self test", Left0, 41, W - 2 * Left0, 8, 514, Bright, "", S(7f)); selfTest.r.gameObject.SetActive(false);
            var lv = new GameObject("live"); lv.layer = pg.layer; live = lv; lv.transform.SetParent(page, false);
            var root = lv.transform;
            // pilot, 2026-12-22: "something on the screen there saying max wing sweep limited due to munitions": in the header, only while
            // the wing stores hold the sweep short (A55BSweepLimit), with the leading-edge angle they allow
            foreach (var sl in GetComponents<A55BSweepLimit>()) if (sl) { limit = sl; break; }
            sweep = Text(root, "sweep limit", Right0, 17.6f, Right1 - Right0, 8f, 516, Amber, "", S(RowText));
            values = new Line[Rows.Length];
            for (int i = 0; i < Rows.Length; i++)
            {
                float x0 = Rows[i].col == 0 ? Left0 : Right0, x1 = Rows[i].col == 0 ? Left1 : Right1, split = x0 + (Rows[i].label.Length + 1) * RowText * CellPerSize * CellAspect;
                Text(root, Rows[i].label, x0, Rows[i].y, split - x0 - 1, RowText, 513, Label, Rows[i].label, S(RowText));
                values[i] = Text(root, Rows[i].label + " value", split, Rows[i].y, x1 - split, RowText, 516, Bright, "--", S(RowText));
            }
            // rules, the divider, the CG bar's outline and quarter marks: one mesh
            var q = new List<Vector4>();   // x0, y0, x1, y1 (mm from the top-left)
            q.Add(new Vector4(Left0, 15.4f, Right1, 15.8f)); q.Add(new Vector4(Left0, 25.8f, Right1, 26.2f));
            q.Add(new Vector4(74.8f, 28.4f, 75.2f, 87.4f));
            rules = Quads(root, "rules", q, -.7f, A55BTheme.Tint(Rule));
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
            getLaser = MakeCall<Func<object>>(aircraft, "GetLaserDesignator"); fEots = FastRead.Up(at, "EOTS");
            fFuelLevel = FastRead.Up(at, "fuelLevel"); fFuelCapacity = FastRead.Up(at, "fuelCapacity"); fParts = FastRead.Up(at, "partLookup"); fIgnition = FastRead.Up(at, "Ignition");
            if (swingWing) { getSweep = MakeCall<Func<float>>(swingWing, "GetWingAngle"); fMode = FastRead.Up(swingWing.GetType(), "swingWingMode"); }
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
                fBurnMin ??= FastRead.Up(et, "fuelConsumptionMin"); fBurnMax ??= FastRead.Up(et, "fuelConsumptionMax"); fSpool ??= FastRead.Up(et, "spoolRatio"); fHasFuel ??= FastRead.Up(et, "hasFuel");
                if (FastRead.Up(et, "nozzles")?.GetValue(engines[i]) is Array nz)
                {
                    nozzleBurn[i] = new Func<float>[nz.Length];
                    for (int k = 0; k < nz.Length; k++) nozzleBurn[i][k] = MakeCall<Func<float>>(nz.GetValue(k), "GetFuelConsumption");
                }
            }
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
            lines.Add(l);
            Write(l, text, colour);
            return l;
        }
        // flat boxes in the line material, seen from both sides
        MeshRenderer Quads(Transform parent, string name, List<Vector4> boxes, float z, Color? colour = null)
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
            if (colour is Color own) { block.Clear(); block.SetColor("_BaseColor", own); block.SetColor("_EmissionColor", own); r.SetPropertyBlock(block); block.Clear(); }
            return r;
        }
        readonly List<Mesh> meshes = new List<Mesh>();
        // the player's HUD colour has changed: every text and the rules again
        readonly List<Line> lines = new List<Line>(); MeshRenderer rules; int themeSeen;
        void ThemeCheck()
        {
            A55BTheme.Poll();
            if (themeSeen == A55BTheme.Version) return;
            themeSeen = A55BTheme.Version;
            foreach (var l in lines) if (l.r) { l.coloured = false; Write(l, l.text, l.colour); }
            var c = A55BTheme.Tint(Rule);
            if (rules) { rules.GetPropertyBlock(block); block.SetColor("_BaseColor", c); block.SetColor("_EmissionColor", c); rules.SetPropertyBlock(block); }
            nextText = 0f;
        }
        void OnDestroy() { foreach (var m in meshes) if (m) Destroy(m); }
    }
}

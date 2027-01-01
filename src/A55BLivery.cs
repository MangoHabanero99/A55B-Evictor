// A-55B skin: livery and stock-style texture damage.
// Livery (pilot, 2026-12-10): the game's LiveryBehaviour loads the chosen LiveryData; twice a second this puts its Texture on
// `_Livery` (and `_Basecolor`) and its Glossiness on `_Glossiness`, as native UnitPart.SetLivery does for AircraftSkin.
// Damage (pilot, 2026-12-12: "let's design the texture-based dmg like the stock game does ... the same hp% thresholds we use for
// the SB-3"): the skin is the game's Shader Graphs/AircraftSkin (A55BLiveries.cs) with one damage map for the whole skin
// (build-scripts-0.3.3/evictor/a55b_damage.py). D = 1 - _HitPoints / 100 fades in the damage colour, normal and the alpha-clip
// holes. As on the SB-3 (SkinDamage.cs), each breakup section writes its damage *stage*, not its HP, so a hole always opens at
// the same HP: stage 1..4 at section HP <= 90 / 60 / 30 / 15 -> _HitPoints 85 / 70 / 50 / 0 (100 intact).
// Each section can have its own copy of the skin (one per UnitPart listed by the builder; renderers listed by the builder too, since
// air-spawned parts leave the root before the first frame); since the performance pass (2026-12-12) every section shares one intact
// copy until it first shows damage, and renderers listed without a part (the LOD1 airframe) always keep the intact copy. The stage is worked out on the part's own onApplyDamage event
// (the parts' damageMaterial.renderers lists stay empty, so native code never writes these materials).
// Serialized fields: Unity objects, primitives and arrays of them only. One log line per session, at the first livery.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BLivery : MonoBehaviour
    {
        public Material skin;                              // the shared skin material asset (AircraftSkin)
        public Renderer[] renderers = new Renderer[0];     // every renderer with the skin in a slot
        public int[] rendererPart = new int[0];            // per renderer: index into parts (-1: no part, held intact)
        public Component[] parts = new Component[0];       // the UnitPart of each section that carries skin
        public float pollSeconds = .5f;
        // Liveries with a metal / gloss map of their own (Bare Metal, 2026-12-29), from the builder's LiveryMasks: the livery texture's name and the
        // map; every other livery shows the skin's own `_Metallic`
        public string[] maskFor = new string[0];
        public Texture2D[] maskMap = new Texture2D[0];
        // 2026-12-31: the shader's colour is lerp(_Basecolor, _Livery, vertex colour red). The skin itself is white and shows the livery; plain metal and black
        // that used to be a second material is black there and shows this small picture of plain colours (the builder's SkinSpots), whatever the livery
        public Texture2D spots;
        // Performance pass (2026-12-12): enclosed structure (the "<part> internals" meshes inside closed skins) is shipped
        // switched off and drawn only once its section shows damage (stage 1, the first holes), as the SB-3's hidden internals.
        // One line per renderer, from the builder's HiddenInternals table: the renderer and its index in parts. The torn edges and bulkheads
        // of the break lines (pilot, 2026-12-22) have a line for each section whose damage shows them, one after the other.
        public Renderer[] hiddenInternals = new Renderer[0];
        public int[] hiddenPart = new int[0];
        // the LOD1 airframe's pieces (A55BLods): every slot takes the intact copy, at every damage stage (a far piece's flat UVs
        // would sample the damage map's holes); they ship on a plain stand-in material, so they are not skin renderers above
        public Renderer[] alwaysIntact = new Renderer[0];
        // Wounds (pilot, 2026-12-13: "if the elevator falls off, the tailplane root looks very damaged visually"): one line per
        // renderer from the builder's Wounds table; once the part listed for it has come off the aircraft, the renderer gets its own
        // copy of the skin at that damage stage (1..4), whatever its own section's health; stage 0: the renderer (shipped off) is
        // switched on instead (the tail boom's snapped pivot shaft once its tailplane is gone)
        public Renderer[] woundRenderers = new Renderer[0];
        public Component[] woundWhenLost = new Component[0];
        public int[] woundStage = new int[0];

        // SB-3 Systems.LightSkinHP / DamagedSkinHP / SevereSkinHP / CriticalSkinHP and SkinDamage.StageHitPoints
        static readonly float[] StageAtHP = { 90f, 60f, 30f, 15f };
        static readonly float[] StageHitPoints = { 100f, 85f, 70f, 50f, 0f };
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int HitPointsId = Shader.PropertyToID("_HitPoints"), LiveryId = Shader.PropertyToID("_Livery"),
            BasecolorId = Shader.PropertyToID("_Basecolor"), GlossId = Shader.PropertyToID("_Glossiness"),
            MetallicId = Shader.PropertyToID("_Metallic");

        // Performance pass: one shared intact copy + at most 4 lazily-created stage materials (1..4) per aircraft.
        // Every section and wound at the same damage stage shares identical shader properties, capping crash-frame
        // Material allocations at 4 (down from up to 41+ per crash) and keeping damaged wreckage batched.
        Material intact; Material[] stageMats; int[] stage; Texture last; float next, lastGloss = float.NaN;
        Component aircraftComponent; bool aircraftLooked;
        static FieldInfo fBehaviour, fHandle, fLoaded, fHitPoints, fGloss; static PropertyInfo pResult; static bool looked;

        public Texture Shown { get { return last; } }   // the livery texture the skin shows now (A55BFinMarks picks its ink by it)
        public int MaterialCount { get { int n = intact ? 1 : 0; if (stageMats != null) for (int i = 1; i < stageMats.Length; i++) if (stageMats[i]) n++; return n; } }

        void Awake()
        {
            if (!skin) return;
            intact = new Material(skin) { name = skin.name + " (intact)" };
            intact.SetFloat(HitPointsId, StageHitPoints[0]); if (spots) intact.SetTexture(BasecolorId, spots);
            stageMats = new Material[StageHitPoints.Length];
            stageMats[0] = intact;
            stage = new int[parts.Length];
            Assign(-1, intact);
            foreach (var r in alwaysIntact)
            {
                if (!r) continue;
                var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = intact; r.sharedMaterials = mats;
            }
            for (int p = 0; p < parts.Length; p++) Bind(p);
        }

        Material StageMaterial(int s)
        {
            int idx = Mathf.Clamp(s, 0, StageHitPoints.Length - 1);
            if (idx == 0) return intact;
            if (!stageMats[idx])
            {
                var m = new Material(intact) { name = skin.name + " (stage " + idx + ")" };
                m.SetFloat(HitPointsId, StageHitPoints[idx]);
                stageMats[idx] = m;
            }
            return stageMats[idx];
        }

        bool IsOurSkin(Material m)
        {
            if (m == skin || m == intact) return true;
            if (stageMats != null) for (int i = 1; i < stageMats.Length; i++) if (stageMats[i] && m == stageMats[i]) return true;
            return false;
        }

        // put material m on every renderer of section p (p = -1: every renderer)
        void Assign(int p, Material m)
        {
            for (int r = 0; r < renderers.Length; r++)
            {
                var rend = renderers[r]; if (!rend) continue;
                int rp = r < rendererPart.Length && rendererPart[r] >= 0 && rendererPart[r] < parts.Length ? rendererPart[r] : -1;
                if (p >= 0 && rp != p) continue;
                var mats = rend.sharedMaterials; bool hit = false;
                for (int i = 0; i < mats.Length; i++) if (IsOurSkin(mats[i])) { mats[i] = m; hit = true; }
                if (hit) rend.sharedMaterials = mats;
            }
        }

        // section p's stage changed: a renderer is drawn while any section on its lines shows damage
        void ShowInternals(int p)
        {
            int n = Math.Min(hiddenInternals.Length, hiddenPart.Length);
            for (int i = 0; i < n;)
            {
                var r = hiddenInternals[i]; bool mine = false, on = false;
                for (; i < n && ReferenceEquals(hiddenInternals[i], r); i++)
                {
                    int k = hiddenPart[i]; if (k < 0 || k >= stage.Length) continue;
                    mine |= k == p; on |= stage[k] > 0;
                }
                if (mine && r && r.enabled != on) r.enabled = on;
            }
        }

        void Bind(int p)
        {
            var part = parts[p]; if (!part) return;
            if (fHitPoints == null) fHitPoints = part.GetType().GetField("hitPoints", Any);
            if (eventsOf != part.GetType())      // looked up once a type, not once a part of every plane
            {
                eventsOf = part.GetType(); hit = eventsOf.GetEvent("onApplyDamage", Any); off = eventsOf.GetEvent("OnDetach", Any);
                MethodInfo Typed(string name, EventInfo ev) => typeof(A55BLivery).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).MakeGenericMethod(ev.EventHandlerType.GetGenericArguments()[0]);
                bindHit = hit == null ? null : Typed(nameof(BindTyped), hit); bindOff = off == null || !off.EventHandlerType.IsGenericType ? null : Typed(nameof(BindBreak), off);
            }
            if (bindHit == null || fHitPoints == null) return;
            bindHit.Invoke(this, new object[] { part, hit, p });
            // a break shows every hidden part in the same step, not at the next poll: the torn edges are what the break looks like
            bindOff?.Invoke(this, new object[] { part, off });
        }
        static Type eventsOf; static EventInfo hit, off; static MethodInfo bindHit, bindOff;

        void BindBreak<T>(Component part, EventInfo ev)
        {
            Action<T> handler = _ => { if (this) ShowAll(); };
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        void BindTyped<T>(Component part, EventInfo ev, int p)
        {
            Action<T> handler = _ => { if (this) Stage(p); };
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        void Stage(int p)
        {
            var part = parts[p]; if (!part || fHitPoints == null) return;
            float hp = fHitPoints.FieldType == typeof(float) ? FastRead.Float(fHitPoints, part, 100f) : Convert.ToSingle(fHitPoints.GetValue(part));
            int s = 0; while (s < StageAtHP.Length && hp <= StageAtHP[s]) s++;
            if (s == stage[p]) return;
            stage[p] = s;
            Assign(p, StageMaterial(s));
            if (!internalsShown) ShowInternals(p);
        }

        // Pilot, 2026-12-18: "Cockpit hatch turns purple after a while after ejecting". The escape capsule (and any debris the game
        // has moved out from under the aircraft) outlives the aircraft object; destroying the skin copies with the aircraft left
        // their skin slots on a destroyed material, which Unity draws magenta. The copies now live as long as any renderer that is
        // not going down with this object: each such renderer gets a keeper, and the last keeper to go destroys the materials.
        void OnDestroy()
        {
            if (!intact) return;
            var share = new A55BSkinKeeper.Share { materials = stageMats ?? new[] { intact } };
            Keep(renderers, share); Keep(alwaysIntact, share); Keep(woundRenderers, share);
            if (share.users == 0) share.Free();
        }
        void Keep(Renderer[] list, A55BSkinKeeper.Share share)
        {
            if (list == null) return;
            foreach (var r in list)
            {
                if (!r || r.transform.IsChildOf(transform) || r.GetComponent<A55BSkinKeeper>()) continue;
                r.gameObject.AddComponent<A55BSkinKeeper>().share = share; share.users++;
            }
        }

        // the wounds: polled with the livery (twice a second), each opened once
        bool[] woundDone; Component[] woundOwn;
        void Wounds()
        {
            int n = Math.Min(woundRenderers.Length, Math.Min(woundWhenLost.Length, woundStage.Length));
            if (n == 0) return;
            if (woundDone == null) { woundDone = new bool[n]; woundOwn = new Component[n]; }
            for (int i = 0; i < n; i++)
            {
                var part = woundWhenLost[i]; var rend = woundRenderers[i];
                if (woundDone[i] || !rend || !part) continue;
                if (!A55BCompat.PartDetached(part)) continue;
                // the renderer's own part gone too (the tail boom fell with its tailplane still on): that debris keeps its look
                if (!woundOwn[i]) woundOwn[i] = rend.GetComponentInParent(part.GetType(), true);
                if (woundOwn[i] && A55BCompat.PartDetached(woundOwn[i])) { woundDone[i] = true; continue; }
                woundDone[i] = true;
                if (woundStage[i] <= 0) { rend.enabled = true; continue; }   // stage 0: shown, not repainted
                var m = StageMaterial(woundStage[i]);
                var mats = rend.sharedMaterials;
                for (int k = 0; k < mats.Length; k++) if (IsOurSkin(mats[k])) mats[k] = m;
                rend.sharedMaterials = mats;
            }
        }

        // 2026-12-12 (SB-3 style seams: every break shows the frames and spars in front of a set-back bulkhead): once any section
        // has broken off, every hidden internal is drawn (the sections' own structure stands open at each tear)
        // and once the escape capsule has launched (pilot, 2026-12-13: "cockpit fuselage walls are invisible when I eject": the
        // capsule leaves through its own joints, and its part never reads detachedFromUnit)
        public Component escapeCapsule;   // the game's EscapeCapsule (its `launched`)
        bool internalsShown; FieldInfo fLaunched;
        void ShowAllOnBreak()
        {
            if (internalsShown || hiddenInternals.Length == 0) return;
            bool open = Launched();
            foreach (var p in parts)
            {
                if (open) break;
                if (!p) continue;
                open = A55BCompat.PartDetached(p);
            }
            if (open) ShowAll();
        }
        bool Launched()
        {
            if (!escapeCapsule) return false;
            if (fLaunched == null) fLaunched = FastRead.Up(escapeCapsule.GetType(), "launched");
            return FastRead.Bool(fLaunched, escapeCapsule);
        }
        void ShowAll()
        {
            if (internalsShown) return;
            internalsShown = true;
            foreach (var r in hiddenInternals) if (r) r.enabled = true;
        }

        void Update()
        {
            if (!intact) return;
            if (!internalsShown && Launched()) ShowAll();   // every frame: the capsule's motors show from the first frame of the launch
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + pollSeconds;
            ShowAllOnBreak();
            Wounds();
            var data = Loaded();
            if (data == null) return;
            var tex = Read<Texture2D>(data, "Texture");
            if (!tex) return;
            if (fGloss == null || fGloss.DeclaringType != data.GetType()) fGloss = data.GetType().GetField("Glossiness");
            float gloss = fGloss != null ? FastRead.Float(fGloss, data, skin.GetFloat(GlossId)) : skin.GetFloat(GlossId);
            if (tex == last && gloss == lastGloss) return;
            var mask = MaskOf(tex);
            Paint(intact, tex, gloss, mask);
            if (stageMats != null) for (int i = 1; i < stageMats.Length; i++) if (stageMats[i]) Paint(stageMats[i], tex, gloss, mask);
            last = tex; lastGloss = gloss;
        }

        void Paint(Material m, Texture tex, float gloss, Texture mask) { m.SetTexture(LiveryId, tex); if (!spots) m.SetTexture(BasecolorId, tex); m.SetFloat(GlossId, gloss); m.SetTexture(MetallicId, mask); }

        Texture MaskOf(Texture tex)
        {
            for (int i = 0; i < maskFor.Length && i < maskMap.Length; i++) if (maskMap[i] && maskFor[i] == tex.name) return maskMap[i];
            return skin.GetTexture(MetallicId);
        }

        object Loaded()
        {
            if (!aircraftLooked) { aircraftLooked = true; aircraftComponent = GetComponent(Type.GetType("Aircraft, Assembly-CSharp")); }
            var aircraft = aircraftComponent;
            if (!aircraft) return null;
            if (!looked)
            {
                looked = true;
                fBehaviour = aircraft.GetType().GetField("liveryBehaviour", Any);
                var lb = Type.GetType("LiveryBehaviour, Assembly-CSharp");
                if (lb != null) { fHandle = lb.GetField("handle", Any); fLoaded = lb.GetField("hasLoaded", Any); }
                if (fHandle != null) pResult = fHandle.FieldType.GetProperty("Result");
            }
            if (fBehaviour == null || fHandle == null || pResult == null) return null;
            var b = fBehaviour.GetValue(aircraft) as UnityEngine.Object;
            if (!b || (fLoaded != null && !(bool)fLoaded.GetValue(b))) return null;
            try { return pResult.GetValue(fHandle.GetValue(b)); } catch { return null; }   // (an invalid handle throws)
        }

        static T Read<T>(object o, string field) where T : class => o.GetType().GetField(field)?.GetValue(o) as T;
    }

    // Added at run time only (never serialized): holds an aircraft's skin copies for a renderer that outlived the aircraft.
    public sealed class A55BSkinKeeper : MonoBehaviour
    {
        public sealed class Share
        {
            public Material[] materials; public int users;
            public void Free() { if (materials != null) foreach (var m in materials) if (m) Destroy(m); materials = null; }
        }
        [NonSerialized] public Share share;
        void OnDestroy() { if (share != null && --share.users <= 0) share.Free(); }
    }
}

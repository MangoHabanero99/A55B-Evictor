// A-55B reheat plume (pilot, 2026-12-08: "take the engine and afterburner effects of [the SB-3] and then tweak it to be on the
// location of where the engine is and the same engine diameter"). A port of the SB-3's Systems.UpdateSpeyReheat (1.1.1):
// the builder puts the SB-3 plume mesh, scaled to the A-55B nozzle, on a pivot at each nozzle exit, and this component
// animates it while the native JetNozzle stage keeps thrust, fuel, sound, heat and its own small length flicker.
//   length    = Lerp(MinLength, 1, amount^0.7) x (1 + ShakeLength x noise)          (light-off at 45 % length)
//   intensity = Lerp(MinBrightness, 1, min(amount, BrightnessCap)^0.7) x night       (brightness stops growing at 25 %)
//   flicker   = 1 + Flicker x noise, lateral shake up to shakeOffset (m) inside the lip
// night = Lerp(DayLevel, NightLevel, darkness), darkness from the sun's elevation (+8 deg day to -4 deg night), as the SB-3's flood
// and reheat. The native nozzle-glow disc stays off (the SB-3 keeps it off; the stage still needs its renderer). A plume
// whose nozzle section has been shot off (UnitPart.detachedFromUnit) goes out. In-game test 11: this was a root-hierarchy test
// (pivot.IsChildOf(transform), as on the SB-3), but in Complex Physics the game moves every part off the aircraft root at spawn,
// so both plumes counted as detached and stayed dark.
// Serialized fields: Unity objects, primitives and arrays only (SB-3 0.11.15). Game types by reflection.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BReheat : MonoBehaviour
    {
        public Component[] nozzles = new Component[0];     // JetNozzle, one per engine
        public Transform[] pivots = new Transform[0];      // plume pivot at each exit (unit world scale, +Z forward)
        public Renderer[] flames = new Renderer[0];        // the plume (native stage's flameRenderer)
        public Renderer[] nozzleGlows = new Renderer[0];   // the native stage's nozzleGlowRenderer, kept off
        public float shakeOffset = .006f;                  // m; the SB-3's 6 mm x the nozzle scale
        public A55BNozzlePetals petals;                    // the plume's width follows the petals' exit (ExitScale)
        // Pilot, 2026-12-11: "Engines are way too easy to see into. Should be pitch black like in the stock planes, and can we also add
        // the engine glow depending on throttle that the SB-3 uses?" (v.98AM: one flat glow on the turbine face, as the SB-3's
        // exhaust backing; replaced 2026-12-12 by the per-part glow below)
        // Pilot, 2026-12-12: "redo how the engine looks when you look inside from the nozzle and how it heats up with the throttle ...
        // make it look more realistic" (master v.98AP: textured jet pipe, turbine face and flameholder, a55b_engine_textures.py).
        // One entry per glowing material slot: its renderer, material index, kind (GlowTurbine / GlowLiner / GlowFlameholder),
        // engine (index into nozzles) and whether it rides the nozzle section (dark once that is shot off).
        //   dry heat h    = spool^SpoolPower, followed with a lag (HeatUpSeconds rising, CoolSeconds falling: hot metal)
        //   dry colour    = Lerp(DryCool, DryHot, h): black-body dull red (~750 C) to red-orange (~900 C)
        //   turbine       = DryMax x h x dry colour + ReheatTurbine x r x Flame
        //   liner         = LinerBounce x DryMax x h x dry colour + ReheatLiner x r x Flame
        //   flameholder   = ReheatFlameholder x r x FlameholderFlame
        //   r (reheat)    = Lerp(LightOffShare, 1, min(amount, BrightnessCap) / BrightnessCap) x night x flicker, 0 when unlit
        public Renderer[] glowRenderers = new Renderer[0];
        public int[] glowSlot = new int[0], glowKind = new int[0], glowEngine = new int[0], glowOnNozzle = new int[0];
        public const int GlowTurbine = 0, GlowLiner = 1, GlowFlameholder = 2;
        public const float SpoolPower = 3f, DryMax = .55f, LinerBounce = .3f, HeatUpSeconds = 1.2f, CoolSeconds = 3.5f;
        // Pilot, 2026-12-18 (a picture into the jet pipe in reheat, a dull red-brown): "make the engine glow a brighter orange/blue
        // inside when afterburner is on like in real life". The pipe's reheat light had run at the plume's day level (DayLevel .25,
        // toned down for the plume only) and plain orange. Now it has its own level (PipeDayLevel by day, PipeNightLevel at night,
        // where the game's exposure brightens emissive light by itself), stronger reheat gains, and a colour that runs as a real
        // reheat flame's does: a blue-violet core at light-off (lean, cooler burning) to bright orange at full reheat
        // (amount ^ PipeColourCurve); the liner keeps a share of the blue (PipeLinerBlue) where the flame lights it from inside.
        // Pilot, 2026-12-21: "slightly reduce the max glow of inside the engine at max AB" (ReheatTurbine 1.1 -> 0.80,
        // ReheatLiner 2.2 -> 1.55, ReheatFlameholder 3.0 -> 2.15; ~25-28% less peak bloom while keeping dry heat & colour curve).
        public const float ReheatTurbine = .80f, ReheatLiner = 1.55f, ReheatFlameholder = 2.15f, LightOffShare = .35f, ReheatFlicker = .08f;
        public const float PipeDayLevel = 1f, PipeNightLevel = .6f, PipeColourCurve = .6f, PipeLinerBlue = .35f;
        public static readonly Color DryCool = new Color(1f, .045f, .006f), DryHot = new Color(1f, .17f, .04f);
        public static readonly Color Flame = new Color(1f, .48f, .14f), FlameholderFlame = new Color(1f, .36f, .08f);
        public static readonly Color BlueFlame = new Color(.32f, .42f, 1f);
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        FieldInfo fThrustRatio; Color[] glowShown; MaterialPropertyBlock glowBlock; float[] heat; float heatClock = -1f;

        public const float MinLength = .45f, MinBrightness = .28f, ShakeLength = .04f, Flicker = .18f;
        // Pilot, 2026-12-10: "Tweak the afterburner jet flame to look more realistic, analyze how real jets look". A real reheat plume
        // at its minimum stage is a short, faint, translucent blue-violet cone (lean, cooler burning); toward full reheat it turns
        // orange-yellow, longer and brighter, with its shock diamonds standing out, and it widens as the nozzle opens. The game's
        // Afterburner shader colours by intensity (faint blue, bright amber) and _Temperature moves its faint range toward violet
        // and holds the blue to a higher intensity (its gradient, read from the SB-3's preview of the compiled shader). Ours wrote
        // the SB-3's 0.04 x min(amount, 25 %): always the amber end. Now _Temperature runs from TemperatureLightOff at light-off to
        // TemperatureFull at full reheat (amount ^ TemperatureCurve), with the length (MinLength..1) and the width (the petals' exit)
        // growing alongside; the brightness keeps the pilot's 25 % cap
        public const float TemperatureLightOff = 1f, TemperatureFull = 0f, TemperatureCurve = .6f;
        // Pilot, 2026-12-15: "tone down the intensity of the afterburner visually during the day? The stock afterburner effects arent
        // as bright / visible as ours in the daytime". Day and night are now each their own level of the full brightness: the plume
        // and the jet pipe's reheat light run at DayLevel by day and NightLevel (unchanged, 0.4) at night. Pilot, same day, after
        // DayLevel 0.5: "still too bright compared to stock" -> 0.25
        public const float BrightnessCap = .25f, DayLevel = .25f, NightLevel = .4f, SunDayElevation = 8f, SunNightElevation = -4f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int BrightnessId = Shader.PropertyToID("_Brightness"), TemperatureId = Shader.PropertyToID("_Temperature");

        Vector3[] restPos, restScale; bool[] unlit; MaterialPropertyBlock block;
        FieldInfo fStages, fAmount, fBrightness, fTemperature, fPart;
        float night = DayLevel, nightClock = -1f, levelClock = -1f;
        static bool levelLookupDone; static FieldInfo levelSun; static Type levelInfoType; UnityEngine.Object levelInfo;

        void Cache()
        {
            restPos = new Vector3[pivots.Length]; restScale = new Vector3[pivots.Length]; unlit = new bool[pivots.Length];
            for (int i = 0; i < pivots.Length; i++) if (pivots[i]) { restPos[i] = pivots[i].localPosition; restScale[i] = pivots[i].localScale; }
        }

        static FieldInfo FieldUp(Type t, string n) { for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; } return null; }

        static float Noise(float x, float y) => Mathf.Clamp01(Mathf.PerlinNoise(x, y)) * 2f - 1f;

        float NightGain()
        {
            if (!Application.isPlaying || Time.time < nightClock) return night;
            nightClock = Time.time + .5f;
            night = SunElevation(out float e) ? Mathf.Lerp(DayLevel, NightLevel, Mathf.Clamp01(Mathf.InverseLerp(SunDayElevation, SunNightElevation, e))) : DayLevel;
            return night;
        }

        bool SunElevation(out float elevation)
        {
            elevation = 0f;
            if (!levelLookupDone)
            {
                levelLookupDone = true;
                var aircraft = GetComponent("Aircraft");
                levelInfoType = aircraft ? aircraft.GetType().Assembly.GetType("LevelInfo", false) : null;
                levelSun = levelInfoType?.GetField("sun", Any);
            }
            if (levelSun == null) return false;
            if (!levelInfo && Time.time >= levelClock) { levelClock = Time.time + 2f; levelInfo = A55BCompat.Single(levelInfoType); }
            var sun = levelInfo ? levelSun.GetValue(levelInfo) as Light : null;
            if (!sun) return false;
            elevation = Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            return true;
        }

        // performance pass (2026-12-12): drawn detail only (plume, glow): every frame while the jet pipe glow or a plume is on screen
        // within 1 km, else every 0.25 s; the heat lag follows the time since the engine's last step
        Renderer[] watch; Component unit; float nextSlow; float[] lastStep;

        void Update()
        {
            if (A55BView.Headless) { enabled = false; return; }      // drawing only
            if (watch == null)
            {
                var w = new System.Collections.Generic.List<Renderer>();
                foreach (var r in glowRenderers) if (r) w.Add(r);
                foreach (var r in flames) if (r) w.Add(r);
                watch = w.ToArray(); unit = GetComponent("Aircraft");
            }
            if (!A55BView.Due(watch, unit, ref nextSlow, .25f)) return;
            for (int i = 0; i < nozzles.Length; i++) Step(i, Time.timeSinceLevelLoad);
        }

        // one engine's jet pipe glow; returns the turbine's emission level (the largest channel; also used by the editor's Verify).
        // nozzleAttached: the nozzle section is still on (its parts go dark when it is shot off; the engine's own keep glowing).
        // amount: the reheat stage's afterburnerAmount (0 when unlit)
        public float PipeGlow(int i, Component nozzle, bool nozzleAttached, float amount, float time = 0f)
        {
            fThrustRatio = fThrustRatio ?? nozzle.GetType().GetField("thrustRatio", Any);
            float spool = fThrustRatio != null ? Mathf.Clamp01(FastRead.Float(fThrustRatio, nozzle)) : 0f;
            float target = Mathf.Pow(spool, SpoolPower);
            if (heat == null || heat.Length != nozzles.Length) heat = new float[nozzles.Length];
            if (!Application.isPlaying) heat[i] = target;   // the editor's checks: no lag
            else
            {
                if (lastStep == null || lastStep.Length != nozzles.Length) { lastStep = new float[nozzles.Length]; for (int k = 0; k < lastStep.Length; k++) lastStep[k] = Time.time - Time.deltaTime; }
                float dt = Mathf.Clamp(Time.time - lastStep[i], 0f, 1f), tau = target > heat[i] ? HeatUpSeconds : CoolSeconds;
                lastStep[i] = Time.time;
                heat[i] = Mathf.Lerp(heat[i], target, 1f - Mathf.Exp(-dt / tau));
            }
            float h = heat[i];
            Color dry = Color.Lerp(DryCool, DryHot, h) * (DryMax * h);
            float r = 0f, hot = 0f;
            if (amount > .005f)
            {
                // the pipe's own day / night level (2026-12-18), from the same sun reading as the plume's
                float t = Mathf.InverseLerp(DayLevel, NightLevel, NightGain());
                r = Mathf.Lerp(LightOffShare, 1f, Mathf.Min(amount, BrightnessCap) / BrightnessCap) * Mathf.Lerp(PipeDayLevel, PipeNightLevel, t);
                r *= 1f + ReheatFlicker * Noise(time * 13f, i * 3.7f);
                hot = Mathf.Pow(Mathf.Clamp01(amount), PipeColourCurve);
            }
            Color core = Color.Lerp(BlueFlame, Flame, hot), holderCol = Color.Lerp(BlueFlame, FlameholderFlame, hot);
            Color linerCol = Color.Lerp(Flame, core, PipeLinerBlue);
            Color turbine = dry + core * (ReheatTurbine * r), liner = dry * LinerBounce + linerCol * (ReheatLiner * r), holder = holderCol * (ReheatFlameholder * r);
            if (glowBlock == null) { glowBlock = new MaterialPropertyBlock(); glowShown = Array.ConvertAll(glowRenderers, _ => new Color(float.NaN, 0f, 0f)); }
            for (int k = 0; k < glowRenderers.Length && k < glowEngine.Length; k++)
            {
                var rend = glowRenderers[k]; if (!rend || glowEngine[k] != i) continue;
                Color c = k < glowKind.Length ? (glowKind[k] == GlowTurbine ? turbine : glowKind[k] == GlowLiner ? liner : holder) : Color.black;
                if (k < glowOnNozzle.Length && glowOnNozzle[k] != 0 && !nozzleAttached) c = Color.black;
                if (Application.isPlaying && c == glowShown[k]) continue;      // steady, dry: as it was last written (nobody else writes these blocks)
                glowShown[k] = c;
                int slot = k < glowSlot.Length ? glowSlot[k] : 0;
                rend.GetPropertyBlock(glowBlock, slot);
                glowBlock.SetColor(EmissionId, c);
                rend.SetPropertyBlock(glowBlock, slot);
            }
            return turbine.maxColorComponent;
        }

        // one engine's plume at this time; returns the flame brightness written (also used by the editor's Verify)
        public float Step(int i, float time)
        {
            if (restPos == null || restPos.Length != pivots.Length) Cache();
            if (i >= nozzles.Length || !nozzles[i]) return 0f;
            var nozzle = nozzles[i]; var pivot = pivots[i]; var flame = flames[i];
            if (i < nozzleGlows.Length && nozzleGlows[i]) nozzleGlows[i].enabled = false;
            fPart = fPart ?? nozzle.GetType().GetField("part", Any);
            var part = FastRead.Object(fPart, nozzle) as Component;   // (2026-12-18, code review: FastRead, not FieldInfo.GetValue per frame)
            bool attached = pivot && part && !A55BCompat.PartDetached(part) && !A55BNozzleLoss.Lost(nozzle);
            fStages = fStages ?? nozzle.GetType().GetField("afterburners", Any);
            var stages = FastRead.Object(fStages, nozzle) as IList;
            var stage = stages != null && stages.Count > 0 ? stages[0] : null;
            float amount = 0f;
            if (attached && stage != null)
            {
                fAmount = fAmount ?? stage.GetType().GetField("afterburnerAmount", Any);
                fBrightness = fBrightness ?? stage.GetType().GetField("flameBrightness", Any);
                fTemperature = fTemperature ?? stage.GetType().GetField("temperature", Any);
                amount = Mathf.Clamp01(FastRead.Float(fAmount, stage));
            }
            bool lit = amount > .005f;
            float shown = Mathf.Min(amount, BrightnessCap);
            PipeGlow(i, nozzle, attached, amount, time);
            float intensity = lit ? Mathf.Lerp(MinBrightness, 1f, Mathf.Pow(shown, .7f)) * NightGain() : 0f;
            float flicker = 1f;
            // unlit and already written dark: leave it (the native stage switches the renderer on again when it lights)
            bool settled = !lit && unlit[i] && Application.isPlaying;
            if (pivot && !settled)
            {
                pivot.localScale = restScale[i]; pivot.localPosition = restPos[i];
                if (lit)
                {
                    float seed = i * 17.3f;
                    float length = Mathf.Lerp(MinLength, 1f, Mathf.Pow(amount, .7f)) * (1f + ShakeLength * Noise(seed, time * 23f));
                    float width = petals ? petals.ExitScale(nozzle) : 1f;
                    pivot.localScale = Vector3.Scale(restScale[i], new Vector3(width, width, length));
                    var lateral = new Vector3(Noise(time * 31f, seed + 3f), Noise(seed + 7f, time * 29f), 0f);
                    var shake = pivot.rotation * lateral * shakeOffset; pivot.localPosition += pivot.parent ? pivot.parent.InverseTransformVector(shake) : shake;
                    flicker += Flicker * (.8f * Noise(time * 27f, i * 5.1f) + .2f * Noise(i * 9.7f, time * 61f));
                }
            }
            unlit[i] = !lit;
            if (!flame) return 0f;
            if (settled) { if (flame.enabled) flame.enabled = false; return 0f; }
            if (!lit) flame.enabled = false;
            if (block == null) block = new MaterialPropertyBlock();
            flame.GetPropertyBlock(block);
            float brightness = stage != null && fBrightness != null ? FastRead.Float(fBrightness, stage) * intensity * flicker : 0f;
            block.SetFloat(BrightnessId, brightness);
            block.SetFloat(TemperatureId, Mathf.Lerp(TemperatureLightOff, TemperatureFull, Mathf.Pow(amount, TemperatureCurve)));
            flame.SetPropertyBlock(block);
            return brightness;
        }
    }
}

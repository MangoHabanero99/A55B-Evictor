// The current track on the COMMS panel (pilot, 2026-12-22: "Can we also have the comms show the name of the song/track currently
// playing?"). While the game plays music, the panel's lower radio line (VHF2) gives way to the track's name, running through if it
// is longer than the line; with no music the painted frequency is back. Only read, only while the pilot looks from this cockpit.
// The game's player (0.35, by reflection once): MusicManager.i: currentSource (takeoff, mission and menu music), then dynamicMusic's
// loudest layer (flight music), then musicArea.musicSource. The name is the clip's own, tidied; internal names in Names below.
// Serialized fields: Unity objects and primitives only. Nothing is logged but one line if the line cannot be shown.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BComms : MonoBehaviour
    {
        public Transform anchor;                    // the LCD's centre, just over it: +x the reader's right, +y up, +z into the panel
        public Vector2 size = new Vector2(.054f, .023f);   // the LCD (m)
        public Material lineMaterial, textMaterial; // the telemetry screen's
        const float LineTop = 11.7f, TextSize = 8f; // the lower radio line's top edge and the letters' nominal height (mm)
        const int Letters = 12;                     // what fits across the LCD at that height
        const float LookEvery = .5f, StepEvery = .28f, HoldFirst = 1.6f, Audible = .02f;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // clip names that say nothing to a pilot: one line each (the aircraft whose takeoff music it is)
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "A55B_Takeoff_PacificShrapnel_TeknoAXE", "Pacific Shrapnel" }, { "CAS1 master", "A-19 Brawler" }, { "VTOLTrainer1", "VT-7 Vagrant" }, { "Compass_song1", "T/A-30 Compass" },
        };

        Component aircraft; A55BPage page; A55BPage.Line line; bool built, failed; int theme;
        Func<object> player; FieldInfo fCurrent, fDynamic, fArea, fLayers, fAreaSource;
        AudioClip shown; string track; float nextLook, nextStep; int step;

        // off for now (pilot, 2026-12-22: "also remove the comms showing the song for now"): the painted frequency stays; true brings the track back
        static readonly bool ShowTrack = false;
        void Awake() { aircraft = GetComponent("Aircraft"); enabled = ShowTrack; }

        void LateUpdate()
        {
            if (failed || !anchor || !aircraft) return;
            bool on = A55BView.CockpitView(aircraft) && A55BBoot.Phase(aircraft) == A55BBoot.Ready;
            if (!on) { if (built && page.root.gameObject.activeSelf) page.root.gameObject.SetActive(false); return; }
            try
            {
                if (!built) { Build(); built = true; }
                float now = Time.unscaledTime;
                if (now >= nextLook) { nextLook = now + LookEvery; var clip = Playing(); if (clip != shown) { shown = clip; track = clip ? Tidy(clip.name) : null; step = 0; nextStep = now + HoldFirst; Show(); } }
                bool draw = !string.IsNullOrEmpty(track);
                if (page.root.gameObject.activeSelf != draw) page.root.gameObject.SetActive(draw);
                if (!draw) return;
                if (theme != A55BTheme.Version) { theme = A55BTheme.Version; page.Repaint(); }
                if (track.Length > Letters && now >= nextStep) { step = (step + 1) % (track.Length + Gap.Length); nextStep = now + (step == 0 ? HoldFirst : StepEvery); Show(); }
            }
            catch (Exception e) { failed = true; if (page != null && page.root) page.root.gameObject.SetActive(false); Debug.LogWarning("A-55B: the comms panel cannot show the track: " + e.Message); }
        }
        void OnDestroy() { page?.Destroy(); }

        const string Gap = "   ";
        void Show()
        {
            if (string.IsNullOrEmpty(track)) return;
            if (track.Length <= Letters) { page.Write(line, track); return; }
            string round = track + Gap; int left = round.Length - step;
            page.Write(line, left >= Letters ? round.Substring(step, Letters) : round.Substring(step) + round.Substring(0, Letters - left));
        }

        void Build()
        {
            var t = Type.GetType("MusicManager, Assembly-CSharp") ?? throw new Exception("no MusicManager");
            var get = t.GetProperty("i", Any)?.GetGetMethod(true) ?? throw new Exception("no MusicManager.i");
            player = (Func<object>)Delegate.CreateDelegate(typeof(Func<object>), get);
            fCurrent = FastRead.Up(t, "currentSource") ?? throw new Exception("no MusicManager.currentSource"); fDynamic = FastRead.Up(t, "dynamicMusic"); fArea = FastRead.Up(t, "musicArea");
            float w = size.x * 1000f, h = size.y * 1000f;
            page = new A55BPage("A55B comms track", anchor, .001f, w, h, textMaterial, lineMaterial);
            page.Quads(page.content, "backing", new List<Vector4> { new Vector4(.4f, LineTop, w - .4f, h - .4f) }, 0f, Color.black);
            line = page.Text(page.content, "track", 1f, LineTop + .4f, w - 2f, h - LineTop - 1.2f, 0, A55BPage.Bright, "", TextSize, -.3f, Letters);
        }

        static bool Heard(AudioSource s) => s && s.isPlaying && s.clip && s.volume > Audible;
        AudioClip Playing()
        {
            var m = player() as Component; if (!m) return null;
            var a = FastRead.Object(fCurrent, m) as AudioSource; if (Heard(a)) return a.clip;
            var d = FastRead.Object(fDynamic, m) as Component;
            if (d)
            {
                if (fLayers == null) fLayers = FastRead.Up(d.GetType(), "sources");
                AudioSource best = null;
                if (FastRead.Object(fLayers, d) is IDictionary all) foreach (var v in all.Values) { var s = v as AudioSource; if (Heard(s) && (!best || s.volume > best.volume)) best = s; }
                if (best) return best.clip;
            }
            var r = FastRead.Object(fArea, m) as Component;
            if (r) { if (fAreaSource == null) fAreaSource = FastRead.Up(r.GetType(), "musicSource"); var s = FastRead.Object(fAreaSource, r) as AudioSource; if (Heard(s)) return s.clip; }
            return null;
        }

        // "10. Agrapol" -> AGRAPOL, "Stratosphere_-_fadeout_ending" -> STRATOSPHERE, "Mission_Failed_extended (1)" -> MISSION FAILED
        internal static string Tidy(string clip)
        {
            string n = clip.Replace("(Clone)", "").Trim();
            if (!Names.TryGetValue(n, out var name))
            {
                name = Regex.Replace(n.Replace('_', ' '), @"^\s*\d+\s*[.)]\s*|\s*\(\d+\)|\s*-?\s*\b(fadeout ending|extended|master|loop)\b", "", RegexOptions.IgnoreCase);
                name = Regex.Replace(name, @"\s+", " ").Trim(' ', '-'); if (name.Length == 0) name = n;
            }
            return name.ToUpperInvariant();
        }
    }
}

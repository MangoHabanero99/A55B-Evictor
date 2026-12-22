// A-55B 76mm bay cannon (pilot, 2026-12-09): "make it sound twice as loud when shooting and in the cockpit" and "add a slot for the
// shell casings to come out of. It should slide open and close every time a shell is fire[d]". On the cannon's mount prefab
// (Stores/A55B_gun_76mm_bay), set up by the editor builder (A55BBayCannon.cs).
// A shot: the game's Gun drives its recoilTransform (localPosition.z = -recoil x recoilTravel; out at recoilRate, back at
// recoilReturnRate) on every copy of the aircraft, local or remote, so a shot is the step its z starts falling again. No game field
// is read.
// Twice as loud: the Gun plays one of its fire clips on its own AudioSource, at volume 1, Unity's most. That source is muted in the
// prefab; for each fire clip the builder made two AudioSources (same clip, same settings and game mixer group as the Gun's), and a
// shot plays one clip on both at once: the same sound at double amplitude (+6 dB), outside and in the cockpit.
// Slot door (pilot, 2026-12-09: "make the case ejector open at the same speed and distance that the gun shoots so it looks better"):
// it follows the barrel. The Gun sets recoilTransform.localPosition = (0, 0, -recoilPosition x recoilTravel) every step (IL), out at
// recoilRate and back at recoilReturnRate; the door slides back (its parent's -Z, the aircraft's aft) doorPerRecoil times as far, at
// the same moments.
// Serialized fields: Unity objects and primitives only. One log line, when the louder shot clips are first made.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BGunFx : MonoBehaviour
    {
        public Transform recoil;                              // the Gun's recoilTransform
        public AudioSource[] shotPairs = new AudioSource[0];  // two per fire clip, one after the other
        public Transform door;                                // the casing-slot door's slide node
        public float doorPerRecoil = 1f;                      // door travel per metre of barrel recoil

        Component unit; float lastZ, lastOpen = -1f; bool falling; Vector3 doorRest;

        void Awake()
        {
            if (recoil) lastZ = recoil.localPosition.z;
            if (door) doorRest = door.localPosition;
        }

        void Start()
        {
            // as Gun.AttachToHardpoint does for its own sources: the aircraft's doppler pitch
            // (the section the cannon hangs on leaves the aircraft's hierarchy at a spawn with complex physics, so the aircraft is
            // found through its UnitPart, as the laser pod does; the hierarchy only as a fall-back)
            var part = GetComponentInParent(System.Type.GetType("UnitPart, Assembly-CSharp"));
            unit = part ? FastRead.Up(part.GetType(), "parentUnit")?.GetValue(part) as Component : null;
            if (!unit) unit = GetComponentInParent(System.Type.GetType("Unit, Assembly-CSharp"));
            var m = unit ? unit.GetType().GetMethod("RegisterDopplerSound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(AudioSource) }, null) : null;
            bool inside = unit && A55BView.CockpitView(unit);     // registered after the game's own switch on entering the cockpit
            if (m != null) foreach (var s in shotPairs) if (s) { m.Invoke(unit, new object[] { s }); if (inside) s.dopplerLevel = 0f; }
            StartCoroutine(BuildLoud());
        }

        void LateUpdate()
        {
            if (recoil)
            {
                float z = recoil.localPosition.z;
                if (Mathf.Abs(z - lastZ) > 1e-5f)             // only on the steps the Gun moved it (not every rendered frame)
                {
                    bool nowFalling = z < lastZ;
                    if (nowFalling && !falling) Shot();
                    falling = nowFalling; lastZ = z;
                }
            }
            if (door && recoil)
            {
                float back = Mathf.Max(0f, -recoil.localPosition.z) * doorPerRecoil;   // the barrel's travel back from its rest at z 0
                if (back != lastOpen) { door.localPosition = doorRest + Vector3.back * back; lastOpen = back; }
            }
        }

        // pilot, 2026-12-10: "sometimes the audio in the cockpit when shooting the 76mm is weird" (shots cut out or missing). Each shot
        // is two voices at the stock priority 128, and a shot's tail outlasts the 1 s between shots, so in a busy fight Unity's voice
        // limit drops or cuts them. Seen from this aircraft's cockpit it is the pilot's own cannon: it plays at CockpitPriority
        // (Unity's most important); everyone else's stays at the stock priority, so AI cannons far away take no voices from other
        // sounds. (Until 2026-12-21 the test was the source's spatialBlend; 0.35 Unit.SetDoppler no longer writes it.)
        public int cockpitPriority = 0, basePriority = 128;

        // pilot, 2026-12-10: "every once in a while a shot sounds like a short static, inside and outside the cockpit". Two voices of
        // one loud clip sum past full scale and the mixer clips them (the AGR-50 ripple lost its headroom the same way), and two
        // starts a few ms apart flam into a crackle. Now the clip is made louder once, here, from the game's own clip in memory
        // (nothing ships): x loudGain under a soft limiter that never passes `ceiling` (-1 dBFS), played on one voice. Where the clip
        // cannot be read (not decompressed in memory) the two voices stay. A second shot sooner than minShotGap is not played.
        public float loudGain = 2f, ceiling = .89f, knee = .5f, minShotGap = .3f;

        AudioClip[] loud; float lastShot = -10f; static bool reported;
        // one louder copy per game clip, shared by every A-55B cannon (AI copies included)
        static readonly System.Collections.Generic.Dictionary<AudioClip, AudioClip> Loud = new System.Collections.Generic.Dictionary<AudioClip, AudioClip>();

        System.Collections.IEnumerator BuildLoud()
        {
            int pairs = shotPairs.Length / 2;
            loud = new AudioClip[pairs];
            string report = "";
            for (int k = 0; k < pairs; k++)
            {
                var s = shotPairs[2 * k]; var c = s ? s.clip : null;
                if (!c) continue;
                if (Loud.TryGetValue(c, out var done) && done) { loud[k] = done; continue; }   // (an unload between missions destroys it)
                if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
                for (float t = 0; c.loadState == AudioDataLoadState.Loading && t < 10f; t += Time.unscaledDeltaTime) yield return null;
                var d = new float[c.samples * c.channels];
                if (c.loadState != AudioDataLoadState.Loaded || !c.GetData(d, 0)) { report += $" {c.name}: kept two voices ({c.loadType});"; continue; }
                float peak = 0f; foreach (var x in d) peak = Mathf.Max(peak, Mathf.Abs(x));
                float top = 0f;
                for (int i = 0; i < d.Length; i++)
                {
                    float y = d[i] * loudGain, a = Mathf.Abs(y);
                    if (a > knee) a = knee + (ceiling - knee) * (float)System.Math.Tanh((a - knee) / (ceiling - knee));
                    d[i] = Mathf.Sign(y) * a; top = Mathf.Max(top, a);
                }
                var l = AudioClip.Create(c.name + " x" + loudGain, c.samples, c.channels, c.frequency, false);
                l.SetData(d, 0); loud[k] = l; Loud[c] = l;
                report += $" {c.name}: peak {20 * Mathf.Log10(Mathf.Max(peak, 1e-6f)):F1} dBFS, x{loudGain} -> {20 * Mathf.Log10(Mathf.Max(top, 1e-6f)):F1} dBFS on one voice;";
            }
            // once per session (bind report); 2026-12-18 (code review): a clip that cannot be read is not cached, so its line came
            // again with every cannon spawned (every AI A-55B); now the line is written by the first cannon only
            if (report.Length > 0 && !reported) { reported = true; Debug.Log("A55BGunFx: 76mm shot sound" + report); }
        }

        void Shot()
        {
            int pairs = shotPairs.Length / 2;
            if (pairs == 0) return;
            if (Time.time - lastShot < minShotGap) return;
            lastShot = Time.time;
            int k = Random.Range(0, pairs);
            int priority = unit && A55BView.CockpitView(unit) ? cockpitPriority : basePriority;
            bool one = loud != null && k < loud.Length && loud[k];
            for (int i = 0; i < (one ? 1 : 2); i++)
            {
                var s = shotPairs[2 * k + i];
                if (!s || !s.clip) continue;
                s.priority = priority;
                s.PlayOneShot(one ? loud[k] : s.clip);
            }
        }
    }
}

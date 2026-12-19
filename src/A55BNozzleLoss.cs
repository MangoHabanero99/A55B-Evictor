// A-55B nozzle loss (pilot, 2026-12-13: "My plane is heavy damaged and no afterburner is on and im losing speed but the engine
// screen says im producing 200+ thrust which is false"). The game's JetNozzle pushes through its own part's rigidbody
// (JetNozzle.Thrust: part.rb.AddForceAtPosition), and the engine screen reads Turbofan.GetThrust = currentThrust + every nozzle's
// afterburner thrust. Our nozzles are their own sections: once one is shot off, its thrust (reheat included) pushed the falling
// debris while the dials still counted it. Now, when a nozzle's part has left the aircraft and its engine's part has not, the
// nozzle pushes through the engine's part from where it was (the torn jet pipe), the engine keeps `dryShareKept` of its dry
// thrust and the reheat gives nothing (no nozzle, no afterburner): what the dials read is what pushes. Polled every pollSeconds.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public class A55BNozzleLoss : MonoBehaviour
    {
        public Component[] nozzles = new Component[0];       // JetNozzle, one per engine
        public Component[] nozzleParts = new Component[0];   // its section's UnitPart
        public Component[] engineParts = new Component[0];   // the engine section's UnitPart
        public Component[] engines = new Component[0];       // Turbofan
        public float dryShareKept = 0.6f, pollSeconds = 0.25f;
        // a lost intake (pilot, 2026-12-13: "the front intake coming off entirely should cut engine output by 10%"): its engine's
        // dry and reheat thrust x intakeShareKept, once, while the engine's own part is still on
        public Component[] intakeParts = new Component[0];   // the intake section's UnitPart, same order as engines
        public float intakeShareKept = 0.9f;

        bool[] done, intakeDone; float next;
        // nozzles handed to their engine: A55BNozzlePetals and A55BReheat treat them as shot off (they read the nozzle's part, which
        // is the engine's now), so the petals and plume on the debris stay as they were
        static readonly System.Collections.Generic.HashSet<int> lost = new System.Collections.Generic.HashSet<int>();
        public static bool Lost(Component nozzle) => nozzle && lost.Contains(nozzle.GetInstanceID());
        // 2026-12-18 (code review): this aircraft's entries leave the shared set with it, so the set never grows past the
        // nozzles of the A-55Bs alive
        readonly System.Collections.Generic.List<int> mine = new System.Collections.Generic.List<int>();
        void OnDestroy() { foreach (var id in mine) lost.Remove(id); mine.Clear(); }

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + pollSeconds;
            int n = Mathf.Min(Mathf.Min(nozzles.Length, nozzleParts.Length), Mathf.Min(engineParts.Length, engines.Length));
            if (done == null || done.Length != n) done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (done[i] || !nozzles[i] || !nozzleParts[i] || !engineParts[i] || !engines[i]) continue;
                if (!A55BCompat.PartDetached(nozzleParts[i]) || A55BCompat.PartDetached(engineParts[i])) continue;
                done[i] = true;
                Lose(nozzles[i], engineParts[i], engines[i]);
            }
            int m = Mathf.Min(Mathf.Min(intakeParts.Length, engineParts.Length), Mathf.Min(engines.Length, nozzles.Length));
            if (intakeDone == null || intakeDone.Length != m) intakeDone = new bool[m];
            for (int i = 0; i < m; i++)
            {
                if (intakeDone[i] || !intakeParts[i] || !engineParts[i] || !engines[i]) continue;
                if (!A55BCompat.PartDetached(intakeParts[i]) || A55BCompat.PartDetached(engineParts[i])) continue;
                intakeDone[i] = true;
                Starve(engines[i], nozzles[i]);
            }
        }

        void Starve(Component engine, Component nozzle)
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var fs = engine.GetType().GetField("staticThrust", F);
            if (fs != null) fs.SetValue(engine, (float)fs.GetValue(engine) * intakeShareKept);
            if (nozzle && nozzle.GetType().GetField("afterburners", F)?.GetValue(nozzle) is System.Array abs)
                foreach (var ab in abs)
                {
                    if (ab == null) continue;
                    var ft = ab.GetType().GetField("thrust", F);
                    if (ft != null) ft.SetValue(ab, (float)ft.GetValue(ab) * intakeShareKept);
                }
        }

        void Lose(Component nozzle, Component enginePart, Component engine)
        {
            lost.Add(nozzle.GetInstanceID()); mine.Add(nozzle.GetInstanceID());
            var nt = nozzle.GetType(); const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            nt.GetField("part", F)?.SetValue(nozzle, enginePart);
            if (nt.GetField("thrustTransform", F)?.GetValue(nozzle) is Transform tt && tt) tt.SetParent(enginePart.transform, true);
            if (nt.GetField("afterburners", F)?.GetValue(nozzle) is System.Array abs)
                foreach (var ab in abs)
                {
                    if (ab == null) continue;
                    ab.GetType().GetField("thrust", F)?.SetValue(ab, 0f);
                    ab.GetType().GetField("fuelConsumption", F)?.SetValue(ab, 0f);
                }
            var fs = engine.GetType().GetField("staticThrust", F);
            if (fs != null) fs.SetValue(engine, (float)fs.GetValue(engine) * dryShareKept);
        }
    }
}

// A-55B sweep riders (pilot, 2026-12-13: "The two ribs sticking out comes from our changes segmentation that moved the spars that
// were on the variable wing onto the glove. They now stay fixed instead of still moving with the variable wing"). The v.164
// owners step gave wing1's pivot-box ribs and spar roots to the glove (`glove_<s> internals sweep`), so they stay with the glove
// when the wing comes off. In flight the game turns the wing part through its joint, not the anchor node, so a child of the
// anchor stood still. Each rider is held at its build pose relative to its wing part every frame while that part is on the
// aircraft; once the part has left, the rider stays where it was, on the glove.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    // 2026-12-18: placed in the physics step, after A55BWingHold (execution order), whose drawn wing the riders follow; nothing
    // under a part body is moved between physics steps or while the game is paused (A55BWingHold.FixedUpdate has the reason)
    [DefaultExecutionOrder(100)]
    public class A55BSweepRider : MonoBehaviour
    {
        public Transform[] riders = new Transform[0];
        public Component[] wings = new Component[0];          // the wing1 UnitPart each rider follows
        public Vector3[] localPosition = new Vector3[0];      // the rider in its wing's space at the build pose
        public Quaternion[] localRotation = new Quaternion[0];
        public Transform[] follow = new Transform[0];         // optional: the wing's A55BWingHold node (its drawn pose), else the wing part

        bool[] gone;

        void FixedUpdate()
        {
            int n = Mathf.Min(Mathf.Min(riders.Length, wings.Length), Mathf.Min(localPosition.Length, localRotation.Length));
            if (gone == null || gone.Length != n) gone = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (gone[i] || !riders[i] || !wings[i]) continue;
                if (A55BCompat.PartDetached(wings[i])) { gone[i] = true; continue; }
                var w = i < follow.Length && follow[i] ? follow[i] : wings[i].transform;
                riders[i].SetPositionAndRotation(w.TransformPoint(localPosition[i]), w.rotation * localRotation[i]);
            }
        }
    }
}

// A-55B airbrake hydraulics from the Blender clip (pilot, 2026-12-08: "Airbrake hydraulics need to match the animation in the
// blender"). The game's ControlSurface split turns each dorsal airbrake leaf (its splitUpper, our airbrakeHinge) about its local
// X up to maxSplit; the two jacks a side (body and rod) stood still. This component reads how far the leaf is open and poses
// the jacks from EvictorBrake.fbx's clip (baked per frame by the builder: frame 0 shut, fullFrame open at maxSplit):
//   frame = fullFrame x angle(leaf, leaf at rest) / maxSplit
// Serialized fields: Unity objects, primitives, Unity structs and arrays only.
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BBrakeClip : MonoBehaviour
    {
        public Transform[] leaf = new Transform[0];        // per side: the leaf the game turns
        public Quaternion[] leafRest = new Quaternion[0];
        public float maxSplit = 50f, fullFrame = 30f;
        public Transform[] nodes = new Transform[0];       // jack bodies and rods
        public int[] nodeSide = new int[0];
        public Vector3[] pos = new Vector3[0];
        public Quaternion[] rot = new Quaternion[0];
        public int frames;
        float[] shown;

        public float Frame(int s) => leaf[s] ? fullFrame * Mathf.Clamp01(Quaternion.Angle(leaf[s].localRotation, leafRest[s]) / Mathf.Max(1f, maxSplit)) : 0f;

        public void PoseAt(int s, float frame)
        {
            if (shown == null || shown.Length != leaf.Length) { shown = new float[leaf.Length]; for (int i = 0; i < shown.Length; i++) shown[i] = -1f; }
            float f = Mathf.Clamp(frame, 0f, frames - 1); int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, frames - 1); float t = f - a;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodeSide[i] != s || !nodes[i]) continue;
                int k = i * frames;
                nodes[i].localPosition = Vector3.Lerp(pos[k + a], pos[k + b], t);
                nodes[i].localRotation = Quaternion.Slerp(rot[k + a], rot[k + b], t);
            }
            shown[s] = frame;
        }

        // performance pass (2026-12-12): the jacks are drawn detail only: posed every frame while on screen within 1 km, else every 0.25 s
        Renderer[] watch; Component unit; float nextSlow;

        void LateUpdate()
        {
            if (watch == null) { var roots = new System.Collections.Generic.List<Transform>(nodes); roots.AddRange(leaf); watch = A55BView.Watch(roots); unit = GetComponent("Aircraft"); }
            if (!A55BView.Due(watch, unit, ref nextSlow, .25f)) return;
            for (int s = 0; s < leaf.Length; s++)
            {
                float f = Frame(s);
                if (shown == null || shown.Length != leaf.Length || Mathf.Abs(f - shown[s]) > 1e-3f) PoseAt(s, f);
            }
        }
    }
}

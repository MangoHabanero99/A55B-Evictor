// A-55B airbrake hydraulics from the Blender clip (pilot, 2026-12-08: "Airbrake hydraulics need to match the animation in the
// blender"). The game's ControlSurface split turns each dorsal airbrake leaf (its splitUpper, our airbrakeHinge) about its local
// X up to maxSplit; the two jacks a side (body and rod) stood still. This component poses the jacks from EvictorBrake.fbx's clip
// (baked per frame by the builder: frame 0 shut, fullFrame open at maxSplit):
//   frame = fullFrame x split / maxSplit
// Smooth motion (pilot, 2026-12-22: "fix the airbrake animation, its choppy rn"): the game turns the leaf only in its physics
// steps (50 a second, 0.9 deg each at 45 deg/s) while the aircraft's body is drawn interpolated between them. So the leaf is drawn
// the way Unity draws an interpolated body: between the last two steps' split, by how far the frame lies between steps, and the
// jacks at that same split. Drawing only: the game keeps its own split (drag, sound and timing read that, not the transform) and
// writes the leaf again in every step.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BBrakeClip : MonoBehaviour
    {
        public Transform[] leaf = new Transform[0];        // per side: the leaf the game turns
        public Quaternion[] leafRest = new Quaternion[0];
        public Component[] surface = new Component[0];     // per side: the game's ControlSurface that turns it
        public float maxSplit = 50f, fullFrame = 30f;
        public Transform[] nodes = new Transform[0];       // jack bodies and rods
        public int[] nodeSide = new int[0];
        public Vector3[] pos = new Vector3[0];
        public Quaternion[] rot = new Quaternion[0];
        public int frames;

        FieldInfo fSplit;
        float[] before, after, shown;                      // split at the last two physics steps, and as drawn (deg)
        float stepTime;

        // how far the game has the leaf open (deg): its own split in play, the leaf's turn in the editor
        float Split(int s)
        {
            if (fSplit != null && s < surface.Length && surface[s]) return FastRead.Float(fSplit, surface[s]);
            return leaf[s] ? Quaternion.Angle(leaf[s].localRotation, leafRest[s]) : 0f;
        }

        float ToFrame(float split) => fullFrame * Mathf.Clamp01(split / Mathf.Max(1f, maxSplit));
        public float Frame(int s) => ToFrame(Split(s));

        public void PoseAt(int s, float frame)
        {
            float f = Mathf.Clamp(frame, 0f, frames - 1); int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, frames - 1); float t = f - a;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodeSide[i] != s || !nodes[i]) continue;
                int k = i * frames;
                nodes[i].localPosition = Vector3.Lerp(pos[k + a], pos[k + b], t);
                nodes[i].localRotation = Quaternion.Slerp(rot[k + a], rot[k + b], t);
            }
        }

        void Start()
        {
            foreach (var c in surface) if (c) { fSplit = FastRead.Up(c.GetType(), "splitAmount"); break; }
            if (fSplit != null && fSplit.FieldType != typeof(float)) fSplit = null;
            int n = leaf.Length; before = new float[n]; after = new float[n]; shown = new float[n];
            for (int s = 0; s < n; s++) { before[s] = after[s] = Split(s); shown[s] = -1f; }
            stepTime = Time.fixedTime;
        }

        // Nothing is posed while a leaf stands still; while it moves, every frame at any distance (the 0.25 s far-away gate of the
        // performance pass held the jacks to 4 poses a second on the spawn screen, whose aircraft has no view distance)
        void LateUpdate()
        {
            float step = Mathf.Max(1e-4f, Time.fixedDeltaTime);
            if (Time.fixedTime != stepTime)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt((Time.fixedTime - stepTime) / step)); stepTime = Time.fixedTime;
                // after a frame that ran several steps, the split one step back (the servo turns at a constant rate)
                for (int s = 0; s < leaf.Length; s++) { float now = Split(s); before[s] = Mathf.Lerp(after[s], now, (n - 1f) / n); after[s] = now; }
            }
            float between = Mathf.Clamp01((Time.time - Time.fixedTime) / step);
            for (int s = 0; s < leaf.Length; s++)
            {
                float split = Mathf.Lerp(before[s], after[s], between);
                if (before[s] == after[s] && split == shown[s]) continue;
                if (fSplit != null && leaf[s]) leaf[s].localRotation = leafRest[s] * Quaternion.AngleAxis(split, Vector3.right);
                PoseAt(s, ToFrame(split)); shown[s] = split;
            }
        }
    }
}
// The ejection handle's loop is pulled when the crew ejects (pilot, 2026-12-18: "When the pilot ejects, the eject handle should be
// pulled"). The loop (A55B_eject_handle_loop, a55b_eject_handle.py) is its own node with its origin where its legs meet the plate;
// its mesh's centre lies along the pull, so the direction is read from the mesh. When Aircraft.ejected turns true the loop slides
// `pull` metres out of the plate over `seconds`, and stays out. Drawing only: nothing here touches the ejection itself.
// Serialized fields: Unity objects and primitives only. Nothing is logged.
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BEjectHandle : MonoBehaviour
    {
        public Transform loop;
        public float pull = .06f;       // m the loop comes out
        public float seconds = .18f;    // how long the pull takes

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft; FieldInfo fEjected; Vector3 rest, along; float t = -1f; bool ready;

        void Start()
        {
            aircraft = GetComponent("Aircraft");
            if (!aircraft || !loop) { enabled = false; return; }
            for (var ty = aircraft.GetType(); ty != null && fEjected == null; ty = ty.BaseType) fEjected = ty.GetField("ejected", Any | BindingFlags.DeclaredOnly);
            var mf = loop.GetComponent<MeshFilter>();
            if (fEjected == null || !mf || !mf.sharedMesh || !loop.parent) { enabled = false; return; }
            var dir = loop.TransformVector(mf.sharedMesh.bounds.center);   // from the legs' foot toward the grip: the pull (world)
            if (dir.sqrMagnitude < 1e-10f) { enabled = false; return; }
            rest = loop.localPosition;
            along = loop.parent.InverseTransformVector(dir.normalized * pull);   // in the parent's units (FBX nodes are scaled)
            ready = true;
        }

        /// <summary>The crew may have left (A55BCrewless, which looks for that on every plane anyway).</summary>
        internal void Wake() { if (waiting) enabled = true; waiting = false; woken = true; }
        bool waiting, woken;

        void Update()
        {
            if (!ready) return;
            if (t < 0f)
            {
                if (!FastRead.Bool(fEjected, aircraft)) { if (!woken && A55BView.Unattended(aircraft)) { waiting = true; enabled = false; } return; }   // cached IL read, no boxing (2026-12-18 review)
                t = 0f;
            }
            if (t >= 1f) { enabled = false; return; }   // out and staying out: nothing left to do
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(.01f, seconds));
            float s = 1f - (1f - t) * (1f - t);   // eased out: a hard pull that stops at the end of its cable
            loop.localPosition = rest + along * s;
        }
    }
}

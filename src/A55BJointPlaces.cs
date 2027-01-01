// Where the joints between the A-55B's sections sit (2026-12-31, fewer nodes). The game reads a joint's place off a node of its own (PartJoint.anchor) and only while it makes the joints
// (0.35 IL: AeroPart.CreateJoints, from Aircraft.SetComplexPhysics, which raises onSetPhysicsLod right after the last one). 68 nodes did nothing else, so the builder keeps the places as
// numbers here (A55BBuilderMerge.JointPlaces) and they are put in at that event, before the next physics step: same place, same break force and torque.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BJointPlaces : MonoBehaviour
    {
        // a line a joint
        public Component[] part = new Component[0];     // the AeroPart that has it
        public int[] index = new int[0];                // which of its joints
        public Vector3[] place = new Vector3[0];        // in the part's own space, as Joint.anchor

        FieldInfo fJoints, fJoint; bool failed;

        void Awake()
        {
            var craft = GetComponent("Aircraft"); var ev = craft ? craft.GetType().GetEvent("onSetPhysicsLod", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
            if (ev == null || ev.EventHandlerType != typeof(Action)) { Failed("no Aircraft.onSetPhysicsLod"); return; }
            Action put = Put; ev.GetAddMethod(true).Invoke(craft, new object[] { put });
        }

        void Put()
        {
            if (!this || failed) return;
            try
            {
                for (int i = 0; i < part.Length; i++)
                {
                    if (!part[i]) continue;
                    if (fJoints == null) fJoints = FastRead.Up(part[i].GetType(), "joints") ?? throw new Exception("no AeroPart.joints");
                    var one = ((Array)fJoints.GetValue(part[i])).GetValue(index[i]); if (fJoint == null) fJoint = FastRead.Up(one.GetType(), "joint") ?? throw new Exception("no PartJoint.joint");
                    // the bodies stand in their build pose when the joints are new; the event also comes before Simple Physics, when they do not: a joint in its place is left alone
                    if (fJoint.GetValue(one) is Joint joint && joint && (joint.anchor - place[i]).sqrMagnitude > 1e-10f) joint.anchor = place[i];
                }
            }
            catch (Exception e) { Failed(e.Message); }
        }
        void Failed(string why) { failed = true; Debug.LogWarning("A55BJointPlaces: joints sit on their sections' own middles: " + why); }
    }
}

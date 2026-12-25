// The player's camera outlives the escape capsule (pilot, 2026-12-25: errors flooded the log while they stayed in the cockpit after ejecting; Player.log: 13,139 NullReferenceExceptions, all
// asking the destroyed main camera where it is). In the cockpit view the camera hangs on Unit.cockpitViewPoint, inside the capsule. Game 0.35 (IL): EscapeCapsule.Disembark destroys the
// capsule about 35 s after the crew has climbed out and frees the camera first only when CameraStateManager.followingRB is the capsule's body, which the cockpit view never sets; and an
// aircraft that is removed (30 s after it is disabled) takes every part in its partLookup with it. As the SB-3's Systems.RescueCamera, the camera goes to the free view just before.
//  - The capsule: Disembark destroys its UnitPart component first and the object after it, so the component's destroyCancellationToken fires while the object can still let go of a child.
//  - The aircraft: A55BCrewless.OnDestroy, before the parts' own destruction (Object.Destroy waits for the end of the frame).
// Not in a teardown (restart, quit to menu: time stopped, or another scene active), where moving the camera would wake its manager again.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace A55BEvictor
{
    static class A55BCameraRescue
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void Watch(Component capsulePart)
        {
            if (!(capsulePart is MonoBehaviour part) || !part) return;
            var capsule = part.transform;
            part.destroyCancellationToken.Register(() => Free(capsule));
        }

        /// <summary>The aircraft is being removed: the capsule goes with it while the aircraft still lists it.</summary>
        internal static void AircraftGone(Component aircraft, Component capsulePart)
        {
            bool listed = capsulePart && A55BCompat.Fld(aircraft.GetType(), "partLookup")?.GetValue(aircraft) is IList parts && parts.Contains(capsulePart);
            Free(aircraft.transform, listed ? capsulePart.transform : null);
        }

        static void Free(params Transform[] going)
        {
            try
            {
                if (Time.timeScale <= 0f) return;
                var type = Type.GetType("CameraStateManager, Assembly-CSharp"); var cam = type?.BaseType?.GetField("i", Any)?.GetValue(null) as Behaviour;
                if (!cam || !cam.isActiveAndEnabled) return;
                var pivot = type.GetField("cameraPivot", Any)?.GetValue(cam) as Transform; var main = type.GetField("mainCamera", Any)?.GetValue(cam) as Camera; Transform from = null;
                foreach (var t in going) if (t && (pivot && pivot.IsChildOf(t) || main && main.transform.IsChildOf(t))) from = t;
                if (!from || !from.gameObject.scene.isLoaded || SceneManager.GetActiveScene() != from.gameObject.scene) return;
                if (pivot) pivot.SetParent(null, true);
                if (main && main.transform.IsChildOf(from)) main.transform.SetParent(pivot, true);
                type.GetMethod("SetFollowingUnit", Any)?.Invoke(cam, new object[] { null });
            }
            catch (Exception e) { Debug.LogWarning("A-55B: the camera could not leave the capsule: " + (e.InnerException ?? e).Message); }
        }
    }
}

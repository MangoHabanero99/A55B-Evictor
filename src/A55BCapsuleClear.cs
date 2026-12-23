// A-55B capsule launch: clear of the airframe, always out of the top (pilot, 2026-12-22: "We're also ejecting through the bottom of the plane
// sometimes? fix"). Game 0.35 (EscapeCapsule.Eject): the launch pushes the capsule along its own up for launchDuration (1 s; about 4 g with our
// toned-down force) and from the first step turns it towards the world's up. So
//   - in a pull harder than that push the airframe rises faster than the capsule, which drops out through the floor;
//   - banked or inverted, the capsule turns over while still inside, and its motors push it back through the airframe.
// Until it is ClearMetres above its seat (or for MostSeconds) this keeps the capsule's attitude to the airframe and gives it whatever speed it
// lacks along the airframe's up for a climb of ExitG relative to the airframe. In level flight the motors already give more, so nothing is added
// and the launch the pilot tuned stays as it was. (The sections' colliders do not touch one another: A55BAirframe.IgnoreSelf.) Works on positions relative to the airframe, so a shift of the game's origin, or an
// airframe that is only drawn here (another player's), does not matter. Nothing is logged but one line if it stops on an error.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BCapsuleClear : MonoBehaviour
    {
        public Component capsule;                      // the game's EscapeCapsule
        public const float ExitG = 2.6f, ClearMetres = 7f, MostSeconds = 1.5f, MostTurn = 12f;   // MostTurn: rad/s

        FieldInfo fLaunched; bool done, started; Rigidbody body; float t;
        Vector3 seat; Quaternion turn; float last;

        void FixedUpdate()
        {
            if (done) return;
            try
            {
                if (!capsule) { done = true; return; }
                if (fLaunched == null) fLaunched = FastRead.Up(capsule.GetType(), "launched");
                if (fLaunched == null || !FastRead.Bool(fLaunched, capsule)) return;
                if (!started) { started = true; Begin(transform, capsule.transform); }
                if (!body) { body = capsule.GetComponent<Rigidbody>(); if (!body) { t += Time.fixedDeltaTime; if (t > MostSeconds) done = true; return; } }
                if (Step(transform, body, Time.fixedDeltaTime)) done = true;
            }
            catch (Exception e) { done = true; Debug.LogWarning("A55BCapsuleClear: stopped: " + e.Message); }
        }

        public void Begin(Transform airframe, Transform cap)
        {
            seat = airframe.InverseTransformPoint(cap.position); turn = Quaternion.Inverse(airframe.rotation) * cap.rotation; last = 0f; t = 0f;
        }

        // one physics step; true once the capsule is clear
        public bool Step(Transform airframe, Rigidbody rb, float dt)
        {
            if (rb.isKinematic) return true;
            t += dt;
            var up = airframe.up; float h = Vector3.Dot(rb.position - airframe.TransformPoint(seat), up);
            if (h > ClearMetres || t > MostSeconds) return true;
            float speed = (h - last) / dt; last = h;
            float lack = ExitG * 9.81f * t - speed;
            if (lack > 0f) rb.AddForce(up * Mathf.Min(lack, 20f), ForceMode.VelocityChange);
            var q = airframe.rotation * turn * Quaternion.Inverse(rb.rotation); if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            q.ToAngleAxis(out float deg, out var axis);
            if (!float.IsNaN(axis.x) && !float.IsInfinity(axis.x)) rb.angularVelocity = Vector3.ClampMagnitude(axis * (deg * Mathf.Deg2Rad / dt), MostTurn);
            return false;
        }
    }
}

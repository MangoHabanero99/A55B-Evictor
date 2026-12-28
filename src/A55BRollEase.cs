// Flight assist takes a little roll off at high speed (pilot, 2026-12-28: "less tail roll from 10 degrees to 7 once you go super fast"): the roll control the
// fly-by-wire asks for goes from all of it at Mach 1 at sea level to 0.7 of it at the overspeed limit, Mach 1.5 there (the tail's 10 deg to 7, the inner wing's 3
// to 2.1). Higher up the speeds that press as hard. The game has a setting for this (maxRollSpeed), but FlyByWire.Filter compares it with a pressure ratio of
// 1 to 9, so its cut never comes on any plane. With flight assist off the whole roll is there.
using UnityEngine;

namespace A55BEvictor
{
    public static class A55BRollEase
    {
        const float From = 340f, To = 510f, Least = .7f;       // m/s at sea level density; A55BOverspeed's limit is the 510
        public static float Share(float speed, float density) => Mathf.Lerp(1f, Least, Mathf.InverseLerp(From, To, speed * Mathf.Sqrt(Mathf.Max(density, 0f) / 1.225f)));
    }
}

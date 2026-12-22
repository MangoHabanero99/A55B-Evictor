// A-55B terrain following: where and how often the ground ahead is sampled, and the small lead on the command. Kept apart from the
// component, without Unity types, so the offline simulation (tfr-sim) uses the same numbers.
using System;

namespace A55BEvictor
{
    internal static class A55BTfrScan
    {
        public const int Samples = 56;            // points ahead along the track
        public const float Every = .1f;           // s between scans
        public const float Seconds = 14f;         // how far ahead, in flight time
        public const int Extra = 16;              // things standing up between two points (masts, towers), found by a line from
        public const float LineShare = .3f;       // point to point, this share of the clearance over the ground
        const float Spread = 1.35f;               // > 1: closer together near the aircraft

        public static float Distance(int i, float groundSpeed) =>
            Math.Max(groundSpeed, 100f) * Seconds * (float)Math.Pow(i / (double)(Samples - 1), Spread);

        const float LeadGain = .8f, LeadMost = 15f;
        /// <summary>The command with a share of what the aircraft has not yet answered added, so the path follows sooner.</summary>
        public static float Lead(float wanted, float measured) =>
            wanted + Math.Max(-LeadMost, Math.Min(LeadMost, LeadGain * (wanted - measured)));
    }
}

// How the AI flies the A-55B fast and low (pilot, 2026-12-21: "tweak the AI behavior for A-55b; we should make AI fly it very fast and
// low"): which height for what the game's AI is doing, and the bank that turns it. The height itself is held by the terrain following's
// law (A55BTfrLaw). No game or Unity types, so tfr-sim flies this same file (AiLowSim.cs). A55BAiLow.cs applies it.
using System;

namespace A55BEvictor
{
    internal struct AiTask
    {
        public int Attack, Evade;           // the game's AttackMode and EvadeMode (0.35)
        public bool FollowTerrain;          // the AI is on its way (false: it aims itself straight at the target)
        public bool HasTarget, Obscured;    // the target cannot be seen from here
        public float TargetDistance, TargetHeight;      // m; the target's height over the ground
        public bool Missile, Bomb, GlideBomb, LaserGuided, OverHorizon; public float MaxRange, Alignment;   // the weapon: m, degrees
    }

    internal static class A55BAiLowLaw
    {
        const float G = 9.81f;
        public const float Low = 30f, Slot = 8f; public const int Slots = 4;    // m: 30, 38, 46 or 54, so that a formation is not all at one height
        public const float LookHeight = 250f, LookRange = 12000f;               // up to see a target in weapon range, inside this distance
        public const float BombHeight = 450f, BombRange = 14000f;               // the game's AI breaks off a bomb run that starts under about 320 m
        public const float GlideRange = 25000f;                                 // glide bombs: the game's climb starts here
        public const float AirHeight = 300f, AirRange = 15000f;                 // a flying target this high and near is the game's
        public const float LeastAlignment = 10f;                                // a weapon with a narrower launch cone is aimed by the game
        public const float HeightRate = 60f;                                    // m/s the wanted height changes at
        public const float MostBank = 66f;                                      // degrees
        const float ReturnRoom = 1.35f;                                         // turning circles away before it turns back
        const float TurnGain = .2f, RollGain = 2f, RollMost = 1.5f;

        const int FlyToTarget = 0, BreakOff = 1, Retreat = 2, NoTarget = 3, Bombing = 4, GlideBombing = 5, Missiles = 9, LaserGuidedRun = 10;
        const int EvadeNone = 0, EvadeRadar = 2;

        /// <summary>The height over the ground to hold, or 0: the game's own flying stands.</summary>
        public static float Height(AiTask t, float low)
        {
            if (t.Evade != EvadeNone) return t.Evade != EvadeRadar || t.FollowTerrain ? low : 0f;   // its last-moment pull-up is the game's
            if (t.HasTarget && t.TargetHeight > AirHeight && t.TargetDistance < AirRange && (t.Attack == FlyToTarget || t.Attack > Bombing)) return 0f;
            bool falls = t.Bomb || t.LaserGuided && !t.Missile;     // needs height to drop
            switch (t.Attack)
            {
                case BreakOff: case Retreat: case NoTarget: return low;
                case FlyToTarget:
                    if (!t.HasTarget) return low;
                    if (falls && !t.GlideBomb && t.TargetDistance < BombRange) return BombHeight;
                    return t.Obscured && !t.OverHorizon && t.TargetDistance < Math.Min(LookRange, Math.Max(t.MaxRange, 4000f)) ? LookHeight : low;
                case Bombing: return t.FollowTerrain ? BombHeight : 0f;
                case GlideBombing: return t.TargetDistance > GlideRange ? low : 0f;
                case Missiles: case LaserGuidedRun:
                    if (t.FollowTerrain) return falls ? BombHeight : low;
                    return t.Missile && t.Alignment >= LeastAlignment ? low : 0f;
                default: return t.FollowTerrain ? low : 0f;
            }
        }

        // Reheat (pilot, 2026-12-21: 15 minutes of fuel in full reheat). The game's AI asks for full throttle nearly all the time, and an AI
        // A-55B leaves with half its fuel: it lights the reheat to get up to speed and to evade, and flies on without it
        public const float Dry = .89f, DashBelow = 290f, DashUntil = 340f;      // the throttle just under the reheat's 0.9; m/s

        /// <summary>The throttle to fly with, for what the game's AI asks for.</summary>
        public static float Throttle(float asked, float speed, int evade, ref bool dash)
        {
            if (speed < DashBelow) dash = true; else if (speed > DashUntil) dash = false;
            return dash || evade != EvadeNone ? asked : Math.Min(asked, Dry);
        }

        /// <summary>The heading error to turn by. A place inside the turning circle would be circled for ever: it flies straight on until
        /// the place is outside, then turns back to it (extending: which of the two it is doing). rides: the place is a direction only, set
        /// anew ahead of the aircraft as it flies, so there is nothing to circle: it just turns (bug check, 2026-12-21: in those modes the
        /// rule held the wings level for ever).</summary>
        public static float Turn(float headingError, float distance, float speed, bool rides, ref bool extending)
        {
            if (rides) { extending = false; return headingError; }
            if (distance < 500f) return 0f;
            float across = 2f * speed * speed / (G * (float)Math.Tan(MostBank * Math.PI / 180.0)), sin = (float)Math.Abs(Math.Sin(headingError));
            // back only with room for the whole turn and a third more (pulling over hills takes bank off, which widens it), or once it lies ahead
            extending = distance < across * sin || extending && distance < ReturnRoom * across && !(Math.Abs(headingError) < .7f && distance > 1.4f * across * sin);
            return extending ? 0f : headingError;
        }

        /// <summary>The attack modes whose destination the game sets from the aircraft's own place (0.35 IL: bomb runs 500 m ahead every step,
        /// the retreat two turning radii away every second).</summary>
        public static bool Rides(int attack) => attack == Retreat || attack == Bombing || attack == GlideBombing;

        /// <summary>The bank (radians, right wing down +) for a heading error (radians, right +): as steep as the pull the ground
        /// asks for leaves room, and level for a fly-up.</summary>
        public static float Bank(float headingError, float speed, float accel, float availableG, bool flyUp)
        {
            if (flyUp) return 0f;
            float least = Math.Max((float)Math.Cos(MostBank * Math.PI / 180.0), Math.Min(1f, 1.15f * (1f + Math.Max(0f, accel) / G) / Math.Max(1f, availableG)));
            float most = (float)Math.Acos(least), bank = (float)Math.Atan(TurnGain * headingError * speed / G);
            return Math.Max(-most, Math.Min(most, bank));
        }
        /// <summary>Roll rate (rad/s, right wing down +) towards that bank.</summary>
        public static float RollRate(float wanted, float bank)
        {
            float d = wanted - bank; while (d > Math.PI) d -= 2f * (float)Math.PI; while (d < -Math.PI) d += 2f * (float)Math.PI;
            return Math.Max(-RollMost, Math.Min(RollMost, RollGain * d));
        }
        /// <summary>A banked wing reaches down: that much more height.</summary>
        public static float WingRoom(float bank) => 10f * (float)Math.Abs(Math.Sin(bank));
    }
}

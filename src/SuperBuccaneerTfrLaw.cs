// Holding a height over the ground (the A-55B's terrain following law, with the SB-3's G limits): the law, and where the ground ahead is
// sampled. No Unity types, so build-scripts-0.3.3\sb3-ai-low-sim flies this same file over made-up terrain.
//
// Each terrain sample ahead, raised by the set clearance, is the top of a crest curve: the path that passes over it level, pushed
// over at CrestG, with straight flanks at ClimbSlope. The aircraft must be on or above every crest curve. Its slope command is the
// highest of the slopes that bring it onto each curve without crossing it: the curve's own slope, less the closing slope from which
// a DesignPullG pull-up still rounds out on the curve. So it climbs early for a ridge, crests it level, and eases down behind it.
// The answer is an acceleration across the flight path (m/s2, up +), inside -PushG .. +PullG, or up to FlyUpG when a normal pull
// would pass closer to the ground than FlyUpShare of the clearance.
using System;

namespace SuperBuccaneerS1A
{
    internal sealed class TfrLaw
    {
        const float G = 9.81f;
        // G beyond level flight's 1 G: +5 is a 6 G pull, -2 is -1 G. Pilot, 2026-12-21: "You can allow it to pull hard the goal is to
        // stay as low as possible on average" (first tuning: 2, 1, 1.2, .65, 4, slopes .45, .8, .20)
        public const float PullG = 3.2f, PushG = 2f, DesignPullG = 2.1f, CrestG = 1.3f, FlyUpG = 3.6f;      // SB-3: gentler than the A-55B, so that the peak with the lag stays under its wing's 6.3 G limit at full load
        public const float ClimbSlope = .5f, MaxSlope = 1f, DiveSlope = .5f;   // rise over run: 27, 45 and 27 degrees. Steeper flanks sail over the ridges
        // The load it may ask for in all, turn and pull together: with the overshoot this stays under the wing's 6.3 G limit at full
        // load. WingG: what the wing lifts at 200 m/s at sea level at the heaviest SB-3 (27.8 t), so a lighter one has more in hand.
        public const float MostG = 4.6f, WingG = 5.5f, Reserve = .75f;
        /// <summary>q200: dynamic pressure as a share of 200 m/s at sea level; limit: the fly-by-wire's G limit.</summary>
        public static float AvailableG(float q200, float limit) => Math.Min(MostG, Math.Min(limit, WingG * q200) * Reserve);
        const float HoldRate = 1f;          // near the set height a height error is taken out at this rate (1/s); farther off, at DesignPullG,
        const float SlopeTime = .38f;        // s to take out a slope error
        const float Lag = .55f;              // s from a command to the flight path following it
        const float FlyUpShare = .4f, FlyUpSeconds = 7f;

        public bool FlyUp { get; private set; }
        public void Reset() { FlyUp = false; }

        /// <summary>dist: metres ahead along the track (ascending), ground: terrain heights, z: own height (same datum), vz: climb rate,
        /// vg: ground speed, accel: what the flight path is doing now (m/s2, up +), availableG: load factor the wing can make now.</summary>
        public float Accel(float[] dist, float[] ground, int n, float travelled, float z, float vz, float vg, float accel, float clearance, float availableG)
        {
            vg = Math.Max(vg, 30f);
            float v2 = vg * vg, s = vz / vg;
            float pull = Clamp(availableG - 1f, .3f, PullG) * G, up = Clamp(availableG - 1f, .3f, FlyUpG) * G;
            float kCrest = CrestG * G / v2, kPull = Math.Min(DesignPullG * G, .6f * pull) / v2;
            float Round = kPull * vg / HoldRate;   // the closing slope is linear, not a square root, within about this slope
            // steered from where it will be, and how it will be climbing, once a command given now is answered
            float lead = vg * Lag, z0 = z + vz * Lag + .5f * accel * Lag * Lag, s0 = s + accel * Lag / vg, xFlank = ClimbSlope / kCrest;
            float want = -DiveSlope, bend = 0f; bool flyUp = false;   // bend: how the wanted slope itself changes along the track
            float kUp = pull / v2, floorShare = FlyUp ? FlyUpShare + .25f : FlyUpShare;
            for (int i = 0; i < n; i++)
            {
                float x = dist[i] - travelled;
                if (x < -.1f * vg) continue;
                float raw = Math.Max(0f, x);
                x = Math.Max(0f, x - lead);
                // the crest curve through this sample, here: its height and slope
                float h = ground[i] + clearance, curve, slope;
                if (x < xFlank) { curve = h - .5f * kCrest * x * x; slope = kCrest * x; }
                else { curve = h - .5f * kCrest * xFlank * xFlank - ClimbSlope * (x - xFlank); slope = ClimbSlope; }
                float e = curve - z0, close = (float)Math.Sqrt(2f * kPull * Math.Abs(e) + Round * Round) - Round;
                // that rounding alone would hold it above the set height over flat ground (the slopes of points a little ahead);
                // taken off again on and above the curve
                float over = x < xFlank ? kCrest * Math.Min(1f, slope / .1f) : 0f;   // the push over a crest, none on the level
                slope -= Math.Min(slope, Round) * Math.Max(0f, 1f - Math.Max(0f, e) / (.2f * clearance));
                float w = e > 0f ? slope + close : slope - close;
                if (w > want) { want = w; bend = -over + (e < 0f ? kPull * close / (close + Round) : 0f); }
                // would a normal pull started now still pass over it?
                if (raw < FlyUpSeconds * vg)
                {
                    float t = Math.Max(0f, raw - lead), xMax = Math.Max(0f, (MaxSlope - s) / kUp), tp = Math.Min(t, xMax);
                    float path = z + s * raw + .5f * kUp * tp * tp + kUp * xMax * Math.Max(0f, t - xMax);
                    if (path < ground[i] + floorShare * clearance) flyUp = true;
                }
            }
            FlyUp = flyUp;
            if (flyUp) return up;
            if (want > MaxSlope) { want = MaxSlope; bend = 0f; }
            return Clamp((want - s0) * vg / SlopeTime + bend * v2, -PushG * G, pull);
        }

        /// <summary>The body pitch rate (rad/s, nose up +) that gives this acceleration across the path at this climb slope and bank:
        /// the rate the path turns, seen in the banked body, plus the pull that holds the turn.</summary>
        public static float PitchRate(float accel, float v, float climbAngle, float bank)
        {
            float cb = Math.Max(.35f, (float)Math.Cos(bank)), sb = (float)Math.Sin(bank);
            float n = ((float)Math.Cos(climbAngle) + accel / G) / cb;       // the load factor
            return accel / v * cb + n * G * sb * sb / v;
        }

        static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
    }

    internal static class TfrScan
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

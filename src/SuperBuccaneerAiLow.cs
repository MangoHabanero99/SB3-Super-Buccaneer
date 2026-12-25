// The AI flies the SB-3 fast and low, 30 m over the ground (pilot, 2026-12-21; the A-55B's A55BAiLow, SB-3 copy). The game's own AI
// still chooses targets, weapons, evasion and the way there; while it is under way, pitch and roll come from the terrain following
// instead of its autopilot, which cannot hold a low height: Autopilot.TerrainWaypoint lifts its aim point until the straight line to it
// is clear (why the earlier SB-3 attempts did not hold it: WIP SB-3 AI.md). Heights and exceptions are AiLowLaw's. The throttle is the
// game's. Taxi, takeoff and landing are the game's own, and so is everything with the gear down, slow, with the radar or the
// fly-by-wire lost (a lost crew capsule switches that off), or at a player's hand. Runs only where the aircraft is simulated (the
// host), from SB3ControlsFilter. Added to every SB-3 by Systems.Start.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class AiLow : MonoBehaviour
    {
        const float LeastSpeed = 130f;      // m/s; under this the game flies it
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static readonly Dictionary<object, AiLow> ByFilter = new Dictionary<object, AiLow>(new Same());     // read by SB3ControlsFilter
        sealed class Same : IEqualityComparer<object>      // the object itself, without Unity's own comparison
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
        static bool broken;

        // the game's members, looked up once
        static bool bound; static Type combat;
        static FieldInfo fFilter, fPilots, fState, fAutopilot, fDisabled, fRadarAlt, fAttack, fEvade, fFollow, fTarget, fObscured, fDistance, fWeapon, fRoll, fYaw,
                         fMissile, fBomb, fGlide, fLaser, fHorizon, fRollRate, fRollSpeed;
        static Func<object, Vector3> destination; static Func<object, float> maxRange, alignment;

        Component aircraft; TfrCore core; object pilot, autopilot; float height; bool flying, extending; Vector3 wayWas;

        internal static void Bind(Assembly asm)
        {
            if (bound) return;
            FieldInfo Need(Type o, string n) => TfrCore.Need(o, n);
            var t = asm.GetType("Aircraft", true); var weapon = asm.GetType("WeaponInfo", true); combat = asm.GetType("AIPilotCombatModes", true);
            fFilter = Need(t, "controlsFilter"); fPilots = Need(t, "pilots"); fState = Need(asm.GetType("Pilot", true), "currentState"); fAutopilot = Need(t, "autopilot"); fDisabled = Need(t, "disabled"); fRadarAlt = Need(t, "radarAlt");
            fAttack = Need(combat, "attackMode"); fEvade = Need(combat, "evadeMode"); fFollow = Need(combat, "followTerrain"); fTarget = Need(combat, "currentTarget");
            fObscured = Need(combat, "targetObscured"); fDistance = Need(combat, "targetDist"); fWeapon = Need(combat, "currentWeaponInfo");
            // the numbers AiLowLaw works with
            string modes = string.Join(" ", Enum.GetNames(fAttack.FieldType)) + " / " + string.Join(" ", Enum.GetNames(fEvade.FieldType));
            if (modes != Modes) throw new Exception("the AI's modes have changed: " + modes);
            var inputs = Need(t, "controlInputs").FieldType; fRoll = Need(inputs, "roll"); fYaw = Need(inputs, "yaw");
            fMissile = Need(weapon, "missile"); fBomb = Need(weapon, "bomb"); fGlide = Need(weapon, "glideBomb"); fLaser = Need(weapon, "laserGuided"); fHorizon = Need(weapon, "overHorizon");
            var fbw = Need(asm.GetType("ControlsFilter", true), "flyByWire").FieldType; fRollRate = Need(fbw, "maxRollAngularVel"); fRollSpeed = Need(fbw, "maxRollSpeed");
            var o = Expression.Parameter(typeof(object)); var need = Need(weapon, "targetRequirements");
            Func<object, float> Number(string n) => Expression.Lambda<Func<object, float>>(Expression.Field(Expression.Field(Expression.Convert(o, weapon), need), Need(need.FieldType, n)), o).Compile();
            maxRange = Number("maxRange"); alignment = Number("minAlignment");
            var pilotType = asm.GetType("Autopilot", true); var to = Need(pilotType, "destination");
            var local = asm.GetType("GlobalPositionExtensions", true).GetMethod("ToLocalPosition", Any, null, new[] { to.FieldType }, null) ?? throw new Exception("GlobalPositionExtensions.ToLocalPosition not found");
            destination = Expression.Lambda<Func<object, Vector3>>(Expression.Call(local, Expression.Field(Expression.Convert(o, pilotType), to)), o).Compile();
            bound = true;
        }
        const string Modes = "FlyingToTarget BreakOffAttack RetreatStandoff NoTarget Bombing GlideBombing Jammer EnergyWeapon LongRangeLaser UsingMissiles UsingLaserGuided UsingFixedGuns / None IR Radar";

        // The game sets Aircraft.controlsFilter a little after the spawn: tried again until it is there. Then this step stops.
        const float RetryEvery = .5f, GiveUpAfter = 20f; float nextTry, firstTry = -1f;
        void FixedUpdate()
        {
            if (broken) { enabled = false; return; }
            float now = Time.time; if (now < nextTry) return;
            nextTry = now + RetryEvery; if (firstTry < 0f) firstTry = now;
            try
            {
                aircraft = GetComponent("Aircraft"); if (!aircraft) { enabled = false; return; }
                try
                {
                    Bind(aircraft.GetType().Assembly);
                }
                catch (Exception e) { broken = true; enabled = false; ByFilter.Clear(); Warn(e); return; }      // a changed game: no SB-3 flies low
                autopilot = fAutopilot.GetValue(aircraft); pilot = fPilots.GetValue(aircraft) is Array p && p.Length > 0 ? p.GetValue(0) : null;
                if (autopilot == null || pilot == null || !(fFilter.GetValue(aircraft) is Component filter) || !filter) { if (now - firstTry > GiveUpAfter) enabled = false; return; }
#if SUPER_BUCCANEER_RELEASE
                OwnFilter.Put(aircraft);
#endif
                core = new TfrCore(aircraft);
                ByFilter[core.Filter] = this; enabled = false;
            }
            catch (Exception e) { enabled = false; WarnOnce(e); }      // this aircraft alone
        }
        static bool warned; static void WarnOnce(Exception e) { if (!warned) { warned = true; Warn(e); } }
        static void Warn(Exception e) => Debug.LogWarning("[Buccaneer] AI low flight off, the game's own AI flies: " + e.Message);
        void OnDestroy() { if (core != null && ByFilter.TryGetValue(core.Filter, out var me) && ReferenceEquals(me, this)) ByFilter.Remove(core.Filter); }

        // before the fly-by-wire, after the game's autopilot has written its stick (SB3ControlsFilter)
        internal void Steer(object inputs, Rigidbody body)
        {
            if (!aircraft || inputs == null || !body) return;
            try { if (!Fly(inputs, body)) flying = false; }
            catch (Exception e) { flying = false; ByFilter.Remove(core.Filter); WarnOnce(e); }      // this aircraft alone
        }

        bool Fly(object inputs, Rigidbody body)
        {
            var state = FastRead.Object(fState, pilot);
            if (state == null || !combat.IsInstanceOfType(state)) return false;     // a player, or taxi, takeoff, landing
            if (body.velocity.sqrMagnitude < LeastSpeed * LeastSpeed || core.GearDown || FastRead.Bool(fDisabled, aircraft) || !core.FlyByWireOn() || !core.RadarWorks()) return false;
            var task = Task(state); float wanted = AiLowLaw.Height(task, AiLowLaw.Low);
            if (wanted <= 0f) return false;
            if (!flying) { flying = true; extending = false; core.Reset(); height = Mathf.Clamp(core.RadarAltitude, AiLowLaw.Low, Mathf.Max(AiLowLaw.Low, wanted)); }
            height = Mathf.MoveTowards(height, wanted, AiLowLaw.HeightRate * Time.fixedDeltaTime);

            var right = transform.right; float bank = Mathf.Atan2(-right.y, transform.up.y);
            core.Look(body, height + AiLowLaw.WingRoom(bank));

            var way = destination(autopilot) - transform.position; way.y = 0f;
            float off = Mathf.DeltaAngle(core.Heading * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            // a destination that keeps its distance as we fly rides along with us (an exclusion zone's way out, too)
            float still = .3f * core.Speed * Time.fixedDeltaTime; bool rides = AiLowLaw.Rides(task.Attack) || (way - wayWas).sqrMagnitude < still * still; wayWas = way;
            off = AiLowLaw.Turn(off, way.magnitude, core.Speed, rides, ref extending);
            float turn = AiLowLaw.RollRate(AiLowLaw.Bank(off, core.Speed, core.Accel, core.AvailableG, core.FlyUp), bank);
            // the roll rate of a full stick in FlyByWire.Filter (0.35 IL); a positive roll input is right wing down
            var fbw = core.Fbw; float full = FastRead.Float(fRollRate, fbw, 7f) * Mathf.Clamp(core.Q / Mathf.Max(.01f, FastRead.Float(fRollSpeed, fbw, 250f)), .5f, 1f);
            FastWrite.Float(fRoll, inputs, Mathf.Clamp(turn / Mathf.Max(.1f, full), -1f, 1f)); FastWrite.Float(fYaw, inputs, 0f);
            if (Mathf.Abs(bank) < 1.75f) core.WritePitch(inputs);
            else FastWrite.Float(core.Pitch, inputs, 0f);       // taken over upside down: roll upright first
            return true;
        }

        static AiTask Task(object state)
        {
            var t = new AiTask { Attack = FastRead.Int(fAttack, state, 0), Evade = FastRead.Int(fEvade, state, 0), FollowTerrain = FastRead.Bool(fFollow, state), Obscured = FastRead.Bool(fObscured, state), TargetDistance = FastRead.Float(fDistance, state, 0f) };
            if (FastRead.Object(fTarget, state) is Component target && target) { t.HasTarget = true; t.TargetHeight = FastRead.Float(fRadarAlt, target, 0f); }
            var w = FastRead.Object(fWeapon, state);
            if (w is UnityEngine.Object o && o)
            {
                t.Missile = FastRead.Bool(fMissile, w); t.Bomb = FastRead.Bool(fBomb, w); t.GlideBomb = FastRead.Bool(fGlide, w); t.LaserGuided = FastRead.Bool(fLaser, w);
                t.OverHorizon = FastRead.Bool(fHorizon, w); t.MaxRange = maxRange(w); t.Alignment = alignment(w);
            }
            return t;
        }
    }
}

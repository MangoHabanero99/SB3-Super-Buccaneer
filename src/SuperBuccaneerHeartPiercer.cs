// AGR-50 Heart Piercer two-stage launch (1.2.1, pilot), in SuperBuccaneer.Runtime.dll with the rest of the runtime.
//
// Sits on the AGR-50 missile prefab (Stores/HeartPiercer, built by the editor's SuperBuccaneerHeartPiercer). Game facts
// (0.34.6 IL):
//   - MountedMissile.Fire -> RailLaunch waits railDelay, plays deploySound on an AudioSource added to the round's parent
//     (our cell: stage 1, the "phtunk" at the firing cell), slides the mounted round forward railLength at railSpeed,
//     then spawns WeaponInfo.weaponPrefab there with the aircraft's point velocity + railSpeed and switches the mounted
//     round off (its cell is left empty).
//   - Missile.FixedUpdate -> MotorThrust -> Motor.Thrust gives no thrust while Motor.delayTimer > 0 (counting it down);
//     the step it reaches 0, Motor.Activate plays the motor's particle systems, lights, trail emitters and audio sources
//     (stage 2: the exhaust and the motor bark, at the missile).
// This component ends the delay by distance instead of time: the step the round's nozzle exit (tailBehindPivot behind
// its pivot) is clearanceMetres ahead of the tube mouth, measured along the launching aircraft's forward axis in the
// aircraft's frame, it zeroes delayTimer, so the motor lights in that same step (this runs before Missile, see
// DefaultExecutionOrder). The prefab's delayTimer stays as the fallback (owner gone, or never 3 m clear).
// The tube mouth is fixed to the aircraft: recorded at the first physics step as a point in the owner's frame, from the
// spawn pose (mouthAheadOfPivot along the round's axis from its pivot; negative = behind).
// Top speed (1.2.1 second pass, pilot: "increase max speed to mach 3"): Motor.Thrust pushes only while Unit.speed is
// below Motor.topSpeed (fuel burns either way), so every physics step this component sets the first motor's topSpeed to
// topSpeedMach x the speed of sound at the round's altitude (LevelInfo.GetSpeedOfSound: max(340 - 0.005 h, 290) m/s,
// h above sea level = local y - Datum.LocalSeaY). The prefab's topSpeed (Mach 3 at sea level) is the fallback.
// Canards: HeartPiercerCanards below (visual only). Until 1.3.1 they were the game's Missile.foldingFins, but no stock
// laser-guided missile has folding fins: LaserSeeker.Initialize calls Missile.DeployFins, which with folding fins sends the
// RpcUnfoldFins client RPC from inside the seeker's launch setup, before it sets the first aim point and starts its checks.
// The AGR-50 was the only round on that path, and the pilot found it would not steer; with foldingFins empty the seeker path
// is the AGR-24's exactly (DeployFins sets the full fin area at once).
// No logging (release rule); the editor's SuperBuccaneerHeartPiercer.Probe measures the sequence.
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    [DefaultExecutionOrder(-50)]
    public sealed class HeartPiercerIgnition : MonoBehaviour
    {
        // Serialized: primitives only (AGENTS 0.11.15). Written by the editor builder from the Blender layout.
        public float clearanceMetres = 3f;      // nozzle exit ahead of the tube mouth when the motor lights
        public float mouthAheadOfPivot = -1.26f; // tube mouth along the round's axis from its pivot, at spawn
        public float tailBehindPivot = 1.2185f;  // nozzle exit behind the pivot
        public float topSpeedMach = 3f;          // motor thrust stops above this Mach number (0 = leave the prefab topSpeed)

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static Type missileType;
        static PropertyInfo ownerProperty;
        static FieldInfo motorsField, delayField, topSpeedField;
        static Func<float> localSeaY;
        static bool seaResolved;

        Component missile;
        object motor;
        Transform owner;
        Rigidbody body, ownerBody;
        Vector3 mouthLocal;
        bool started, lit, failed;

        void OnEnable() { started = lit = false; owner = null; }

        static bool Bind(Component c)
        {
            if (missileType != null) return motorsField != null && delayField != null && ownerProperty != null;
            missileType = c.GetType();
            ownerProperty = missileType.GetProperty("owner", Any);
            motorsField = missileType.GetField("motors", Any);
            var motorType = motorsField?.FieldType.GetElementType();
            delayField = motorType?.GetField("delayTimer", Any);
            topSpeedField = motorType?.GetField("topSpeed", Any);
            return motorsField != null && delayField != null && ownerProperty != null;
        }

        static float SeaY(Component c)
        {
            if (!seaResolved)
            {
                seaResolved = true;
                var getter = c.GetType().Assembly.GetType("Datum")?.GetProperty("LocalSeaY", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
                try { if (getter != null && getter.ReturnType == typeof(float)) localSeaY = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), getter); }
                catch (Exception) { localSeaY = null; }
            }
            try { float y = localSeaY != null ? localSeaY() : 0f; return float.IsNaN(y) ? 0f : y; }
            catch { return 0f; }
        }

        Component FindMissile()
        {
            foreach (var c in GetComponents<Component>())
                if (c && c.GetType().Name == "Missile") return c;
            return null;
        }

        void FixedUpdate()
        {
            if (failed) return;
            if (!missile)
            {
                missile = FindMissile();
                if (!missile || !Bind(missile)) { failed = true; return; }
                if (motorsField.GetValue(missile) is Array motors && motors.Length > 0) motor = motors.GetValue(0);
            }
            if (topSpeedMach > 0f && motor != null && topSpeedField != null)
            {
                float h = transform.position.y - SeaY(missile);
                FastWrite.Float(topSpeedField, motor, topSpeedMach * Mathf.Max(340f - .005f * h, 290f));
            }
            if (lit) return;
            if (!started)
            {
                var o = ownerProperty.GetValue(missile) as Component;
                if (!o) return;   // owner not resolved yet (network spawn): the prefab delay still counts down
                owner = o.transform;
                body = GetComponent<Rigidbody>();
                ownerBody = o.GetComponentInParent<Rigidbody>();
                mouthLocal = owner.InverseTransformPoint(transform.position + transform.forward * mouthAheadOfPivot);
                started = true;
            }
            if (!owner) { lit = true; return; }   // owner gone: leave it to the prefab delay
            Vector3 tail = transform.position - transform.forward * tailBehindPivot;
            Vector3 forward = owner.forward;
            float ahead = Vector3.Dot(tail - owner.TransformPoint(mouthLocal), forward);
            float closing = body && ownerBody ? Vector3.Dot(body.velocity - ownerBody.GetPointVelocity(tail), forward) : 0f;
            if (ahead + Mathf.Max(0f, closing) * Time.fixedDeltaTime < clearanceMetres) return;
            Ignite();
        }

        void Ignite()
        {
            lit = true;
            if (!(motorsField.GetValue(missile) is Array motors)) return;
            foreach (var m in motors)
                if (m != null && (float)delayField.GetValue(m) > 0f) { delayField.SetValue(m, 0f); break; }   // the first motor stage only
        }
    }

    // AGR-50 canards (1.2.1 v.4, pilot: "add front fins to the AGR-50 that only deploy after its out of the tube"; runtime
    // since 1.3.1). Sits on the flying round, whose children "canard 1".."canard 4" stand on their hinges (a line along the
    // body axis) folded at foldDegrees about local z. The round spawns only at the end of its rail, with its nozzle already
    // past the tube mouth, so from the first frame the canards swing open over deploySeconds (eased) and stay open. Purely
    // visual and local on every machine: lift and steering are the missile's own (full fin area from spawn, as the AGR-24).
    // Serialized: Unity objects and primitives only. No logging.
    public sealed class HeartPiercerCanards : MonoBehaviour
    {
        public Transform[] canards;
        public float foldDegrees = 90f;
        public float deploySeconds = .4f;

        float age;
        bool open;

        void OnEnable() { age = 0f; open = false; Pose(0f); }

        void Update()
        {
            if (open) return;
            age += Time.deltaTime;
            float u = Mathf.Clamp01(age / Mathf.Max(deploySeconds, 1e-3f));
            Pose(u * u * (3f - 2f * u));
            if (u >= 1f) open = true;
        }

        void Pose(float deployed)
        {
            if (canards == null) return;
            var e = new Vector3(0f, 0f, foldDegrees * (1f - deployed));
            foreach (var c in canards) if (c) c.localEulerAngles = e;
        }
    }

    // AGR-50 stage 1 sound (1.2.1 second pass, pilot: "missing PHTUNK sounds when launched and inside cockpit"). Sits on each
    // mounted round in the silo. The game's own deploy sound (MountedMissile.PlayLaunchSound: Effects group, full level only to
    // 5 m) was lost under the engines and the bark, so the round's deploySound is empty and its cell carries an AudioSource
    // on the motor's Effects_Heavy group instead. RailLaunch slides the fired round forward along its own axis every frame
    // (then switches it off), so the first frame the round has moved forward in its cell, this plays the cell's phtunk once.
    // Re-armed rounds are put back (a backward move), which never plays it; OnEnable re-arms the check. No logging.
    public sealed class HeartPiercerTube : MonoBehaviour
    {
        public AudioSource phtunk;      // on the round's cell (stays on when the fired round is switched off)
        public float pitchMin = .92f, pitchMax = 1.08f;

        Vector3 last;
        bool played;

        void OnEnable() { last = transform.localPosition; played = false; }

        void LateUpdate()
        {
            Vector3 p = transform.localPosition;
            if (!played && p.z - last.z > .001f && phtunk)
            {
                played = true;
                phtunk.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
                phtunk.Play();
            }
            last = p;
        }
    }
}

// The flying part of the AI's low flight (the A-55B's A55BTfrCore, SB-3 copy): scans the ground ahead and turns TfrLaw's answer into the
// pitch command that goes in before the fly-by-wire (SuperBuccaneerAiLowPatch). One for each aircraft, owned by AiLow.
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal sealed class TfrCore
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float LaneHalf = 12f, LaneSpread = .01f;      // side lanes: m either side, and that share of the distance more
        const float RayTop = 5000f;

        internal readonly object Filter; internal readonly FieldInfo Inputs, Pitch;
        readonly Component aircraft; readonly Transform transform;
        readonly FieldInfo fGear, fRadar, fRadarOff, fRadarAlt, fDensity, fFbw, fFbwOn, fLimit, fCorner, fPitchRate, fBlend;
        readonly Func<float> seaLevel; readonly int mask;
        readonly TfrLaw law = new TfrLaw();
        readonly float[] dist = new float[TfrScan.Samples + TfrScan.Extra], ground = new float[TfrScan.Samples + TfrScan.Extra];
        readonly Vector3[] point = new Vector3[TfrScan.Samples];
        float fullLimit;         // the G limit for a pull: Systems.UpdateNegativeGLimit lowers the field while the stick is forward
        int count; float scanAt = -1f, travelled, climbWas, accelNow, headingWas, turnRate; bool haveLast;

        internal bool FlyUp => law.FlyUp;
        internal float Speed { get; private set; }
        internal float Heading => headingWas;               // of the track, radians
        internal float Accel { get; private set; }          // wanted across the path, m/s2
        internal float AvailableG { get; private set; }
        internal float Q { get; private set; }              // dynamic pressure as a share of corner speed's

        internal TfrCore(Component aircraft)
        {
            this.aircraft = aircraft; transform = aircraft.transform;
            var t = aircraft.GetType(); var asm = t.Assembly;
            Inputs = Need(t, "controlInputs"); Pitch = Need(Inputs.FieldType, "pitch");
            fGear = Need(t, "gearDeployed"); fRadar = Need(t, "radar"); fRadarOff = Need(fRadar.FieldType, "disabled");
            fRadarAlt = Need(t, "radarAlt"); fDensity = Need(t, "airDensity");
            Filter = Need(t, "controlsFilter").GetValue(aircraft); if (!(Filter is Component fc) || !fc) throw new Exception("no controls filter");
            fFbw = Need(Filter.GetType(), "flyByWire"); var ft = fFbw.FieldType;
            fFbwOn = Need(ft, "Enabled"); fLimit = Need(ft, "gLimitPositive"); fCorner = Need(ft, "cornerSpeed");
            fPitchRate = Need(ft, "maxPitchAngularVel"); fBlend = Need(ft, "limitFactorSmoothed");
            var sea = asm.GetType("Datum", true).GetProperty("LocalSeaY", Static)?.GetGetMethod(true) ?? throw new Exception("Datum.LocalSeaY not found");
            seaLevel = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), sea);
            var layers = asm.GetType("PhysicsLayers", true).GetField("RadarAltSources", Static) ?? throw new Exception("PhysicsLayers.RadarAltSources not found");
            mask = ((LayerMask)layers.GetValue(null)).value;   // ground and buildings, ships, water: what the radar altimeter sees
        }
        internal static FieldInfo Need(Type o, string n)
        {
            for (var x = o; x != null; x = x.BaseType)
            { var f = x.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new Exception(o.Name + "." + n + " not found");
        }

        internal bool RadarWorks() { var r = FastRead.Object(fRadar, aircraft) as Component; return r && !FastRead.Bool(fRadarOff, r); }
        internal object Fbw => FastRead.Object(fFbw, Filter);
        internal bool FlyByWireOn() { var f = Fbw; return f != null && FastRead.Bool(fFbwOn, f); }
        internal bool GearDown => FastRead.Bool(fGear, aircraft);
        internal float RadarAltitude => FastRead.Float(fRadarAlt, aircraft, 0f);
        internal void Reset() { scanAt = -1f; haveLast = false; law.Reset(); }

        float climb;
        /// <summary>Each physics step: the ground ahead and the acceleration the law wants (Accel, FlyUp).</summary>
        internal void Look(Rigidbody body, float clearance)
        {
            float dt = Time.fixedDeltaTime; var v = body.velocity; float speed = Speed = v.magnitude;
            float vg = Mathf.Sqrt(v.x * v.x + v.z * v.z);

            // what the flight path is doing: its turn up or down as an acceleration, and its turn over the ground
            climb = Mathf.Atan2(v.y, vg); float heading = Mathf.Atan2(v.x, v.z);
            if (haveLast)
            {
                float k = Mathf.Min(1f, dt / .1f);
                accelNow += (speed * (climb - climbWas) / dt - accelNow) * k;
                turnRate += (Mathf.DeltaAngle(headingWas * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt - turnRate) * k;
            }
            else { accelNow = 0f; turnRate = 0f; }
            climbWas = climb; headingWas = heading; haveLast = true;

            float sea = seaLevel(); var at = transform.position;
            travelled += vg * dt;
            if (scanAt < 0f || Time.fixedTime - scanAt >= TfrScan.Every - .001f) { Scan(at, heading, vg, sea, clearance); scanAt = Time.fixedTime; travelled = 0f; }

            var fbw = Fbw; float corner = Mathf.Max(50f, FastRead.Float(fCorner, fbw, 168f)), limit = Mathf.Max(1f, FastRead.Float(fLimit, fbw, 7.5f));
            Q = speed * speed * FastRead.Float(fDensity, aircraft, 1.225f) / (corner * corner * 1.225f);
            fullLimit = Mathf.Max(fullLimit, limit);
            AvailableG = TfrLaw.AvailableG(speed * speed * FastRead.Float(fDensity, aircraft, 1.225f) / (200f * 200f * 1.225f), fullLimit);
            Accel = law.Accel(dist, ground, count, travelled, at.y - sea, v.y, vg, accelNow, clearance, AvailableG);
        }

        /// <summary>The pitch input that gives the wanted acceleration at the bank it has now.</summary>
        internal void WritePitch(object inputs)
        {
            float speed = Speed; var fbw = Fbw;
            float rate = TfrLaw.PitchRate(TfrScan.Lead(Accel, accelNow), speed, climb, Mathf.Acos(Mathf.Clamp(transform.up.y / Mathf.Max(.2f, Mathf.Cos(climb)), -1f, 1f)));
            // the rate a full stick asks of FlyByWire.Filter now (0.35 IL); a positive pitch input is nose down
            float corner = Mathf.Max(50f, FastRead.Float(fCorner, fbw, 168f)), limit = Mathf.Max(1f, FastRead.Float(fLimit, fbw, 7.5f));
            float full = limit * 9.81f / Mathf.Max(speed, corner * .75f); if (Q < 1f) full *= Mathf.Clamp(Q, .3f, 1f);
            full = Mathf.Lerp(FastRead.Float(fPitchRate, fbw, .5f), full, FastRead.Float(fBlend, fbw, 1f));
            FastWrite.Float(Pitch, inputs, Mathf.Clamp(-rate / Mathf.Max(.05f, full), -1f, 1f));
        }

        // ---------------------------------------------------------------- the ground ahead, along the track the aircraft is turning
        void Scan(Vector3 at, float heading, float vg, float sea, float clearance)
        {
            float top = sea + RayTop, angle = heading, last = 0f; var p = at;
            for (int i = 0; i < TfrScan.Samples; i++)
            {
                float d = TfrScan.Distance(i, vg), step = d - last; last = d;
                float turned = Mathf.Clamp(turnRate * (d - step * .5f) / Mathf.Max(vg, 50f), -1.4f, 1.4f);
                angle = heading + turned;
                var along = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)); p += along * step;
                var side = new Vector3(along.z, 0f, -along.x) * (LaneHalf + d * LaneSpread);
                float h = Mathf.Max(Height(p, top, sea), Mathf.Max(Height(p + side, top, sea), Height(p - side, top, sea)));
                dist[i] = d; ground[i] = h; point[i] = new Vector3(p.x, sea + h, p.z);
            }
            count = TfrScan.Samples;
            // masts and towers between two points: a line from point to point, a little over the ground
            var lift = Vector3.up * (TfrScan.LineShare * clearance);
            for (int i = 1; i < TfrScan.Samples && count < dist.Length; i++)
            {
                if (!Physics.Linecast(point[i - 1] + lift, point[i] + lift, out var hit, mask, QueryTriggerInteraction.Ignore)) continue;
                var ahead = point[i] - point[i - 1]; ahead.y = 0f; float len = ahead.magnitude; if (len < 1f) continue;
                float share = Mathf.Clamp01(Vector3.Dot(hit.point - point[i - 1], ahead) / (len * len));
                dist[count] = Mathf.Lerp(dist[i - 1], dist[i], share);
                ground[count++] = Mathf.Max(hit.point.y - sea, Height(hit.point + ahead / len, top, sea));
            }
        }
        // over sea level; the sea itself is 0
        float Height(Vector3 p, float top, float sea)
        {
            p.y = top;
            return Physics.Raycast(p, Vector3.down, out var hit, RayTop, mask, QueryTriggerInteraction.Ignore) ? Mathf.Max(0f, hit.point.y - sea) : 0f;
        }
    }
}

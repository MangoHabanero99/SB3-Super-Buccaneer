// The two lower screens under the master screen (pilot, 2026-12-21: "redesign the navball and the screen on the left to look
// sharper and match the cockpit aesthetic better", "the left screen should only include metrics that aren't already redundant in
// the plane"). Both were stock tac-screen panels drawn at about 195 x 155 pixels; they are now pages drawn over the glass in the
// telemetry screen's green on black (SuperBuccaneerScreenPage.cs). The stock panels stay on the tac screen, invisible.
//   Left:  AIRFRAME     surface deflections, airbrake, the BLC with the HUD gauge's picture (pilot, 2026-12-25; it took the nozzles' rows), each gear leg. Left out because another instrument already
//                       shows them: fuel, engines, thrust, fly-by-wire, masses and ranges (telemetry, engine panels), radar, stores,
//                       flaps (lamp), G, bay, power (gauges). One line per bar in Bars.
//   Right: navball      attitude ball with pitch ladder, bank scale and flight path marker; heading tape; airspeed, Mach, angle of
//                       attack; radar altitude, vertical speed and bank. Speed, altitude and climb use the game's own unit readings.
// Drawn only while the pilot looks from this cockpit (Systems.CockpitViewed). Serialized fields: Unity objects and Unity structs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class LowerScreens : MonoBehaviour
    {
        public Transform leftAnchor, rightAnchor;       // each glass's centre, just over it: +x the reader's right, +y up, +z into the dash
        public Vector2 leftSize = new Vector2(.212f, .174f), rightSize = new Vector2(.210f, .174f);     // metres
        public Material lineMaterial, textMaterial;
        public Systems systems;
        public Component aircraft;                      // Aircraft

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float Units = 1000f, TextEvery = .1f;
        static readonly Color Ground = new Color(.05f, .20f, .10f), Sky = Color.black;

        ScreenPage left, right; BootTerminal leftBoot, rightBoot;
        bool built, failed; float nextText; Rigidbody body;
        FieldInfo fSpeed, fRadarAlt; Func<float, string> speedText, altitudeText, climbText; Func<float, float> soundSpeed;

        // ---------------------------------------------------------------- left: the bars, one line each
        sealed class Bar
        {
            public string label; public float full; public string negative, positive;      // centre-zero when `negative` is set
            public Func<float> value;                                                     // degrees or percent; NaN when gone
            public ScreenPage.Line text; public float y, shown = float.NaN, room;             // room: kept free over it (mm)
        }
        readonly List<Bar> bars = new List<Bar>();
        ScreenPage.Strokes barFill, barMark; ScreenPage.Line[] legText; ScreenPage.Paint[] legBox; readonly int[] legShown = { -1, -1, -1 };
        static readonly (string name, int index)[] Legs = { ("LEFT", 0), ("NOSE", 2), ("RIGHT", 1) };    // Systems.gears order: L, R, F
        const float BarLeft = 62f, BarRight = 150f, BarTop = 30f, BarPitch = 14.6f, BarHeight = 5f, BlcRoom = 29f, BlcWidth = 80f;

        static readonly string[] LeftScript =
        {
            "SBX-AFM 2.4  AIRFRAME MONITOR", "MEM 512K ........ OK", "BUS A .......... SYNC", "BUS B .......... SYNC", "LOAD SURF.CAL", "  ELEVATOR L/R  ZEROED", "  AILERON L/R   ZEROED",
            "  RUDDER        ZEROED", "LOAD BLC.CAL", "  WING SLOTS    SHUT", "  FLAP SLOTS    SHUT", "  DUCT PRESS    OK", "LOAD GEAR.SEQ", "  UPLOCKS  3/3", "  DNLOCKS  3/3",
            "AIRBRAKE LVDT ... OK", "HYD PRESS A ..... OK", "HYD PRESS B ..... OK", "SELF TEST 0 FAULTS", "WAITING FOR MASTER",
        };
        static readonly string[] RightScript =
        {
            "SBX-ADI 1.9  ATTITUDE REF", "GYRO SPIN-UP", "  X  24000 RPM", "  Y  24000 RPM", "  Z  24000 RPM", "LEVELING ....... FINE", "ALIGN HDG ...... LOCK", "AIR DATA COMPUTER", "  PITOT HEAT  ON", "  STATIC L/R  AGREE",
            "  ALPHA VANE  FREE", "RADALT SELF TEST", "  PING ... ECHO 3.1 NS", "LADDER.FNT LOADED", "TAPE.FNT LOADED", "DRIFT 0.01 DEG/HR", "SELF TEST 0 FAULTS", "WAITING FOR MASTER",
        };

        void Awake() { body = GetComponent<Rigidbody>(); }
        void OnDestroy() { left?.Destroy(); right?.Destroy(); }

        void LateUpdate()
        {
            if (failed || !leftAnchor || !rightAnchor || !systems || !aircraft) return;
            bool on = systems.CockpitViewed;
            if (!built)
            {
                if (!on) return;
                try { Build(); } catch (Exception e) { failed = true; Debug.LogWarning("[Buccaneer] lower screens not built: " + e.Message); return; }
            }
            if (left.root.gameObject.activeSelf != on) { left.root.gameObject.SetActive(on); right.root.gameObject.SetActive(on); nextText = 0f; }
            if (!on) return;
            CockpitColour.Poll(aircraft); float boot = systems.BootSeconds;
            bool leftBusy = leftBoot.Step(boot), rightBusy = rightBoot.Step(boot);
            bool words = Time.time >= nextText; if (words) nextText = Time.time + TextEvery;
            if (!leftBusy) DrawAirframe(words);
            if (!rightBusy) DrawBall(words);
        }

        static string Int(float v) => Mathf.RoundToInt(v).ToString(CultureInfo.InvariantCulture);

        void Build()
        {
            var at = aircraft.GetType();
            fSpeed = Up(at, "speed"); fRadarAlt = Up(at, "radarAlt");
            var units = at.Assembly.GetType("UnitConverter");
            speedText = Static<Func<float, string>>(units, "SpeedReading"); altitudeText = Static<Func<float, string>>(units, "AltitudeReading");
            climbText = Static<Func<float, string>>(units, "ClimbRateReading"); soundSpeed = Static<Func<float, float>>(at.Assembly.GetType("LevelInfo"), "GetSpeedOfSound");
            left = new ScreenPage("SB-3 airframe page", leftAnchor, 1f / Units, leftSize.x * Units, leftSize.y * Units, textMaterial, lineMaterial);
            right = new ScreenPage("SB-3 navball page", rightAnchor, 1f / Units, rightSize.x * Units, rightSize.y * Units, textMaterial, lineMaterial);
            foreach (var p in new[] { left, right }) p.Quads(p.root, "backing", new List<Vector4> { new Vector4(0, 0, p.W, p.H) }, 0f, Color.black);
            BuildAirframe(); BuildBall();
            leftBoot = new BootTerminal(left, LeftScript, .5f, 1); rightBoot = new BootTerminal(right, RightScript, 1.1f, 2);
            built = true;
        }
        static FieldInfo Up(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { var f = t.GetField(name, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }
        static T Static<T>(Type t, string name) where T : Delegate
        {
            var m = t?.GetMethod(name, Any, null, new[] { typeof(float) }, null);
            try { return m != null && m.IsStatic ? (T)Delegate.CreateDelegate(typeof(T), m) : null; } catch (Exception) { return null; }
        }

        // ================================================================ left: AIRFRAME
        // a control surface's trailing-edge travel in degrees: up (or right, for the rudder) positive
        void Surface(string label, Func<Systems.Actuator, bool> pick, string negative, string positive, bool sideways = false)
        {
            foreach (var a in systems.actuators ?? Array.Empty<Systems.Actuator>())
            {
                if (a == null || !a.hinge || !pick(a)) continue;
                var axis = transform.InverseTransformDirection(a.hinge.right); var move = Vector3.Cross(axis, Vector3.back);
                float sign = (sideways ? move.x : move.y) >= 0f ? 1f : -1f, full = Mathf.Max(5f, Mathf.Abs(a.pitch) + Mathf.Abs(a.roll) + Mathf.Abs(a.yaw));
                bars.Add(new Bar { label = label, full = full, negative = negative, positive = positive, value = () => a.angle * sign });
                return;
            }
        }
        void BuildAirframe()
        {
            float Side(Systems.Actuator a) => transform.InverseTransformPoint(a.hinge.position).x;
            Surface("ELEVATOR", a => a.pitch != 0f, "DN", "UP");
            Surface("AILERON L", a => a.roll != 0f && a.pitch == 0f && Side(a) < 0f, "DN", "UP");
            Surface("AILERON R", a => a.roll != 0f && a.pitch == 0f && Side(a) > 0f, "DN", "UP");
            Surface("RUDDER", a => a.yaw != 0f && a.pitch == 0f && a.roll == 0f, "L", "R", true);
            bars.Add(new Bar { label = "AIRBRAKE", full = 100f, value = () => systems.AirbrakeOpen * 100f });
            bars.Add(new Bar { label = "BLC", full = 100f, value = () => systems.blcSet * 100f, room = BlcRoom });

            var p = left; var c = p.content;
            p.Text(c, "title", 8f, 5f, 120f, 10f, 0, ScreenPage.Bright, "AIRFRAME", 9.6f);
            var rules = new List<Vector4> { new Vector4(8f, 19.5f, p.W - 8f, 20f) }; var ends = new List<Vector4>(); float next = BarTop;
            for (int i = 0; i < bars.Count; i++)
            {
                var b = bars[i]; b.y = next + b.room; next = b.y + BarPitch; float y0 = b.y - BarHeight / 2f, y1 = b.y + BarHeight / 2f;
                p.Text(c, b.label, 8f, b.y - 4f, BarLeft - 12f, 8f, 0, ScreenPage.Label, b.label, 8.4f);
                b.text = p.Text(c, b.label + " value", BarRight + 4f, b.y - 4f, p.W - 8f - BarRight - 4f, 8f, 2, ScreenPage.Bright, "--", 8.6f);
                ScreenPage.Frame(ends, BarLeft, y0, BarRight, y1, .4f);
                if (b.negative != null) { float m = (BarLeft + BarRight) / 2f; ends.Add(new Vector4(m - .25f, y0 - 1.2f, m + .25f, y1 + 1.2f)); }
            }
            var wing = BlcGauge.Wing(0f); var blc = bars[bars.Count - 1]; float bx = (BarLeft + BarRight) / 2f, foot = blc.y - BarHeight / 2f - 1f;
            var blcPicture = p.Picture(c, "BLC picture", new Vector4(bx - BlcWidth / 2f, foot - BlcWidth * wing.height / wing.width, bx + BlcWidth / 2f, foot), -.2f, ScreenPage.Bright);
            p.Show(blcPicture, Sprite.Create(wing, new Rect(0, 0, wing.width, wing.height), new Vector2(.5f, .5f)));
            float gy = next - 1f, gh = 20f, x = BarLeft, gw = (p.W - 8f - x - 8f) / 3f;
            p.Text(c, "gear", 8f, gy + gh / 2f - 4f, 40f, 8f, 0, ScreenPage.Label, "GEAR", 8.4f);
            legText = new ScreenPage.Line[3]; legBox = new ScreenPage.Paint[3];
            for (int i = 0; i < 3; i++)
            {
                float gx = x + i * (gw + 4f); var box = new List<Vector4>(); ScreenPage.Frame(box, gx, gy, gx + gw, gy + gh, .6f);
                legBox[i] = p.Quads(c, "gear " + Legs[i].name, box, -.4f, ScreenPage.Dim);
                p.Text(c, "gear name " + Legs[i].name, gx + 1f, gy + 1.4f, gw - 2f, 7f, 1, ScreenPage.Label, Legs[i].name, 6.4f);
                legText[i] = p.Text(c, "gear state " + Legs[i].name, gx + 1f, gy + 9.6f, gw - 2f, 8.6f, 1, ScreenPage.Bright, "", 7.8f);
            }
            p.Quads(c, "rule", rules, -.4f, ScreenPage.Label); p.Quads(c, "bars", ends, -.4f, ScreenPage.Dim);
            barFill = new ScreenPage.Strokes(p, c, "fills", bars.Count, -.25f, ScreenPage.Label); barMark = new ScreenPage.Strokes(p, c, "marks", bars.Count, -.6f, ScreenPage.Bright);
        }
        void DrawAirframe(bool words)
        {
            BlcGauge.Wing(systems.blcSet);     // the one picture both show, redrawn only when the percentage changes
            bool moved = false;
            foreach (var b in bars) { float v = b.value(); if (float.IsNaN(v) != float.IsNaN(b.shown) || Mathf.Abs(v - b.shown) > b.full * .002f) { b.shown = v; moved = true; } }
            if (moved)
            {
                barFill.Begin(); barMark.Begin(); float mid = (BarLeft + BarRight) / 2f;
                foreach (var b in bars)
                {
                    if (float.IsNaN(b.shown)) continue;
                    float from = b.negative != null ? mid : BarLeft, to = b.negative != null ? mid + Mathf.Clamp(b.shown / b.full, -1f, 1f) * (BarRight - mid) : BarLeft + Mathf.Clamp01(b.shown / b.full) * (BarRight - BarLeft);
                    barFill.Add(new Vector2(from, b.y), new Vector2(to, b.y), BarHeight - 1.6f);
                    barMark.Add(new Vector2(to, b.y - BarHeight / 2f - .8f), new Vector2(to, b.y + BarHeight / 2f + .8f), 1.1f);
                }
                barFill.End(); barMark.End();
            }
            if (!words) return;
            foreach (var b in bars)
            {
                int n = float.IsNaN(b.shown) ? 0 : Mathf.RoundToInt(Mathf.Abs(b.shown));
                left.Write(b.text, float.IsNaN(b.shown) ? "--" : b.negative == null ? Int(b.shown) + "%" : n == 0 ? "0\u00b0" : (b.shown < 0f ? b.negative : b.positive) + " " + Int(n) + "\u00b0", ScreenPage.Bright);
            }
            for (int i = 0; i < 3; i++)
            {
                int s = systems.GearLeg(Legs[i].index); if (s == legShown[i]) continue; legShown[i] = s;
                var colour = s == Systems.LegLost ? ScreenPage.Red : s == Systems.LegMoving ? ScreenPage.Amber : s == Systems.LegDown ? ScreenPage.Bright : ScreenPage.Label;
                left.Write(legText[i], s == Systems.LegLost ? "LOST" : s == Systems.LegMoving ? "MOVE" : s == Systems.LegDown ? "DOWN" : "UP", colour);
                left.Colour(legBox[i], s == Systems.LegUp ? ScreenPage.Dim : colour);
            }
        }

        // ================================================================ right: the navball
        const float Cy = 95f, R = 58f, PerDegree = R / 32f, TapePerDegree = 1.15f, TapeHalf = 58f;
        float Cx => right.W / 2f;
        ScreenPage.Segment ground; ScreenPage.Strokes ladder, amber; ScreenPage.Line[] tapeText; Vector2 sky = Vector2.down;
        ScreenPage.Line speedLine, machLine, alphaLine, altLine, climbLine, bankLine, headingLine;
        static readonly float[] BankTicks = { -60f, -45f, -30f, -20f, -10f, 0f, 10f, 20f, 30f, 45f, 60f };

        void BuildBall()
        {
            var p = right; var c = p.content; float cx = Cx;
            new ScreenPage.Segment(p, c, "sky", cx, Cy, R, -.15f, Sky).Set(Vector2.down, -R);
            ground = new ScreenPage.Segment(p, c, "ground", cx, Cy, R, -.3f, Ground);
            var rim = new ScreenPage.Strokes(p, c, "rim", 96, -.6f, ScreenPage.Label); rim.Begin();
            for (int i = 0; i < 72; i++) rim.Add(On(cx, R, i * 5f), On(cx, R, i * 5f + 5.2f), .7f);
            foreach (float b in BankTicks) rim.Add(On(cx, R + 1f, b), On(cx, R + (b % 30f == 0f ? 5f : 3.2f), b), .8f);
            rim.End();
            ladder = new ScreenPage.Strokes(p, c, "ladder", 300, -.45f, ScreenPage.Bright); amber = new ScreenPage.Strokes(p, c, "markers", 16, -.9f, ScreenPage.Amber);
            tapeText = new ScreenPage.Line[5]; for (int i = 0; i < tapeText.Length; i++) tapeText[i] = p.Label2(c, "tape number " + i, 9f, 6.4f, ScreenPage.Label, -.6f, 2);
            const float side = 40f; float rx = p.W - 7f - side;
            ScreenPage.Line Field(string label, float x, float y, float size, int align)
            {
                p.Text(c, label, x, y, side, 6.6f, align, ScreenPage.Label, label, 6.4f, -.8f); return p.Text(c, label + " value", x, y + 7.6f, side, size + 1f, align, ScreenPage.Bright, "--", size, -.8f);
            }
            speedLine = Field("SPEED", 7f, 26f, 9.6f, 0); machLine = Field("MACH", 7f, 129f, 8.8f, 0); alphaLine = Field("ALPHA", 7f, 150f, 8.8f, 0);
            altLine = Field("RADAR ALT", rx, 26f, 9.6f, 2); climbLine = Field("VERT SPD", rx, 129f, 8.8f, 2); bankLine = Field("BANK", rx, 150f, 8.8f, 2);
            headingLine = p.Text(c, "heading", cx - 11f, 20.5f, 22f, 8f, 1, ScreenPage.Bright, "000\u00b0", 8.2f, -1f, 4);
        }
        Vector2 On(float cx, float r, float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(cx + r * Mathf.Sin(a), Cy - r * Mathf.Cos(a)); }   // clockwise from the top
        static void Place(ScreenPage page, ScreenPage.Line l, Vector2 at, float turn, bool on)
        {
            if (l.t.gameObject.activeSelf != on) l.t.gameObject.SetActive(on);
            if (on) l.t.SetLocalPositionAndRotation(page.At(at.x, at.y, 0f), Quaternion.Euler(0f, 0f, turn));
        }

        void DrawBall(bool words)
        {
            var p = right; float cx = Cx; var centre = new Vector2(cx, Cy);
            var up = transform.InverseTransformDirection(Vector3.up); float pitch = Mathf.Asin(Mathf.Clamp(up.z, -1f, 1f)) * Mathf.Rad2Deg;
            var flat = new Vector2(up.x, -up.y);                   // page axes: y down
            if (flat.sqrMagnitude > 1e-4f) sky = flat.normalized;   // straight up or down: the last roll
            var along = new Vector2(-sky.y, sky.x);                // the horizon's right
            ground.Set(sky, Mathf.Clamp(-pitch * PerDegree, -R, R));

            ladder.Begin();
            for (int deg = -90; deg <= 90; deg += 5)
            {
                float d = (deg - pitch) * PerDegree; if (Mathf.Abs(d) > R - 5f) continue;
                var mid = centre + sky * d; float reach = Mathf.Sqrt(R * R - d * d) - 1f;
                if (deg == 0) { ladder.Add(mid - along * reach, mid + along * reach, 1f); continue; }
                bool ten = deg % 10 == 0; float half = Mathf.Min(ten ? 17f : 8f, reach), gap = ten ? 5f : 0f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var o = along * s;
                    if (deg > 0) ladder.Add(mid + o * gap, mid + o * half, .7f);
                    else for (float x = gap; x < half; x += 4f) ladder.Add(mid + o * x, mid + o * Mathf.Min(x + 2.6f, half), .7f);      // below the horizon: dashed
                    if (!ten || half < 16f || reach < 26f) continue;
                    ladder.Add(mid + o * half, mid + o * half + sky * (deg > 0 ? -2.4f : 2.4f), .7f);
                    ScreenPage.Digit(ladder, Mathf.Abs(deg) / 10, mid + o * (half + 5f) - along * 1.7f, along, sky); ScreenPage.Digit(ladder, 0, mid + o * (half + 5f) + along * 1.7f, along, sky);
                }
            }

            // heading tape
            var ahead = transform.forward; float heading = Mathf.Repeat(Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, 360f); int numbers = 0;
            for (int h = Mathf.CeilToInt((heading - TapeHalf / TapePerDegree) / 10f) * 10; h <= heading + TapeHalf / TapePerDegree; h += 10)
            {
                float x = cx + (h - heading) * TapePerDegree; int hh = ((h % 360) + 360) % 360; bool big = hh % 30 == 0;
                ladder.Add(new Vector2(x, big ? 13f : 14.6f), new Vector2(x, 17.4f), .7f);
                if (big && numbers < tapeText.Length && Mathf.Abs(x - cx) < TapeHalf - 4f) { p.Write(tapeText[numbers], Compass[hh / 30]); Place(p, tapeText[numbers++], new Vector2(x, 8.6f), 0f, true); }
            }
            for (; numbers < tapeText.Length; numbers++) Place(p, tapeText[numbers], centre, 0f, false);
            ladder.Add(new Vector2(cx - TapeHalf, 17.6f), new Vector2(cx + TapeHalf, 17.6f), .5f);
            ladder.End();

            // amber: the aircraft symbol, the sky pointer on the bank scale, the heading index, the flight path marker
            var v = body ? transform.InverseTransformDirection(body.velocity) : Vector3.zero; float speed = v.magnitude; bool flying = v.z > 15f;
            float alpha = flying ? Mathf.Atan2(-v.y, v.z) * Mathf.Rad2Deg : 0f, beta = flying ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg : 0f;
            amber.Begin();
            amber.Add(centre + new Vector2(-24f, 0), centre + new Vector2(-9f, 0), 1.5f); amber.Add(centre + new Vector2(9f, 0), centre + new Vector2(24f, 0), 1.5f);
            amber.Add(centre + new Vector2(-9f, -.75f), centre + new Vector2(-9f, 4f), 1.5f); amber.Add(centre + new Vector2(9f, -.75f), centre + new Vector2(9f, 4f), 1.5f);
            amber.Add(centre + new Vector2(-1f, 0), centre + new Vector2(1f, 0), 2f);
            Vector2 tip = centre + sky * (R - .8f), foot = centre + sky * (R - 5.5f);
            amber.Add(tip, foot + along * 2.8f, .9f); amber.Add(tip, foot - along * 2.8f, .9f); amber.Add(foot + along * 2.8f, foot - along * 2.8f, .9f);
            amber.Add(new Vector2(cx - 2f, 20.4f), new Vector2(cx, 18f), .9f); amber.Add(new Vector2(cx + 2f, 20.4f), new Vector2(cx, 18f), .9f);
            if (flying)
            {
                var f = Vector2.ClampMagnitude(new Vector2(beta, alpha) * PerDegree, R - 8f) + centre; const float q = 2.4f;
                amber.Add(f + new Vector2(-q, 0), f + new Vector2(0, -q), .8f); amber.Add(f + new Vector2(0, -q), f + new Vector2(q, 0), .8f);
                amber.Add(f + new Vector2(q, 0), f + new Vector2(0, q), .8f); amber.Add(f + new Vector2(0, q), f + new Vector2(-q, 0), .8f);
                amber.Add(f + new Vector2(-q, 0), f + new Vector2(-q - 3.4f, 0), .8f); amber.Add(f + new Vector2(q, 0), f + new Vector2(q + 3.4f, 0), .8f);
            }
            amber.End();
            if (!words) return;
            float shown = FastRead.Float(fSpeed, aircraft, speed), radar = FastRead.Float(fRadarAlt, aircraft, 0f), climb = body ? body.velocity.y : 0f;
            p.Write(speedLine, speedText != null ? speedText(shown) : Int(shown * 3.6f) + "km/h"); p.Write(altLine, altitudeText != null ? altitudeText(radar) : Int(radar) + "m");
            p.Write(climbLine, climbText != null ? climbText(climb) : climb.ToString("+0;-0;0", CultureInfo.InvariantCulture) + "m/s");
            p.Write(machLine, (shown / (soundSpeed != null ? soundSpeed(systems.SeaAltitude) : 340f)).ToString("0.00", CultureInfo.InvariantCulture));
            p.Write(alphaLine, flying ? alpha.ToString("0.0", CultureInfo.InvariantCulture) + "\u00b0" : "--");
            float bank = -Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg; int lean = Mathf.RoundToInt(Mathf.Abs(bank));
            p.Write(bankLine, lean == 0 ? "0\u00b0" : (bank > 0f ? "R " : "L ") + Int(lean) + "\u00b0");
            p.Write(headingLine, (Mathf.RoundToInt(heading) % 360).ToString("000", CultureInfo.InvariantCulture) + "\u00b0");
        }
        static readonly string[] Compass = { "N", "03", "06", "E", "12", "15", "S", "21", "24", "W", "30", "33" };
    }
}

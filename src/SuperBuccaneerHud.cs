// The SB-3's own HUD (1.3.8, pilot: "yes make it"). Our parameters pointed at the FS-12's two HUD prefabs, whose stall horn waits for 30 degrees; our wing's lift peaks at 16.
// Stock (0.35 IL): each aircraft's AircraftParameters name two HUD prefabs of its own, HUDExtras (flat HUD) and physicalHUDExtras (3D HUD), and Aircraft.SetupLocalPlayerAndUI makes
// both for the local pilot. At load, before any spawn, the plugin copies the FS-12's in the player's game, sets our numbers in the copies and names them in our parameters. Nothing of the
// game's is shipped, the FS-12's own HUD is not touched, and nothing is searched for in the scene. The A-55B's is A55BHud.cs.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    // On the root of both HUD prefabs, added at run time only. The fuel number waits for the tanks: they are filled at the end of the spawn, and the gauges read before that show 0% for a moment.
    [DefaultExecutionOrder(90)]   // after the game's gauges
    public sealed class HudExtras : MonoBehaviour
    {
        public Component fuelGauge, fuelReading;   // FuelGauge or PhysicalFuelGauge, and its number
        public bool physical;
        const float FuelWait = 3f;                 // s at most: then the number shows whatever it says
        float waited; FieldInfo fShown, fRead, fRatio; Func<float> level; PropertyInfo text;

        void Awake() => HideFuel(true);
        void HideFuel(bool hide)
        {
            if (!fuelReading) return;
            if (physical) { var r = fuelReading.GetComponent<MeshRenderer>(); if (r) r.forceRenderingOff = hide; }
            else { var c = fuelReading.GetComponent("CanvasRenderer"); if (c) c.GetType().GetMethod("SetAlpha").Invoke(c, new object[] { hide ? 0f : 1f }); }   // the UI module is not among our references
        }
        void LateUpdate()
        {
            bool done; try { done = FuelShown(); } catch (Exception) { done = true; }
            if (!done && (waited += Time.unscaledDeltaTime) < FuelWait) { HideFuel(true); return; }
            HideFuel(false); enabled = false;
        }
        // true once the number agrees with the tanks; until then the gauge is made to read again each frame
        bool FuelShown()
        {
            if (!fuelGauge || !fuelReading) return true;
            var gt = fuelGauge.GetType();
            if (level == null)
            {
                if (!(GameCompat.Fld(gt, "aircraft")?.GetValue(fuelGauge) is Component of) || !of) return false;   // the game has not set it up yet
                level = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), of, of.GetType().GetMethod("GetFuelLevel", Type.EmptyTypes));
                fRead = GameCompat.Fld(gt, physical ? "lastReadingTime" : "lastReading"); fRatio = physical ? GameCompat.Fld(gt, "lastFuelRatio") : null; fShown = physical ? GameCompat.Fld(gt, "lastFuelPercent") : null;
                text = fuelReading.GetType().GetProperty("text");
            }
            float now = level(); if (now <= 0f) return false;
            int shown = physical ? (int)fShown.GetValue(fuelGauge) : int.TryParse(((string)text.GetValue(fuelReading)).TrimEnd('%'), out int n) ? n : -1;
            if (Mathf.Abs(shown - now * 100f) <= 1f) return true;
            fRead.SetValue(fuelGauge, -100f); fRatio?.SetValue(fuelGauge, -1f);
            return false;
        }
    }

    // 1.3.10 (pilot: a 0-100 % scale, "should match the style [of the C-75's] but for a whole wing"): picture, words, scale and marker over the throttle reading, on the
    // place the pilot circled, drawn here. The pieces are copies of this HUD's own gear icon and throttle label, so they take the player's HUD colour. Shown while the scale is open.
    public sealed class BlcGauge : MonoBehaviour
    {
        public GameObject shown; public bool physical; public Transform marker; public Component words; public float span;   // span: the marker's travel
        PropertyInfo text; int percent = -1; float closedAt = float.NegativeInfinity;
        const float Linger = 5f;   // s it stays after closing, so the lids are seen to shut (the C-75's fades as late)

        void OnEnable() => Show();
        void LateUpdate() => Show();
        void Show()
        {
            float set = Systems.HudBlc; bool open = set > .005f; if (open) closedAt = Time.time;
            bool on = physical == Systems.Hud3D && (open || Time.time - closedAt < Linger); if (shown.activeSelf != on) shown.SetActive(on);
            int now = Mathf.RoundToInt(set * 100f); if (!on || now == percent) return;
            percent = now; var at = marker.localPosition; at.x = (set - .5f) * span; marker.localPosition = at; Wing(now / 100f);
            if (words) (text ?? (text = words.GetType().GetProperty("text"))).SetValue(words, "BLC " + now + "%");
        }

        // The picture (pilot, 2026-12-25): wing and flap from the side, a lid at the front of each that slides back under the skin with the setting, and dashed air from under
        // each lid along the skin, longer the higher the setting. Lengths in picture widths. Redrawn into one texture when the percentage changes.
        const int W = 256, H = 104;
        const float Ox = .02f, Oy = .205f, Main = .62f, FlapSize = .35f, FlapDeg = -40f, Edge = .0065f, Fill = .133f, EdgeInk = .63f;
        const float LidDepth = .017f, Lift = .040f, Head = .066f, Thin = .0070f, Dash = .036f, Step = .064f, Shortest = .32f;
        sealed class Skin   // an upper surface, front to back, by the length along it
        {
            public Vector2[] p; public float[] w; public float lid, gap;   // where its slit starts, and how long it is
            public float Length => w[w.Length - 1];
            public Vector2 At(float s) { int i = 1; while (i < w.Length - 1 && w[i] < s) i++; return Vector2.LerpUnclamped(p[i - 1], p[i], Mathf.Clamp01((s - w[i - 1]) / (w[i] - w[i - 1]))); }
            public Vector2 Up(float s) { var d = (At(Mathf.Min(s + .03f, Length)) - At(Mathf.Max(s - .03f, 0f))).normalized; return new Vector2(-d.y, d.x); }
        }
        static Skin[] skins; static float[] still; static Texture2D wing, scale, point; static int drawnAt = -1;

        // a NACA four-digit section, chord 1: upper and lower line
        static (Vector2[] up, Vector2[] low) Section(float thick, float camber, float at)
        {
            const int n = 48; var u = new Vector2[n]; var l = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float x = (1f - Mathf.Cos(Mathf.PI * i / (n - 1))) / 2f, y = 5f * thick * (.2969f * Mathf.Sqrt(x) - .126f * x - .3516f * x * x + .2843f * x * x * x - .1036f * x * x * x * x);
                float c = x < at ? camber / (at * at) * (2f * at * x - x * x) : camber / ((1f - at) * (1f - at)) * (1f - 2f * at + 2f * at * x - x * x); u[i] = new Vector2(x, c + y); l[i] = new Vector2(x, c - y);
            }
            return (u, l);
        }
        static Vector2[] CutAt(Vector2[] p, float x)
        {
            var r = new List<Vector2>(); int i = 0; for (; i < p.Length && p[i].x < x; i++) r.Add(p[i]);
            r.Add(Vector2.Lerp(p[i - 1], p[i], (x - p[i - 1].x) / (p[i].x - p[i - 1].x))); return r.ToArray();
        }
        // wing and flap with their slits left out of the outline: the part of the picture that never changes. The flap's round nose lies in the end of
        // the wing: its top is where the wing's skin ends, so the upper skin runs on without a step, and one line parts the two.
        static void Prepare()
        {
            var origin = new Vector2(Ox, Oy); var main = Section(.12f, .045f, .4f); Vector2[] Move(Vector2[] p) => Array.ConvertAll(p, x => x + origin);
            Vector2[] up = Move(CutAt(main.up, Main)); var below = CutAt(main.low, Main); float round = (up[up.Length - 1].y - below[below.Length - 1].y - Oy) / 2f; var hinge = up[up.Length - 1] - new Vector2(0f, round);
            Vector2 Nose(float deg) => hinge + round * new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
            Vector2 aft = new Vector2(Mathf.Cos(FlapDeg * Mathf.Deg2Rad), Mathf.Sin(FlapDeg * Mathf.Deg2Rad)), tail = hinge + aft * FlapSize;
            IEnumerable<Vector2> Arc(float from, float to) { for (int i = 0; i <= 16; i++) yield return Nose(Mathf.Lerp(from, to, i / 16f)); }
            IEnumerable<Vector2> Side(Vector2 from, float reach) { var c = from + aft * (FlapSize * reach); for (int i = 1; i <= 24; i++) { float q = i / 24f; yield return (1 - q) * (1 - q) * from + 2 * q * (1 - q) * c + q * q * tail; } }
            // the flap's lower side leaves the nose here, and comes out of the wing where it passes the wing's lower skin
            var leave = Nose(270f + FlapDeg); float floor = hinge.y - round; var meet = leave + aft * ((floor - leave.y) / aft.y);
            var low = Move(CutAt(main.low, meet.x - Ox)); low[low.Length - 1] = meet;
            var joint = new List<Vector2>(Arc(90f, 270f + FlapDeg)) { meet }; var flapTop = new List<Vector2>(Arc(90f, 90f + FlapDeg)); flapTop.AddRange(Side(Nose(90f + FlapDeg), .55f));
            var flapLow = new List<Vector2> { leave }; flapLow.AddRange(Side(leave, .30f)); var parts = new[] { (top: up, under: low), (top: flapTop.ToArray(), under: flapLow.ToArray()) };
            still = new float[W * H]; skins = new Skin[2];
            for (int k = 0; k < 2; k++)
            {
                var top = parts[k].top; var under = parts[k].under; var s = skins[k] = new Skin { p = top, w = new float[top.Length], lid = k == 0 ? .050f : .034f, gap = k == 0 ? .105f : .090f };
                for (int i = 1; i < top.Length; i++) s.w[i] = s.w[i - 1] + (top[i] - top[i - 1]).magnitude;
                var outline = new List<Vector2>(top); if (k == 0) outline.AddRange(joint); for (int i = under.Length - 1; i >= 0; i--) outline.Add(under[i]); if (k == 1) for (int i = joint.Count - 2; i >= 0; i--) outline.Add(joint[i]);
                Shape(still, outline.ToArray(), Fill);
                float from = s.lid, to = s.lid + s.gap; const int n = 60;
                for (int i = 0; i < n; i++) { Stroke(still, s.At(from * i / n), s.At(from * (i + 1) / n), Edge, EdgeInk); Stroke(still, s.At(Mathf.Lerp(to, s.Length, i / (float)n)), s.At(Mathf.Lerp(to, s.Length, (i + 1f) / n)), Edge, EdgeInk); }
                for (int i = 1; i < under.Length; i++) Stroke(still, under[i - 1], under[i], Edge, EdgeInk);
            }
            for (int i = 1; i < joint.Count; i++) Stroke(still, joint[i - 1], joint[i], Edge * .8f, EdgeInk * .8f);
        }
        /// <summary>The picture at a setting of 0 to 1.</summary>
        public static Texture2D Wing(float set)
        {
            int now = Mathf.RoundToInt(set * 100f); if (wing && now == drawnAt) return wing;
            if (!wing) wing = Blank("SB3_BLC_Wing", W, H);
            Put(wing, Ink(now / 100f)); drawnAt = now; return wing;
        }
        static float[] Ink(float open)
        {
            if (skins == null) Prepare();
            var v = (float[])still.Clone();
            foreach (var s in skins)
            {
                float from = s.lid + s.gap * open, depth = LidDepth * Mathf.Clamp01(open * 5f);     // drops under the skin first, then slides back
                Vector2 Lid(int i) { float at = from + s.gap * i / 12f; return s.At(at) - s.Up(at) * depth; }
                for (int i = 0; i < 12; i++) Stroke(v, Lid(i), Lid(i + 1), Edge * 1.35f, 1f);
                if (open > 0f) Blow(v, s, open);
            }
            return v;
        }
        static void Blow(float[] v, Skin s, float open)
        {
            const int n = 90; float s0 = s.lid + .70f * s.gap, s1 = .985f * s.Length; var way = new Skin { p = new Vector2[n], w = new float[n] };
            for (int i = 0; i < n; i++)
            {
                float at = Mathf.Lerp(s0, s1, i / (n - 1f)); way.p[i] = s.At(at) + s.Up(at) * (Lift * Mathf.Sin(Mathf.Clamp01((at - s0) / .13f) * Mathf.PI / 2f));
                if (i > 0) way.w[i] = way.w[i - 1] + (way.p[i] - way.p[i - 1]).magnitude;
            }
            float end = way.Length * Mathf.Lerp(Shortest, 1f, open), body = end - Head * .8f;
            for (float d = 0f; d < body - .012f; d += Step) { float stop = Mathf.Min(d + Dash, body - .004f); for (int i = 0; i < 4; i++) Stroke(v, way.At(Mathf.Lerp(d, stop, i / 4f)), way.At(Mathf.Lerp(d, stop, (i + 1) / 4f)), Thin, 1f); }
            var tip = way.At(end); var back = (way.At(end - Head) - tip).normalized * Head; var side = new Vector2(-back.y, back.x) * .58f;
            Shape(v, new[] { tip, tip + back + side, tip + back * .8f, tip + back - side }, 1f);
        }
        // ink only over the pixels a piece can touch: a whole redraw is well under a millisecond
        static void Stroke(float[] v, Vector2 a, Vector2 b, float half, float ink) => Over(v, Vector2.Min(a, b), Vector2.Max(a, b), half, p => ink * Line(p, a, b, half, 1f / W));
        static void Shape(float[] v, Vector2[] s, float ink) { Vector2 lo = s[0], hi = s[0]; foreach (var q in s) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); } Over(v, lo, hi, 0f, p => ink * Inside(p, s, 1f / W)); }
        static void Over(float[] v, Vector2 lo, Vector2 hi, float half, Func<Vector2, float> ink)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt((lo.x - half) * W) - 1), x1 = Mathf.Min(W - 1, Mathf.CeilToInt((hi.x + half) * W) + 1), y0 = Mathf.Max(0, Mathf.FloorToInt((lo.y - half) * W) - 1), y1 = Mathf.Min(H - 1, Mathf.CeilToInt((hi.y + half) * W) + 1);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float i = ink(new Vector2((x + .5f) / W, (y + .5f) / W)); if (i > v[y * W + x]) v[y * W + x] = i; }
        }        // four times as wide as high; heights in widths
        public static Texture2D Scale() => scale ? scale : scale = Draw("SB3_BLC_Scale", 256, 64, (p, px) => Mathf.Max(Mathf.Max(Line(p, new Vector2(.02f, .10f), new Vector2(.98f, .10f), .009f, px), Line(p, new Vector2(.02f, .10f), new Vector2(.02f, .18f), .009f, px)),
            Mathf.Max(Line(p, new Vector2(.98f, .10f), new Vector2(.98f, .18f), .009f, px), Line(p, new Vector2(.5f, .10f), new Vector2(.5f, .15f), .009f, px))));
        public static Texture2D Point() => point ? point : point = Draw("SB3_BLC_Marker", 32, 32, (p, px) => Inside(p, P(.5f, .92f, .95f, .12f, .05f, .12f), px));

        static Vector2[] P(params float[] v) { var p = new Vector2[v.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new Vector2(v[2 * i], v[2 * i + 1]); return p; }
        static Texture2D Draw(string name, int w, int h, Func<Vector2, float, float> ink)
        {
            var v = new float[w * h]; for (int i = 0; i < v.Length; i++) v[i] = ink(new Vector2((i % w + .5f) / w, (i / w + .5f) / w), 1f / w);
            var t = Blank(name, w, h); Put(t, v); return t;
        }
        static Texture2D Blank(string name, int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
        static void Put(Texture2D t, float[] v)
        {
            var px = new Color32[v.Length];   // light on black with the same alpha, so it is right on an additive and on a blending HUD material
            for (int i = 0; i < px.Length; i++) { byte b = (byte)(255f * Mathf.Clamp01(v[i])); px[i] = new Color32(b, b, b, b); }
            t.SetPixels32(px); t.Apply(true);
        }        static float Line(Vector2 p, Vector2 a, Vector2 b, float half, float px) => Mathf.Clamp01((half - Away(p, a, b)) / px + .5f);
        static float Away(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; return (p - a - Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude) * d).magnitude; }
        static float Inside(Vector2 p, Vector2[] s, float px)
        {
            bool within = false; float away = 9f;
            for (int i = 0, j = s.Length - 1; i < s.Length; j = i++) { away = Mathf.Min(away, Away(p, s[j], s[i])); if (s[i].y > p.y != s[j].y > p.y && p.x < (s[j].x - s[i].x) * (p.y - s[i].y) / (s[j].y - s[i].y) + s[i].x) within = !within; }
            return Mathf.Clamp01((within ? away : -away) / px + .5f);
        }

        /// <summary>Adds the gauge to one of our HUD copies; false if that HUD has no gear icon to copy.</summary>
        public static bool Add(GameObject hud, bool physical)
        {
            Transform Find(string n) { foreach (var t in hud.GetComponentsInChildren<Transform>(true)) if (string.Equals(t.name, n, StringComparison.OrdinalIgnoreCase) && t.gameObject.activeSelf) return t; return null; }
            var gear = Find("GearIcon"); if (!gear || !(physical ? gear.GetComponent<MeshRenderer>() : gear.GetComponent("Image"))) return false;
            float unit = physical ? 8f : 100f;                      // the picture's width: 3D HUD units, or canvas units
            var root = new GameObject("BLC gauge"); root.transform.SetParent(hud.transform, false);
            var all = new GameObject("shown"); if (!physical) { root.AddComponent<RectTransform>(); all.AddComponent<RectTransform>(); }
            all.transform.SetParent(root.transform, false); root.transform.localPosition = physical ? new Vector3(39.5f, 15.1f, 0f) : new Vector3(458f, 175f, 0f);
            Transform Piece(string name, Texture2D picture, Vector2 at, Vector2 size)
            {
                var go = Instantiate(gear.gameObject, all.transform, false); go.name = name;
                for (int i = go.transform.childCount - 1; i >= 0; i--) DestroyImmediate(go.transform.GetChild(i).gameObject);
                if (physical)
                {
                    go.transform.localScale = new Vector3(size.x * unit, size.y * unit, 1f); go.transform.localRotation = Quaternion.identity;
                    var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = new Material(r.sharedMaterial) { name = picture.name }; r.sharedMaterial.SetTexture("_BaseMap", picture);
                }
                else
                {
                    var rect = (RectTransform)go.transform; rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.sizeDelta = size * unit; rect.localScale = Vector3.one;
                    var image = go.GetComponent("Image"); image.GetType().GetProperty("sprite").SetValue(image, Sprite.Create(picture, new Rect(0, 0, picture.width, picture.height), new Vector2(.5f, .5f)));
                }
                go.transform.localPosition = at * unit; return go.transform;
            }
            var gauge = root.AddComponent<BlcGauge>(); gauge.shown = all; gauge.physical = physical; gauge.span = .96f * unit;
            Piece("wing", Wing(0f), Vector2.zero, new Vector2(1f, H / (float)W)); Piece("scale", Scale(), new Vector2(0f, -.2175f), new Vector2(1f, .25f)); gauge.marker = Piece("marker", Point(), new Vector2(0f, -.29f), new Vector2(.085f, .085f));
            var label = Find(physical ? "ThrottleLabelText" : "throttleLabel"); var tmp = label ? label.GetComponent(physical ? "TextMeshPro" : "TextMeshProUGUI") : null;
            if (tmp)
            {
                var go = Instantiate(label.gameObject, all.transform, false); go.name = "words"; gauge.words = go.GetComponent(tmp.GetType());
                if (go.transform is RectTransform rect) { rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); }
                go.transform.localPosition = new Vector3(0f, .27f * unit, 0f);
                var align = tmp.GetType().GetProperty("alignment"); align?.SetValue(gauge.words, Enum.Parse(align.PropertyType, "Center"));
            }
            return true;
        }
    }
    // Overspeed warning from Mach 1.02 at sea level (pilot, 2026-12-28). The game's speed gauge flashes OVERSPEED, turns red and speaks while the speed is over its overspeedThreshold
    // (the FS-12's: 580 m/s at any height). As on the A-55B (A55BOverspeed.cs) ours is an air pressure, so in thinner air the limit is higher. Over it the cockpit view shakes as the A-55B's
    // (pilot, 2026-12-28), through the game's own Aircraft.ShakeAircraft: nothing pushes or slows the plane.
    public sealed class OverspeedLimit : MonoBehaviour
    {
        public const float Sea = 1.02f * 340f, SeaDensity = 1.225f;   // m/s and kg/m3: the game's own sea level air (LevelInfo)
        public Component gauge; public bool physical;                 // SpeedGauge or PhysicalSpeedGauge
        FieldInfo limit, of, density, speed; Component aircraft; Action<float, float> shake;
        public static float At(float airDensity) => Sea * Mathf.Sqrt(SeaDensity / Mathf.Clamp(airDensity, .01f, SeaDensity));
        void LateUpdate()
        {
            if (limit == null) { limit = GameCompat.Fld(gauge.GetType(), "overspeedThreshold"); of = GameCompat.Fld(gauge.GetType(), "aircraft"); }
            if (!aircraft)
            {
                aircraft = of.GetValue(gauge) as Component; if (!aircraft) return;   // not set up yet
                var t = aircraft.GetType(); density = GameCompat.Fld(t, "airDensity"); speed = GameCompat.Fld(t, "speed");
                var m = t.GetMethod("ShakeAircraft", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(float), typeof(float) }, null);
                if (m != null) shake = (Action<float, float>)Delegate.CreateDelegate(typeof(Action<float, float>), aircraft, m); else Debug.LogWarning("[Buccaneer] overspeed: no ShakeAircraft in this game version, so no shake.");
            }
            FastWrite.Float(limit, gauge, At(FastRead.Float(density, aircraft, SeaDensity)));
            AimCircle.Step(aircraft);      // on both HUDs, for the local pilot only
        }
        // both HUDs stay loaded, so only the one in use shakes the view
        void FixedUpdate()
        {
            if (!aircraft || shake == null || physical != Systems.Hud3D) return;
            var s = Shake(FastRead.Float(speed, aircraft, 0f), At(FastRead.Float(density, aircraft, SeaDensity))); if (s.y > 0f) shake(s.x * Time.fixedDeltaTime, s.y * Time.fixedDeltaTime);
        }
        /// <summary>Slow and fast shake to add each second: the A-55B's strengths, full at 10 % over, times how fast the game lets each fade.</summary>
        public static Vector2 Shake(float speed, float limit) { float over = Mathf.Clamp01((speed / limit - 1f) / .1f); return speed <= limit ? Vector2.zero : new Vector2(Mathf.Lerp(.06f, .35f, over) * 5f, Mathf.Lerp(.3f, .9f, over) * 4f); }
        /// <summary>Puts the limit on one of our HUD copies; false if it has no such gauge.</summary>
        public static bool Add(GameObject hud, string type, bool physical)
        {
            var t = Type.GetType(type + ", Assembly-CSharp"); var gauge = t != null ? hud.GetComponentInChildren(t, true) : null;
            if (!gauge || GameCompat.Fld(t, "overspeedThreshold") == null || GameCompat.Fld(t, "aircraft") == null) return false;
            GameCompat.Fld(t, "overspeedThreshold").SetValue(gauge, Sea); var own = hud.AddComponent<OverspeedLimit>(); own.gauge = gauge; own.physical = physical; return true;
        }
    }
    public static class OwnHud
    {
        // one line per HUD: the parameters' field, the angle-of-attack display's, the landing indexer's, the fuel gauge's and the speed gauge's types, 3D or flat
        static readonly (string field, string aoa, string indexer, string fuel, string speed, bool physical)[] Kinds =
        {
            ("HUDExtras", "AoADisplay", "AoAIndexer", "FuelGauge", "SpeedGauge", false),
            ("physicalHUDExtras", "NuclearOption.PhysicalHUD.PhysicalAoADisplay", "NuclearOption.PhysicalHUD.PhysicalAoAIndexer", "NuclearOption.PhysicalHUD.PhysicalFuelGauge", "NuclearOption.PhysicalHUD.PhysicalSpeedGauge", true),
        };
        public const float StallDeg = 17f;   // horn, flashing STALL and the number's red end: just past the wing's peak (16), so hard turns up to it stay quiet

        static Transform holder;   // inactive, so nothing in it wakes or draws; kept through scene changes
        static readonly Dictionary<GameObject, GameObject> made = new Dictionary<GameObject, GameObject>();   // stock prefab -> ours

        /// <summary>Names our own HUD prefabs in the SB-3's parameters; true when nothing is left to do. A plugin job, before any spawn.</summary>
        internal static bool GiveOwn()
        {
            if (!GameCompat.FillPhysicalHudExtras()) return false;   // finds the 3D HUD to copy, by our flat one: so before either is replaced
            var parameters = GameCompat.OwnParameters(); if (!parameters) return false;
            bool all = true;
            foreach (var k in Kinds)
            {
                var field = GameCompat.Fld(parameters.GetType(), k.field); if (field == null) continue;   // not in this game version
                var stock = field.GetValue(parameters) as GameObject;
                if (!stock) { all &= k.physical; continue; }      // flat: not patched in yet; 3D: none found (logged there)
                if (stock.GetComponent<HudExtras>()) continue;
                if (!made.TryGetValue(stock, out var ours) || !ours) made[stock] = ours = Make(stock, k.physical);
                field.SetValue(parameters, ours);
            }
            return all;
        }

        /// <summary>Our prefab of one kind, from the stock extras.</summary>
        public static GameObject Make(GameObject stock, bool physical)
        {
            var kind = Kinds[physical ? 1 : 0];
            if (!holder)
            {
                var h = new GameObject("SB-3 HUD prefabs"); h.SetActive(false); holder = h.transform;
                if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(h);
            }
            var ours = UnityEngine.Object.Instantiate(stock, holder, false);
            ours.name = physical ? "SB3_PhysicalHUDExtras" : "SB3_HUDExtras";
            var mark = ours.AddComponent<HudExtras>(); mark.physical = physical;
            var fuel = Type.GetType(kind.fuel + ", Assembly-CSharp"); mark.fuelGauge = fuel != null ? ours.GetComponentInChildren(fuel, true) : null;
            if (mark.fuelGauge) mark.fuelReading = GameCompat.Fld(fuel, "fuelReading")?.GetValue(mark.fuelGauge) as Component;
            var aoa = Type.GetType(kind.aoa + ", Assembly-CSharp"); int set = 0;
            if (aoa != null) foreach (var a in ours.GetComponentsInChildren(aoa, true)) foreach (var n in new[] { "hornThreshold", "gradientMax" })
                if (GameCompat.Fld(aoa, n) is FieldInfo f && f.FieldType == typeof(float)) { f.SetValue(a, StallDeg); set++; }
            if (set == 0) Debug.LogWarning("[Buccaneer] own HUD: no stall horn in " + stock.name + ", it keeps the stock angle.");
            // no landing indexer on our HUD (pilot, 2026-12-25), and none left switched off: the game shows a flat part whenever its 3D twin is off, and the indexer hides
            // and shows the fuel gauge, so the flat one brought a second fuel gauge up. The lamps on the windscreen frame then use the FS-12's angles (Systems.AoaTarget).
            var indexer = Type.GetType(kind.indexer + ", Assembly-CSharp"); if (indexer != null) foreach (var i in ours.GetComponentsInChildren(indexer, true)) UnityEngine.Object.DestroyImmediate(i.gameObject);
            if (!OverspeedLimit.Add(ours, kind.speed, physical)) Debug.LogWarning("[Buccaneer] own HUD: no speed gauge in " + stock.name + ", so the stock overspeed warning.");
            if (!BlcGauge.Add(ours, physical)) Debug.LogWarning("[Buccaneer] own HUD: no gear icon in " + stock.name + ", so no BLC gauge.");
            return ours;
        }
    }
}
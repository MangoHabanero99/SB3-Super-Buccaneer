// The master screen (pilot, 2026-12-21: "Redo the top screen layout to match the new display look and sharpness"; "Copy the style of
// the detail layout with weapon info we did for the A-55B and make the Engine L | R sit right and left of each other at the bottom
// right of the screen"). A page over the glass in the telemetry screen's green on black (SuperBuccaneerScreenPage.cs), 610 x 220 mm:
//   left     the game's own radar picture (cone, sweep and contacts stay the game's); its frame, rings, ranges and keys are drawn here
//   middle   clock, fuel and throttle bars (amber line: reheat), heat gauge, mass, thrust to weight
//   right, below the engines    STORES: the aircraft in plan in its damage sections (SuperBuccaneerPlanSections.cs, coloured by hit points at the skin
//            stages: dim green, amber, red; only an outline once a section is gone), with a numbered square a station (green loaded, amber used up, dim nothing), and a box a
//            station: number and name over its store and rounds; the outer left and right pylons load separately, so each has its own,
//            side by side in one row
//   right, at the top    ENGINE L | ENGINE R side by side: thrust, RPM, state (pilot, 2026-12-21: "move engine info to the top actually and the stores below it")
// While a camera picture is on (the game draws it over the left and middle) those two parts hide; under the game's blue screen the
// whole page hides. Values come from the game's own panels, which stay on the tac screen, invisible: StatusGauges. The engines are read
// themselves: the game's EngineTelemetry finds them by a damageable part of the name engine_L / engine_R, which the SB-3 has not had since 1.3.9.
// Drawn only while the pilot looks from this cockpit. Serialized fields: Unity objects and Unity structs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class MasterScreen : MonoBehaviour
    {
        public Transform anchor;                        // the glass's centre, just over it: +x the reader's right, +y up, +z into the dash
        public Vector2 size = new Vector2(.610f, .220f);    // metres
        public Vector2 millimetresPerPixel = new Vector2(.5955f, .6066f);    // the game's 1024-wide canvas on this glass
        public Vector2 canvasOrigin;                    // that canvas's top-left corner on the glass (mm from the glass's own)
        public Renderer screen;                         // the glass (the game puts its blue screen on it)
        public Material lineMaterial, textMaterial;
        public Systems systems;
        public Component aircraft;                      // Aircraft
        public Component[] engines = new Component[0];  // Turbojet, left then right

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float TextEvery = .05f, StoresEvery = .05f;      // pilot, 2026-12-21: "increase the refresh rate of the stores and thrust / RPM indicator"
        const float MidLeft = 266f, MidRight = 374f, RightLeft = 381f;      // the middle and right parts (mm)

        // a square a station: hardpoint set (0 bay, 1 inner, 2 middle, 3 outer left, 4 outer right), x and y on the plan (m; x + = port)
        static readonly Vector3[] Marks =
        {
            new Vector3(0, 0, -.6f), new Vector3(1, 2.92f, -1.3f), new Vector3(1, -2.92f, -1.3f), new Vector3(2, 4.5f, 0f), new Vector3(2, -4.5f, 0f), new Vector3(3, 5.8f, 1.2f), new Vector3(4, -5.8f, 1.2f),
        };
        static readonly string[] Keys = { "NAV", "RESET", "VIEW", "CNTR" };

        // what the page shows; Read fills it
        float fuel, throttle, heat; string clock = "--:--:--", mass = "--", twr = "--";
        readonly float[] thrust = new float[2], thrustShare = new float[2], rpm = new float[2]; readonly string[] state = { "--", "--" };
        sealed class Station { public string name, store = "EMPTY"; public int rounds; public bool mounted, counted, beside, lost; public int set, shown = int.MinValue; public string shownStore; public ScreenPage.Line title, load; public ScreenPage.Paint box; }
        readonly List<Station> stations = new List<Station>(); int[] stationOf = new int[0];

        ScreenPage page; BootTerminal boot; Transform radarPart, midPart; bool built, failed, found, blue; float nextText, nextStores, nextFind, firstFind = -1f;
        ScreenPage.Strokes levels, burn, heatArc; GameObject milWord; readonly ScreenPage.Strokes[] engineArc = new ScreenPage.Strokes[2]; readonly ScreenPage.Paint[] engineBox = new ScreenPage.Paint[2];
        ScreenPage.Paint[] marks;
        ScreenPage.Line clockText, fuelText, throttleText, heatText, massText, twrText; readonly ScreenPage.Line[] thrustText = new ScreenPage.Line[2], rpmText = new ScreenPage.Line[2], stateText = new ScreenPage.Line[2];

        void OnDestroy() { page?.Destroy(); }

        void LateUpdate()
        {
            if (failed || !anchor || !systems || !aircraft) return;
            bool on = systems.CockpitViewed;
            if (!built)
            {
                if (!on) return;
                try { Build(); } catch (Exception e) { failed = true; page?.root.gameObject.SetActive(false); Debug.LogWarning("[Buccaneer] master screen not built: " + e.Message); return; }
            }
            bool words = Time.time >= nextText; if (words) { nextText = Time.time + TextEvery; blue = BlueScreen(); }
            on &= !blue;
            if (page.root.gameObject.activeSelf != on) { page.root.gameObject.SetActive(on); nextStores = 0f; }
            if (!on) return;
            if (boot.Step(systems.BootSeconds)) return;
            if (!found && Time.time >= nextFind) { nextFind = Time.time + .5f; FindPanels(); }
            bool camera = (targetCam && targetCam.activeInHierarchy) || (landingCam && landingCam.activeInHierarchy);
            if (radarPart.gameObject.activeSelf == camera) { radarPart.gameObject.SetActive(!camera); midPart.gameObject.SetActive(!camera); }
            ReadLevels(words);
            CockpitColour.Poll(aircraft); if (words) DrawDamage(false);
            if (Time.time >= nextStores) { nextStores = Time.time + StoresEvery; ReadStores(); DrawStores(); }
            Draw(words);
        }

        // ================================================================ the game's values
        GameObject targetCam, landingCam; object throttleInputs, irSource; FieldInfo fThrottle, fHeat; Func<float> fuelLevel; readonly Func<float>[] fullThrust = new Func<float>[2], nowThrust = new Func<float>[2], nowRpm = new Func<float>[2]; FieldInfo fOperable, fCondition;
        Func<string> readClock, readMass, readTwr;
        Material blueScreen; Component manager; IList sets; FieldInfo fMount, fMountWeapon, fHardpoints, fIndex, fInfo, fShort, fMountName, fAmmo; IDictionary weaponsAt;

        static FieldInfo Up(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { var f = t.GetField(name, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }
        static object Get(object o, string name) => o == null ? null : Up(o.GetType(), name)?.GetValue(o);
        static Func<string> Reader(object label)      // a TextMeshPro label's words
        {
            if (!(label is Component c) || !c) return null;
            var m = c.GetType().GetProperty("text")?.GetGetMethod(); return m != null ? (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), c, m) : null;
        }
        static T Call<T>(object target, string name) where T : Delegate
        {
            var m = target?.GetType().GetMethod(name, Any, null, Type.EmptyTypes, null);
            try { return m != null ? (T)Delegate.CreateDelegate(typeof(T), target, m) : null; } catch (Exception) { return null; }
        }

        // our tac screen is made by the game's Cockpit at the spawn; this page may come first
        void FindPanels()
        {
            var tac = GameCompat.TacScreen(aircraft); if (!tac) return;
            found = true; if (firstFind < 0f) firstFind = Time.time;
            targetCam = Get(tac, "targetCamDisplay") as GameObject; landingCam = Get(tac, "landingCamDisplay") as GameObject; readClock = Reader(Get(tac, "timeDisplay"));
            foreach (var c in tac.GetComponentsInChildren<Component>(true))
            {
                if (!c) continue;
                string kind = c.GetType().Name;
                if (kind == "StatusGauges")
                {
                    irSource = Get(c, "irSource"); if (irSource != null) fHeat = Up(irSource.GetType(), "intensity");
                    readMass = Reader(Get(c, "massValue")); readTwr = Reader(Get(c, "twrValue"));
                }
                // the radar's own frame, rings and numbers: drawn sharp here instead
                else if (kind == "Image" && (c.name == "Border" || c.name == "center") && c is Behaviour image) image.enabled = false;
                else if (c.name.StartsWith("range", StringComparison.Ordinal) && kind == "TextMeshProUGUI" && c is Behaviour label) label.enabled = false;
            }
            if (irSource == null || fHeat == null) { found = false; if (Time.time - firstFind > 20f) nextFind = Time.time + 5f; }     // the panel had not met the aircraft yet: look again, less often after 20 s
        }
        bool BlueScreen()
        {
            if (!screen) return false;
            if (!blueScreen) { var t = aircraft.GetType().Assembly.GetType("GameAssets"); var i = t?.GetProperty("i", Any)?.GetValue(null) ?? t?.GetField("i", Any)?.GetValue(null); blueScreen = Get(i, "BSOD") as Material; if (!blueScreen) return false; bluePicture = blueScreen.mainTexture; }
            var now = screen.sharedMaterial; return now && (now == blueScreen || (bluePicture && now.shader == blueScreen.shader && now.HasProperty("_MainTex") && now.mainTexture == bluePicture) || now.name.StartsWith(blueScreen.name, StringComparison.Ordinal));
        }
        Texture bluePicture;

        void ReadLevels(bool words)
        {
            if (fuelLevel != null) fuel = fuelLevel();
            throttle = FastRead.Float(fThrottle, throttleInputs, throttle); heat = FastRead.Float(fHeat, irSource, heat);
            if (!words) return;
            if (readClock != null) clock = readClock(); if (readMass != null) mass = readMass(); if (readTwr != null) twr = readTwr();
            for (int e = 0; e < 2; e++)
            {
                var jet = e < engines.Length ? engines[e] : null; bool there = jet && nowThrust[e] != null && nowRpm[e] != null;
                thrust[e] = there ? nowThrust[e]() / 1000f : 0f; rpm[e] = there ? nowRpm[e]() : 0f;
                state[e] = !there || !FastRead.Bool(fOperable, jet) ? "INOPERABLE" : FastRead.Float(fCondition, jet, 1f) < 1f ? "FAULT" : "NOMINAL";      // the game's words
                float full = fullThrust[e] != null && jet ? fullThrust[e]() / 1000f : 0f; if (full > 1f) fullKn[e] = Mathf.Max(fullKn[e], full);
                thrustShare[e] = Mathf.Clamp01(thrust[e] / fullKn[e]);
            }
        }
        readonly float[] fullKn = { 80f, 80f };

        // stations: one a hardpoint set, in the game's order. The outer left and right pylons can carry different stores (pilot, 2026-12-21:
        // "ensure the outer wing pylons is split for L/R pylons since they can be split"): the right one sits beside the left one
        void BindStores()
        {
            manager = Get(aircraft, "weaponManager") as Component; sets = manager ? Get(manager, "hardpointSets") as IList : null; int n = sets?.Count ?? 0; stationOf = new int[n]; stations.Clear();
            for (int i = 0; i < n; i++)
            {
                bool beside = i > 0 && !stations[i - 1].beside && Get(sets[i], "SymmetryWithPrev") is bool b && b; string name = Get(sets[i], "name") as string ?? "STATION";
                if (name == "Tail Hook") continue;      // the last set; not a weapon station
                stations.Add(new Station { set = i, name = name, beside = beside }); stationOf[i] = i;
                if (beside) foreach (int k in new[] { i - 1, i }) stations[k].name = stations[k].name.Replace(" Wing Pylon", "");      // half a row wide
            }
        }
        FieldInfo fPart; bool Gone(object point) { if (fPart == null) fPart = Up(point.GetType(), "part"); return systems.SectionGone(FastRead.Object(fPart, point) as Component); }      // the pylon left with its section
        void ReadStores()
        {
            if (sets == null || !manager) return;
            weaponsAt = weaponsAt ?? Get(manager, "HardpointsIndexes") as IDictionary;
            foreach (var s in stations)
            {
                s.mounted = s.counted = s.lost = false; s.rounds = 0; s.store = "EMPTY";
                {
                    var set = sets[s.set]; if (fMount == null) { fMount = Up(set.GetType(), "mount"); fHardpoints = Up(set.GetType(), "hardpoints"); }
                    var points = FastRead.Object(fHardpoints, set) as IList; if (points != null && points.Count > 0) { s.lost = true; foreach (var p in points) if (p != null && !Gone(p)) { s.lost = false; break; } }
                    if (s.lost) { s.store = "LOST"; continue; }
                    object value = fMount?.GetValue(set); if (value != null && !(value is UnityEngine.Object)) { fMountWeapon = fMountWeapon ?? Up(value.GetType(), "WeaponMount"); value = fMountWeapon?.GetValue(value); }
                    if (!(value is UnityEngine.Object mount) || !mount) continue;
                    if (fInfo == null) { fInfo = Up(mount.GetType(), "info"); fMountName = Up(mount.GetType(), "mountName"); }
                    var info = FastRead.Object(fInfo, mount) as UnityEngine.Object; if (info && fShort == null) fShort = Up(info.GetType(), "shortName");
                    string name = info ? FastRead.Object(fShort, info) as string : null; if (string.IsNullOrEmpty(name)) name = FastRead.Object(fMountName, mount) as string;
                    s.mounted = true; s.store = string.IsNullOrEmpty(name) ? "STORE" : name;
                    if (points == null || weaponsAt == null) continue;
                    foreach (var p in points)
                    {
                        if (p == null || Gone(p)) continue; if (fIndex == null) fIndex = Up(p.GetType(), "HardpointIndex");
                        int at = FastRead.Int(fIndex, p, -1); if (!weaponsAt.Contains(at) || !(weaponsAt[at] is IList weapons)) continue;
                        foreach (var w in weapons) if (w is Component c && c) { if (fAmmo == null) fAmmo = Up(c.GetType(), "ammo"); s.counted = true; s.rounds += FastRead.Int(fAmmo, c, 0); }
                    }
                }
            }
        }

        // ================================================================ the page
        void Build()
        {
            page = new ScreenPage("SB-3 master page", anchor, .001f, size.x * 1000f, size.y * 1000f, textMaterial, lineMaterial);
            var p = page; var c = p.content; radarPart = p.Part("radar"); midPart = p.Part("levels"); float W = p.W, H = p.H;
            p.Quads(midPart, "backing", new List<Vector4> { new Vector4(MidLeft, 0, MidRight, H) }, 0f, Color.black); p.Quads(c, "backing", new List<Vector4> { new Vector4(MidRight + 1f, 0, W, H) }, 0f, Color.black);
            BuildRadar(); BuildLevels(); BindStores(); BuildStores(); BuildEngines();
            fuelLevel = Call<Func<float>>(aircraft, "GetFuelLevel");
            throttleInputs = aircraft.GetType().GetMethod("GetInputs", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null); if (throttleInputs != null) fThrottle = Up(throttleInputs.GetType(), "throttle");
            for (int e = 0; e < 2 && e < engines.Length; e++) if (engines[e])
            {
                fullThrust[e] = Call<Func<float>>(engines[e], "GetMaxThrust"); nowThrust[e] = Call<Func<float>>(engines[e], "GetThrust"); nowRpm[e] = Call<Func<float>>(engines[e], "GetRPMRatio");
                fOperable = Up(engines[e].GetType(), "operable"); fCondition = Up(engines[e].GetType(), "condition");
            }
            boot = new BootTerminal(page, Array.Empty<string>(), 0f, 5); built = true;
        }

        // the game's radar: a 512 canvas-pixel square at 0.69948, 250 pixels left of the middle, 40 km to its contact layer's edge
        void BuildRadar()
        {
            var p = page; Vector2 k = millimetresPerPixel, centre = canvasOrigin + new Vector2((512f - 250f) * k.x, 256f * .69948f * k.y), half = 256f * .69948f * k, ring = 235f / 2f * 2.15f * .69948f / 4f * k;
            var frame = new List<Vector4>(); ScreenPage.Frame(frame, centre.x - half.x + .4f, 1.5f, centre.x + half.x - .4f, Mathf.Min(p.H - 1.5f, centre.y + half.y), .5f);
            float kx = 8f, kw = centre.x - half.x - 6f - kx;
            for (int i = 0; i < Keys.Length; i++)
            {
                float y = 5f + i * 20f; ScreenPage.Frame(frame, kx, y, kx + kw, y + 13f, .5f); p.Text(radarPart, "key " + Keys[i], kx + 1f, y + 2.5f, kw - 2f, 8f, 1, ScreenPage.Label, Keys[i], 7.6f);
            }
            p.Quads(radarPart, "frame", frame, -.4f, ScreenPage.Label);
            var rings = new ScreenPage.Strokes(p, radarPart, "rings", 4 * 72 + 8, -.2f, ScreenPage.Dim); var numbers = new ScreenPage.Strokes(p, radarPart, "ranges", 64, -.3f, ScreenPage.Label); rings.Begin(); numbers.Begin();
            float top = 2.2f, bottom = Mathf.Min(p.H - 2.2f, centre.y + half.y);
            for (int r = 1; r <= 4; r++)
            {
                for (int a = 0; a < 72; a++)
                {
                    Vector2 On(float d) => centre + new Vector2(Mathf.Sin(d * Mathf.Deg2Rad) * ring.x, -Mathf.Cos(d * Mathf.Deg2Rad) * ring.y) * r;
                    var from = On(a * 5f); var to = On(a * 5f + 5.1f); if (from.y > top && to.y > top && from.y < bottom && to.y < bottom) rings.Add(from, to, .35f);
                }
                var at = centre + new Vector2(-ring.x, -ring.y) * (r * .7071f) + new Vector2(-4.2f, -3.2f);
                ScreenPage.Digit(numbers, r, at - new Vector2(2.2f, 0), Vector2.right, Vector2.down, 1.3f, .6f); ScreenPage.Digit(numbers, 0, at + new Vector2(2.2f, 0), Vector2.right, Vector2.down, 1.3f, .6f);
            }
            rings.Add(new Vector2(centre.x - half.x + 1f, centre.y), new Vector2(centre.x + half.x - 1f, centre.y), .3f); rings.Add(new Vector2(centre.x, top), new Vector2(centre.x, bottom), .3f);
            rings.End(); numbers.End();
        }

        const float BarTop = 27f, BarBottom = 107f, BarWidth = 15f, FuelX = 295f, ThrottleX = 345f, ReheatFrom = .9f, MilFrom = .882f, Detent = .002f;
        static readonly Vector2 HeatAt = new Vector2((MidLeft + MidRight) / 2f, 148f); const float HeatRadius = 20f, HeatFull = 12f;
        void BuildLevels()
        {
            var p = page; var g = midPart; float l = MidLeft + 5f, r = MidRight - 5f, mid = (l + r) / 2f;
            clockText = p.Text(g, "clock", l, 2.5f, r - l, 9f, 1, ScreenPage.Label, clock, 8.4f);
            var line = new List<Vector4>();
            foreach (var (name, x) in new[] { ("FUEL", FuelX), ("THROTTLE", ThrottleX) })
            {
                p.Text(g, name, x - 24f, 15.5f, 48f, 9f, 1, ScreenPage.Label, name, 7.2f); ScreenPage.Frame(line, x - BarWidth / 2f, BarTop, x + BarWidth / 2f, BarBottom, .5f);
                for (int i = 0; i <= 10; i++) { float y = Mathf.Lerp(BarBottom, name == "THROTTLE" ? Mathf.Lerp(BarBottom, BarTop, ReheatFrom) : BarTop, i / 10f) /* 100 % dry sits on the amber line */, t = i % 5 == 0 ? 4f : 2.2f; line.Add(new Vector4(x - BarWidth / 2f - 1.5f - t, y - .25f, x - BarWidth / 2f - 1.5f, y + .25f)); }
            }
            fuelText = p.Text(g, "fuel value", FuelX - 24f, 109f, 48f, 10f, 1, ScreenPage.Bright, "--", 9f); throttleText = p.Text(g, "throttle value", ThrottleX - 24f, 109f, 48f, 10f, 1, ScreenPage.Bright, "--", 9f);
            for (int i = 0; i < 2; i++) ScreenPage.Frame(line, l, 184f + i * 16f, r, 198f + i * 16f, .5f);
            p.Text(g, "mass", l + 4f, 187f, 30f, 8f, 0, ScreenPage.Label, "MASS", 8f); massText = p.Text(g, "mass value", mid - 16f, 187f, r - 4f - mid + 16f, 8f, 2, ScreenPage.Bright, mass, 9f);
            p.Text(g, "twr", l + 4f, 203f, 30f, 8f, 0, ScreenPage.Label, "TWR", 8f); twrText = p.Text(g, "twr value", mid - 16f, 203f, r - 4f - mid + 16f, 8f, 2, ScreenPage.Bright, twr, 9f);
            p.Quads(g, "lines", line, -.4f, ScreenPage.Dim);
            float ab = Mathf.Lerp(BarBottom, BarTop, ReheatFrom); p.Quads(g, "reheat mark", new List<Vector4> { new Vector4(ThrottleX - BarWidth / 2f - 5.5f, ab - .4f, ThrottleX + BarWidth / 2f + 3f, ab + .4f) }, -.8f, ScreenPage.Amber);
            levels = new ScreenPage.Strokes(p, g, "levels", 2, -.25f, ScreenPage.Label);
            // pilot, 2026-12-22: "Change the AB throttle to how it works in the A-55B rn": no AB in the zone over the line, it fills red from 0 to 100 % reheat
            burn = new ScreenPage.Strokes(p, g, "reheat level", 1, -.3f, ScreenPage.Red);
            float ly = (BarTop + 1f + ab) / 2f;
            GameObject Word(Transform under, string name, Color colour, float wide, float width, params (Vector4[] shape, float x)[] shapes)
            {
                int n = 0; foreach (var l in shapes) n += l.shape.Length; var word = new ScreenPage.Strokes(p, under, name, n, -.6f, colour); word.Begin();
                foreach (var (shape, x) in shapes) foreach (var b in shape) word.Add(new Vector2(ThrottleX + x + b.x * wide, ly + b.y * 1.2f), new Vector2(ThrottleX + x + b.z * wide, ly + b.w * 1.2f), width);
                word.End(); return word.paint.r.gameObject;
            }
            // "throttle should say MIL when we hit MIL": full dry power, up to the line where reheat lights
            milWord = Word(g, "MIL", ScreenPage.Amber, 1.35f, .9f, (LetterM, -3.5f), (LetterI, 0f), (LetterL, 3.3f)); milWord.SetActive(false);
            var dial = new ScreenPage.Strokes(p, g, "heat dial", 60, -.4f, ScreenPage.Dim); dial.Begin(); Dial(dial, HeatAt, HeatRadius); dial.End();
            heatArc = new ScreenPage.Strokes(p, g, "heat arc", 48, -.5f, ScreenPage.Bright);
            heatText = p.Text(g, "heat value", HeatAt.x - 13f, HeatAt.y - 5f, 26f, 10f, 1, ScreenPage.Bright, "--", 9.4f, -.3f); p.Text(g, "heat", HeatAt.x - 14f, HeatAt.y + 14f, 28f, 7f, 1, ScreenPage.Label, "HEAT", 7.4f, -.3f);
        }

        // stroke letters for the reheat zone (x -1..1, y -2 top .. 2 bottom)
        static readonly Vector4[] LetterM = { new Vector4(-1, 2, -1, -2), new Vector4(-1, -2, 0, .2f), new Vector4(0, .2f, 1, -2), new Vector4(1, -2, 1, 2) }, LetterI = { new Vector4(0, -2, 0, 2) }, LetterL = { new Vector4(-1, -2, -1, 2), new Vector4(-1, 2, 1, 2) };

        // a 270 degree dial, open at the bottom: its scale, and the part up to `share` with a pointer
        static Vector2 OnDial(Vector2 c, float r, float share) { float a = (-135f + 270f * share) * Mathf.Deg2Rad; return c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r; }
        static void Dial(ScreenPage.Strokes s, Vector2 c, float r)
        {
            for (int i = 0; i < 36; i++) s.Add(OnDial(c, r, i / 36f), OnDial(c, r, (i + 1.05f) / 36f), .5f);
            for (int i = 0; i <= 10; i++) s.Add(OnDial(c, r, i / 10f), OnDial(c, r + (i % 5 == 0 ? 3.4f : 2f), i / 10f), .5f);
        }
        static void Arc(ScreenPage.Strokes s, Vector2 c, float r, float share)
        {
            share = Mathf.Clamp01(share); int n = Mathf.CeilToInt(share * 36f);
            for (int i = 0; i < n; i++) s.Add(OnDial(c, r - 2.6f, share * i / n), OnDial(c, r - 2.6f, Mathf.Min(share, share * (i + 1.06f) / n)), 2.8f);
            s.Add(OnDial(c, r - (r < 15f ? 4.2f : 6.5f), share), OnDial(c, r + 1.2f, share), 1f);
        }

        const float StoresDown = 53f, StoresTop = StoresDown + 19f, StoresBottom = StoresDown + 161f, PlanScale = 7.25f, PlanX = RightLeft + 57f, PlanY = StoresDown + 20f, CellLeft = RightLeft + 118f, MarkSize = 7f;
        static Vector2 OnPlan(float x, float y) => new Vector2(PlanX - x * PlanScale, PlanY + (y + 10.47f) * PlanScale);
        void BuildStores()
        {
            var p = page; var c = p.content; float right = p.W - 5f;
            p.Text(c, "stores", RightLeft, StoresDown + 3.5f, 90f, 9f, 0, ScreenPage.Bright, "STORES", 9.2f); p.Quads(c, "stores rule", new List<Vector4> { new Vector4(RightLeft, StoresDown + 14.6f, right, StoresDown + 15.1f) }, -.4f, ScreenPage.Label);
            var all = PlanSection.All; sections = new ScreenPage.Paint[all.Length]; sectionAt = new int[all.Length];
            void Lines(string name, float[] xy, float width, float z, Color colour)
            {
                var line = new ScreenPage.Strokes(p, c, name, xy.Length / 4, z, colour); line.Begin(); Vector2 At(int i) => new Vector2(PlanX + xy[i] * PlanScale, PlanY + xy[i + 1] * PlanScale);
                for (int i = 0; i < xy.Length; i += 4) line.Add(At(i), At(i + 2), width); line.End();
            }
            Lines("plan detail", PlanSection.Detail, .28f, -.42f, new Color(.16f, .47f, .26f)); Lines("plan seams", PlanSection.Seams, .5f, -.46f, ScreenPage.Label);            for (int k = 0; k < all.Length; k++)
            {
                var a = all[k]; var q = new Vector2[a.xy.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = new Vector2(PlanX + a.xy[2 * i] * PlanScale, PlanY + a.xy[2 * i + 1] * PlanScale);
                sections[k] = p.Shape(c, "section " + a.owner, q, a.triangles, -.1f - k * .008f, Sound); /* later ones lie over earlier ones: the fin over the fuselage */ sectionAt[k] = systems.SectionIndex(a.owner);
            }
            marks = new ScreenPage.Paint[Marks.Length]; var digits = new ScreenPage.Strokes(p, c, "station numbers", Marks.Length * 7, -.8f, Color.black); digits.Begin();
            for (int i = 0; i < Marks.Length; i++)
            {
                var at = OnPlan(Marks[i].y, Marks[i].z); int set = (int)Marks[i].x;
                marks[i] = p.Quads(c, "station mark " + i, new List<Vector4> { new Vector4(at.x - MarkSize / 2f, at.y - MarkSize / 2f, at.x + MarkSize / 2f, at.y + MarkSize / 2f) }, -.6f, ScreenPage.Dim);
                ScreenPage.Digit(digits, ((set < stationOf.Length ? stationOf[set] : set) + 1) % 10, at, Vector2.right, Vector2.down, .95f, .7f);
            }
            digits.End();
            int n = 0; foreach (var s in stations) if (!s.beside) n++; n = Mathf.Max(1, n); int row = -1; float pitch = (StoresBottom - StoresTop) / n, h = Mathf.Min(33f, pitch - 2.5f);
            for (int i = 0; i < stations.Count; i++)
            {
                var s = stations[i]; if (!s.beside) row++; bool half = s.beside || (i + 1 < stations.Count && stations[i + 1].beside); float middle = (CellLeft + right) / 2f;
                float y = StoresTop + row * pitch, x0 = s.beside ? middle + 1f : CellLeft, x1 = half && !s.beside ? middle - 1f : right; var box = new List<Vector4>(); ScreenPage.Frame(box, x0, y, x1, y + h, .5f);
                s.box = p.Quads(c, "station box " + i, box, -.4f, ScreenPage.Dim); float k = h / 24f, gap = half ? 2.2f : 4f;
                s.title = p.Text(c, "station " + i, x0 + gap, y + 2.4f * k, x1 - x0 - 2f * gap, 7f * k, 0, ScreenPage.Label, (i + 1) + (half ? " " : "  ") + s.name.ToUpperInvariant(), 6.4f * k, -.3f, 34);
                s.load = p.Text(c, "store " + i, x0 + gap, y + 11.4f * k, x1 - x0 - 2f * gap, 10f * k, 0, ScreenPage.Bright, "EMPTY", 9f * k, -.3f, 40);
            }
        }
        // the damage picture, at the stages the skins change (Systems.LightSkinHP ...)
        ScreenPage.Paint[] sections; int[] sectionAt; int damageShown = -1;
        static readonly Color Sound = new Color(.07f, .24f, .13f), Light = new Color(.42f, .33f, .07f), Worse = new Color(.85f, .55f, .1f), Severe = new Color(1f, .38f, .12f), Critical = new Color(.9f, .1f, .08f);
        static Color Stage(float hp) => float.IsNaN(hp) ? Color.black : hp <= Systems.CriticalSkinHP ? Critical : hp <= Systems.SevereSkinHP ? Severe : hp <= Systems.DamagedSkinHP ? Worse : hp <= Systems.LightSkinHP ? Light : Sound;
        void DrawDamage(bool always)
        {
            int now = systems.DamageVersion; if (!always && now == damageShown) return; damageShown = now;
            for (int i = 0; i < sections.Length; i++) page.Colour(sections[i], Stage(systems.SectionHP(sectionAt[i])));
        }
        void DrawStores()
        {
            foreach (var s in stations)
            {
                int now = s.lost ? -3 : !s.mounted ? -2 : !s.counted ? -1 : s.rounds; if (now == s.shown && s.store == s.shownStore) continue; s.shown = now; s.shownStore = s.store;      // new words only when something changed
                bool loaded = s.mounted && (!s.counted || s.rounds > 0); var colour = s.lost ? ScreenPage.Amber : !s.mounted ? ScreenPage.Dim : loaded ? ScreenPage.Bright : ScreenPage.Amber;
                page.Write(s.load, s.lost ? "LOST" : !s.mounted ? "EMPTY" : s.counted ? s.store.ToUpperInvariant() + "  x" + s.rounds.ToString(CultureInfo.InvariantCulture) : s.store.ToUpperInvariant(), s.mounted || s.lost ? colour : ScreenPage.Label);
                page.Colour(s.box, s.lost || s.mounted && !loaded ? ScreenPage.Amber : ScreenPage.Dim);
            }
            for (int i = 0; i < marks.Length; i++)
            {
                int set = (int)Marks[i].x; if (set >= stationOf.Length) continue;
                var s = stations[stationOf[set]]; page.Colour(marks[i], s.lost ? ScreenPage.Amber : !s.mounted ? new Color(.16f, .42f, .24f) : !s.counted || s.rounds > 0 ? ScreenPage.Bright : ScreenPage.Amber);
            }
        }

        const float EngineTop = 5f, EngineHeight = 49f, EngineRadius = 12f;
        float EngineWidth => (page.W - 5f - RightLeft - 5f) / 2f;
        // as on the stock panel: the reading at the top left of its dial, the name under it, at the stock size (19 canvas px = 11 mm; pilot, 2026-12-21:
        // "still too small, make text bigger and move it to top left for the thrust and RPM like it was in stock")
        const float ReadingSize = 11.2f;
        Vector2 EngineDial(int e, int dial) => new Vector2(RightLeft + e * (EngineWidth + 5f) + EngineWidth * (dial == 0 ? .36f : .855f), EngineTop + 28.5f);
        void BuildEngines()
        {
            var p = page; var c = p.content; float w = EngineWidth, bottom = EngineTop + EngineHeight; var scale = new ScreenPage.Strokes(p, c, "engine dials", 4 * 50, -.4f, ScreenPage.Dim); scale.Begin();
            for (int e = 0; e < 2; e++)
            {
                float x = RightLeft + e * (w + 5f); var box = new List<Vector4>(); ScreenPage.Frame(box, x, EngineTop, x + w, bottom, .5f); box.Add(new Vector4(x, EngineTop + 10.6f, x + w, EngineTop + 11f));
                engineBox[e] = p.Quads(c, "engine box " + e, box, -.4f, ScreenPage.Dim);
                p.Text(c, "engine name " + e, x + 3f, EngineTop + 1.2f, 50f, 8.4f, 0, ScreenPage.Bright, e == 0 ? "ENGINE L" : "ENGINE R", 9f, -.3f); stateText[e] = p.Text(c, "engine state " + e, x + w - 59f, EngineTop + 1.2f, 56f, 8.4f, 2, ScreenPage.Bright, "--", 9f, -.3f);
                for (int d = 0; d < 2; d++)
                {
                    var at = EngineDial(e, d); Dial(scale, at, EngineRadius);
                    var value = p.Text(c, (d == 0 ? "thrust " : "rpm ") + e, x + w * d * .5f + 2.5f, EngineTop + 12.6f, 24f, 9f, 0, ScreenPage.Bright, "--", ReadingSize, -.3f); if (d == 0) thrustText[e] = value; else rpmText[e] = value;
                    p.Text(c, "dial name " + e + d, x + w * d * .5f + 2.5f, bottom - 10f, w * .5f - 5f, 8f, 0, ScreenPage.Label, d == 0 ? "THRUST kN" : "RPM", 8.6f, -.3f);
                }
                engineArc[e] = new ScreenPage.Strokes(p, c, "engine arcs " + e, 2 * 40, -.5f, ScreenPage.Bright);
            }
            scale.End();
        }

        readonly float[] thrustDrawn = new float[2], rpmDrawn = new float[2], thrustAt = { -1f, -1f }, rpmAt = { -1f, -1f }; readonly int[] thrustShown = { int.MinValue, int.MinValue }, rpmShown = { int.MinValue, int.MinValue };
        static Color Grade(float share, float amber, float red) => share >= red ? ScreenPage.Red : share >= amber ? ScreenPage.Amber : ScreenPage.Bright;
        void Draw(bool words)
        {
            var p = page; levels.Begin();
            void Level(float x, float share) { share = Mathf.Clamp01(share); levels.Add(new Vector2(x, BarBottom - 1f), new Vector2(x, BarBottom - 1f - share * (BarBottom - BarTop - 2f)), BarWidth - 2.4f); }
            bool reheat = throttle > ReheatFrom + Detent, mil = !reheat && throttle >= MilFrom; Level(FuelX, fuel); Level(ThrottleX, Mathf.Min(throttle, ReheatFrom)); levels.End();
            float lit = reheat ? Mathf.InverseLerp(ReheatFrom, 1f, throttle) : 0f, line = Mathf.Lerp(BarBottom, BarTop, ReheatFrom);
            burn.Begin(); if (reheat) burn.Add(new Vector2(ThrottleX, line), new Vector2(ThrottleX, line - lit * (line - BarTop - 1f)), BarWidth - 2.4f); burn.End();
            if (milWord.activeSelf != mil) milWord.SetActive(mil);
            float hot = heat / HeatFull; heatArc.Begin(); Arc(heatArc, HeatAt, HeatRadius, hot); heatArc.End(); p.Colour(heatArc.paint, Grade(hot, .5f, .8f));
            // the dials glide to the newest reading every frame, so they never step
            float glide = Application.isPlaying ? 1f - Mathf.Exp(-Time.deltaTime * 18f) : 1f;
            for (int e = 0; e < 2; e++)
            {
                thrustDrawn[e] += (thrustShare[e] - thrustDrawn[e]) * glide; rpmDrawn[e] += (rpm[e] - rpmDrawn[e]) * glide;
                if (Mathf.Abs(thrustDrawn[e] - thrustAt[e]) + Mathf.Abs(rpmDrawn[e] - rpmAt[e]) < .0005f) continue; thrustAt[e] = thrustDrawn[e]; rpmAt[e] = rpmDrawn[e];
                var a = engineArc[e]; a.Begin(); Arc(a, EngineDial(e, 0), EngineRadius, thrustDrawn[e]); Arc(a, EngineDial(e, 1), EngineRadius, rpmDrawn[e]); a.End();
            }
            if (!words) return;
            for (int e = 0; e < 2; e++)
            {
                var a = engineArc[e];
                var colour = state[e] == "INOPERABLE" ? ScreenPage.Red : state[e] == "FAULT" ? ScreenPage.Amber : ScreenPage.Bright; bool well = colour == ScreenPage.Bright;
                p.Colour(a.paint, colour); p.Colour(engineBox[e], well ? ScreenPage.Dim : colour); p.Write(stateText[e], state[e], colour);
                int t10 = Mathf.RoundToInt(thrust[e] * 10f), r100 = Mathf.RoundToInt(rpm[e] * 100f); p.Colour(thrustText[e].paint, colour); p.Colour(rpmText[e].paint, colour);
                if (t10 != thrustShown[e]) { thrustShown[e] = t10; p.Write(thrustText[e], thrust[e].ToString("0.0", CultureInfo.InvariantCulture)); } if (r100 != rpmShown[e]) { rpmShown[e] = r100; p.Write(rpmText[e], r100.ToString(CultureInfo.InvariantCulture) + "%"); }
            }
            p.Write(clockText, clock); p.Write(massText, mass); p.Write(twrText, twr); p.Write(heatText, heat.ToString("0.0", CultureInfo.InvariantCulture), Grade(hot, .5f, .8f));
            p.Write(fuelText, Mathf.RoundToInt(fuel * 100f).ToString(CultureInfo.InvariantCulture) + "%", fuel < .15f ? ScreenPage.Red : fuel < .3f ? ScreenPage.Amber : ScreenPage.Bright);
            p.Write(throttleText, reheat ? "AB " + Mathf.RoundToInt(lit * 100f).ToString(CultureInfo.InvariantCulture) + "%" : mil ? "MIL" : Mathf.RoundToInt(Mathf.Clamp01(throttle / ReheatFrom) * 100f).ToString(CultureInfo.InvariantCulture) + "%" /* pilot: "0-100%, MIL, then AB"; "the AB text should also scale 0-100% like it does on the HUD" */, reheat ? ScreenPage.Red : mil ? ScreenPage.Amber : ScreenPage.Bright);
        }
    }
}
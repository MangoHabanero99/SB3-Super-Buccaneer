// SB-3 flight telemetry screen (1.3.5, pilot 2026-12-20: "put a new screen there that is the FLIGHT TELEMETRY screen with same
// info minus the sweep stuff that we added to the A-55B"). The glass is the lower dash's old ELEC / ENG place (Blender S2.A
// v.108, object "Telemetry screen", plain black); the page is drawn just over it: letters as quads cut from our own glyph sheet
// (evictor/draw_a55b_telemetry_glyphs.ps1: 16 x 6 cells, ASCII 32..126, white on black, mip-mapped), rules as flat quads.
// Matte, no glare. Shown only while the pilot looks from this cockpit (Systems.CockpitViewed). One column, millimetres from the
// glass's top-left; one line per row in Rows.
//
// Every value is read from the game (0.35 members, by reflection once; delegates, no boxing per read):
//   DRY / FUEL / MUNITIONS / GROSS  Unit.GetMass(), Aircraft.GetFuelQuantity(), WeaponManager.GetCurrentMass(); dry = the rest
//   FUEL FLOW, ENDURANCE            the engines' burn as Turbojet.FixedUpdate computes it: per working engine
//                                   Lerp(fuelConsumptionMin, fuelConsumptionMax, thrustRatio) + each nozzle's GetFuelConsumption()
//                                   (reheat), kg/s; time to empty and to the game's low-fuel share. If those members are missing,
//                                   the fuel mass's fall over the last FlowWindow seconds
//   TWR (DRY / AB)                  the working engines' Turbojet.maxThrust and GetMaxThrust() (with full reheat) over weight
//   DRAG INDEX                      the stores' drag as the game counts it, x 100: for every loaded hardpoint still on the aircraft, the mount's
//                                   emptyDrag + GetDragPerRound() a round left (0.35 adds it to AeroPart.dragArea and leaves
//                                   UnitPart.weaponDrag, read here until 1.3.6, at 0)
//   EXCESS PWR (Ps)                 specific excess power, V x dV/dt / g + climb rate (m/s)
//   STALL MARGIN                    speed over the 1 g stall speed now: V x (1 - sqrt(alpha / (stallAlpha x load factor)))
//   MAX G LIMIT                     FlyByWire.gLimitPositive (the game uses it both ways), FBW OFF when it is off
//   TGT RANGE / LASER RANGE         Aircraft.EOTS.visualRange and LaserDesignator.range ("POD" with a Pave Spike); FAIL when gone
//   STATUS                          ENGINE OUT, BINGO FUEL, else COMPUTE OK
// The page itself (glyph and line meshes) and its boot-up are in SuperBuccaneerScreenPage.cs.
// Serialized fields: Unity objects and primitives only. Nothing is logged but one line if the screen cannot be built.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class Telemetry : MonoBehaviour
    {
        public Transform anchor;                    // the glass's centre, just over it: +x the reader's right, +y up, +z into the dash
        public Vector2 size = new Vector2(.166f, .178f);   // the glass (m)
        public Material lineMaterial;               // the rules and the status box
        public Material textMaterial;               // the glyph sheet (white on black, 16 x 6 cells from ' ')
        public Systems systems;
        public Component aircraft;                  // Aircraft
        public Component controlsFilter;            // ControlsFilter (its fly-by-wire's G limit)
        public Component[] engines = new Component[0];     // Turbojet
        public float bingoShare = .15f;             // the game's low-fuel share of the fuel capacity
        public float stallAlpha = 16f;              // the swept wing's stall angle (Systems.VaporOwnStallAlpha)
        public float textEvery = .25f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const float Units = 1000f;                  // the page is laid out in millimetres and scaled down
        const float W = 166f, H0 = 178f;            // the layout's size (mm); scaled uniformly to `size`.x (v.109: the page keeps its aspect)
        float H = H0, f = 1f;                       // page height in layout mm, and the vertical squeeze when the glass is shorter than H0
        const float RowText = 7.2f, RowTop = 33f, RowPitch = 10.2f, FlowWindow = 10f, MetresPerSecondToKnots = 1.943844f;
        static readonly Color Bright = ScreenPage.Bright, Label = ScreenPage.Label, Amber = ScreenPage.Amber, Red = ScreenPage.Red;
        static readonly string[] BootScript =
        {
            "SBX-TLM 3.1 FLIGHT TELEMETRY", "ROM CHECK ........ OK", "RAM 1024K ........ OK", "PROBE FUEL QTY", "  CELLS 7/7  VALID", "PROBE LOAD CELLS", "  STATIONS 5/5  TARE", "SPEY FADEC LINK", "  PORT  ONLINE", "  STBD  ONLINE",
            "MASS MODEL ....... OK", "DRAG TABLE ....... OK", "STALL MAP ........ OK", "LASER RANGER", "  COOLER  77 K", "  Q-SWITCH  READY", "CLOCK SYNC ....... OK", "SELF TEST 0 FAULTS", "WAITING FOR MASTER",
        };
        // the rows, top to bottom; the values are written by label in Refresh
        static readonly string[] Rows =
        {
            "DRY MASS", "FUEL MASS", "MUNITIONS", "GROSS MASS", "FUEL FLOW", "ENDURANCE", "TWR (DRY / AB)", "DRAG INDEX",
            "EXCESS PWR (Ps)", "STALL MARGIN", "MAX G LIMIT", "TGT RANGE", "LASER RANGE", "STATUS",
        };
        const float Left = 7f, Right = 159f, Split = .40f;

        Rigidbody body; ScreenPage page; BootTerminal boot; bool built, failed; float nextText, nextFuel;
        ScreenPage.Line[] values; ScreenPage.Line statText, clock;
        ScreenPage.Paint statBox;
        Func<float> getMass, getStores, getFuel; Func<float>[] engineMax; Func<float>[][] nozzleBurn;
        FieldInfo fBurnMin, fBurnMax, fRatio, fDry, fOperable, fFuelCapacity, fFbw, fGLimit, fFbwOn;
        Component manager; IList sets; IDictionary weaponsAt; FieldInfo fPoints, fPointMount, fMountWeapon, fPointPart, fPointIndex, fDrag, fEmptyDrag, fRounds, fAmmo;
        FieldInfo fEots, fVisual, fLaserRange; Func<object> getLaser;
        Vector3 lastVelocity; bool haveVelocity; float loadFactor = 1f, excessPower;
        readonly Queue<KeyValuePair<float, float>> fuelLog = new Queue<KeyValuePair<float, float>>();

        static FieldInfo Up(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { var f = t.GetField(name, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        void Awake() { body = GetComponent<Rigidbody>(); }

        void FixedUpdate()
        {
            if (!built || !anchor || !page.root.gameObject.activeSelf || !body) { haveVelocity = false; return; }
            var v = body.velocity; float dt = Time.fixedDeltaTime;
            if (haveVelocity && dt > 0f)
            {
                var a = (v - lastVelocity) / dt;
                float k = dt / .6f;   // 0.6 s smoothing
                loadFactor += (Vector3.Dot(a - Physics.gravity, transform.up) / 9.81f - loadFactor) * k;
                excessPower += (Vector3.Dot(a, v) / 9.81f + v.y - excessPower) * k;
            }
            lastVelocity = v; haveVelocity = true;
        }

        void LateUpdate()
        {
            if (failed || !anchor || !aircraft || !systems) return;
            bool on = systems.CockpitViewed;
            if (!built) { if (!on) return; try { Build(); } catch (Exception e) { failed = true; Debug.LogWarning("[Buccaneer] telemetry screen not built: " + e.Message); return; } }
            if (page.root.gameObject.activeSelf != on) { page.root.gameObject.SetActive(on); fuelLog.Clear(); nextText = 0f; }
            if (!on) return;
            bool booting = boot.Step(systems.BootSeconds);
            if (Time.time >= nextFuel)
            {
                nextFuel = Time.time + 1f; fuelLog.Enqueue(new KeyValuePair<float, float>(Time.time, Fuel()));
                while (fuelLog.Count > 1 && Time.time - fuelLog.Peek().Key > FlowWindow) fuelLog.Dequeue();
            }
            if (!booting && Time.time >= nextText) { nextText = Time.time + textEvery; Refresh(); }
        }

        float Fuel() => getFuel != null ? getFuel() : 0f;

        // kg/s the working engines burn now, as Turbojet.FixedUpdate computes it; -1 when the members were not found
        float EngineBurn()
        {
            if (fBurnMin == null || fBurnMax == null || fRatio == null) return -1f;
            float kg = 0f;
            for (int i = 0; i < engines.Length; i++)
            {
                var e = engines[i]; if (!e) continue;
                if (fOperable != null && !FastRead.Bool(fOperable, e, true)) continue;
                kg += Mathf.Lerp(FastRead.Float(fBurnMin, e, 0f), FastRead.Float(fBurnMax, e, 0f), FastRead.Float(fRatio, e, 0f));
                var nb = nozzleBurn[i];
                if (nb != null) for (int k = 0; k < nb.Length; k++) if (nb[k] != null) kg += nb[k]();
            }
            return kg;
        }
        static string Km(float m) => (m / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + " km";
        static string Kg(float kg) => Mathf.RoundToInt(kg).ToString("N0", CultureInfo.InvariantCulture) + " kg";
        static string Clock(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60:00}:{t % 60:00}"; }
        static string Clock3(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return $"{t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}"; }

        void Refresh()
        {
            float gross = getMass != null ? getMass() : 0f, fuel = Fuel(), stores = getStores != null ? getStores() : 0f;
            Value("DRY MASS", Kg(Mathf.Max(0f, gross - fuel - stores)), Bright);
            float capacity = FastRead.Float(fFuelCapacity, aircraft, 0f), bingo = capacity * bingoShare;
            bool low = fuel <= bingo;
            Value("FUEL MASS", Kg(fuel), low ? Amber : Bright);
            Value("MUNITIONS", Kg(stores), Bright);
            Value("GROSS MASS", Kg(gross), Bright);
            float flow = EngineBurn();
            if (flow < 0f && fuelLog.Count > 1)
            {
                var first = fuelLog.Peek(); float span = Time.time - first.Key;
                if (span >= 2.5f) flow = Mathf.Max(0f, (first.Value - fuel) / span);
            }
            Value("FUEL FLOW", flow < 0f ? "--" : Mathf.RoundToInt(flow * 60f).ToString("N0", CultureInfo.InvariantCulture) + " kg/min", Bright);
            Value("ENDURANCE", flow < .02f ? "--:--" : Clock(fuel / flow) + (low ? " (BINGO)" : $" (BINGO +{Clock((fuel - bingo) / flow)})"), low ? Amber : Bright);
            // thrust to weight: the working engines
            float dry = 0f, wet = 0f; int dead = 0;
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) { dead++; continue; }
                if (fOperable != null && !FastRead.Bool(fOperable, engines[i], true)) { dead++; continue; }
                float d = FastRead.Float(fDry, engines[i], 0f);
                dry += d; wet += engineMax != null && engineMax[i] != null ? engineMax[i]() : d;
            }
            float weight = Mathf.Max(1f, gross * 9.81f);
            Value("TWR (DRY / AB)", $"{(dry / weight).ToString("0.00", CultureInfo.InvariantCulture)} / {(wet / weight).ToString("0.00", CultureInfo.InvariantCulture)}", dead > 0 ? Amber : Bright);
            Value("DRAG INDEX", "DI " + Mathf.RoundToInt(StoresDrag() * 100f), Bright);
            // energy and stall
            float speed = body ? body.velocity.magnitude : 0f;
            bool flying = speed > 40f;
            Value("EXCESS PWR (Ps)", flying ? excessPower.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " m/s" : "--", excessPower < -1f && flying ? Amber : Bright);
            string margin = "--"; var marginColour = Bright;
            if (flying && body)
            {
                var lv = transform.InverseTransformDirection(body.velocity);
                float alpha = Mathf.Max(.3f, Mathf.Atan2(-lv.y, lv.z) * Mathf.Rad2Deg), n = Mathf.Max(.3f, loadFactor);
                float kts = speed * (1f - Mathf.Sqrt(alpha / (stallAlpha * n))) * MetresPerSecondToKnots;
                margin = Mathf.RoundToInt(kts).ToString("+0;-0", CultureInfo.InvariantCulture) + " kts"; if (kts < 20f) marginColour = kts < 0f ? Red : Amber;
            }
            Value("STALL MARGIN", margin, marginColour);
            // G limit
            var fbw = controlsFilter ? FastRead.Object(fFbw, controlsFilter) : null;
            bool fbwOn = fbw != null && FastRead.Bool(fFbwOn, fbw, true);
            float g = fbw != null ? FastRead.Float(fGLimit, fbw, 0f) : 0f;
            string gs = g.ToString("0.0", CultureInfo.InvariantCulture);
            Value("MAX G LIMIT", fbwOn && g > 0f ? $"+{gs} / -{gs}" : "FBW OFF", fbwOn ? Bright : Amber);
            // targeting and laser range (20 km "POD" while a Pave Spike hangs on the aircraft)
            var eots = FastRead.Object(fEots, aircraft) as Component;
            if (eots && fVisual == null) fVisual = Up(eots.GetType(), "visualRange");
            float spot = eots && fVisual != null ? FastRead.Float(fVisual, eots, 0f) : 0f;
            Value("TGT RANGE", spot > 0f ? Km(spot) + (spot >= LaserPod.SpotRangeMetres - 1f ? " POD" : "") : "FAIL", spot > 0f ? Bright : Amber);
            var laser = getLaser != null ? getLaser() as Component : null;
            if (laser && fLaserRange == null) fLaserRange = Up(laser.GetType(), "range");
            float lase = laser && fLaserRange != null ? FastRead.Float(fLaserRange, laser, 0f) : 0f;
            Value("LASER RANGE", lase > 0f ? Km(lase) + (lase >= LaserPod.LaserRangeMetres - 1f ? " POD" : "") : "FAIL", lase > 0f ? Bright : Amber);
            // status
            string status = dead > 0 ? "ENGINE OUT" : low ? "BINGO FUEL" : "COMPUTE OK";
            var statusColour = dead > 0 ? Red : low ? Amber : Bright;
            Value("STATUS", status, statusColour);
            page.Write(statText, dead > 0 ? "WARN" : low ? "CAUT" : "NORM", statusColour);
            page.Colour(statBox, statusColour);
            page.Write(clock, Clock3(Time.timeSinceLevelLoad), Label);
        }

        /// <summary>A hardpoint's drag: the empty rack's, and each round's share while it is there.</summary>
        public static float MountDrag(float empty, float full, int rounds, int left) => rounds <= 0 ? empty : empty + (full - empty) / rounds * Mathf.Clamp(left, 0, rounds);
        float StoresDrag()
        {
            float drag = 0f; if (sets == null || !manager) return drag;
            weaponsAt = weaponsAt ?? Up(manager.GetType(), "HardpointsIndexes")?.GetValue(manager) as IDictionary;
            foreach (var set in sets)
            {
                if (set == null) continue; if (fPoints == null) fPoints = Up(set.GetType(), "hardpoints");
                if (!(FastRead.Object(fPoints, set) is IList points)) continue;
                foreach (var p in points)
                {
                    if (p == null) continue;
                    if (fPointMount == null) { var t = p.GetType(); fPointMount = Up(t, "mount"); fPointPart = Up(t, "part"); fPointIndex = Up(t, "HardpointIndex"); }
                    object value = fPointMount?.GetValue(p); if (value != null && !(value is UnityEngine.Object)) { fMountWeapon = fMountWeapon ?? Up(value.GetType(), "WeaponMount"); value = fMountWeapon?.GetValue(value); }
                    if (!(value is UnityEngine.Object mount) || !mount || systems.SectionGone(FastRead.Object(fPointPart, p) as Component)) continue;
                    if (fDrag == null) { var t = mount.GetType(); fDrag = Up(t, "drag"); fEmptyDrag = Up(t, "emptyDrag"); fRounds = Up(t, "ammo"); }
                    int at = FastRead.Int(fPointIndex, p, -1), left = 0;
                    if (weaponsAt != null && weaponsAt.Contains(at) && weaponsAt[at] is IList weapons)
                        foreach (var w in weapons) if (w is Component c && c) { if (fAmmo == null) fAmmo = Up(c.GetType(), "ammo"); left += FastRead.Int(fAmmo, c, 0); }
                    drag += MountDrag(FastRead.Float(fEmptyDrag, mount, 0f), FastRead.Float(fDrag, mount, 0f), FastRead.Int(fRounds, mount, 0), left);
                }
            }
            return drag;
        }

        void Value(string label, string text, Color colour) { for (int i = 0; i < Rows.Length; i++) if (Rows[i] == label) { page.Write(values[i], text, colour); return; } }

        // ---------------------------------------------------------------- the page
        void Build()
        {
            float s = size.x / W; H = size.y / s; f = Mathf.Min(1f, H / H0);
            page = new ScreenPage("SB-3 telemetry page", anchor, s, W, H, textMaterial, lineMaterial); var c = page.content;
            page.Quads(page.root, "backing", new List<Vector4> { new Vector4(0, 0, W, H) }, 0f, Color.black);     // the glass under it is lighter than the letters' cells
            float rt = RowText * f;
            page.Text(c, "title", Left, 4.5f * f, Right - Left, 10f * f, 0, Bright, "FLIGHT TELEMETRY", 9.6f * f);
            page.Text(c, "stat label", Left, 17f * f, 22f, rt, 0, Label, "STAT:", rt);
            statText = page.Text(c, "stat", 32f, 17f * f, 24f, rt, 1, Bright, "NORM", 6.4f * f);
            clock = page.Text(c, "clock", 110f, 17f * f, Right - 110f, rt, 2, Label, "00:00:00", 8.2f * f);
            values = new ScreenPage.Line[Rows.Length];
            float split = Left + (Right - Left) * Split;
            for (int i = 0; i < Rows.Length; i++)
            {
                float y = (RowTop + i * RowPitch) * f;
                page.Text(c, Rows[i], Left, y, split - Left - 1f, rt, 0, Label, Rows[i], 7.7f * f);
                values[i] = page.Text(c, Rows[i] + " value", split, y, Right - split, rt, 2, Bright, "--", 8.4f * f);
            }
            page.Quads(c, "rules", new List<Vector4> { new Vector4(Left, 28.2f * f, Right, 28.7f * f) }, -.7f, Label);
            statBox = page.Quads(c, "stat box", new List<Vector4> { new Vector4(31, 16.2f * f, 57, 16.7f * f), new Vector4(31, 25f * f, 57, 25.5f * f), new Vector4(31, 16.2f * f, 31.5f, 25.5f * f), new Vector4(56.5f, 16.2f * f, 57, 25.5f * f) }, -.7f, Bright);
            boot = new BootTerminal(page, BootScript, 1.8f, 3);
            var at = aircraft.GetType();
            // the game's own low-fuel share (AircraftParameters.lowFuelThreshold), if it is one
            try
            {
                var par = at.GetMethod("GetAircraftParameters", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null);
                if (par != null && Up(par.GetType(), "lowFuelThreshold")?.GetValue(par) is float share && share > 0f && share < 1f) bingoShare = share;
            }
            catch (Exception) { }
            getMass = Call<Func<float>>(aircraft, "GetMass");
            manager = Up(at, "weaponManager")?.GetValue(aircraft) as Component; sets = manager ? Up(manager.GetType(), "hardpointSets")?.GetValue(manager) as IList : null;
            getStores = Call<Func<float>>(manager, "GetCurrentMass");
            getFuel = Call<Func<float>>(aircraft, "GetFuelQuantity");
            getLaser = Call<Func<object>>(aircraft, "GetLaserDesignator"); fEots = Up(at, "EOTS");
            fFuelCapacity = Up(at, "fuelCapacity");
            if (controlsFilter)
            {
                fFbw = Up(controlsFilter.GetType(), "flyByWire");
                if (fFbw != null) { fGLimit = Up(fFbw.FieldType, "gLimitPositive"); fFbwOn = Up(fFbw.FieldType, "Enabled"); }
            }
            engineMax = new Func<float>[engines.Length]; nozzleBurn = new Func<float>[engines.Length][];
            for (int i = 0; i < engines.Length; i++)
            {
                if (!engines[i]) continue;
                var et = engines[i].GetType();
                if (fDry == null) fDry = Up(et, "maxThrust"); if (fOperable == null) fOperable = Up(et, "operable");
                if (fBurnMin == null) fBurnMin = Up(et, "fuelConsumptionMin"); if (fBurnMax == null) fBurnMax = Up(et, "fuelConsumptionMax");
                if (fRatio == null) fRatio = Up(et, "thrustRatio");
                engineMax[i] = Call<Func<float>>(engines[i], "GetMaxThrust");
                if (Up(et, "nozzles")?.GetValue(engines[i]) is Array nz)
                {
                    nozzleBurn[i] = new Func<float>[nz.Length];
                    for (int k = 0; k < nz.Length; k++) nozzleBurn[i][k] = Call<Func<float>>(nz.GetValue(k), "GetFuelConsumption");
                }
            }
            built = true;
        }
        static T Call<T>(object target, string name) where T : Delegate
        {
            var m = target?.GetType().GetMethod(name, Any, null, Type.EmptyTypes, null);
            try { return m != null ? (T)Delegate.CreateDelegate(typeof(T), target, m) : null; } catch (Exception) { return null; }
        }

        void OnDestroy() { page?.Destroy(); }
    }
}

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

    public static class OwnHud
    {
        // one line per HUD: the parameters' field, the angle-of-attack display's and the fuel gauge's types, 3D or flat
        static readonly (string field, string aoa, string fuel, bool physical)[] Kinds =
        {
            ("HUDExtras", "AoADisplay", "FuelGauge", false),
            ("physicalHUDExtras", "NuclearOption.PhysicalHUD.PhysicalAoADisplay", "NuclearOption.PhysicalHUD.PhysicalFuelGauge", true),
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
            return ours;
        }
    }
}
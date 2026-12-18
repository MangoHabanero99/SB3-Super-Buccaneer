// 1.3.3 (pilot: "Remove the flare/power and weapon select from the green HUD, we already have it on the plane panels").
// The game's HUD is one scene HUD for whatever the local player flies (HUDAppManager for the flat HUD, PhysicalHUDAppManager
// for the 0.35 physical HUD, each a SceneSingleton with an `apps` array). Their Update / LateUpdate refresh only apps that are
// active and enabled (0.35 IL), and only HUDModeManager changes and Initialize turn apps back on, so while the local player
// flies this SB-3 the listed apps are switched off (GameObject inactive) and re-checked every frame; every app this class
// switched off is switched back on when the aircraft is no longer the local one or is destroyed. One line per app in Hidden.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal sealed class HudTrim
    {
        // stock HUD apps the cockpit panels replace (type full names, 0.35)
        public static readonly string[] Hidden =
        {
            "WeaponCMStatus",                                           // weapon, ammo, flares and jammer charge (flat HUD)
            "WeaponIndicator",                                          // weapon and ammo (flat HUD)
            "CountermeasureIndicator",                                  // FLARE / JAMMER readout (flat HUD)
            "NuclearOption.PhysicalHUD.PhysicalWeaponIndicator",        // weapon and ammo (physical HUD)
            "NuclearOption.PhysicalHUD.PhysicalCounterMeasureIndicator",// FLARE / JAMMER readout (physical HUD)
        };
        static readonly string[] Managers = { "HUDAppManager", "NuclearOption.PhysicalHUD.PhysicalHUDAppManager" };
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        readonly List<GameObject> targets = new List<GameObject>();
        readonly List<GameObject> switchedOff = new List<GameObject>();
        FieldInfo[] singletons, appArrays;
        MethodInfo isLocal;
        bool bound, failed;
        float nextResolve;

        void Bind(Component aircraft)
        {
            bound = true;
            singletons = new FieldInfo[Managers.Length]; appArrays = new FieldInfo[Managers.Length];
            for (int i = 0; i < Managers.Length; i++)
            {
                var t = Type.GetType(Managers[i] + ", Assembly-CSharp");
                if (t == null) continue;
                for (var b = t.BaseType; b != null && singletons[i] == null; b = b.BaseType) singletons[i] = b.GetField("i", Any);
                appArrays[i] = t.GetField("apps", Any);
            }
            isLocal = Type.GetType("GameManager, Assembly-CSharp")?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "IsLocalAircraft" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsInstanceOfType(aircraft));
            Debug.Log($"[Buccaneer] HUD trim: {singletons.Count(f => f != null)} of {Managers.Length} HUD app managers, local check {(isLocal != null ? "bound" : "MISSING")}; " +
                      $"hides {Hidden.Length} stock readouts while flown.");
        }

        public void Update(Component aircraft)
        {
            if (failed || !aircraft) return;
            try
            {
                if (!bound) Bind(aircraft);
                if (isLocal == null) return;
                if (Time.unscaledTime >= nextResolve)
                {
                    nextResolve = Time.unscaledTime + 1f;
                    targets.Clear();
                    if (isLocal.Invoke(null, new object[] { aircraft }) is bool local && local)
                        for (int i = 0; i < Managers.Length; i++)
                        {
                            var manager = singletons[i]?.GetValue(null) as Component;
                            if (!manager || !(appArrays[i]?.GetValue(manager) is Array apps)) continue;
                            foreach (var o in apps)
                            {
                                var app = o as Component;
                                if (app && app.gameObject != manager.gameObject && Array.IndexOf(Hidden, app.GetType().FullName) >= 0) targets.Add(app.gameObject);
                            }
                        }
                    if (targets.Count == 0) Restore();
                }
                for (int i = 0; i < targets.Count; i++)
                {
                    var go = targets[i];
                    if (!go || !go.activeSelf) continue;
                    go.SetActive(false);
                    if (!switchedOff.Contains(go)) switchedOff.Add(go);
                }
            }
            catch (Exception e) { failed = true; Restore(); Debug.LogWarning("[Buccaneer] HUD trim off: " + e.Message); }
        }

        public void Restore()
        {
            for (int i = 0; i < switchedOff.Count; i++) if (switchedOff[i]) switchedOff[i].SetActive(true);
            switchedOff.Clear();
            targets.Clear();
        }
    }
}

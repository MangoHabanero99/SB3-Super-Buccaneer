// RADAR DMG screen (1.3.1 WIP, pilot: "when the nose breaks off and the radar shuts off, add a blue screen over the radar
// screen saying RADAR DMG, like stock does but just over where the radar screen and target camera would be").
// Sits on our tac screen's canvas (tacScreen_SuperBuccaneer, built by the editor's SuperBuccaneerOverhead). The panels are
// blue RADAR DMG images over the radar display and the target / landing camera window, inactive in the prefab. A few times a
// second this finds the aircraft through the native TacScreen's own `aircraft` field (set by TacScreen.Initialize) and
// shows the panels once that aircraft's Systems reports the radar failed (Systems.UpdateSensorFailures: the radome at its
// Critical stage or broken off, or the stock damage path having shut the radar off). Drawing only; no logging.
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class RadarDamageScreen : MonoBehaviour
    {
        public GameObject[] panels;
        public float checkSeconds = .25f;

        static FieldInfo aircraftField;
        Component tacScreen;
        Systems systems;
        float nextCheck;
        bool shown;

        void OnEnable() { nextCheck = 0f; Show(false); }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + checkSeconds;
            if (!systems)
            {
                if (!tacScreen)
                    foreach (var c in GetComponentsInParent<Component>(true))
                        if (c && c.GetType().Name == "TacScreen") { tacScreen = c; break; }
                if (!tacScreen) return;
                if (aircraftField == null) aircraftField = tacScreen.GetType().GetField("aircraft", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var aircraft = aircraftField?.GetValue(tacScreen) as Component;
                if (!aircraft) return;
                systems = aircraft.GetComponentInChildren<Systems>(true);
                if (!systems) return;
            }
            Show(systems.RadarFailed);
        }

        void Show(bool on)
        {
            if (on == shown && panels != null && panels.Length > 0 && panels[0] && panels[0].activeSelf == on) return;
            shown = on;
            if (panels == null) return;
            foreach (var p in panels) if (p && p.activeSelf != on) p.SetActive(on);
        }
    }
}

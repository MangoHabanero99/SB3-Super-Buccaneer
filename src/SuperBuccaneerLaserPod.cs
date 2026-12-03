// Laser designator pod (Pave Spike v.3), in SuperBuccaneer.Runtime.dll since 0.11.34; it shares the namespace and assembly
// with SuperBuccaneerSystems.cs.
//
// Sits on the pod store prefab (SuperBuccaneer_LaserPod). While the pod hangs on an aircraft, that aircraft's
// LaserDesignator.maxTargets is raised by targetsPerPod (1). Game facts (0.34.6 IL):
//   - Hardpoint.SpawnMount instantiates WeaponMount.prefab under the hardpoint transform and registers only the Weapon
//     components it finds, so a pod with no Weapon and no flags (radar, countermeasure, turret) adds no weapon station.
//   - LaserDesignator.LaseTargets clears lasedTargets every cycle and refills it with the first min(targets, maxTargets)
//     selected targets in line of sight, so raising or lowering maxTargets at any time takes effect on the next cycle.
// The count is given back when the pod's own UnitPart (the pylon section hull) detaches, when the pod leaves the
// aircraft's hierarchy, or when the pod is disabled or destroyed (rearm, loadout change, aircraft removed).
//
// 1.2.1 (pilot, 2026-12-02: "does the pave spike increase max ground spotting distance to 15km? If not make it so it does").
// Spotting (0.34.6 IL): TargetDetector.VisualCheck gathers units within visualRange (read on every scan; also the map
// tooltip's spotting circle) and RequestLoSCheck -> InVisualRange sees one within its own visibility x magnification. While
// a pod hangs on the aircraft, every visual detector of it (Aircraft.EOTS and Aircraft.targetDetectors with a visualRange
// above 0; the radar has 0) is raised to at least SpotRangeMetres. The detectors are counted, so two pods raise once, and the
// last pod to go puts the old value back unless the game changed it meanwhile. Magnification is unchanged (SB-3 2), so
// structures and ships (visibleRange 10 km and more) are seen out to 15 km, tanks (6.5 km) to 13 km.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class LaserPod : MonoBehaviour
    {
        // Serialized: primitives only (no custom serializable classes on runtime components, AGENTS 0.11.15).
        public int targetsPerPod = 1;
        public const float SpotRangeMetres = 15000f;   // visual spotting radius while a pod is carried (not serialized)

        static readonly Dictionary<Component, float> spotBase = new Dictionary<Component, float>();
        static readonly Dictionary<Component, int> spotUsers = new Dictionary<Component, int>();
        Component[] spotting;   // the detectors this pod raised; null = not raised (yet)
        int spotTries;

        static FieldInfo RangeField(Component detector)
        {
            for (var t = detector.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField("visualRange", Any | BindingFlags.DeclaredOnly);
                if (f != null && f.FieldType == typeof(float)) return f;
            }
            return null;
        }

        List<Component> VisualDetectors()
        {
            var found = new List<Component>();
            var t = aircraft.GetType();
            if (t.GetField("EOTS", Any)?.GetValue(aircraft) is Component eots && eots) found.Add(eots);
            if (t.GetField("targetDetectors", Any)?.GetValue(aircraft) is IEnumerable all)
                foreach (var d in all)
                    if (d is Component c && c && !found.Contains(c)) found.Add(c);
            return found;
        }

        void RaiseSpotting()
        {
            if (spotting != null || !aircraft) return;
            var raised = new List<Component>();
            foreach (var d in VisualDetectors())
            {
                var f = RangeField(d);
                if (f == null) continue;
                float now = (float)f.GetValue(d);
                if (!spotUsers.TryGetValue(d, out int users) || users <= 0)
                {
                    if (now <= 0f) continue;   // not a visual detector (the radar)
                    spotBase[d] = now; users = 0;
                }
                spotUsers[d] = users + 1;
                if (now < SpotRangeMetres) f.SetValue(d, SpotRangeMetres);
                raised.Add(d);
            }
            if (raised.Count > 0) spotting = raised.ToArray();   // none yet (detectors not set up): try again next check
        }

        void LowerSpotting()
        {
            if (spotting == null) return;
            foreach (var d in spotting)
            {
                if (!spotUsers.TryGetValue(d, out int users)) continue;
                if (--users > 0) { spotUsers[d] = users; continue; }
                spotUsers.Remove(d);
                if (spotBase.TryGetValue(d, out float before) && d)
                {
                    var f = RangeField(d);
                    if (f != null && Mathf.Approximately((float)f.GetValue(d), Mathf.Max(before, SpotRangeMetres))) f.SetValue(d, before);
                }
                spotBase.Remove(d);
            }
            spotting = null;
        }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft, designator, part;
        FieldInfo maxTargets;
        MethodInfo isDetached;
        int added;            // what this pod has added to the designator right now (0 or targetsPerPod)
        bool lost;            // the pod's section broke off: never count again
        float next;
        bool logged, errorLogged;

        static bool Is(Type t, string name)
        {
            for (; t != null; t = t.BaseType) if (t.Name == name) return true;
            return false;
        }

        static Component Ancestor(Transform from, string typeName)
        {
            for (var t = from; t; t = t.parent)
                foreach (var c in t.GetComponents<Component>())
                    if (c && Is(c.GetType(), typeName)) return c;
            return null;
        }

        bool Bind()
        {
            if (!aircraft) aircraft = Ancestor(transform.parent, "Aircraft");
            if (!aircraft) return false;
            if (!part) { part = Ancestor(transform.parent, "UnitPart"); isDetached = part ? part.GetType().GetMethod("IsDetached", Any, null, Type.EmptyTypes, null) : null; }
            if (!designator)
            {
                designator = aircraft.GetType().GetMethod("GetLaserDesignator", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null) as Component;
                maxTargets = designator ? designator.GetType().GetField("maxTargets", Any) : null;
            }
            return designator && maxTargets != null;
        }

        bool Detached()
        {
            if (!aircraft || !transform.IsChildOf(aircraft.transform)) return true;
            return part && isDetached != null && isDetached.Invoke(part, null) is bool d && d;
        }

        void Change(int delta)
        {
            if (!designator || maxTargets == null) return;
            int before = (int)maxTargets.GetValue(designator), after = Mathf.Max(1, before + delta);
            maxTargets.SetValue(designator, after);
            added += after - before;
        }

        void Update()
        {
            if (Time.time < next || lost) return;
            next = Time.time + .5f;
            try
            {
                if (added == 0)
                {
                    if (!Bind())
                    {
                        if (!logged && Time.time > 10f) { logged = true; Debug.LogWarning($"[Buccaneer] laser pod: no aircraft or laser designator above {name}; it adds nothing."); }
                        return;
                    }
                    if (Detached()) { lost = true; return; }
                    Change(targetsPerPod);
                    RaiseSpotting();
                }
                else if (Detached())
                {
                    lost = true;
                    Change(-added);
                    LowerSpotting();
                }
                else if (spotting == null && spotTries++ < 20) RaiseSpotting();   // detectors not set up at the first try (10 s at most)
            }
            catch (Exception e)
            {
                // 1.2.1 code scan: warn once per pod, not every retry (a lasting fault logged every 5 s for the whole flight)
                if (!errorLogged) { errorLogged = true; Debug.LogWarning("[Buccaneer] laser pod: " + e.Message); }
                next = Time.time + 5f;
            }
        }

        void OnDisable()
        {
            try { if (added != 0) Change(-added); } catch (Exception) { }
            try { LowerSpotting(); } catch (Exception) { spotting = null; }
            added = 0;
        }
    }
}

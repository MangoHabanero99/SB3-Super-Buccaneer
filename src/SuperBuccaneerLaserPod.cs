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
//
// 2026-12-19 (pilot: the AGR-50 description must say an SB-3 Pave Spike on an outer pylon gives its full 20 km; asked, "Pod gives
// 20 km"): spotting goes to 20 km, and the aircraft's LaserDesignator.range (15 km) to LaserRangeMetres (20 km), counted per
// designator like the detectors. Ported back from the A-55B's copy (A55BLaserPod) at the same time: on 0.35, where
// Aircraft.targetDetectors is gone, every TargetDetector on the aircraft is raised; the aircraft is found through the pod's
// section UnitPart.parentUnit (a section with its own body leaves the root's hierarchy at spawn, so the hierarchy check made the
// pod count as lost), and the pod counts as lost only when that part detaches or belongs to another unit.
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
        public const float SpotRangeMetres = 20000f;   // visual spotting radius while a pod is carried (not serialized)
        public const float LaserRangeMetres = 20000f;  // laser designation range while a pod is carried

        static readonly Dictionary<Component, float> laserBase = new Dictionary<Component, float>();
        static readonly Dictionary<Component, int> laserUsers = new Dictionary<Component, int>();
        FieldInfo laserRange; Component rangeOn;   // the designator this pod raised (null: not raised)

        void RaiseLaserRange()
        {
            if (rangeOn || !designator) return;
            laserRange ??= Up(designator.GetType(), "range");
            if (laserRange == null || laserRange.FieldType != typeof(float)) return;
            float now = (float)laserRange.GetValue(designator);
            if (!laserUsers.TryGetValue(designator, out int users) || users <= 0) { laserBase[designator] = now; users = 0; }
            laserUsers[designator] = users + 1; rangeOn = designator;
            if (now < LaserRangeMetres) laserRange.SetValue(designator, LaserRangeMetres);
        }

        void LowerLaserRange()
        {
            var d = rangeOn; rangeOn = null;
            if ((object)d == null || !laserUsers.TryGetValue(d, out int users)) return;
            if (--users > 0) { laserUsers[d] = users; return; }
            laserUsers.Remove(d);
            if (laserBase.TryGetValue(d, out float before) && d && laserRange != null && Mathf.Approximately((float)laserRange.GetValue(d), Mathf.Max(before, LaserRangeMetres))) laserRange.SetValue(d, before);
            laserBase.Remove(d);
        }

        static FieldInfo Up(Type t, string n)
        {
            for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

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
            // 0.35 dropped Aircraft.targetDetectors: take every TargetDetector on the aircraft (RaiseSpotting skips those without a visual range)
            if (t.GetField("targetDetectors", Any) == null)
                foreach (var c in aircraft.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c && c.GetType().Name == "TargetDetector" && !found.Contains(c)) found.Add(c);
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
            if (!part) { part = Ancestor(transform.parent, "UnitPart"); isDetached = part ? part.GetType().GetMethod("IsDetached", Any, null, Type.EmptyTypes, null) : null; }
            if (!aircraft && part && Up(part.GetType(), "parentUnit")?.GetValue(part) is Component u && u && Is(u.GetType(), "Aircraft")) aircraft = u;
            if (!aircraft) aircraft = Ancestor(transform.parent, "Aircraft");
            if (!aircraft) return false;
            if (!designator)
            {
                designator = aircraft.GetType().GetMethod("GetLaserDesignator", Any, null, Type.EmptyTypes, null)?.Invoke(aircraft, null) as Component;
                maxTargets = designator ? designator.GetType().GetField("maxTargets", Any) : null;
            }
            return designator && maxTargets != null;
        }

        bool Detached()
        {
            if (!aircraft) return true;
            if (!part) return !transform.IsChildOf(aircraft.transform);
            if (Up(part.GetType(), "parentUnit")?.GetValue(part) is Component u && u != aircraft) return true;
            return isDetached != null && isDetached.Invoke(part, null) is bool d && d;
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
                        // (no aircraft above it: a loadout-menu preview; only a pod on an aircraft that has no designator is reported)
                        if (!logged && aircraft && Time.time > 10f) { logged = true; Debug.LogWarning($"[Buccaneer] laser pod: no aircraft or laser designator above {name}; it adds nothing."); }
                        return;
                    }
                    if (Detached()) { lost = true; return; }
                    Change(targetsPerPod);
                    RaiseLaserRange();
                    RaiseSpotting();
                }
                else if (Detached())
                {
                    lost = true;
                    Change(-added);
                    LowerLaserRange();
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
            try { LowerLaserRange(); } catch (Exception) { rangeOn = null; }
            try { LowerSpotting(); } catch (Exception) { spotting = null; }
            added = 0;
        }
    }
}

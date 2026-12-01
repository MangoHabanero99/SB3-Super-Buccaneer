// Laser designator pod (Pave Spike v.3), staged 2026-11-29. Not yet compiled into SuperBuccaneer.Runtime.dll.
// Compile together with SuperBuccaneerSystems.cs at pull-in (see ../README.md); it shares the namespace and assembly.
//
// Sits on the pod store prefab (SuperBuccaneer_LaserPod). While the pod hangs on an aircraft, that aircraft's
// LaserDesignator.maxTargets is raised by targetsPerPod (1). Game facts (0.34.6 IL):
//   - Hardpoint.SpawnMount instantiates WeaponMount.prefab under the hardpoint transform and registers only the Weapon
//     components it finds, so a pod with no Weapon and no flags (radar, countermeasure, turret) adds no weapon station.
//   - LaserDesignator.LaseTargets clears lasedTargets every cycle and refills it with the first min(targets, maxTargets)
//     selected targets in line of sight, so raising or lowering maxTargets at any time takes effect on the next cycle.
// The count is given back when the pod's own UnitPart (the pylon section hull) detaches, when the pod leaves the
// aircraft's hierarchy, or when the pod is disabled or destroyed (rearm, loadout change, aircraft removed).
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class LaserPod : MonoBehaviour
    {
        // Serialized: primitives only (no custom serializable classes on runtime components, AGENTS 0.11.15).
        public int targetsPerPod = 1;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Component aircraft, designator, part;
        FieldInfo maxTargets;
        MethodInfo isDetached;
        int added;            // what this pod has added to the designator right now (0 or targetsPerPod)
        bool lost;            // the pod's section broke off: never count again
        float next;
        bool logged;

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
            if (delta > 0) Debug.Log($"[Buccaneer] laser pod on {(transform.parent ? transform.parent.name : "?")}: laser targets {before} -> {after}.");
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
                }
                else if (Detached())
                {
                    lost = true;
                    Change(-added);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] laser pod: " + e.Message); next = Time.time + 5f; }
        }

        void OnDisable()
        {
            try { if (added != 0) Change(-added); } catch (Exception) { }
            added = 0;
        }
    }
}

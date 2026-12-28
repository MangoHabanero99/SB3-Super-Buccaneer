// Our cockpit is drawn by the game's cockpit camera, as every stock plane's (pilot, 2026-12-28: "uncut within 3 meters of cockpit, 0.2m further out", then "IMPLEMENT IN BOTH").
// In the cockpit view the game draws the world from 0.2 m on with the main camera, and over it layers 3 (Cockpit) and 14 (CockpitAndExternal) from 0.01 to 5 m with a second one.
// On layer 0 our cockpit was drawn by the main camera, whose near clip then had to come close: the far map lost detail and far water flickered (B54).
// While one's own cockpit is looked from, its renderers go to 3 and everything else of the plane within that camera's 5 m to 14 (what stayed on 0 in front would be drawn over).
// On leaving, everything goes back to its layer, so outside views and other cameras see what they always did. The plane's renderers carry no colliders (the builder checks): no physics changes.
// The A-55B's A55BCockpitCamera.cs is this file with the namespace, the class name and LogName changed: change both together.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal static class CockpitCamera
    {
        const string LogName = "[Buccaneer]";
        // ---- both planes
        const int Cockpit = 3, Both = 14; const float Reach = 5f, LookEvery = 1f;      // m, the game's cockpit camera's far clip; s, for pages and lamps made later
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly Dictionary<GameObject, int> was = new Dictionary<GameObject, int>(); static readonly HashSet<Transform> inside = new HashSet<Transform>(); static readonly List<Renderer> found = new List<Renderer>(512); static readonly List<Material> materials = new List<Material>();
        static object owner; static float next; static bool failed;

        /// <summary>Each frame, after the view is known. eye: the main camera while this plane's cockpit is looked from, else null.</summary>
        internal static void Keep(object who, Component aircraft, Camera eye)
        {
            if (!eye || !aircraft) { Release(who); return; }
            if (failed) return; if (!ReferenceEquals(owner, who)) { Back(); owner = who; next = 0f; }
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + LookEvery;
            try { Move(aircraft, eye.transform.position); }
            catch (Exception e) { failed = true; Back(); owner = null; Debug.LogWarning(LogName + " the cockpit stays on the main camera: " + e.Message); }
        }
        internal static void Release(object who) { if (owner == null || !ReferenceEquals(owner, who)) return; owner = null; Back(); }
        static void Back() { foreach (var x in was) if (x.Key) x.Key.layer = x.Value; was.Clear(); }

        static void Move(Component aircraft, Vector3 eye)
        {
            inside.Clear(); foreach (var r in (Renderer[])Field(aircraft, "cockpitRenderers")) if (r) inside.Add(r.transform);
            Under(aircraft, eye); foreach (var p in (IEnumerable)Field(aircraft, "partLookup")) if (p is Component part && part) Under(part, eye);      // sections off the root
        }
        static void Under(Component root, Vector3 eye)
        {
            root.GetComponentsInChildren(true, found);      // what is off as well: a page or lamp may come on between two looks
            foreach (var r in found)
            {
                var g = r.gameObject; if (g.layer != 0 || r is ParticleSystemRenderer || r is TrailRenderer || r.bounds.SqrDistance(eye) > Reach * Reach) continue;
                if (g.TryGetComponent<Collider>(out var hit) && hit.enabled) continue;      // a store's: the layer also decides what it collides with
                bool own = Own(r.transform); if (!own && Clear(r)) continue;      // the main camera draws 14 too: outer glass there would tint twice. Stock leaves it on 0
                was[g] = 0; g.layer = own ? Cockpit : Both;
            }
            found.Clear();
        }
        static bool Clear(Renderer r) { r.GetSharedMaterials(materials); foreach (var m in materials) if (m && m.renderQueue <= 2500) return false; return true; }
        static bool Own(Transform t) { for (; t; t = t.parent) if (inside.Contains(t)) return true; return false; }      // a cockpit renderer, or made under one
        static object Field(object o, string name)
        {
            for (var t = o.GetType(); t != null; t = t.BaseType) if (t.GetField(name, Any) is FieldInfo f) return f.GetValue(o) ?? throw new Exception(name + " is empty");
            throw new Exception(name + " not found");
        }
    }
}

// 1.0.3 gear doors tear off on ground contact (pilot: "Gear bay doors don't break off when they hit the ground").
// Driven from Systems (FixedUpdate); no Harmony patch, no collider while attached.
//
// The bay doors are animated meshes on their sections (main doors and strut doors on the nacelles, the nose door on the
// forward fuselage) with no collider, so they pass through the ground in a belly landing or a wing-low scrape. Stock
// aircraft have no breakable doors either. Here each door's mesh bounds are probed under its lowest corners (rays from
// ProbeHeight above, own colliders skipped); a corner at or below the surface while the door moves at BreakSpeed or more
// against it tears the door off: it is re-parented to the game's floating origin (Datum.origin) keeping its world pose,
// gets a box collider (its mesh bounds, at least MinThickness thick) and a DoorMass rigidbody carrying the section's
// point velocity, ignores its own aircraft's colliders, and is destroyed after DebrisLifetime. The gear animation binds
// by hierarchy path, so a loose door is no longer posed. With the gear down the open doors hang about 0.8 m above the
// tyre contact (Blender v.68: main doors 1.256 m, nose door 1.280 m below the datum, tyres 2.083 m), so a normal or hard
// landing does not reach them. Strut doors already leave with a broken leg (Systems.BindGearBreak); a strut door that
// broke here first stays loose. Runs on every copy (it is visual debris); attached doors are probed only below
// CheckRadarAlt, doors on a detached section always.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    sealed class GearDoorBreakaway
    {
        // One line per door node.
        internal static readonly string[] DoorNames =
        {
            "gearDoor_L_main", "gearDoor_R_main", "gearDoor_L_strut", "gearDoor_R_strut", "noseGearDoor",
        };
        public const float BreakSpeed = 3f;        // m/s of the door against the surface it touches
        public const float ProbeHeight = 1.5f;     // rays start this far above each corner
        public const float ContactSkin = .02f;     // a corner within this of the surface counts as touching
        public const float CheckRadarAlt = 8f;     // attached doors are probed only below this radar altitude
        public const float DoorMass = 25f;         // kg, a light alloy panel
        public const float MinThickness = .02f;    // m, the debris box for the zero-thickness strut doors
        public const float DebrisLifetime = 60f;   // s

        sealed class Door
        {
            internal Transform node, homeParent;
            internal Rigidbody body;
            internal Bounds bounds;                // mesh bounds, node-local
            internal bool loose;
        }

        readonly Transform root;
        readonly List<Door> doors = new List<Door>();
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Vector3[] corners = new Vector3[8];
        Transform floatingOrigin;
        bool originResolved;

        internal int Count => doors.Count;

        internal GearDoorBreakaway(Transform root)
        {
            this.root = root;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var n = t.name;      // the engine makes a new string each time it is asked
                if (!byName.ContainsKey(n)) byName[n] = t;
            }
            foreach (var name in DoorNames)
            {
                if (!byName.TryGetValue(name, out var node)) continue;
                var filter = node.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                doors.Add(new Door { node = node, homeParent = node.parent, bounds = filter.sharedMesh.bounds });
            }
        }

        internal bool IsLoose(Transform node)
        {
            foreach (var door in doors)
                if (door.node == node) return door.loose;
            return false;
        }

        // ownColliders is asked for only when a ray meets something, so the probe costs a few raycasts per door.
        internal void Update(float radarAlt, Func<HashSet<Collider>> ownColliders)
        {
            HashSet<Collider> own = null;
            foreach (var door in doors)
            {
                if (door.loose || !door.node) continue;
                // A strut door handed to its broken leg (Systems.BindGearBreak) is that leg's debris now.
                if (door.node.parent != door.homeParent) continue;
                bool onAircraft = door.node.IsChildOf(root);
                if (onAircraft && radarAlt > CheckRadarAlt) continue;
                var body = door.body;
                if (!body || !door.node.IsChildOf(body.transform))
                    door.body = body = door.node.GetComponentInParent<Rigidbody>();
                if (!body) continue;
                // 1.0.3 crash cost: a section lying still (a wreck, or debris at rest) can never move a door corner at
                // BreakSpeed, so it is not probed; this stopped 4 rays per door every physics step on settled debris.
                if (!CanReachBreakSpeed(door, body)) continue;
                if (Touching(door, body, ref own, ownColliders, out var contact) && contact >= BreakSpeed)
                    TearOff(door, body, own ?? ownColliders());
            }
        }

        // Upper bound of any door point's speed: the body's linear speed plus its spin times the farthest the door reaches
        // from the body's centre of mass (door centre distance + half its world-space bounds diagonal).
        static bool CanReachBreakSpeed(Door door, Rigidbody body)
        {
            if (body.IsSleeping()) return false;
            var centre = door.node.TransformPoint(door.bounds.center);
            float reach = Vector3.Distance(centre, body.worldCenterOfMass) +
                          .5f * door.node.TransformVector(door.bounds.size).magnitude;
            return body.velocity.magnitude + body.angularVelocity.magnitude * reach >= BreakSpeed;
        }

        bool Touching(Door door, Rigidbody body, ref HashSet<Collider> own, Func<HashSet<Collider>> ownColliders, out float speed)
        {
            speed = 0f;
            var b = door.bounds;
            var m = door.node.localToWorldMatrix;
            int k = 0;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                        corners[k++] = m.MultiplyPoint3x4(new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z));
            Array.Sort(corners, (p, q) => p.y.CompareTo(q.y));
            bool touching = false;
            for (int i = 0; i < 4; i++)
            {
                var start = corners[i] + Vector3.up * ProbeHeight;
                int n = Physics.RaycastNonAlloc(start, Vector3.down, hits, ProbeHeight + ContactSkin, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                for (int h = 0; h < n; h++)
                {
                    var hit = hits[h];
                    if (!hit.collider) continue;
                    if (own == null) own = ownColliders();
                    if (own.Contains(hit.collider)) continue;
                    touching = true;
                    var relative = body.GetPointVelocity(corners[i]) - (hit.rigidbody ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero);
                    speed = Mathf.Max(speed, relative.magnitude);
                }
            }
            return touching;
        }

        void TearOff(Door door, Rigidbody body, HashSet<Collider> own)
        {
            door.loose = true;
            var node = door.node;
            var velocity = body.GetPointVelocity(node.position);
            var spin = body.angularVelocity;
            node.SetParent(FloatingOrigin(), true);

            var box = node.gameObject.AddComponent<BoxCollider>();
            var size = door.bounds.size;
            var scale = node.lossyScale;
            for (int i = 0; i < 3; i++)
                size[i] = Mathf.Max(size[i], MinThickness / Mathf.Max(Mathf.Abs(scale[i]), 1e-6f));
            box.center = door.bounds.center;
            box.size = size;
            foreach (var other in own)
                if (other && other != box) Physics.IgnoreCollision(box, other, true);

            var debris = node.gameObject.AddComponent<Rigidbody>();
            debris.mass = DoorMass;
            debris.interpolation = RigidbodyInterpolation.Interpolate;
            debris.collisionDetectionMode = CollisionDetectionMode.Discrete;
            debris.velocity = velocity;
            debris.angularVelocity = spin + UnityEngine.Random.insideUnitSphere * 4f;
            UnityEngine.Object.Destroy(node.gameObject, DebrisLifetime);
        }

        // The game's floating origin (Datum.origin) moves the world under the camera; debris must ride it, as stock
        // damage effects do (DamageParticles.ParentObjectCulled).
        Transform FloatingOrigin()
        {
            if (!originResolved)
            {
                originResolved = true;
                try
                {
                    Type datum = null;
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                        if (assembly.GetName().Name == "Assembly-CSharp") { datum = assembly.GetType("Datum", false); break; }
                    const BindingFlags statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                    var value = datum?.GetField("origin", statics)?.GetValue(null) ?? datum?.GetProperty("origin", statics)?.GetValue(null, null);
                    floatingOrigin = value as Transform;
                }
                catch (Exception) { floatingOrigin = null; }
            }
            return floatingOrigin;
        }
    }
}

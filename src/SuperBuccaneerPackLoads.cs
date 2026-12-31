// Bay loads of Aryx's weapon pack that the pack itself does not have (pilot, 2026-12-28: PGM-400LR x4). As the A-55B's (A55BPackStacks.cs): made in the player's memory once the game has listed
// its weapons, from the pack's own load of the same bomb. Without the pack there is nothing to make it from and no option. Nothing of the pack ships: only its names are here.
// One line a load: our key, the pack's load, and where each round hangs in the bay hardpoint's frame, measured by the editor's StorePackBay (5 mm from the door, two bombs and the ends included).
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public static class PackLoads
    {
        const string Set = "Weapon Bay";
        public static readonly (string key, string from, Vector3[] places)[] Loads =
        {
            ("SuperBuccaneer_pack_glidebomb400_x4", "aryx_glidebomb400_double_internal",
                new[] { new Vector3(-.277f, .03f, -1.48f), new Vector3(.277f, .03f, -1.48f), new Vector3(-.277f, .04f, 1.495f), new Vector3(.277f, .04f, 1.495f) }),
        };

        // The game sends a mount over the network as its place in Encyclopedia.IndexLookup, so with both planes installed ours must always come after the A-55B's: wait for its last one.
        // shortcut: an A-55B without its stacked loads (before 0.1.3) is waited for in vain, so ours comes anyway after Patience tries, two seconds apart.
        const string OtherPlane = "A55BEvictor_Local", OthersLast = "A55B_rear_pyre_x6"; const int Patience = 15; static int waited;
        static Transform shelf;   // inactive, kept through scene changes

        /// <summary>A plugin job, asked again every two seconds: does nothing once the loads are listed.</summary>
        internal static void Make()
        {
            var ours = GameCompat.AircraftBy(GameCompat.JsonKey); var prefab = ours ? Value(ours, "unitPrefab") as GameObject : null; if (!prefab) return;
            var type = Type.GetType("Encyclopedia, Assembly-CSharp", true); const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; var game = type.GetProperty("i", S)?.GetValue(null, null);
            if (!(type.GetField("WeaponLookup", S)?.GetValue(null) is IDictionary mounts) || !(Value(game, "IndexLookup") is IList index)) return;
            if (Loads.All(l => mounts.Contains(l.key) || !mounts.Contains(l.from))) return;      // all there, or no pack
            if (GameCompat.AircraftBy(OtherPlane) && !mounts.Contains(OthersLast) && Loads.Any(l => mounts.Contains(l.from)) && ++waited < Patience) return;
            Make(prefab, mounts, index);
        }

        /// <summary>On an aircraft prefab, with the game's two lists of weapon mounts.</summary>
        public static void Make(GameObject prefab, IDictionary mounts, IList index)
        {
            IList options = null; foreach (var s in (IEnumerable)Value(prefab.GetComponentInChildren(Type.GetType("WeaponManager, Assembly-CSharp", true), true), "hardpointSets")) if (Value(s, "name") as string == Set) options = Value(s, "weaponOptions") as IList;
            if (options == null) throw new Exception("no hardpoint set " + Set);
            foreach (var load in Loads)
            {
                if (!mounts.Contains(load.from)) continue;     // no pack
                if (!mounts.Contains(load.key))
                {
                    var made = Build(load.key, load.places, (ScriptableObject)mounts[load.from]);
                    made.GetType().GetInterface("INetworkDefinition").GetProperty("LookupIndex").SetValue(made, index.Count, null); index.Add(made); mounts.Add(load.key, made);
                }
                if (!options.Contains(mounts[load.key])) options.Add(mounts[load.key]);
            }
        }

        static ScriptableObject Build(string key, Vector3[] places, ScriptableObject source)
        {
            if (!shelf) { var h = new GameObject("SB-3 pack loads"); h.SetActive(false); shelf = h.transform; if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(h); }
            var weapon = Type.GetType("Weapon, Assembly-CSharp", true); var root = UnityEngine.Object.Instantiate((GameObject)Value(source, "prefab"), shelf, false); root.name = key;
            var rounds = root.GetComponentsInChildren(weapon, true).Select(w => w.transform).ToList(); if (rounds.Count == 0 || rounds.Any(t => t.parent != root.transform)) throw new Exception(source.name + " is not laid out as expected");
            for (int i = 1; i < rounds.Count; i++) UnityEngine.Object.DestroyImmediate(rounds[i].gameObject);      // one round of theirs, set at each of our places
            for (int i = 0; i < places.Length; i++)
            {
                var r = i == places.Length - 1 ? rounds[0] : UnityEngine.Object.Instantiate(rounds[0].gameObject, root.transform, false).transform;
                r.localPosition = places[i]; Put(r.GetComponent(weapon), "priority", i);
            }
            var mount = UnityEngine.Object.Instantiate(source); mount.name = key; mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
            int n = places.Length, had = Mathf.Max(1, (int)Value(source, "ammo")); float empty = (float)Value(source, "emptyMass");
            Put(mount, "jsonKey", key); Put(mount, "prefab", root); Put(mount, "ammo", n); Put(mount, "mountName", Value(Value(source, "info"), "weaponName") + " x" + n); Put(mount, "sortWeapons", false);      // they leave in the order of the table
            Put(mount, "mass", empty + ((float)Value(source, "mass") - empty) / had * n); return mount;
        }

        static object Value(object o, string field) => o == null ? null : GameCompat.Fld(o.GetType(), field)?.GetValue(o);
        static void Put(object o, string field, object value) => (GameCompat.Fld(o.GetType(), field) ?? throw new Exception(o.GetType().Name + " has no " + field)).SetValue(o, value);
    }
}

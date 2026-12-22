// One pool of airframes for the SB-3 and the A-19 (pilot, 2026-12-21: "ADD ability for SB-3 to get stockpile by A-19 factories; they
// should share the pool of aircraft available"). The game keeps one count a faction and aircraft type (FactionHQ.AircraftSupply); its
// menu, reserve requests, AI spawns and Factory.Produce all go through it, so holding the two counts equal is the whole of it: whatever
// changes one (a factory's new A-19, an SB-3 bought, returned or flown by the AI) changes the other by the same amount.
// On the server or host only; clients see the counts the game already sends them. Run by the plugin every Every seconds, no patches.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    static class SharedSupply
    {
        internal const float Every = .25f;
        const string Ours = "SuperBuccaneerS1A_Local", Partner = "CAS1";      // the A-19 Brawler
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // the player's choice (Plugin's config). A faction keeps the one it began its mission with: joining two stocks that have moved apart
        // would add them up.
        internal static bool Enabled = true; static readonly HashSet<UnityEngine.Object> apart = new HashSet<UnityEngine.Object>();

        static MethodInfo allHqs, get, modify, add; static PropertyInfo encyclopedia, isServer; static FieldInfo aircraftList;
        static UnityEngine.Object ours, partner; static readonly Dictionary<UnityEngine.Object, int> pools = new Dictionary<UnityEngine.Object, int>(); static readonly List<UnityEngine.Object> gone = new List<UnityEngine.Object>();
        static readonly HashSet<UnityEngine.Object> unsettled = new HashSet<UnityEngine.Object>();      // the game threw while the two counts were being set

        // the shared count after both sides moved from `last`; a first look adds two different starting stocks and takes equal ones as one pool
        internal static int Pool(bool known, int last, int a, int b) => Mathf.Max(0, known ? last + (a - last) + (b - last) : a == b ? a : a + b);

        static bool Bind()
        {
            if (get != null) return true;
            var hq = Type.GetType("FactionHQ, Assembly-CSharp", false); var registry = Type.GetType("FactionRegistry, Assembly-CSharp", false); var book = Type.GetType("Encyclopedia, Assembly-CSharp", false);
            var unit = Type.GetType("UnitDefinition, Assembly-CSharp", false); if (hq == null || registry == null || book == null || unit == null) throw new Exception("game types not found");
            allHqs = registry.GetMethod("GetAllHQs", Any); modify = hq.GetMethod("ModifyUnitSupply", Any, null, new[] { unit, typeof(int) }, null); add = hq.GetMethod("AddSupplyUnit", Any, null, new[] { unit, typeof(int) }, null);
            isServer = hq.GetProperty("IsServer", Any); encyclopedia = book.GetProperty("i", Any); aircraftList = book.GetField("aircraft", Any); get = hq.GetMethod("GetUnitSupply", Any, null, new[] { unit }, null);
            if (allHqs == null || modify == null || add == null || isServer == null || encyclopedia == null || aircraftList == null || get == null) { get = null; throw new Exception("game members not found"); }
            return true;
        }
        static bool Definitions()
        {
            if (ours && partner) return true;
            var book = encyclopedia.GetValue(null, null); if (!(book is UnityEngine.Object o) || !o || !(aircraftList.GetValue(book) is IEnumerable list)) return false;
            foreach (var d in list)
            {
                if (!(d is UnityEngine.Object u) || !u) continue;
                FieldInfo key = null; for (var t = d.GetType(); t != null && key == null; t = t.BaseType) key = t.GetField("jsonKey", Any | BindingFlags.DeclaredOnly);
                string k = key?.GetValue(d) as string; if (k == Ours) ours = u; else if (k == Partner) partner = u;
            }
            return ours && partner;
        }
        static int Count(object hq, UnityEngine.Object d) => (int)get.Invoke(hq, new object[] { d });

        // AddSupplyUnit hands the whole amount over as one airframe when a pilot is waiting, so only one goes through it
        static void Raise(object hq, UnityEngine.Object d, int n) { add.Invoke(hq, new object[] { d, 1 }); if (n > 1) modify.Invoke(hq, new object[] { d, n - 1 }); }

        static void Settle(object hq, int pool)
        {
            int a = Count(hq, partner), b = Count(hq, ours); if (a != pool) modify.Invoke(hq, new object[] { partner, pool - a }); if (b != pool) modify.Invoke(hq, new object[] { ours, pool - b });
        }

        internal static void Step()
        {
            if (!Bind() || !(allHqs.Invoke(null, null) is IEnumerable hqs)) return;
            foreach (var each in hqs)
            {
                if (!(each is UnityEngine.Object hq) || !hq || !(isServer.GetValue(each, null) is bool server) || !server) continue;
                if (!Definitions()) return;
                if (apart.Contains(hq)) continue; if (!Enabled && !pools.ContainsKey(hq)) { apart.Add(hq); continue; }
                if (unsettled.Contains(hq) && pools.TryGetValue(hq, out int half)) Settle(each, half);      // finish that first, or the half done change counts twice
                unsettled.Remove(hq); int a = Count(each, partner), b = Count(each, ours); bool known = pools.TryGetValue(hq, out int last); if (known && a == last && b == last) continue;
                int pool = Pool(known, last, a, b); pools[hq] = pool; unsettled.Add(hq);
                // up through AddSupplyUnit, which first serves a pilot waiting for that type (the airframe then leaves the pool); down directly
                if (pool > b) Raise(each, ours, pool - b); if (pool > a) Raise(each, partner, pool - a);
                a = Count(each, partner); b = Count(each, ours); pool = Mathf.Min(pool, Mathf.Min(a, b));
                pools[hq] = pool; Settle(each, pool); unsettled.Remove(hq);
            }
            apart.RemoveWhere(k => !k); gone.Clear(); foreach (var k in pools.Keys) if (!k) gone.Add(k); foreach (var k in gone) { pools.Remove(k); unsettled.Remove(k); }
        }
    }
}
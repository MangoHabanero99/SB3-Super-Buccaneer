// Where a mission's SB-3s come from (pilot, 2026-12-28: "make it so the factory doesnt share stock but gives +1 to SB3 stock instead same time as when the factory finishes"; "for heartland and
// the archipelago, both sides should spawn it. for cold front, only PALA should have factories for it"; "give config options to adjust as well"). Before, the SB-3 and the A-19 drew on one pool.
//  - Each time a factory finishes an A-19, its side also gets one SB-3, in a stock of its own. A plane taken or brought back changes only its own type's count.
//  - A mission's starting A-19s count the same way, once, unless the mission stocks SB-3s itself. So the free flights still have them.
//  - Switched: factories that build ours instead of what the mission says, as the game's missions do it (ModifyFactoryOutcome): Factory.ChangeProductionType.
// On the server or host only, which sends the counts to everybody. No patches; the game's mission files are not touched.
// The A-55B's A55BFactoryStock.cs is this file with the lines under "this plane" changed: change both together.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public static class FactoryStock
    {
        // ---- this plane
        const string Ours = "SuperBuccaneerS1A_Local", Partner = "CAS1", LogName = "[Buccaneer]";      // jsonKeys; CAS1 is the A-19 Brawler
        // one line a map: the keys its missions name it by (MapKey.Path; none is the Heartland), its setting's name, who gets ours
        public static readonly Map[] Maps =
        {
            new Map { keys = new[] { "", "Terrain1" }, name = "Heartland", sides = Both },
            new Map { keys = new[] { "Terrain_naval" }, name = "Ignus Archipelago", sides = Both },
            new Map { keys = new[] { "Inland", "Terrain_inland1" }, name = "Inverno Highlands (Cold Front)", sides = Pala },
        };
        // mission | side | building | what it built (anything else is left alone). In Cold Front only BDF has A-19 factories; Pathara and Kramenka have two T/A-30 factories each, and one of each goes on
        public static readonly (string mission, string faction, string building, string from)[] Switched =
        {
            ("Cold Front", "Primeva", "factory_tall_N13-5", "trainer"),    // Pathara
            ("Cold Front", "Primeva", "factory_tall_N8-2", "trainer"),     // Kramenka
        };
        // mission | side | ours in stock at the start, where the side has no partner planes to count (pilot, 2026-12-28: "Give PALA 1 SB3 stock beginning of cold front")
        static readonly (string mission, string faction, int count)[] Start = { ("Cold Front", "Primeva", 1) };
        // ---- both planes
        public const string Both = "Both", Bdf = "BDF", Pala = "PALA", None = "None";
        public sealed class Map { public string[] keys; public string name, sides; }
        public static bool InMissions = true; public static float SwitchedMinutes = 10f;      // the player's settings, taken when a mission begins; the host's count
        internal const float Every = .25f; const int MostFailures = 20;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        public static bool Gets(string sides, string faction) => sides == Both || sides == Bdf && faction == "Boscali" || sides == Pala && faction == "Primeva";
        /// <summary>One more plane of ours: the factory builds the partner, did so at the last look too, and has finished one since. A change of type also sets the time, and is no plane.</summary>
        public static bool Finished(bool partnerWas, float timeWas, bool partner, float time) => partnerWas && partner && time != timeWas;

        /// <summary>What a mission says: who gets ours, its factories, and each side's starting stock of ours.</summary>
        public sealed class Plan { public string sides = Both; public List<object> factories = new List<object>(); public List<(object saved, string faction, string from)> switched = new List<(object, string, string)>(); public Dictionary<string, int> start = new Dictionary<string, int>(); }
        public static Plan Read(object mission)
        {
            var plan = new Plan(); string name = Get(mission, "Name") as string; bool any = false;
            if (Get(mission, "buildings") is IEnumerable buildings) foreach (var b in buildings)
            {
                var type = Get(Get(b, "factoryOptions"), "productionType") as string; if (string.IsNullOrEmpty(type)) continue;
                plan.factories.Add(b); any |= type == Partner; var id = Get(b, "private_uniqueName") as string;
                foreach (var s in Switched) if (s.mission == name && s.building == id) { any = true; plan.switched.Add((b, s.faction, s.from)); }
            }
            // sides are chosen, and the whole switched off, only where factories supply ours: a free flight stocks everything for everybody
            string key = Get(Get(mission, "MapKey"), "Path") as string ?? ""; if (any && !InMissions) plan.sides = None; else if (any) foreach (var m in Maps) if (Array.Exists(m.keys, k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase))) plan.sides = m.sides;
            plan.switched.RemoveAll(s => !Gets(plan.sides, s.faction));
            if (Get(mission, "factions") is IEnumerable factions) foreach (var f in factions)
            {
                int partner = 0; bool own = false; if (!(Get(f, "factionName") is string side) || !(Get(f, "supplies") is IEnumerable supplies)) continue;
                foreach (var u in supplies) { var t = Get(u, "UnitType") as string; if (t == Partner) partner += (int)Get(u, "Count"); else if (t == Ours) own = true; }
                if (partner > 0 && !own && Gets(plan.sides, side)) plan.start[side] = partner;
            }
            foreach (var s in Start) if (s.mission == name && Gets(plan.sides, s.faction)) plan.start[s.faction] = (plan.start.TryGetValue(s.faction, out int n) ? n : 0) + s.count;
            return plan;
        }

        sealed class Look { public object saved; public Component factory; public bool partner; public float time; }
        static object missionWas; static Plan plan; static float minutes, nextTry; static int failures;
        static readonly List<Look> looks = new List<Look>(); static readonly HashSet<UnityEngine.Object> stocked = new HashSet<UnityEngine.Object>();
        static Type factoryType; static MethodInfo add, count, modify, allHqs, changeType, changeTime; static PropertyInfo current, isServer, hqIsServer, unitHq; static FieldInfo product, finished, attached, lookup, stock; static PropertyInfo stocks;

        static void Bind()
        {
            Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true); var hq = T("FactionHQ"); var unit = T("UnitDefinition"); factoryType = T("Factory"); var pair = new[] { unit, typeof(int) };
            M(out add, hq, "AddSupplyUnit", pair); M(out modify, hq, "ModifyUnitSupply", pair); M(out count, hq, "GetUnitSupply", unit); M(out allHqs, T("FactionRegistry"), "GetAllHQs"); M(out changeType, factoryType, "ChangeProductionType", typeof(string)); M(out changeTime, factoryType, "ChangeProductionTime", typeof(float));
            P(out current, T("MissionManager"), "CurrentMission"); P(out isServer, factoryType, "IsServer"); P(out hqIsServer, hq, "IsServer"); P(out unitHq, T("Unit"), "NetworkHQ");
            product = F(factoryType, "productionUnit"); finished = F(factoryType, "lastProductionTime"); attached = F(factoryType, "attachedUnit"); lookup = F(T("Encyclopedia"), "Lookup"); stock = F(hq, "AircraftSupply"); stocks = stock.FieldType.GetProperty("Count") ?? throw new Exception("AircraftSupply.Count not found");
        }
        static void M(out MethodInfo m, Type t, string n, params Type[] p) => m = t.GetMethod(n, Any & ~BindingFlags.DeclaredOnly, null, p, null) ?? throw new Exception(t.Name + "." + n + " not found");
        static void P(out PropertyInfo p, Type t, string n) { p = null; for (var x = t; x != null && p == null; x = x.BaseType) p = x.GetProperty(n, Any); if (p == null) throw new Exception(t.Name + "." + n + " not found"); }
        static FieldInfo Up(Type t, string n) { for (; t != null; t = t.BaseType) if (t.GetField(n, Any) is FieldInfo f) return f; return null; }
        static FieldInfo F(Type t, string n) => Up(t, n) ?? throw new Exception(t.Name + "." + n + " not found");
        static object Get(object o, string field) => o == null ? null : Up(o.GetType(), field)?.GetValue(o);
        /// <summary>Binds the game's members; throws with the name of one that is missing. For the editor's check.</summary>
        public static void Test() => Bind();

        /// <summary>A plugin job, each frame; looks every quarter second.</summary>
        internal static void Step()
        {
            if (failures >= MostFailures || Time.unscaledTime < nextTry) return; nextTry = Time.unscaledTime + Every;
            try { Do(); failures = 0; }
            catch (Exception e)      // a mission loading or closing under it: tried again
            {
                nextTry = Time.unscaledTime + 1f; if (++failures == MostFailures) Debug.LogWarning(LogName + " factory stock stopped: " + (e.InnerException ?? e).Message);
            }
        }
        static void Do()
        {
            if (lookup == null) Bind(); var mission = current.GetValue(null, null);
            if (!ReferenceEquals(mission, missionWas))
            {
                looks.Clear(); stocked.Clear(); plan = null; missionWas = mission; if (mission == null) return;
                minutes = SwitchedMinutes; plan = Read(mission); foreach (var f in plan.factories) looks.Add(new Look { saved = f });
            }
            if (plan == null || !(lookup.GetValue(null) is IDictionary book) || !book.Contains(Ours) || !book.Contains(Partner)) return; object ours = book[Ours], partner = book[Partner];
            foreach (var l in looks)
            {
                if (!l.factory) { var unit = Get(l.saved, "Unit") as Component; l.factory = unit ? unit.GetComponent(factoryType) : null; if (!l.factory) continue; l.partner = false; }      // not there yet, or gone
                if (!(bool)isServer.GetValue(l.factory, null)) continue; var makes = product.GetValue(l.factory);
                foreach (var (saved, _, from) in plan.switched) if (ReferenceEquals(saved, l.saved) && Get(makes, "jsonKey") as string == from) { changeType.Invoke(l.factory, new object[] { Ours }); changeTime.Invoke(l.factory, new object[] { Mathf.Max(1f, minutes) * 60f }); }
                bool is_ = ReferenceEquals(makes, partner); float time = (float)finished.GetValue(l.factory); bool one = Finished(l.partner, l.time, is_, time); l.partner = is_; l.time = time; if (!one) continue;
                var owner = attached.GetValue(l.factory) as UnityEngine.Object; var hq = owner ? unitHq.GetValue(owner, null) as UnityEngine.Object : null; if (hq &&      /* captured: the new side's; destroyed: nobody's */ Gets(plan.sides, Side(hq))) add.Invoke(hq, new object[] { ours, 1 });      // through the game's own way in: a player waiting for one gets it
            }
            if (plan.start.Count == 0) return;
            foreach (var each in (IEnumerable)allHqs.Invoke(null, null))
                if (each is UnityEngine.Object hq && hq && (bool)hqIsServer.GetValue(hq, null) && !stocked.Contains(hq) && plan.start.TryGetValue(Side(hq) ?? "", out int n) && (int)stocks.GetValue(stock.GetValue(hq), null) > 0)      // the game has filled its stocks
                { stocked.Add(hq); if ((int)count.Invoke(hq, new[] { ours }) == 0) modify.Invoke(hq, new object[] { ours, n }); }
        }
        static string Side(object hq) => Get(Get(hq, "faction"), "factionName") as string;
    }
}

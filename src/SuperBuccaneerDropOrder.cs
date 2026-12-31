// The order rounds of one kind leave the aircraft (pilot, 2026-12-29: "expending munitions from outermost pylons to innermost and then the bomb bay last"). As the A-55B's (A55BDropOrder.cs).
// The game keeps every round of a kind in one list (WeaponStation.Weapons) and fires it from the front. It sorts the list once, when the stores are hung: by the rack's own number, then by the
// distance from the aircraft's middle, fore and aft included, so the ends of the bay came before the inner pylons. (0.35 IL: WeaponManager.OrganizeWeaponStations, WeaponStation.SortWeapons, LaunchMount.)
// This puts each new list in one order: pylons before the bay; outer pylon to inner; left and right in turn; on a rack its own number, then outer, then front; the bay keeps the game's order.
// On the aircraft's root (SuperBuccaneerSync.Apply). Runs when the game says a load is hung (WeaponManager.OnWeaponsLoaded, raised right after its own sort), so a mission's ammunition change cannot come in between.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class DropOrder : MonoBehaviour
    {
        const float SameStep = .3f;   // pylons as far out as each other are one step (left and right are not the same to the millimetre)
        readonly Dictionary<object, int> done = new Dictionary<object, int>();   // station -> rounds in it when it was put in order
        Component aircraft, manager; FieldInfo fStations, fWeapons, fIndex; bool failed;

        void Awake()      // before the game hangs the first load
        {
            try { Bind(); manager.GetType().GetEvent("OnWeaponsLoaded").AddEventHandler(manager, (Action)Loaded); } catch (Exception e) { Fail(e); }
        }

        void Loaded()
        {
            if (failed) return;
            try { Look(); } catch (Exception e) { Fail(e); }
        }

        void Fail(Exception e) { failed = true; Debug.LogWarning("SB-3 DropOrder: rounds leave in the game's own order: " + e.Message); }

        void Bind()
        {
            aircraft = GetComponent(Type.GetType("Aircraft, Assembly-CSharp", true)); var station = Type.GetType("WeaponStation, Assembly-CSharp", true);
            fStations = Need(aircraft.GetType(), "weaponStations"); fWeapons = Need(station, "Weapons"); fIndex = Need(station, "weaponIndex");
            // through the aircraft's own field: the parts leave the root when their physics start, so a search of the children finds nothing in flight (B61)
            manager = Need(aircraft.GetType(), "weaponManager").GetValue(aircraft) as Component; if (!manager) throw new Exception("no weapon manager");
        }

        void Look()
        {
            if (!manager) Bind();
            if ( !(FastRead.Object(fStations, aircraft) is IList stations)) return;
            if (stations.Count == 0) { done.Clear(); return; }
            for (int i = 0; i < stations.Count; i++)
            {
                var s = stations[i]; if (s == null || !(FastRead.Object(fWeapons, s) is IList w)) continue;
                if (done.TryGetValue(s, out int n) && n == w.Count) continue;
                done[s] = w.Count; int gone = FastRead.Int(fIndex, s, 0); if (w.Count - gone < 2) continue;
                var left = Sorted(w.Cast<Component>().Skip(gone)); for (int k = 0; k < left.Length; k++) w[gone + k] = left[k];
            }
        }

        static FieldInfo Need(Type t, string name) => GameCompat.Fld(t, name) ?? throw new Exception(t.Name + " has no " + name);

        Component[] Sorted(IEnumerable<Component> weapons)
        {
            var pylons = new List<(Transform at, float side)>();
            foreach (var set in (IEnumerable)Need(manager.GetType(), "hardpointSets").GetValue(manager))
            {
                if (((string)Need(set.GetType(), "name").GetValue(set)).Contains("Bay")) continue;
                foreach (var h in (IEnumerable)Need(set.GetType(), "hardpoints").GetValue(set))
                    if (Need(h.GetType(), "transform").GetValue(h) is Transform t && t) pylons.Add((t, transform.InverseTransformPoint(t.position).x));
            }
            pylons = pylons.OrderByDescending(p => Mathf.Abs(p.side)).ToList();
            var step = new int[pylons.Count]; for (int i = 1; i < step.Length; i++) step[i] = step[i - 1] + (Mathf.Abs(pylons[i - 1].side) - Mathf.Abs(pylons[i].side) > SameStep ? 1 : 0);
            var fPriority = Need(Type.GetType("Weapon, Assembly-CSharp", true), "priority");
            var rounds = weapons.Select(c => (c, p: c ? pylons.FindIndex(q => c.transform.IsChildOf(q.at)) : -1)).ToArray();
            // a round's turn on its own pylon, measured in the pylon's frame so that every player's game finds the same order
            var wing = rounds.Where(r => r.p >= 0).GroupBy(r => r.p).SelectMany(g => g
                .Select(r => (r.c, at: pylons[g.Key].at.InverseTransformPoint(r.c.transform.position)))
                .OrderBy(r => (int)fPriority.GetValue(r.c)).ThenByDescending(r => Mathf.Round(r.at.x * Mathf.Sign(pylons[g.Key].side) * 20f)).ThenByDescending(r => r.at.z)
                .Select((r, turn) => (r.c, p: g.Key, turn)));
            return wing.OrderBy(r => step[r.p]).ThenBy(r => r.turn).ThenBy(r => pylons[r.p].side).Select(r => r.c).Concat(rounds.Where(r => r.p < 0).Select(r => r.c)).ToArray();
        }
    }
}

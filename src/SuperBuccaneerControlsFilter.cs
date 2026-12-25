// The SB-3's own controls filter (2026-12-24, stock setup audit): the AI's low flight steers here (AiLow), and the roll command is
// cut with speed on its way to the game's ControlSurface components, whose travel is fixed (Systems.rollShare).
// The game's way, as its helicopters' HeloControlsFilter: Aircraft.FilterInputs calls the filter the aircraft names, once each physics
// step between reading the stick and the fly-by-wire. Only our aircraft have it, no game method is patched. It took the place of the
// Harmony patch of 2026-12-21.
// OwnFilter.Put gives it to one aircraft at its spawn, with the values of the game's own filter, which stays where it is, unused. The type is
// asked for by name: if a game update changes the method, only this fails and the aircraft flies as the game's own.
// Game copy only (SUPER_BUCCANEER_RELEASE): it is compiled against the game's Assembly-CSharp.
#if SUPER_BUCCANEER_RELEASE
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class SB3ControlsFilter : ControlsFilter
    {
        public override void Filter(ControlInputs inputs, Vector3 rawInputs, Rigidbody rb, float gForce, bool flightAssist)
        {
            if (AiLow.ByFilter.TryGetValue(this, out var ai)) ai.Steer(inputs, rb);
            base.Filter(inputs, rawInputs, rb, gForce, flightAssist);
            if (owner is object) inputs.roll *= owner.rollShare;
        }
        internal Systems owner;
    }

    internal static class OwnFilter
    {
        internal static void Put(Component aircraft)
        {
            var ours = typeof(OwnFilter).Assembly.GetType("SuperBuccaneerS1A.SB3ControlsFilter", true); var at = TfrCore.Need(aircraft.GetType(), "controlsFilter");
            if (!(at.GetValue(aircraft) is Component stock) || !stock) throw new Exception("no controls filter");
            if (stock.GetType() == ours) return;
            if (stock.GetType() != ours.BaseType) throw new Exception("another mod's controls filter: " + stock.GetType());
            var mine = stock.gameObject.AddComponent(ours); Copy(stock, mine); ((SB3ControlsFilter)mine).owner = aircraft.GetComponent<Systems>(); at.SetValue(aircraft, mine);
        }
        internal static void Copy(object from, object to)
        {
            foreach (var f in from.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) f.SetValue(to, f.GetValue(from));
        }
    }
}
#endif

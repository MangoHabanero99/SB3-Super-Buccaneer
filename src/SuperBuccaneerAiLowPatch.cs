// The SB-3's one Harmony patch (approved by the pilot, 2026-12-21, for the AI's low flight): a prefix on ControlsFilter.Filter, which
// every aircraft calls each physics step between reading the stick and the fly-by-wire. It does nothing unless the filter belongs to
// an SB-3 (AiLow then acts only while the game's AI flies it in combat); the game's method always runs after it, unchanged. The A-55B
// patches the same method under its own id, each for its own aircraft.
// Installed when the first SB-3 spawns. If the method is not there or has changed (a game update), Install throws and the AI flies
// as the game's own. Release DLL only: the editor copy has no Harmony.
#if SUPER_BUCCANEER_RELEASE
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal static class AiLowPatch
    {
        static bool installed;
        internal static void Install()
        {
            if (installed) return;
            var filter = Type.GetType("ControlsFilter, Assembly-CSharp")?.GetMethod("Filter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var p = filter?.GetParameters();
            if (p == null || p.Length < 3 || p[0].ParameterType.Name != "ControlInputs" || p[2].ParameterType != typeof(Rigidbody))
                throw new Exception("ControlsFilter.Filter not found as expected");
            new Harmony("superbuccaneer.sb3.ailow").Patch(filter, prefix: new HarmonyMethod(typeof(AiLowPatch).GetMethod(nameof(Before), BindingFlags.Static | BindingFlags.NonPublic)));
            installed = true;
        }

        static void Before(object __instance, object __0, Rigidbody __2)
        {
            if (AiLow.ByFilter.TryGetValue(__instance, out var ai)) ai.Steer(__0, __2);
        }
    }
}
#endif
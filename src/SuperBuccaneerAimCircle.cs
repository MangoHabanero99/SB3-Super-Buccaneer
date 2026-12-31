// The laser weapon's circle on the 3D HUD (pilot, 2026-12-30: "Shouldn't it be a smaller circle than the agr24 and not a bigger one?"). The flat HUD draws it by its real angle (HUDLaserGuidedState:
// arc / 8). The 3D one draws it as a share of the weapon's own limit (PhysicalHUDLaserGuidedState: arc / minAlignment), which is the same only for a limit of 8 degrees, as every stock laser weapon has: the
// AGR-50's 4 came out twice too big. Its base size is set to limit / 8 here, once on each circle; the game makes a new one whenever a weapon is selected. Nothing of the game's is patched.
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    static class AimCircle
    {
        const float StockLimit = 8f;      // degrees
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Type hudType; static FieldInfo state; static UnityEngine.Object done; static bool failed;

        /// <summary>Every frame on the local pilot's HUD.</summary>
        internal static void Step(Component game)
        {
            if (failed || !game) return;
            try
            {
                if (state == null) { hudType = game.GetType().Assembly.GetType("CombatHUD", true); state = hudType.GetField("weaponState", Any) ?? throw new Exception("CombatHUD.weaponState not found"); }
                var hud = GameCompat.Single(hudType); if (!hud) return;
                var now = state.GetValue(hud) as UnityEngine.Object; if (!now || ReferenceEquals(now, done)) return;
                done = now; var t = now.GetType(); if (t.Name != "PhysicalHUDLaserGuidedState") return;
                FieldInfo F(string n) => t.GetField(n, Any) ?? throw new Exception(t.Name + "." + n + " not found");
                float share = (float)F("minAlignment").GetValue(now) / StockLimit; if (share <= 0f || Mathf.Approximately(share, 1f)) return;
                foreach (var n in new[] { "initialOuterScale", "initialInnerScale", "initialTextPos" }) { var f = F(n); f.SetValue(now, (Vector3)f.GetValue(now) * share); }
                F("currentMaxArcPrev").SetValue(now, -1f);      // drawn anew
            }
            catch (Exception e) { failed = true; Debug.LogWarning("[Buccaneer]: the 3D HUD's laser circle keeps the game's size: " + e.Message); }
        }
    }
}

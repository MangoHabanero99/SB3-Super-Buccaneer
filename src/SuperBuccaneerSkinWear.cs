// 1.1.1 WIP (S2.A v.81; pilot, 2026-12-01: the baked wear "looks very pixelated").
// The darkening service wear (seam grime, dust streaks, exhaust soot, mottle) is one shared per-texel map in the skin
// material's _BasecolorDmg slot instead of being held flat over 8/16-texel squares in each of the 11 liveries.
// Native AircraftSkin (0.34.6, read from the compiled shader): albedo = lerp(base, base * _BasecolorDmg.rgb, D),
// smoothness and metallic x (1 - D (1 - dmg.r)), alpha lerp(0.52, dmg.a, D), normal lerp(_Normal, _NormalDmg, D),
// with D = 1 - saturate(_HitPoints / 100). So the map shows in full only at _HitPoints 0. The prefab material ships 0,
// but native UnitPart.ApplyDamage writes the part's hit points to the first material of every damageMaterial.renderers
// entry (our section skins, which carry the livery that way) and then raises onApplyDamage (game IL). This puts 0 back
// from that event, in the same call, before anything is drawn. Our damage look is the modelled damage skins; the
// stock texture darkening was never used (its map was a neutral 4x4 before v.81).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal static class SkinWear
    {
        internal const float HeldHitPoints = 0f;
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int HitPoints = Shader.PropertyToID("_HitPoints");

        // Binds every UnitPart that lists skin renderers, under root and under each hull, once each; returns how many.
        // 1.1.1 fix: on an air spawn (complex physics) the hulls are already off the root when this runs, so a search under
        // the root alone bound 17 of the prefab's 46 skin parts (Night Strike, 2026-12-01): exactly the 29 hulls were missing.
        internal static int Bind(Component root, Component[] hulls, Type unitPart, EventInfo applyEvent)
        {
            var damageMaterial = unitPart.GetField("damageMaterial", Fields);
            var renderersField = damageMaterial?.FieldType.GetField("renderers", Fields);
            if (applyEvent == null || renderersField == null)
                throw new MissingMemberException("UnitPart.onApplyDamage / damageMaterial.renderers");
            var bind = typeof(SkinWear).GetMethod(nameof(BindPart), BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(applyEvent.EventHandlerType.GetGenericArguments()[0]);
            int bound = 0;
            var parts = new List<Component>(root.GetComponentsInChildren(unitPart, true));
            if (hulls != null)
                foreach (var hull in hulls)
                    if (hull) parts.AddRange(hull.GetComponentsInChildren(unitPart, true));
            var seen = new HashSet<Component>();
            foreach (var part in parts)
            {
                if (!seen.Add(part)) continue;
                var holder = damageMaterial.GetValue(part);
                var list = holder == null ? null : renderersField.GetValue(holder) as IList;
                if (list == null || list.Count == 0) continue;
                var skins = new List<Renderer>(list.Count);
                foreach (var item in list)
                    if (item is Renderer r && r) skins.Add(r);
                if (skins.Count == 0) continue;
                var array = skins.ToArray();
                Hold(array);
                bind.Invoke(null, new object[] { part, applyEvent, array });
                bound++;
            }
            return bound;
        }

        static void BindPart<T>(Component part, EventInfo ev, Renderer[] skins)
        {
            Action<T> handler = _ => Hold(skins);
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        static void Hold(Renderer[] skins)
        {
            for (int i = 0; i < skins.Length; i++)
            {
                var skin = skins[i];
                if (!skin) continue;
                var material = skin.sharedMaterial; // the instance ApplyDamage just wrote, never a new one
                if (material && material.HasProperty(HitPoints) && material.GetFloat(HitPoints) != HeldHitPoints)
                    material.SetFloat(HitPoints, HeldHitPoints);
            }
        }
    }
}

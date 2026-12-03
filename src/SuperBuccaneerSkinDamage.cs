// 1.2.1 WIP (S2.A v.90, checkpoint 5A; pilot 2026-12-02: "Let's go with stock style").
// Native AircraftSkin (0.34.6, read from the compiled shader): albedo = lerp(base, base * _BasecolorDmg.rgb, D),
// smoothness and metallic x (1 - D (1 - dmg.r)), alpha lerp(0.52, dmg.a, D) clipped below 0.5,
// normal lerp(_Normal, _NormalDmg, D), with D = 1 - saturate(_HitPoints / 100). The damage slot carries the stock-style
// damage map again (Atlas_Damage, one map for the whole aircraft, every livery); the service wear is in the liveries.
// Native UnitPart.ApplyDamage writes the part's hit points to the first material of every damageMaterial.renderers
// entry (our section skins) and then raises onApplyDamage (game IL). From that event, in the same call, this writes the
// section's damage stage instead (StageHitPoints): the texture holes open at fixed alphas (Blender
// blender_v90_hybrid_damage.py STAGE_ALPHA), so a hole opens on the same frame as the stage's dressing mesh. The LOD1
// airframe pieces share the atlas and the lists (for the livery) but stay at D = 0: a hole in a convex hull shows sky.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal static class SkinDamage
    {
        // Stage (0 intact .. 4 Critical) -> _HitPoints. D = 0, 0.15, 0.30, 0.50, 1.
        internal static readonly float[] StageHitPoints = { 100f, 85f, 70f, 50f, 0f };
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int HitPoints = Shader.PropertyToID("_HitPoints");

        // For each damageParts index, the skins its UnitPart lists (null when none), subscribed so every native write is
        // replaced by stage(index). Parts with skins that are not in damageParts are held at the intact value.
        // lod1[index][k] is true for a LOD1 airframe piece (held intact). Worked out once here: 1.2.1 code scan, Write used to
        // read Renderer.name (a new string from the engine) for every skin on every damage event, hundreds per breakup.
        internal static Renderer[][] Bind(Component[] damageParts, Type unitPart, EventInfo applyEvent, Func<int, float> stage, out bool[][] lod1)
        {
            lod1 = new bool[damageParts.Length][];
            var damageMaterial = unitPart.GetField("damageMaterial", Fields);
            var renderersField = damageMaterial?.FieldType.GetField("renderers", Fields);
            if (applyEvent == null || renderersField == null)
                throw new MissingMemberException("UnitPart.onApplyDamage / damageMaterial.renderers");
            var bind = typeof(SkinDamage).GetMethod(nameof(BindPart), BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(applyEvent.EventHandlerType.GetGenericArguments()[0]);
            var result = new Renderer[damageParts.Length][];
            var parts = new List<Component>();
            foreach (var hull in damageParts)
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
                var flags = new bool[array.Length];
                for (int k = 0; k < array.Length; k++) flags[k] = array[k].name.EndsWith(" LOD1", StringComparison.Ordinal);
                int index = Array.IndexOf(damageParts, part);
                Func<float> value = index >= 0 ? () => stage(index) : (Func<float>)(() => StageHitPoints[0]);
                if (index >= 0) { result[index] = array; lod1[index] = flags; }
                Write(array, flags, value());
                bind.Invoke(null, new object[] { part, applyEvent, array, flags, value });
            }
            return result;
        }

        static void BindPart<T>(Component part, EventInfo ev, Renderer[] skins, bool[] lod1, Func<float> value)
        {
            Action<T> handler = _ => Write(skins, lod1, value());
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        internal static void Write(Renderer[] skins, bool[] lod1, float stageHitPoints)
        {
            if (skins == null) return;
            for (int i = 0; i < skins.Length; i++)
            {
                var skin = skins[i];
                if (!skin) continue;
                float v = lod1 != null && i < lod1.Length && lod1[i] ? StageHitPoints[0] : stageHitPoints;
                var material = skin.sharedMaterial; // the instance native SetLivery / ApplyDamage made, never a new one
                if (material && material.HasProperty(HitPoints) && material.GetFloat(HitPoints) != v)
                    material.SetFloat(HitPoints, v);
            }
        }
    }
}

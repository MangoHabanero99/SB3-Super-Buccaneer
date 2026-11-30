// 0.11.41 view fixes (pilot, 2026-11-29), revised in 0.11.42. Driven from Systems (Start, LateUpdate, OnDestroy); no Harmony patch.
//
// CockpitShadows - "daytime in the cockpit there's a lot of flickering ... a lighting flicker, likely due to shadows".
//   Our cockpit is drawn by the main camera (stock cockpits use the separate cockpit camera), so its sun shadows come from
//   the main camera's cascades: URP shadow distance 2000 m (the game's default; the menu allows 500-10000 m), 3 cascades,
//   first split 5 % (the game's URP asset), so the first cascade spans about 100 m and a 2048 px tile gives ~10 cm texels
//   with normal bias 0. Shadow edges and self-shadowing on the dash crawl as the aircraft moves. While the main camera
//   is in this cockpit, a first cascade of NearCascadeMetres is put in front of the player's own cascades (one more
//   cascade, up to URP's 4; with 4 the first two of the player's are merged), giving ~4 mm texels in the cockpit. The
//   player's values are put back on leaving, unless the game changed them meanwhile (then the game's values stand).
//   The game writes the same private URP fields (UnityGraphicsBullshit), so this uses them too.
//
// (0.11.41 also had AiLivery, forcing AI to the faction's first livery. Removed in 0.11.42 at the pilot's request: the game
//   picks liveries at random for AI and for a player's first spawn of a type, and the override also caught the hangar
//   preview, which has no player either, so the preview showed the default while the dropdown held the random pick.)
//
// OwnAirframeHider - "when I use the targeting cam and my plane is pointed in generally the opposite direction of the
//   target, some part of the plane is appearing on the camera". TargetCam.SetTargetCam starts on camMountForward (nose,
//   mode 0, targetForward); TargetCam.Update moves the camera to camMountRear (under our aft fuselage, by the airbrake;
//   mode 1, targetRear) once the target is over 135 deg off the nose, and back below 135 deg. The near clip is 2 m, so
//   either mount can see our own airframe. In both target modes our aircraft's renderers are switched off for that camera
//   only (forceRenderingOff between RenderPipelineManager begin/endCameraRendering). The landing view (mode 2) is unchanged.
//   0.11.41 hid them in mode 0 only, so the rear view still showed the airbrake (pilot).
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperBuccaneerS1A
{
    internal static class CockpitShadows
    {
        public const float NearCascadeMetres = 4f;
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static bool lookupDone; static FieldInfo fCount, f2, f3, f4;
        static object owner;                       // the Systems whose cockpit view applied the near cascade
        static int savedCount; static float saved2; static Vector2 saved3; static Vector3 saved4;
        static int appliedCount; static Vector3 appliedSplits; static float appliedDistance;
        static bool logged;

        static UnityEngine.Object Asset()
        {
            var asset = GraphicsSettings.currentRenderPipeline;
            if (!asset) return null;
            if (!lookupDone)
            {
                lookupDone = true;
                var t = asset.GetType();
                fCount = t.GetField("m_ShadowCascadeCount", Inst); f2 = t.GetField("m_Cascade2Split", Inst);
                f3 = t.GetField("m_Cascade3Split", Inst); f4 = t.GetField("m_Cascade4Split", Inst);
                if (fCount == null || f2 == null || f3 == null || f4 == null)
                    Debug.LogWarning("[Buccaneer] cockpit shadows: URP cascade fields not found; near cascade inactive.");
            }
            return fCount == null || f2 == null || f3 == null || f4 == null ? null : asset;
        }

        static float Distance(UnityEngine.Object asset) =>
            asset.GetType().GetProperty("shadowDistance")?.GetValue(asset) is float d ? d : 0f;

        static Vector3 Splits(UnityEngine.Object a, int count) =>
            count == 2 ? new Vector3((float)f2.GetValue(a), 0, 0) :
            count == 3 ? (Vector3)(Vector2)f3.GetValue(a) :
            count == 4 ? (Vector3)f4.GetValue(a) : Vector3.zero;

        static bool IsApplied(UnityEngine.Object a)
        {
            int count = (int)fCount.GetValue(a);
            return count == appliedCount && Splits(a, count) == appliedSplits && Mathf.Approximately(Distance(a), appliedDistance);
        }

        public static void Keep(object who, bool inCockpit)
        {
            if (!inCockpit) { Release(who); return; }
            var a = Asset();
            if (!a) return;
            if (owner != null && IsApplied(a)) { owner = who; return; }
            float d = Distance(a);
            if (d <= NearCascadeMetres * 4f) return;
            // the asset holds the player's (or the game's) values: remember them, then put the near cascade first
            savedCount = (int)fCount.GetValue(a); saved2 = (float)f2.GetValue(a); saved3 = (Vector2)f3.GetValue(a); saved4 = (Vector3)f4.GetValue(a);
            float x = NearCascadeMetres / d;
            int count; Vector3 s;
            switch (savedCount)
            {
                case 1: count = 2; s = new Vector3(x, 0, 0); break;
                case 2: count = 3; s = new Vector3(x, Mathf.Max(saved2, x * 1.5f), 0); break;
                case 3: count = 4; s = new Vector3(x, Mathf.Max(saved3.x, x * 1.5f), Mathf.Max(saved3.y, x * 2.25f)); break;
                default: count = 4; s = new Vector3(x, Mathf.Max(saved4.y, x * 1.5f), Mathf.Max(saved4.z, x * 2.25f)); break;
            }
            fCount.SetValue(a, count);
            if (count == 2) f2.SetValue(a, s.x);
            else if (count == 3) f3.SetValue(a, new Vector2(s.x, s.y));
            else f4.SetValue(a, s);
            appliedCount = count; appliedSplits = count == 2 ? new Vector3(s.x, 0, 0) : count == 3 ? new Vector3(s.x, s.y, 0) : s;
            appliedDistance = d; owner = who;
            if (!logged)
            {
                logged = true;
                Debug.Log($"[Buccaneer] cockpit shadows: first cascade {NearCascadeMetres:F1} m of {d:F0} m; player {savedCount} cascades " +
                          $"({saved2:F3} / {saved3.x:F3},{saved3.y:F3} / {saved4.x:F3},{saved4.y:F3},{saved4.z:F3}) -> {count}: {s.x:F4}, {s.y:F3}, {s.z:F3}.");
            }
        }

        public static void Release(object who)
        {
            if (owner == null || !ReferenceEquals(owner, who)) return;
            owner = null;
            var a = Asset();
            if (!a || !IsApplied(a)) return;           // the game set its own values since: keep them
            fCount.SetValue(a, savedCount); f2.SetValue(a, saved2); f3.SetValue(a, saved3); f4.SetValue(a, saved4);
        }
    }

    internal sealed class OwnAirframeHider
    {
        public const float RefreshSeconds = 2f;
        readonly Transform root;
        Camera camera; bool active, hooked;
        Renderer[] renderers = new Renderer[0];
        readonly List<Renderer> hidden = new List<Renderer>();
        float refreshAt = -1f;
        bool logged;

        public OwnAirframeHider(Transform root) { this.root = root; }

        public void Track(Camera cam, bool targetMode)
        {
            camera = cam; active = cam && targetMode && root;
            if (active && !hooked)
            {
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += End;
                hooked = true;
            }
            if (active && Time.time >= refreshAt)
            {
                refreshAt = Time.time + RefreshSeconds;
                renderers = root.GetComponentsInChildren<Renderer>(false);   // stores and lost sections change the set
                if (!logged) { logged = true; Debug.Log($"[Buccaneer] targeting camera: own airframe ({renderers.Length} renderers) hidden from it in both target modes (nose and rear mount)."); }
            }
        }

        void Begin(ScriptableRenderContext context, Camera cam)
        {
            if (!active || cam != camera) return;
            hidden.Clear();
            foreach (var r in renderers)
                if (r && !r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        }

        void End(ScriptableRenderContext context, Camera cam)
        {
            if (hidden.Count == 0 || cam != camera) return;
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }

        public void Dispose()
        {
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            hidden.Clear();
            if (!hooked) return;
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            hooked = false;
        }
    }
}

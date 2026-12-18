// 1.0.1 bay camera fix (pilot, 2026-11-29): "the game freezes but the audio continues and pressing escape works" with the
// bay open (16 x AGM-48 internal load) and explosions in front of the bay camera. Player.log showed
// "RenderTexture.Create failed: colorFormat & depthStencilFormat cannot both be none" about once a frame while the bay
// camera was on (3,320 to 14,002 per flight), and at no other time.
//
// Cause: Systems.EnsureBayCam made the camera with Camera.CopyFrom(native TargetCam camera), which copies only the built-in
// Camera fields. URP keeps each camera's renderer, post-processing, depth/opaque copies and anti-aliasing on a separate
// UniversalAdditionalCameraData component, so our camera ran on the pipeline's default renderer, which floods that error
// when it renders into the 424 x 240 colour-only texture (test flight 3: 31 errors in the first second).
// BayCameraSetup.Configure copies the native target camera's serialized plain URP values (renderer 3, post-processing on
// its TargetCamPP volume, depth and opaque from the pipeline; no camera stack, volume trigger or other object references)
// and overrides none of them. Test flight 2 turned the depth/opaque copies and post-processing off: URP then rendered
// straight into the depth-less texture and our airframe and stores did not show. The fourth test build (exact copy) was
// confirmed by the pilot ("fixed"): airframe and stores in view, no errors. URP is reached by reflection (the runtime has
// no URP reference).
//
// RenderTextureErrorWatch is the fail-safe: it counts that error message while the bay camera is on and while it is off.
// Systems shuts the bay camera off for the rest of the flight if FailSafeErrors arrive while it is on and fewer than a
// tenth as many arrive while it is off; the bay screen then keeps its stores/quantity page.
using System;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    internal static class BayCameraSetup
    {
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string UrpDataType = "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime";

        static Component UrpData(Camera cam)
        {
            if (!cam) return null;
            foreach (var c in cam.GetComponents<Component>())
                if (c && c.GetType().Name == "UniversalAdditionalCameraData") return c;
            return null;
        }

        // Copies stock's URP camera settings onto cam. With no native camera, adds URP data with post-processing and AA off.
        public static void Configure(Camera stock, Camera cam)
        {
            try
            {
                var src = UrpData(stock);
                var type = src ? src.GetType() : Type.GetType(UrpDataType);
                if (type == null) return;
                var dst = UrpData(cam) ?? cam.gameObject.AddComponent(type);
                if (!src)
                {
                    SetProperty(dst, "renderPostProcessing", false);
                    SetProperty(dst, "antialiasing", 0);           // AntialiasingMode.None
                    return;
                }
                for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                    foreach (var f in t.GetFields(Inst | BindingFlags.DeclaredOnly))
                    {
                        if (f.IsNotSerialized || f.IsInitOnly || f.IsLiteral) continue;
                        if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                        var ft = f.FieldType;
                        if (!(ft.IsPrimitive || ft.IsEnum || ft == typeof(LayerMask) || ft == typeof(string))) continue;
                        f.SetValue(dst, f.GetValue(src));
                    }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] bay camera: URP settings not copied: " + e.GetType().Name + " " + e.Message); }
        }

        static void SetProperty(Component c, string name, object value)
        {
            var p = c.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (p == null || !p.CanWrite) return;
            p.SetValue(c, p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, value) : value);
        }

        // Own aircraft and its stores in the view (pilot: "the point of the camera is to see those things"): the native target
        // camera's culling mask is kept and every layer an enabled renderer under the aircraft root uses is added to it.
        public static int AircraftLayers(Transform root)
        {
            int mask = 0;
            if (!root) return 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                if (r && r.enabled) mask |= 1 << r.gameObject.layer;
            return mask;
        }
    }

    internal sealed class RenderTextureErrorWatch
    {
        public const string Message = "RenderTexture.Create failed";
        // Unity 6 (game 0.35): the render graph's complaint about a camera output texture without depth
        public const string RenderGraphMessage = "In the render graph API, the output Render Texture must have a depth buffer";
        public const int FailSafeErrors = 30;
        int whileOn, whileOff;
        volatile bool on;
        bool hooked;

        public bool On { set => on = value; }
        public int WhileOn => Volatile.Read(ref whileOn);
        public int WhileOff => Volatile.Read(ref whileOff);
        public bool Tripped => WhileOn >= FailSafeErrors && WhileOff * 10 < WhileOn;

        public void Hook()
        {
            if (hooked) return;
            Application.logMessageReceivedThreaded += OnLog;
            hooked = true;
        }

        public void Unhook()
        {
            if (!hooked) return;
            Application.logMessageReceivedThreaded -= OnLog;
            hooked = false;
        }

        void OnLog(string message, string stackTrace, LogType type)
        {
            if (message == null || !(message.StartsWith(Message, StringComparison.Ordinal) || message.StartsWith(RenderGraphMessage, StringComparison.Ordinal))) return;
            if (on) Interlocked.Increment(ref whileOn); else Interlocked.Increment(ref whileOff);
        }
    }
}

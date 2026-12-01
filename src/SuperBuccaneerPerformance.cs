// 1.1.1 performance pass (2026-12-01): helpers shared by the runtime.
//
// FastRead. The runtime reaches game fields by reflection, and FieldInfo.GetValue boxes every float and bool it returns
// (24 bytes of garbage per read, a few hundred reads per aircraft per frame). FastRead builds one small accessor per field
// (System.Reflection.Emit.DynamicMethod, the mechanism HarmonyX already uses in this game) and caches it, so a read costs a
// dictionary lookup and a delegate call and allocates nothing. If an accessor cannot be built, that field falls back to
// plain reflection for the rest of the session. Values are identical to FieldInfo.GetValue.
//
// ViewRelevance. "Can anybody see this aircraft, and how large?" for purely visual work (wing vapor puffs, rotor spin,
// pipe glow, wing flex). Every game camera that actually rendered last frame is recorded from the render pipeline's own
// callback, which covers the main camera in every mode (cockpit, chase, spectator), the targeting camera and its zoom, and
// any camera rendered by hand. ScreenHeight returns the largest share of a camera's view height the given sphere takes in
// any of them, 0 if it is outside every (padded) frustum. Flight simulation, AI and damage never ask it.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperBuccaneerS1A
{
    static class FastRead
    {
        static readonly Dictionary<MemberInfo, Func<object, float>> floats = new Dictionary<MemberInfo, Func<object, float>>();
        static readonly Dictionary<MemberInfo, Func<object, bool>> bools = new Dictionary<MemberInfo, Func<object, bool>>();

        // As Systems.Read always did: the field's value when it is a float on a non-null instance, else the fallback.
        internal static float Float(FieldInfo field, object instance, float fallback)
        {
            if (instance == null || field == null) return fallback;
            if (!floats.TryGetValue(field, out var get))
                floats[field] = get = field.FieldType == typeof(float) ? Build<float>(field) : null;
            if (get != null) return get(instance);
            return field.GetValue(instance) is float number ? number : fallback;
        }

        internal static bool Bool(FieldInfo field, object instance, bool fallback = false)
        {
            if (instance == null || field == null) return fallback;
            if (!bools.TryGetValue(field, out var get))
                bools[field] = get = field.FieldType == typeof(bool) ? Build<bool>(field) : null;
            if (get != null) return get(instance);
            return field.GetValue(instance) is bool flag ? flag : fallback;
        }

        // A bool property (Unit.IsServer, HasAuthority ...): PropertyInfo.GetValue allocates an argument array and a box.
        internal static bool Bool(PropertyInfo property, object instance, bool fallback = false)
        {
            if (instance == null || property == null) return fallback;
            if (!bools.TryGetValue(property, out var get))
                bools[property] = get = property.PropertyType == typeof(bool) ? Build(property) : null;
            if (get != null) return get(instance);
            return property.GetValue(instance, null) is bool flag ? flag : fallback;
        }

        static Func<object, T> Build<T>(FieldInfo field)
        {
            try
            {
                if (field.IsStatic || field.DeclaringType == null) return null;
                var owner = field.DeclaringType;
                var method = new DynamicMethod("sb3_get_" + field.Name, typeof(T), new[] { typeof(object) }, typeof(FastRead).Module, true);
                var il = method.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(owner.IsValueType ? OpCodes.Unbox : OpCodes.Castclass, owner);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ret);
                var get = (Func<object, T>)method.CreateDelegate(typeof(Func<object, T>));
                return get;
            }
            catch (Exception) { return null; }
        }

        static Func<object, bool> Build(PropertyInfo property)
        {
            try
            {
                var getter = property.GetGetMethod(true);
                if (getter == null || getter.IsStatic || property.DeclaringType == null || property.DeclaringType.IsValueType ||
                    getter.GetParameters().Length != 0) return null;
                var method = new DynamicMethod("sb3_get_" + property.Name, typeof(bool), new[] { typeof(object) }, typeof(FastRead).Module, true);
                var il = method.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Castclass, property.DeclaringType);
                il.Emit(getter.IsVirtual ? OpCodes.Callvirt : OpCodes.Call, getter);
                il.Emit(OpCodes.Ret);
                return (Func<object, bool>)method.CreateDelegate(typeof(Func<object, bool>));
            }
            catch (Exception) { return null; }
        }
    }

    static class ViewRelevance
    {
        struct View
        {
            internal Vector3 position;
            internal float halfHeightPerMetre;   // tan(fov / 2); for an orthographic camera, minus its half height in metres
            internal int cullingMask;
            internal Plane p0, p1, p2, p3, p4, p5;
        }

        // The frustum is widened by this share of the distance (about 14 degrees a side) so a fast pan or head turn
        // cannot outrun the one-frame-old camera record.
        public const float FrustumPad = .25f;
        static View[] shown = new View[8], filling = new View[8];
        static int shownCount, fillingCount, fillingFrame = -1, shownFrame = -1;
        static bool hooked;
        static readonly Plane[] planes = new Plane[6];

        internal static void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!camera || camera.cameraType != CameraType.Game) return;
            int frame = Time.frameCount;
            if (frame != fillingFrame)
            {
                // The first camera of a new frame: the list filled during the last rendered frame is the complete one.
                var swap = shown; shown = filling; filling = swap;
                shownCount = fillingCount; shownFrame = fillingFrame;
                fillingCount = 0; fillingFrame = frame;
            }
            if (fillingCount == filling.Length) Array.Resize(ref filling, filling.Length * 2);
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            filling[fillingCount++] = new View
            {
                position = camera.transform.position,
                halfHeightPerMetre = camera.orthographic ? -Mathf.Max(camera.orthographicSize, 1e-3f)
                                                         : Mathf.Tan(Mathf.Clamp(camera.fieldOfView, 1e-2f, 179f) * .5f * Mathf.Deg2Rad),
                cullingMask = camera.cullingMask,
                p0 = planes[0], p1 = planes[1], p2 = planes[2], p3 = planes[3], p4 = planes[4], p5 = planes[5],
            };
        }

        // Largest share of the view height the sphere takes in any camera that drew one of the given layers last frame and
        // whose padded frustum it touches. 1 (always relevant) when no camera record exists, so a failure shows everything.
        internal static float ScreenHeight(Vector3 centre, float radius, int layerMask)
        {
            if (!hooked) return 1f;
            View[] views; int count;
            // During rendering of the current frame the list being filled is the freshest complete view of the scene only
            // once the frame is over; LateUpdate asks before rendering, so it reads the last finished frame.
            if (fillingFrame == Time.frameCount) { views = shown; count = shownCount; if (shownFrame < 0) return 1f; }
            else { views = filling; count = fillingCount; if (fillingFrame < 0) return 1f; }
            if (count == 0) return 1f;
            float best = 0f;
            for (int i = 0; i < count; i++)
            {
                if ((views[i].cullingMask & layerMask) == 0) continue;
                float distance = Vector3.Distance(views[i].position, centre);
                float reach = -(radius + FrustumPad * distance);
                if (views[i].p0.GetDistanceToPoint(centre) < reach || views[i].p1.GetDistanceToPoint(centre) < reach ||
                    views[i].p2.GetDistanceToPoint(centre) < reach || views[i].p3.GetDistanceToPoint(centre) < reach ||
                    views[i].p4.GetDistanceToPoint(centre) < reach || views[i].p5.GetDistanceToPoint(centre) < reach) continue;
                float h = views[i].halfHeightPerMetre;
                float height = h < 0f ? radius / -h : radius / (Mathf.Max(distance, radius) * h);
                if (height > best) best = height;
            }
            return best;
        }
    }
}

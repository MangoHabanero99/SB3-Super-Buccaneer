// The SB-3's tail hook on the carrier (pilot, 2026-12-21: "hook isnt deploying when im landing on carrier", "Yes make it more forgiving +
// plane seems to rip apart when I use tail hook at 350kph"). Two helpers round the game's own TailHook, which stays unchanged:
//  - Lowering. The game looks once a second and wants 30 to 120 m of radar altitude, under 100 m/s, descending. Here the hook also comes
//    down with the gear down at any height from LowestDrop to HighestDrop, looked at every LookEvery. Raising it stays the game's
//    (over 100 m/s, or stopped).
//    1.3.6 (pilot, 2026-12-22: "hook should deploy when sub 400kph"): between the game's 100 m/s and FastestDrop the game would raise it again
//    every second and let the cable go, but only while its `deployed` is set. There this helper holds the hook down itself (`held`), with
//    `deployed` left off, and hands it to the game under 100 m/s.
//  - The trap. The cable pulls at the hook's tip, about 2 m under the centre of mass, with 5 G at 350 km/h. That threw the nose down at 70
//    to 90 deg/s, the nose leg went past its travel and broke, and the nose struck the deck (SuperBuccaneerTrapProbe). While hooked, Relief
//    of that nose-down moment is taken off, as if the shank pulled nearer the centre of mass. The braking itself is the game's.
//  - A lost tail. The hook's hardpoint is on the core, because the cable has to pull there, so with the aft fuselage gone the hook hung in the
//    air behind the stump (pilot, 2026-12-23: "tailhook stays on when tail is broken off, fix"). TailLost puts it on that section's debris.
// The hook comes down on every copy, as by the game's rule, so that other players see it; the torque is only where the aircraft is
// simulated. Added to every SB-3 by Systems.Start; nothing serialized.
using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class HookAssist : MonoBehaviour
    {
        public const float LowestDrop = 5f, HighestDrop = 300f, FastestDrop = 400f / 3.6f, GameFastest = 100f, RaiseAbove = FastestDrop + 3f, LookEvery = .2f;
        public const float Relief = .85f, MostBraking = 60f;      // share of the moment; m/s2: the cable gives up to about 52, a crash on it more
        static readonly Vector3 CentreOfMass = new Vector3(0f, .1f, -1.2f);       // between empty (y .33) and loaded
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal Systems systems; internal Component aircraft; internal Rigidbody body;
        public const string TailSection = "Aft fuselage section";      // the hook hangs under it
        Transform store; Vector3 restPos; Quaternion restRot; bool haveRest;      // the hook's store and its place on the tail section
        public const string HookPoint = "Tail hook hardpoint";      // the hardpoint's node, on the root
        Component hook; Transform tip, hookPoint; bool failed, held; float nextLook, nextFind; Vector3 before; bool haveBefore;
        static Type hookType; static FieldInfo fDeployed, fAmount, fHooked, fTip, fGear, fAlt, fSpeed, fRemote, fHud, fHudAircraft, fReport; static MethodInfo report;

        /// <summary>The nose-up torque for this step: braking (m/s2, backwards along the deck) times mass times the hook tip's depth under the
        /// centre of mass, by Relief.</summary>
        public static Vector3 Torque(Transform aircraft, Vector3 hookTip, float mass, Vector3 acceleration)
        {
            var back = -Vector3.ProjectOnPlane(aircraft.forward, Vector3.up).normalized; float braking = Mathf.Clamp(Vector3.Dot(acceleration, back), 0f, MostBraking);
            float depth = Mathf.Clamp(aircraft.TransformPoint(CentreOfMass).y - hookTip.y, 0f, 3f);
            return -aircraft.right * (Relief * mass * braking * depth);
        }

        static FieldInfo Need(Type t, string n)
        {
            for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new Exception((t != null ? t.Name : "type") + "." + n + " not found");
        }
        internal static void Bind(Assembly asm)
        {
            if (hookType != null) return;
            var air = asm.GetType("Aircraft", true); var type = asm.GetType("TailHook", true); var hud = asm.GetType("CombatHUD", true); var words = asm.GetType("AircraftActionsReport", true);
            fDeployed = Need(type, "deployed"); fAmount = Need(type, "deployedAmount"); fHooked = Need(type, "hooked"); fTip = Need(type, "hookEnd"); fGear = Need(air, "gearDeployed"); fAlt = Need(air, "radarAlt"); fSpeed = Need(air, "speed"); fRemote = Need(air, "<remoteSim>k__BackingField");
            fHud = Need(hud, "i"); fHudAircraft = Need(hud, "aircraft"); fReport = Need(words, "i"); report = words.GetMethod("ReportText", Any, null, new[] { typeof(string), typeof(float) }, null) ?? throw new Exception("AircraftActionsReport.ReportText not found");
            hookType = type;
        }

        // 1.4.4 (pilot, 2026-12-29: "make the tailhook off by default unless you spawn on the Hyperion class carrier"). The game keeps one default loadout an aircraft, and the last one flown, so
        // the plane in the selection menu sets the hook itself, once, for the base it stands on; the player may still change it. AI planes choose their own stores (the game always hooks them).
        internal const string HookBase = "FleetCarrier1", HookSet = "Tail Hook";      // FleetCarrier1: the Hyperion
        static FieldInfo fPreview, fSelector, fBase, fUnit, fDefinition, fKey, fSelectors, fManager, fSets; static MethodInfo getValue, setValue, updateWeapons; static Type menuType;
        /// <summary>The names of the game's menu this needs; throws where one is gone (checked by the editor's Verify).</summary>
        public static void BindMenu(Assembly asm)
        {
            if (menuType != null) return;
            var menu = asm.GetType("AircraftSelectionMenu", true); var selector = asm.GetType("LoadoutSelector", true); var one = asm.GetType("WeaponSelector", true); var air = asm.GetType("Aircraft", true); var mount = asm.GetType("WeaponMount", true);
            fPreview = Need(menu, "previewAircraft"); fSelector = Need(menu, "loadoutSelector"); fBase = Need(menu, "airbase"); fUnit = Need(asm.GetType("Airbase", true), "attachedUnit"); fDefinition = Need(asm.GetType("Unit", true), "definition"); fKey = Need(asm.GetType("UnitDefinition", true), "jsonKey");
            fSelectors = Need(selector, "weaponSelectors"); fManager = Need(air, "weaponManager"); fSets = Need(asm.GetType("WeaponManager", true), "hardpointSets"); getValue = Method(one, "GetValue"); setValue = Method(one, "SetValue", mount); updateWeapons = Method(selector, "UpdateWeapons", typeof(bool)); menuType = menu;
        }
        static MethodInfo Method(Type t, string n, params Type[] takes) => t.GetMethod(n, Any, null, takes, null) ?? throw new Exception(t.Name + "." + n + " not found");
        /// <summary>The option of the hook's set for a base: the hook on the Hyperion, else none.</summary>
        public static UnityEngine.Object HookFor(string baseKey, System.Collections.IEnumerable options)
        {
            if (baseKey == HookBase) foreach (var o in options) if (o is UnityEngine.Object m && m) return m;
            return null;
        }
        /// <summary>Called once for the plane in the selection menu, by Systems.HoldPreview.</summary>
        internal static void ForBase(Component plane)
        {
            try
            {
                BindMenu(plane.GetType().Assembly);
                foreach (var menu in FindObjectsOfType(menuType))      // the menu has no singleton; looked for once a preview, never in flight
                {
                    if (!ReferenceEquals(fPreview.GetValue(menu), plane)) continue;
                    var sets = (Array)fSets.GetValue(fManager.GetValue(plane)); var selectors = (System.Collections.IList)fSelectors.GetValue(fSelector.GetValue(menu)); int i = sets.Length - 1; var set = sets.GetValue(i);
                    if (selectors.Count != sets.Length || (string)Need(set.GetType(), "name").GetValue(set) != HookSet) throw new Exception("the hook is not the last set");
                    var at = fBase.GetValue(menu) as UnityEngine.Object; var unit = at ? fUnit.GetValue(at) as UnityEngine.Object : null; var definition = unit ? fDefinition.GetValue(unit) as UnityEngine.Object : null;
                    var want = HookFor(definition ? (string)fKey.GetValue(definition) : null, (System.Collections.IEnumerable)Need(set.GetType(), "weaponOptions").GetValue(set)); var now = getValue.Invoke(selectors[i], null) as UnityEngine.Object;
                    if (now == want) return;
                    setValue.Invoke(selectors[i], new object[] { want }); updateWeapons.Invoke(fSelector.GetValue(menu), new object[] { true }); return;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] tail hook: not set for this base: " + (e.InnerException ?? e).Message); }
        }

        /// <summary>The hook is down, or on its way: the HOOK lamp.</summary>
        public bool Down => hook && (held || FastRead.Bool(fDeployed, hook));

        void FixedUpdate()
        {
            if (failed) return;
            try { Step(); }
            catch (Exception e) { failed = true; enabled = false; Debug.LogWarning("[Buccaneer] tail hook: the game's own rules only: " + (e.InnerException ?? e).Message); }
        }
        void Step()
        {
            if (!aircraft || !body || !systems) return;
            Bind(aircraft.GetType().Assembly);
            if (!hook)
            {
                haveBefore = held = false; if (Time.time < nextFind) return; nextFind = Time.time + 1f;
                if (!hookPoint) hookPoint = transform.Find(HookPoint);
                hook = hookPoint ? hookPoint.GetComponentInChildren(hookType, true) : null; if (!hook) return;      // none fitted
                tip = fTip.GetValue(hook) as Transform; FindStore(); if (TailLost()) return;
            }
            if (held) Hold();
            if (FastRead.Bool(fHooked, hook) && tip && !body.isKinematic)
            {
                if (FastRead.Bool(fRemote, aircraft)) return;      // the copy that flies it does this
                var v = body.velocity; if (haveBefore) body.AddTorque(Torque(transform, tip.position, systems.AttachedMassNow, (v - before) / Time.fixedDeltaTime)); before = v; haveBefore = true;
                return;
            }
            haveBefore = false; if (Time.time < nextLook) return; nextLook = Time.time + LookEvery;
            if (held || FastRead.Bool(fDeployed, hook) || !FastRead.Bool(fGear, aircraft) || body.velocity.y >= 0f) return;
            float height = FastRead.Float(fAlt, aircraft, 0f), speed = FastRead.Float(fSpeed, aircraft, 999f); if (height < LowestDrop || height > HighestDrop || speed >= FastestDrop) return;
            if (speed < GameFastest) fDeployed.SetValue(hook, true); else held = true;
            ((Behaviour)hook).enabled = true; Say("Tail Hook Deployed");
        }
        // between 100 m/s and RaiseAbove: the game's FixedUpdate swings the hook up by half a step while `deployed` is off, so a whole step down here is its own pace
        void Hold()
        {
            float speed = FastRead.Float(fSpeed, aircraft, 999f);
            if (speed < GameFastest) { fDeployed.SetValue(hook, true); held = false; return; }
            if (FastRead.Bool(fHooked, hook)) return;
            if (speed > RaiseAbove || !FastRead.Bool(fGear, aircraft)) { held = false; Say("Tail Hook Retracted"); return; }
            FastWrite.Float(fAmount, hook, Mathf.Min(1f, FastRead.Float(fAmount, hook, 0f) + Time.fixedDeltaTime)); ((Behaviour)hook).enabled = true;
        }
        // the store's root (what hangs on the hardpoint node, itself a child of the aircraft) and where it sits on the tail section
        void FindStore()
        {
            store = hook.transform; while (store.parent && store.parent != transform && store.parent.parent != transform) store = store.parent;
            int i = systems.SectionIndex(TailSection); var tail = systems.SectionVisual(i); haveRest = tail && !systems.SectionLost(i); if (!haveRest) return;
            restPos = tail.InverseTransformPoint(store.position); restRot = Quaternion.Inverse(tail.rotation) * store.rotation;
        }
        /// <summary>Once the tail section has gone the hook goes with it, as it stands, and stops working. True when it has left. Called by
        /// Systems when a section is adopted as debris.</summary>
        internal bool TailLost()
        {
            if (!hook || !store || !systems) return false; int i = systems.SectionIndex(TailSection); if (!systems.SectionLost(i)) return false;
            var tail = systems.SectionVisual(i); var debris = tail ? tail.GetComponentInParent<Rigidbody>() : null; held = haveBefore = false;
            if (debris && debris != body) Ride(store, tail, debris.transform, haveRest, restPos, restRot); else store.gameObject.SetActive(false);      // no debris left to ride on
            fHooked.SetValue(hook, false); Destroy(hook); hook = null; tip = null; store = null; return true;      // the cable lets go of a hook that is gone
        }
        public static void Ride(Transform store, Transform tail, Transform debris, bool haveRest, Vector3 restPos, Quaternion restRot)
        {
            store.SetParent(debris, true); if (haveRest) { store.position = tail.TransformPoint(restPos); store.rotation = tail.rotation * restRot; }
        }
        void Say(string text)
        {
            var hud = fHud.GetValue(null); var words = fReport.GetValue(null) as UnityEngine.Object;
            if (words && hud is UnityEngine.Object h && h && ReferenceEquals(fHudAircraft.GetValue(hud), aircraft)) report.Invoke(words, new object[] { text, 4f });
        }
    }
}

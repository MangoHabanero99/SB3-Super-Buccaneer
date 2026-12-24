using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    [DefaultExecutionOrder(10000)]
    public sealed class Systems : MonoBehaviour
    {
        public class Gear
        {
            public Component station;
            public Transform nativeWheel, visibleWheel, suspension;
            public Quaternion wheelRest;
            public Vector3 suspensionRest;
            public bool suspensionInClip;
            public float tireRadius;
            // Spring/slider axis in the suspension's parent space (zero = aircraft up).
            public Vector3 strutAxis;
            [NonSerialized] public bool lost;
        }
        public class Trim
        {
            public Transform droop, trimTab;
            public Vector3 droopAxis, tabAxis;
            public Quaternion droopRest, tabRest;
        }
        public GameObject model;
        public AnimationClip gearTrack, brakeTrack;
        public Component brake, highLift, aircraft;
        public Component[] jets, blownWings;
        public class Actuator
        {
            public Transform hinge;
            public Quaternion rest;
            public float pitch, roll, yaw;
            [NonSerialized] public float angle;
        }
        public Transform[] flapNormals;
        public Quaternion[] flapNormalRest;
        public ParticleSystem[] exhausts;
        public Light landingLight;
        public ParticleSystemRenderer landingLightBeam;
        public Component[] massParts;
        public Transform[] massCenters;
        public float wingAreaPerSide = 15.8f;
        // Use Unity references and built-in value types in the bundle. The game
        // drops arrays of the custom binding classes during deserialization.
        [SerializeField] Component[] gearStations;
        [SerializeField] Transform[] nativeWheels, visibleWheels, suspensions;
        [SerializeField] Quaternion[] wheelRestRotations;
        [SerializeField] Vector3[] suspensionRestPositions;
        [SerializeField] bool[] suspensionClipFlags;
        [SerializeField] float[] tireRadii;
        [SerializeField] Vector3[] strutAxes;
        [SerializeField] Transform[] visibleGearRoots, gearStrutDoors;
        float gearRetraction;
        // Aileron authority schedule. Steady roll rate scales with deflection x true airspeed,
        // so deflection is scaled by rollReferenceSpeed / airspeed and clamped.
        // 0.5.5: 150 -> 70 m/s and min .28 -> .2 (with the FlyByWire roll retune in the builder); estimates until flown.
        public float rollReferenceSpeed = 70f;
        public float rollMaxScale = 1.333f;
        public float rollMinScale = .2f;
        public float dryThrust = 49000f;
        Rigidbody airframe;
        // Sliding canopies driven by each native Canopy.openAmount: open in the hangar preview and at a ground spawn, then closed for good, as on every
        // stock aircraft. No parked rule (pilot, 2026-12-21: "stop the canopy from reopening once it closes for the first time and your parked").
        [SerializeField] Component[] canopies;
        [SerializeField] Transform[] canopyNodes;
        [SerializeField] Vector3[] canopyClosed, canopyOpen;
        [SerializeField] Transform[] canopyParents;
        [SerializeField] Transform canopyLatch;
        [SerializeField] Quaternion canopyLatchRest;
        const float CanopyLatchTravel = .12f, CanopyLatchDegrees = 48f;
        FieldInfo canopyOpenAmount;
        // Static crew meshes follow the native pilots: hidden once that pilot has ejected or died.
        [SerializeField] Component[] crew;
        [SerializeField] Renderer[] crewRenderers;
        FieldInfo pilotEjected;
        // Afterburner: a vertical twin of each native (flat) flame mirrors its enabled state and material.
        [SerializeField] Renderer[] flames, flameTwins;
        // Extra canopy jettison thump anchored to the aircraft (the native one rides on the departing canopy).
        bool[] canopyGone;
        AudioSource thump;

        // 0.11.14 crew capsule. The native cockpit part (Aircraft.cockpit, both Pilot.unitPart and both Canopy.attachedPart)
        // is a welded sub-body of the forward fuselage hit hull, so the crew, the ejection origin and the native camera's
        // "cockpit detached" follow that section. It has no collider of its own besides the two crew hit capsules.
        [SerializeField] Component crewCapsule;
        [SerializeField] Collider[] crewColliders;
        [SerializeField] Vector3 crewCapsuleInertia = new Vector3(330f, 330f, 90f);
        FieldInfo crewRb, partParentUnit;
        Rigidbody crewBodyConfigured;
        public void ConfigureCrewCapsule(Component capsule, Collider[] colliders, Vector3 inertia)
        {
            crewCapsule = capsule; crewColliders = colliders; crewCapsuleInertia = inertia;
        }

        // 0.11.14 ejection clearance: the jettisoned canopies and the ejecting seats and crew never touch this aircraft.
        // AeroPart.OnCollisionEnter turns every contact impulse into impact damage, and a depenetration kick also reaches
        // the crew as G damage, so each such collider ignores every collider of the aircraft (attached, hull and debris).
        readonly HashSet<Collider> ejectionIgnored = new HashSet<Collider>();
        FieldInfo aircraftEjectedField, canopyCollider, dismountedSeat, seatColliderField;
        PropertyInfo dismountedCockpit;
        Type pilotDismountedType;
        float ejectionWatchUntil = -1f;
        int lastEjectedCrew;
        bool aircraftEjectionSeen;
        static UnityEngine.Object[] dismountCandidates = Array.Empty<UnityEngine.Object>();
        static float dismountScanAt = float.NegativeInfinity;
        // 1.0.3 crash cost: the ejecting crew (PilotDismounted) of this aircraft once found, and their seat and pilot colliders.
        readonly List<Component> crewDismounts = new List<Component>();
        readonly List<Component> crewDismountSeats = new List<Component>();
        readonly List<Collider> crewDismountColliders = new List<Collider>();
        float crewDismountCollidersAt = -1f;
        public const float CrewDismountColliderRefresh = .25f;

        public void ConfigureFlames(Renderer[] primary, Renderer[] twins) { flames = primary; flameTwins = twins; }

        // 0.11.6: the first stage moved from 80 to 90 HP. The stage meshes are cumulative (Blender v.29): every opening
        // of one stage is in the next, so a skin never looks repaired as HP falls. The wing-loss centre-skin scar is
        // state 1, so it follows this value.
        public const float LightSkinHP = 90f;
        public const float DamagedSkinHP = 60f;
        public const float SevereSkinHP = 30f;
        public const float CriticalSkinHP = 15f;
        [SerializeField] Component[] damageParts, damageAeroParts;
        [SerializeField] Renderer[] intactSkins, lightSkins, damagedSkins, severeSkins, criticalSkins, wingLossSkins;
        [SerializeField] int[] skinSection, damageAeroSection, wingLossTriggers;
        [SerializeField] float[] damageAeroWeight;
        FieldInfo damageHP, damageEffectiveness;
        int[] previousDamageStates;
        // 1.1.1 LOD1 airframe (S2.A v.83, replaces the eight skin proxies of the performance pass). LOD1 draws only these
        // pieces (and the nav and landing lenses): one low-poly hull per intact skin, the canopy, the airbrake leaves and the
        // pylons, each a child of the renderer it stands for, so it follows hinges and breakaway and stays on through every
        // damage stage, as stock LOD1 meshes do. A section that breaks off takes its renderers out of the aircraft's
        // LODGroup and gets a LODGroup of its own with the same switch heights (its full renderers, then its pieces), so the
        // debris has its own distant model and is never culled by the aircraft's distance.
        [SerializeField] Renderer[] lod1Pieces;
        public void ConfigureLod1Airframe(Renderer[] pieces) { lod1Pieces = pieces; }
        public int Lod1PieceCount => lod1Pieces == null ? 0 : lod1Pieces.Length;

        // Once per breakaway pass (FlushDetachedLods, same LateUpdate, before the frame is drawn); GetLODs and SetLODs copy
        // every renderer reference of both levels.
        readonly List<Transform> lodDebris = new List<Transform>(4);
        void DetachLods(Transform debris)
        {
            if (debris && !lodDebris.Contains(debris)) lodDebris.Add(debris);
        }

        // 1.2.1 fix (pilot: after the cockpit broke off, a light surface filled the cabin and the skin holes showed paint):
        // the debris group used to take its renderers while they were still in the aircraft's group, and Unity refused the
        // second registration ("registered with more than one LODGroup", thousands of lines in Player.log), so the section's
        // LOD1 hull drew at full detail inside its own skin. Now every group that loses renderers is set first, then the
        // debris groups take them. A section leaving a body that is already debris (the radome after the cockpit) is taken
        // out of that body's group the same way, not only out of the aircraft's.
        readonly List<LODGroup> debrisLodGroups = new List<LODGroup>(8);
        void FlushDetachedLods()
        {
            if (lodDebris.Count == 0) return;
            if (TryGetComponent<LODGroup>(out var group))
            {
                int levelCount = group.GetLODs().Length;
                var sources = new List<LODGroup>(debrisLodGroups.Count + 1) { group };
                foreach (var g in debrisLodGroups) if (g && g != group) sources.Add(g);
                var sourceLods = sources.Select(g => g.GetLODs()).ToArray();
                var changed = new bool[sources.Count];
                var taken = new List<(Transform debris, List<Renderer>[] own)>(lodDebris.Count);
                var kept = new List<Renderer>();
                foreach (var debris in lodDebris)
                {
                    if (!debris) continue;
                    debris.TryGetComponent<LODGroup>(out var existing);
                    var own = new List<Renderer>[levelCount];
                    for (int i = 0; i < levelCount; i++) own[i] = new List<Renderer>();
                    int moved = 0;
                    for (int s = 0; s < sources.Count; s++)
                    {
                        if (sources[s] == existing) continue;   // already this body's own group
                        var lods = sourceLods[s];
                        for (int i = 0; i < lods.Length && i < levelCount; i++)
                        {
                            kept.Clear();
                            foreach (var r in lods[i].renderers)
                            {
                                if (r && r.transform.IsChildOf(debris)) { own[i].Add(r); moved++; }
                                else kept.Add(r);
                            }
                            if (kept.Count != lods[i].renderers.Length) { lods[i].renderers = kept.ToArray(); changed[s] = true; }
                        }
                    }
                    if (moved > 0) taken.Add((debris, own));
                }
                // first release the renderers from every group that held them ...
                for (int s = 0; s < sources.Count; s++)
                    if (changed[s]) { sources[s].SetLODs(sourceLods[s]); if (s > 0) sources[s].RecalculateBounds(); }
                // ... then give them to the debris bodies' groups
                var heights = sourceLods[0];
                foreach (var (debris, own) in taken)
                {
                    // A debris body that already has a group (two sections leaving on one body) keeps what it has.
                    if (debris.TryGetComponent<LODGroup>(out var debrisGroup))
                    {
                        var had = debrisGroup.GetLODs();
                        for (int i = 0; i < had.Length && i < own.Length; i++)
                            foreach (var r in had[i].renderers) if (r && !own[i].Contains(r)) own[i].Add(r);
                    }
                    else debrisGroup = debris.gameObject.AddComponent<LODGroup>();
                    var levels = new LOD[levelCount];
                    for (int i = 0; i < levelCount; i++) levels[i] = new LOD(heights[i].screenRelativeTransitionHeight, own[i].ToArray());
                    debrisGroup.fadeMode = group.fadeMode;
                    debrisGroup.SetLODs(levels);
                    debrisGroup.RecalculateBounds();
                    if (!debrisLodGroups.Contains(debrisGroup)) debrisLodGroups.Add(debrisGroup);
                }
            }
            lodDebris.Clear();
        }
        bool[] exposedNacelles;
        bool fuselageWingDamage;
        public const float BreakawayHP = 0f;
        [SerializeField] Transform[] breakawayRoots;
        [SerializeField] float[] breakawayMasses;
        [SerializeField] Vector3[] breakawayLocalPos;
        [SerializeField] Quaternion[] breakawayLocalRot;
        [SerializeField] Vector3[] breakawayLocalScale;
        [SerializeField] float coreDryMass = 3641f;
        [SerializeField] int fuselageHitIndex = -1;
        bool[] breakRequested, sectionLost, jointBroken;
        int[] breakawayOrder;
        bool breakawaysInitialized, unitInitHooked, lastSimplePhysics = true, massWasSimple = true, mirroringImpact;
        FieldInfo sectionId, sectionMass, lostArea, lostDrag;
        FieldInfo partSimplePhysics, attachInfoField;
        FieldInfo structuralThresholdField, aircraftSimplePhysics;
        MethodInfo requestDetach, notifyParentDetached, breakAllJoints, triggerJointBreak, takeDamageMethod, clientDamageMethod;
        PropertyInfo isServer, hasAuthority;
        Type damageInfoType;
        object persistentIdNone;
        Collider[] selfHitColliders;
        readonly List<Rigidbody> debrisBodies = new List<Rigidbody>();
        // All skinned hinge covers, cached at init: after a section breaks off, its covers live under a
        // debris body, so a later search of the attached aircraft would miss them (0.11.7 fix).
        SkinnedMeshRenderer[] hingeCovers;

        public void ConfigureDamage(Component[] parts, Renderer[] intact, Renderer[] light, Renderer[] damaged, Renderer[] severe, Renderer[] critical,
                                    Renderer[] wingLoss, int[] wingTriggers, int[] owners, Component[] aero, int[] aeroOwners, float[] weights)
        {
            damageParts = parts;
            intactSkins = intact;
            lightSkins = light;
            damagedSkins = damaged;
            severeSkins = severe;
            criticalSkins = critical;
            wingLossSkins = wingLoss;
            wingLossTriggers = wingTriggers;
            skinSection = owners;
            damageAeroParts = aero;
            damageAeroSection = aeroOwners;
            damageAeroWeight = weights;
            previousDamageStates = null;
        }

        // 1.2.1 (S2.A v.90): skins whose Light..Critical stages are texture damage (alpha holes, soot and dents in the
        // native damage map) plus a dressing mesh of torn lips and hole walls. One flag per intactSkins entry.
        [SerializeField] bool[] textureDamageSkins;
        public void ConfigureTextureDamage(bool[] skins) { textureDamageSkins = skins; previousDamageStates = null; }
        public bool TextureDamageSkin(int skin) => textureDamageSkins != null && skin >= 0 && skin < textureDamageSkins.Length && textureDamageSkins[skin];

        // 0.11.28 render cost. Parts that no ray from outside the intact aircraft reaches (Blender v.54 enclosure test over
        // every gear, bay and airbrake pose) are drawn only once they can be seen: when a damage skin that encloses them
        // shows a damage stage (or the exposed-engine skin), or when one of the sections around them, or their own, is lost.
        // Flattened lists (no custom serializable classes): renderer i's skins are hiddenSkinList[hiddenSkinStart[i] ..
        // hiddenSkinStart[i + 1]) as intactSkins indices, its sections hiddenSectionList[hiddenSectionStart[i] .. [i + 1])
        // as damageParts indices. Not latched, so a repaired aircraft hides them again.
        [SerializeField] Renderer[] hiddenInternals;
        [SerializeField] int[] hiddenSkinStart, hiddenSkinList, hiddenSectionStart, hiddenSectionList;
        bool hiddenInternalsDirty = true;

        public void ConfigureHiddenInternals(Renderer[] renderers, int[] skinStart, int[] skinList, int[] sectionStart, int[] sectionList)
        {
            hiddenInternals = renderers; hiddenSkinStart = skinStart; hiddenSkinList = skinList;
            hiddenSectionStart = sectionStart; hiddenSectionList = sectionList;
            hiddenInternalsDirty = true;
        }

        public int HiddenInternalCount => hiddenInternals == null ? 0 : hiddenInternals.Length;

        public bool HiddenInternalOpen(int i)
        {
            for (int k = hiddenSkinStart[i]; k < hiddenSkinStart[i + 1]; k++)
            {
                int skin = hiddenSkinList[k];
                if (skin < 0 || intactSkins == null || skin >= intactSkins.Length) continue;
                var s = intactSkins[skin];
                if (s && !s.enabled) return true;
                // a texture-damage skin stays enabled; its holes open from the Light stage on
                if (TextureDamageSkin(skin) && previousDamageStates != null && skinSection != null && skin < skinSection.Length &&
                    skinSection[skin] < previousDamageStates.Length && previousDamageStates[skinSection[skin]] >= 1) return true;
                if (sectionLost != null && skinSection != null && skin < skinSection.Length && sectionLost[skinSection[skin]]) return true;
            }
            if (sectionLost != null)
                for (int k = hiddenSectionStart[i]; k < hiddenSectionStart[i + 1]; k++)
                {
                    int section = hiddenSectionList[k];
                    if (section >= 0 && section < sectionLost.Length && sectionLost[section]) return true;
                }
            return false;
        }

        public void UpdateHiddenInternals()
        {
            hiddenInternalsDirty = false;
            if (hiddenInternals == null || hiddenSkinStart == null || hiddenSectionStart == null ||
                hiddenSkinStart.Length != hiddenInternals.Length + 1 || hiddenSectionStart.Length != hiddenInternals.Length + 1) return;
            int shown = 0;
            for (int i = 0; i < hiddenInternals.Length; i++)
            {
                var r = hiddenInternals[i];
                if (!r) continue;
                bool open = HiddenInternalOpen(i);
                if (r.enabled != open) r.enabled = open;
                if (open) shown++;
            }
        }

        // 1.0.3 crash cost (pilot: "turn off shadow on damaged skins and internals when far away"). Stock damage is a shader
        // value, but ours swaps in modelled damage skins: across the 36 skin families Blender vertices go from 31,922 intact
        // to 104,282 at the Critical stage, and the shadow pass draws them all again. Beyond DamageShadowFarDistance from the
        // game's main camera, a damage skin (Light, Damaged, Severe, Critical, Exposed Engine) that is showing stops casting
        // shadows; it casts again (its prefab mode) once the camera is nearer. Checked every DamageShadowCheckInterval s.
        // Intact skins are untouched. The hidden internals need nothing: they have cast no shadows since 0.11.28
        // (SuperBuccaneerRenderCost turns shadows off on every enclosed part).
        public const float DamageShadowFarDistance = 120f, DamageShadowCheckInterval = .25f;
        Renderer[] damageShadowSkins;
        UnityEngine.Rendering.ShadowCastingMode[] damageShadowModes;
        float damageShadowCheckAt;

        void UpdateDamageShadows()
        {
            if (Time.time < damageShadowCheckAt) return;
            damageShadowCheckAt = Time.time + DamageShadowCheckInterval;
            if (damageShadowSkins == null)
            {
                damageShadowSkins = new[] { lightSkins, damagedSkins, severeSkins, criticalSkins, wingLossSkins }
                    .Where(a => a != null).SelectMany(a => a).Where(r => r).Distinct().ToArray();
                damageShadowModes = damageShadowSkins.Select(r => r.shadowCastingMode).ToArray();
            }
            var camera = GameMainCamera();
            if (!camera) return;
            var eye = camera.transform.position;
            float far2 = DamageShadowFarDistance * DamageShadowFarDistance;
            for (int i = 0; i < damageShadowSkins.Length; i++)
            {
                var r = damageShadowSkins[i];
                if (!r || !r.enabled || damageShadowModes[i] == UnityEngine.Rendering.ShadowCastingMode.Off) continue;
                var mode = (r.bounds.center - eye).sqrMagnitude > far2 ? UnityEngine.Rendering.ShadowCastingMode.Off : damageShadowModes[i];
                if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
            }
        }

        // The game's main camera (CameraStateManager.mainCamera), or Camera.main if that cannot be read.
        Camera GameMainCamera()
        {
            if (aircraft && ResolveCockpitCamera(aircraft.GetType()) &&
                ReadRef(camInstance, null) is UnityEngine.Object manager && manager &&
                ReadRef(camMain, manager) is Camera main && main)
                return main;
            return Camera.main;
        }

        public void ConfigureBreakaways(Transform[] roots, float[] masses)
        {
            breakawayRoots = roots;
            breakawayMasses = masses;
        }

        public void ConfigureBreakawayPoses(Vector3[] localPos, Quaternion[] localRot, Vector3[] localScale,
                                            float dryCoreMass, int fuselageIndex)
        {
            breakawayLocalPos = localPos;
            breakawayLocalRot = localRot;
            breakawayLocalScale = localScale;
            coreDryMass = dryCoreMass;
            fuselageHitIndex = fuselageIndex;
        }

        // 1.1.1 performance. This pass ran up to four times per spawn (Awake, InitBreakaways, OnUnitInitialized and the forced
        // mass sync), 406 IgnoreCollision calls each for 29 hulls, and again on every return to Complex Physics. An ignored
        // pair stands while both colliders exist on the same bodies, so the pass is skipped when every hull collider is the
        // same object, on the same Rigidbody, with the same enabled and active state as when the pairs were last set. Any
        // rebuilt body, replaced collider or re-enabled hull changes the signature and the pairs are set again.
        Collider[] hullColliders;
        readonly List<Collider> hullBuffer = new List<Collider>(32);
        int selfHullSignature;
        bool selfHullSigned;
        static int ColliderState(Collider c)
        {
            var rb = c.attachedRigidbody;
            int h = c.GetInstanceID();
            h = h * 486187739 + (rb ? rb.GetInstanceID() : 0);
            return h * 31 + (c.enabled ? 2 : 0) + (c.gameObject.activeInHierarchy ? 1 : 0);
        }

        void IgnoreSelfHullCollisions()
        {
            if (damageParts == null || damageParts.Length == 0) return;
            if (hullColliders == null || hullColliders.Length != damageParts.Length) hullColliders = new Collider[damageParts.Length];
            hullBuffer.Clear();
            int signature = 17;
            for (int i = 0; i < damageParts.Length; i++)
            {
                var p = damageParts[i];
                if (!p) continue;
                var c = hullColliders[i];
                if (!c || c.transform != p.transform) hullColliders[i] = c = p.GetComponent<Collider>();
                if (!c || !c.enabled) continue;
                hullBuffer.Add(c);
                signature = signature * 16777619 + ColliderState(c);
            }
            if (Application.isPlaying && selfHullSigned && signature == selfHullSignature &&
                selfHitColliders != null && selfHitColliders.Length == hullBuffer.Count) return;
            selfHullSignature = signature;
            selfHullSigned = true;
            selfHitColliders = hullBuffer.ToArray();
            for (int i = 0; i < selfHitColliders.Length; i++)
                for (int j = i + 1; j < selfHitColliders.Length; j++)
                    Physics.IgnoreCollision(selfHitColliders[i], selfHitColliders[j], true);
        }

        // 1.1.1 performance: damage, detach and joint events from the game mark what has to be looked at again, so the
        // per-frame polling of every section stops (see ReadDamage and UpdateBreakaways).
        void BindDamageDirty<T>(Component part, EventInfo ev)
        {
            // The version steps here as well: native AeroPart.ApplyDamage rewrites wingEffectiveness right after this event.
            Action<T> handler = _ => { damageReadPending = true; damageVersion++; };
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        void BindDetachDirty<T>(Component part, EventInfo ev)
        {
            // Native AeroPart.Detach also rewrites wingEffectiveness, so the aerodynamic damage is worked out again too.
            Action<T> handler = _ => { detachDirty = true; damageReadPending = true; breakDirty = true; damageVersion++; };
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        void BindJointBroken<T>(Component part, EventInfo ev, int index)
        {
            Action<T> handler = _ =>
            {
                if (jointBroken != null && index >= 0 && index < jointBroken.Length)
                    jointBroken[index] = true;
                hingeCoversDirty = true;
                // The scan then runs every frame for DetachWatchSeconds: Unity removes the broken Joint just after this event.
                breakDirty = true;
                detachDirty = true;
            };
            ev.GetAddMethod(true).Invoke(part, new object[] { handler });
        }

        void BindCoreImpact<T>(Component corePart, EventInfo ev, FieldInfo impactField)
        {
            Action<T> handler = data =>
            {
                if (impactField != null && impactField.GetValue(data) is float dmg && dmg > 0f)
                    MirrorCoreImpactToFuselage(dmg);
            };
            ev.GetAddMethod(true).Invoke(corePart, new object[] { handler });
        }

        void MirrorCoreImpactToFuselage(float impactDamage)
        {
            if (mirroringImpact || !aircraft || damageParts == null ||
                fuselageHitIndex < 0 || fuselageHitIndex >= damageParts.Length) return;
            var fuselagePart = damageParts[fuselageHitIndex];
            if (!fuselagePart) return;
            if (ReadFlag(remote, aircraft)) return;
            mirroringImpact = true;
            try
            {
                bool server = isServer != null && isServer.GetValue(aircraft, null) is bool s && s;
                if (server && takeDamageMethod != null)
                {
                    takeDamageMethod.Invoke(fuselagePart, new object[] { 0f, 0f, 1f, 0f, impactDamage, persistentIdNone });
                }
                else if (clientDamageMethod != null && damageInfoType != null && sectionId != null)
                {
                    var info = Activator.CreateInstance(damageInfoType, new object[] { 0f, 0f, 0f, impactDamage });
                    clientDamageMethod.Invoke(aircraft, new object[] { sectionId.GetValue(fuselagePart), info });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Buccaneer] Failed to mirror core impact onto fuselage hit hull: " + e.Message);
            }
            finally { mirroringImpact = false; }
        }

        void HookUnitInitialize()
        {
            if (unitInitHooked || !aircraft) return;
            unitInitHooked = true;
            try
            {
                // 0.35 (pilot's log: every air-spawned AI SB-3 torn apart within 0.7 s): Aircraft.SetComplexPhysics runs
                // CreateRB on every part, and a massless part (19 on the SB-3) writes mass 0, zero damping and its own centre
                // onto the root body it shares. FixedUpdate's SyncAirframeMass put the core mass back, which was enough while
                // the switch came from Update; in 0.35 it can come from Aircraft.SetPhysicsMode on UniTask's fixed-update
                // loop, after our FixedUpdate, so one physics step ran with a near-massless root and the lift of an
                // air-spawned aircraft threw the airframe apart. onSetPhysicsLod fires at the end of SetComplexPhysics (after
                // CreateRB, CreateJoints and the root's reset), so the mass goes back in the same call.
                var lodEvent = aircraft.GetType().GetEvent("onSetPhysicsLod", Fields);
                if (lodEvent != null) lodEvent.GetAddMethod(true).Invoke(aircraft, new object[] { (Action)OnPhysicsLodSet });
                var initEvent = aircraft.GetType().GetEvent("onInitialize", Fields);
                if (initEvent != null)
                {
                    Action onInit = OnUnitInitialized;
                    initEvent.GetAddMethod(true).Invoke(aircraft, new object[] { onInit });
                }
                else
                {
                    var initField = Field(aircraft, "onInitialize");
                    if (initField != null && initField.FieldType == typeof(Action))
                    {
                        var existing = initField.GetValue(aircraft) as Action;
                        initField.SetValue(aircraft, existing + (Action)OnUnitInitialized);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Buccaneer] Could not hook Unit.onInitialize: " + e.Message);
            }
        }

        void OnPhysicsLodSet()
        {
            if (previewHeld || !aircraft) return;
            if (aircraftSimplePhysics == null) aircraftSimplePhysics = Field(aircraft, "simplePhysics");
            if (!ReadFlag(aircraftSimplePhysics, aircraft)) SyncAirframeMass(true);   // complex: fired after CreateRB
        }

        void OnUnitInitialized()
        {
            MarkOwnCollidersDirty();   // the game has built the unit: bodies and colliders may be new
            InitBreakaways();
            IgnoreSelfHullCollisions();
            IgnoreCrewCollisions();
            HoldPreview();
            if (previewHeld) { FreezePreviewBodies(); return; }
            SyncAirframeMass(true);
        }

        static int TransformDepth(Transform t)
        {
            int d = 0;
            while (t && t.parent) { d++; t = t.parent; }
            return d;
        }

        void InitBreakaways()
        {
            if (breakawaysInitialized) return;
            if (damageParts == null || damageParts.Length == 0 || !aircraft) return;
            breakawaysInitialized = true;
            IgnoreSelfHullCollisions();
            hingeCovers = GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.name.EndsWith(" hinge cover", StringComparison.Ordinal)).ToArray();
            if (breakawayRoots == null || breakawayRoots.Length != damageParts.Length) return;

            breakRequested = new bool[damageParts.Length];
            sectionLost = new bool[damageParts.Length];
            hiddenInternalsDirty = true;
            jointBroken = new bool[damageParts.Length];
            breakawayOrder = Enumerable.Range(0, damageParts.Length)
                .OrderBy(i => breakawayRoots[i] ? TransformDepth(breakawayRoots[i]) : int.MaxValue)
                .ToArray();

            var part = damageParts[0];
            attachInfoField = Field(part, "attachInfo");
            if (attachInfoField == null) return;
            var unitPart = attachInfoField.DeclaringType;
            // 0.35: attachInfo is a struct (AttachInfo.Detached / Broken / Valid); UnitPart.IsDetached() reads it, and
            // UnitPart.Break (what Unit.BreakPart ends in) sets Detached and Broken itself, so nothing is pre-set here.
            // UnitPart.id is a DamageableIndex struct now, passed back to the game as it is.
            sectionId = Field(part, "id");
            sectionMass = Field(part, "mass");
            partSimplePhysics = Field(part, "simplePhysics");
            structuralThresholdField = Field(part, "structuralThreshold");
            notifyParentDetached = unitPart.GetMethod("UnitPart_OnParentDetach", Fields);
            breakAllJoints = part.GetType().GetMethod("BreakAllJoints", Fields);
            triggerJointBreak = unitPart.GetMethod("OnJointBreak", Fields);
            takeDamageMethod = unitPart.GetMethod("TakeDamage", Fields);
            if (takeDamageMethod != null)
            {
                var pType = takeDamageMethod.GetParameters()[5].ParameterType;
                persistentIdNone = pType.GetProperty("None", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
                                   ?? Activator.CreateInstance(pType);
            }
            // 0.35: Unit.DetachPart(byte, ...) became Unit.BreakPart(DamageableIndex, velocity, relativePos), and
            // Unit.Damage(byte, DamageInfo) became Unit.Damage(DamageableIndex, DamageInfo).
            requestDetach = aircraft.GetType().GetMethod("BreakPart", Fields);
            var indexType = sectionId?.FieldType;
            clientDamageMethod = aircraft.GetType().GetMethods(Fields)
                .FirstOrDefault(m => m.Name == "Damage" && m.GetParameters().Length == 2 &&
                                     (indexType == null || m.GetParameters()[0].ParameterType == indexType));
            if (clientDamageMethod != null)
                damageInfoType = clientDamageMethod.GetParameters()[1].ParameterType;
            isServer = aircraft.GetType().GetProperty("IsServer", Fields);
            hasAuthority = aircraft.GetType().GetProperty("HasAuthority", Fields);
            aircraftSimplePhysics = Field(aircraft, "simplePhysics");

            var jointBrokenEvent = unitPart.GetEvent("onJointBroken", Fields);
            if (jointBrokenEvent != null)
            {
                var argType = jointBrokenEvent.EventHandlerType.GetGenericArguments()[0];
                var bindJoint = typeof(Systems).GetMethod("BindJointBroken", BindingFlags.Instance | BindingFlags.NonPublic)
                    .MakeGenericMethod(argType);
                for (int i = 0; i < damageParts.Length; i++)
                {
                    if (!breakawayRoots[i] || !damageParts[i]) continue;
                    bindJoint.Invoke(this, new object[] { damageParts[i], jointBrokenEvent, i });
                }
            }

            var core = GetComponent(unitPart);
            var applyEvent = unitPart.GetEvent("onApplyDamage", Fields);
            if (core && applyEvent != null && fuselageHitIndex >= 0 && fuselageHitIndex < damageParts.Length)
            {
                var argType = applyEvent.EventHandlerType.GetGenericArguments()[0];
                var impactField = argType.GetField("impactDamage", Fields);
                var bindImpact = typeof(Systems).GetMethod("BindCoreImpact", BindingFlags.Instance | BindingFlags.NonPublic)
                    .MakeGenericMethod(argType);
                bindImpact.Invoke(this, new object[] { core, applyEvent, impactField });
            }
            BindDamageEvents(unitPart, applyEvent);
            if (Application.isPlaying) BindSkinDamage(unitPart, applyEvent);
        }

        // 1.2.1 (S2.A v.90): the skins' _HitPoints carries the section's damage stage (SuperBuccaneerSkinDamage.cs), so the
        // stock-style damage map's holes, soot and dents step with the stage meshes.
        float[] skinStageHP;
        Renderer[][] stageSkins;
        bool[][] stageSkinLod1;
        void BindSkinDamage(Type unitPart, EventInfo applyEvent)
        {
            try
            {
                skinStageHP = new float[damageParts.Length];
                for (int i = 0; i < skinStageHP.Length; i++)
                    skinStageHP[i] = SkinDamage.StageHitPoints[previousDamageStates != null && i < previousDamageStates.Length && previousDamageStates[i] > 0 ? previousDamageStates[i] : 0];
                stageSkins = SkinDamage.Bind(damageParts, unitPart, applyEvent, i => skinStageHP[i], out stageSkinLod1);
                int sections = 0, hybrid = 0;
                foreach (var s in stageSkins) if (s != null) sections++;
                if (textureDamageSkins != null) foreach (bool t in textureDamageSkins) if (t) hybrid++;
                Debug.Log($"[Buccaneer] skin damage: stage hit points on the skins of {sections} sections; texture damage on {hybrid} skins.");
            }
            catch (Exception e)
            {
                stageSkins = null;
                Debug.LogWarning("[Buccaneer] skin damage not bound; the damage map follows raw hit points: " + e.Message);
            }
        }

        void SetSkinStage(int part, int state)
        {
            if (skinStageHP == null || stageSkins == null || part >= skinStageHP.Length) return;
            skinStageHP[part] = SkinDamage.StageHitPoints[Mathf.Clamp(state, 0, SkinDamage.StageHitPoints.Length - 1)];
            SkinDamage.Write(stageSkins[part], stageSkinLod1?[part], skinStageHP[part]);
        }

        // 1.1.1 performance. Game IL (0.34.6): UnitPart.hitPoints is written only by ApplyDamage, which always raises
        // onApplyDamage (on every machine, replicated damage included), and by Repair, which raises nothing;
        // detachedFromUnit is set only by Detach (raises onParentDetached and onPartDetached) and by
        // UnitPart_OnParentDetached (raises onParentDetached on the child). So the sections' HP is read again after an
        // onApplyDamage, and every DamagePollInterval as a fallback (repair, a resync that bypasses the events); the
        // breakaway scan runs after a damage, detach or joint event and at the same fallback rate. If the events cannot be
        // bound, both keep polling every frame as before.
        public const float DamagePollInterval = .25f, DetachWatchSeconds = .5f;
        bool damageEventsBound, damageReadPending = true, detachDirty = true, breakDirty = true;
        float damagePollAt, breakPollAt, detachWatchUntil;
        float[] partHP;
        int damageVersion = 1, visualsVersion, aeroVersion;
        bool damageStatesReset;
        void BindDamageEvents(Type unitPart, EventInfo applyEvent)
        {
            try
            {
                // 0.35: onPartDetached and onParentDetached are one event, OnDetach, raised both by UnitPart.Break and by
                // UnitPart_OnParentDetach.
                var partDetached = unitPart.GetEvent("OnDetach", Fields);
                if (applyEvent == null || partDetached == null) return;
                var self = typeof(Systems);
                var bindDamage = self.GetMethod(nameof(BindDamageDirty), BindingFlags.Instance | BindingFlags.NonPublic)
                    .MakeGenericMethod(applyEvent.EventHandlerType.GetGenericArguments()[0]);
                var bindPart = self.GetMethod(nameof(BindDetachDirty), BindingFlags.Instance | BindingFlags.NonPublic)
                    .MakeGenericMethod(partDetached.EventHandlerType.GetGenericArguments()[0]);
                var bound = new HashSet<Component>();
                foreach (var part in damageParts.Concat(damageAeroParts ?? Array.Empty<Component>()))
                {
                    if (!part || !unitPart.IsInstanceOfType(part) || !bound.Add(part)) continue;
                    bindDamage.Invoke(this, new object[] { part, applyEvent });
                    bindPart.Invoke(this, new object[] { part, partDetached });
                }
                damageEventsBound = bound.Count > 0;
                // Spread the fallback polls of a formation over different frames.
                damagePollAt = Time.time + UnityEngine.Random.value * DamagePollInterval;
                breakPollAt = Time.time + UnityEngine.Random.value * DamagePollInterval;
            }
            catch (Exception e)
            {
                damageEventsBound = false;
                Debug.LogWarning("[Buccaneer] damage events not bound; sections are polled every frame: " + e.Message);
            }
        }

        // The sections' hit points, read at most once per frame or physics step and only when something may have changed.
        // damageVersion steps whenever a value differs from the last read.
        void ReadDamage()
        {
            if (damageParts == null || damageHP == null) return;
            bool live = Application.isPlaying && damageEventsBound;
            if (partHP != null && partHP.Length == damageParts.Length && live && !damageReadPending && Time.time < damagePollAt) return;
            bool fresh = partHP == null || partHP.Length != damageParts.Length;
            if (fresh) partHP = new float[damageParts.Length];
            bool changed = fresh;
            for (int i = 0; i < damageParts.Length; i++)
            {
                float hp = damageParts[i] ? Read(damageHP, damageParts[i], 100f) : 100f;
                if (hp != partHP[i]) { partHP[i] = hp; changed = true; }
            }
            if (changed) { damageVersion++; breakDirty = true; }
            damageReadPending = false;
            damagePollAt = Time.time + DamagePollInterval;
        }

        // 0.35 Simplified-physics lift point (GameCompat.SplitLiftArm): after the game has made the aero job copies.
        Component[] liftArmParts;
        int liftArmMoved;
        bool liftArmHooked;
        System.Reflection.EventInfo unitInitEvent;
        void SplitLiftArms()
        {
            if (liftArmParts == null) return;
            if (GameCompat.SplitLiftArm(liftArmParts, ref liftArmMoved) > 0) return;   // still waiting for jobs
            Debug.Log($"[Buccaneer] 0.35 lift arm: {liftArmMoved} lifting parts keep their arm in the aero job and push at their lift point in Simplified physics.");
            liftArmParts = null;
            UnhookLiftArm();
        }
        void OnUnitInitializedLiftArm() => SplitLiftArms();
        void UnhookLiftArm()
        {
            if (!liftArmHooked) return;
            liftArmHooked = false;
            try { if (aircraft) unitInitEvent?.RemoveEventHandler(aircraft, (Action)OnUnitInitializedLiftArm); } catch { }
        }

        void Start()
        {
            InitBreakaways();
            if (Application.isPlaying && liftArmParts != null)
            {
                SplitLiftArms();
                if (liftArmParts != null && aircraft)
                {
                    // subscribed here, after every AeroPart's Awake subscribed its own AeroPart_OnInitialize, so it runs after them
                    unitInitEvent = aircraft.GetType().GetEvent("onInitialize", Fields);
                    if (unitInitEvent != null) { unitInitEvent.AddEventHandler(aircraft, (Action)OnUnitInitializedLiftArm); liftArmHooked = true; }
                }
            }
            if (Application.isPlaying)
            {
                GameCompat.RegisterRepairedAudio(aircraft, repairedAudio);   // 0.35: sources built in Awake, doppler list
                bayLoadoutEvent = aircraft ? aircraft.GetType().GetEvent("onLoadoutChanged", Fields) : null;
                bayLoadoutEvent?.AddEventHandler(aircraft, (Action)InvalidateBayOrder);
                InitEffectAnchors();
                InitGearDoors();
                ViewRelevance.Hook();
                // 0.11.42: the 0.11.41 AI livery override is gone (pilot: "if camo selection is random then DO NOT FORCE CAMO
                // SELECTION"); it also repainted the hangar preview, so the preview and the dropdown disagreed.
                ownAirframeHider = new OwnAirframeHider(transform);   // 0.11.41: not in our own targeting camera
                InitRwr();
                var assist = hookAssist = gameObject.AddComponent<HookAssist>(); assist.systems = this; assist.aircraft = aircraft; assist.body = GetComponent<Rigidbody>();   // 1.3.5: carrier landings
                gameObject.AddComponent<AiLow>();   // 1.3.5: an AI-flown SB-3 stays 30 m over the ground
            }
        }
        OwnAirframeHider ownAirframeHider;

        // 0.11.23: stock damage effects (UnitPart.SpawnFragments' fragments, FuelTank fires) are instantiated as direct
        // children of the hit hull. The hulls are FBX nodes at world scale 100, and the effects scale Local (parent scale
        // ignored), so they look right while attached. DamageParticles.ParentObjectCulled later moves them to
        // Datum.origin with worldPositionStays, which turns their local scale into 100: debris shards tens of metres
        // across. Each scaled hull gets a unit-world-scale anchor that adopts those effects as they appear.
        void InitEffectAnchors()
        {
            if (damageParts == null || !aircraft) return;
            var particlesType = aircraft.GetType().Assembly.GetType("DamageParticles", false);
            if (particlesType == null)
            {
                Debug.LogWarning("[Buccaneer] damage effects: DamageParticles type not found; effect scale fix inactive.");
                return;
            }
            int anchors = 0, mirrored = 0;
            float hullScale = 0f;
            foreach (var part in damageParts)
            {
                if (!part || part.transform == transform) continue;
                var anchor = UnitScaleEffectAnchor.Attach(part.transform, particlesType);
                if (!anchor) continue;
                anchors++;
                if (anchor.wasMirrored) mirrored++;
                hullScale = Mathf.Max(hullScale, part.transform.lossyScale.x);
            }
            Debug.Log($"[Buccaneer] damage effects: {anchors} unit-scale anchors on scaled hit hulls (hull scale {hullScale:F1}), {mirrored} un-mirrored.");
        }

        void UpdateBreakaways()
        {
            if (sectionLost == null || damageHP == null || breakawayOrder == null || previewHeld) return;
            if (debrisBodies.Count > 0 && (hingeCoversDirty || Time.time >= hingeCoverCheckAt)) HideSplitHingeCovers();
            // 1.1.1 performance: the scan below ran for every section every frame. Now it runs after a damage, detach or
            // joint event (and for DetachWatchSeconds after a detach, in case a body appears a step late), and otherwise
            // every DamagePollInterval; every frame if the events could not be bound.
            float now = Time.time;
            bool poll = !damageEventsBound || now >= breakPollAt;
            if (detachDirty) detachWatchUntil = now + DetachWatchSeconds;
            if (!poll && !detachDirty && !breakDirty && now >= detachWatchUntil) return;
            if (poll) breakPollAt = now + DamagePollInterval;
            ReadDamage();
            detachDirty = false;
            breakDirty = false;
            bool canBreak = ReadFlag(isServer, aircraft) || ReadFlag(hasAuthority, aircraft);
            if (!airframe) airframe = GetComponent<Rigidbody>();
            var airframeBody = airframe;
            int adopted = debrisBodies.Count;
            inBreakawayPass = true;

            for (int k = 0; k < breakawayOrder.Length; k++)
            {
                int i = breakawayOrder[k];
                var part = damageParts[i];
                var visual = breakawayRoots[i];
                if (!part || !visual || sectionLost[i]) continue;
                if (part.transform.parent == null && PartDetached(part) && part.TryGetComponent<Rigidbody>(out var debris))
                {
                    AdoptBrokenSection(i, debris);
                    continue;
                }
                if (!canBreak || requestDetach == null || breakRequested[i]) continue;

                bool isSimple = partSimplePhysics == null || ReadFlag(partSimplePhysics, part);
                bool jointsGone = !isSimple && jointBroken[i] && !part.GetComponent<Joint>();
                float threshold = Read(structuralThresholdField, part, BreakawayHP);
                float hp = partHP != null && i < partHP.Length ? partHP[i] : Read(damageHP, part, 100f);
                bool hpFailed = hp <= threshold;
                // Native CheckAttachment owns position-based separation.
                if (!jointsGone && !hpFailed) continue;

                breakRequested[i] = true;
                if (!isSimple && hpFailed && !jointsGone)
                {
                    breakAllJoints?.Invoke(part, null);
                    triggerJointBreak?.Invoke(part, new object[] { 0f });
                }
                var vel = part.TryGetComponent<Rigidbody>(out var partRb)
                    ? partRb.velocity
                    : (airframeBody ? airframeBody.GetPointVelocity(part.transform.position) : Vector3.zero);
                var rel = airframeBody ? part.transform.position - airframeBody.position : Vector3.zero;
                requestDetach.Invoke(aircraft, new object[] { sectionId.GetValue(part), vel, rel });

                if (part.transform.parent == null && part.TryGetComponent<Rigidbody>(out var nowDebris) &&
                    PartDetached(part))
                {
                    AdoptBrokenSection(i, nowDebris);
                }
            }
            inBreakawayPass = false;
            if (debrisBodies.Count != adopted)
            {
                // Once for every section adopted in this pass, still before the frame is drawn.
                HideSplitHingeCovers();
                FlushDetachedLods();
            }
        }
        bool inBreakawayPass;

        // 1.1.1 performance: the attached aircraft's colliders as they were before the first section of this breakaway pass
        // was adopted. Each adoption used to search the whole aircraft again; several sections can go in one pass. A
        // collider that has since left with an earlier section is no longer under the root and is skipped when used.
        readonly List<Collider> attachedSnapshot = new List<Collider>(64), debrisColliderBuffer = new List<Collider>(16);
        int attachedSnapshotFrame = -1;
        List<Collider> AttachedColliderSnapshot()
        {
            if (attachedSnapshotFrame == Time.frameCount && Application.isPlaying) return attachedSnapshot;
            attachedSnapshotFrame = Time.frameCount;
            GetComponentsInChildren(false, attachedSnapshot);
            return attachedSnapshot;
        }

        void AdoptBrokenSection(int index, Rigidbody debris)
        {
            if (sectionLost != null && sectionLost[index]) return;
            hiddenInternalsDirty = true;
            ownCollidersDirty = true;
            damageVersion++;
            var visual = breakawayRoots[index];
            bool wingLossChanged = MarkWingLoss(index, visual);
            var attachedColliders = AttachedColliderSnapshot();

            if (breakawayLocalPos != null && index < breakawayLocalPos.Length &&
                breakawayLocalRot != null && index < breakawayLocalRot.Length &&
                breakawayLocalScale != null && index < breakawayLocalScale.Length &&
                breakawayLocalScale[index].sqrMagnitude > 1e-6f)
            {
                visual.SetParent(debris.transform, false);
                visual.localPosition = breakawayLocalPos[index];
                visual.localRotation = breakawayLocalRot[index];
                visual.localScale = breakawayLocalScale[index];
            }
            else
            {
                visual.SetParent(debris.transform, true);
            }
            debrisBodies.Add(debris);
            GuardDebris(debris);   // 1.2.1 debris energy guard
            DetachLods(debris.transform);
            hingeCoversDirty = true;   // UpdateBreakaways runs the check once at the end of this pass

            bool isSimple = partSimplePhysics == null || ReadFlag(partSimplePhysics, damageParts[index]);
            if (!isSimple)
            {
                sectionLost[index] = true;
            }
            else
            {
                float debrisMass = 0f;
                for (int i = 0; i < breakawayRoots.Length; i++)
                {
                    var child = breakawayRoots[i];
                    if (!child || sectionLost[i] || !child.IsChildOf(debris.transform)) continue;
                    if (i != index && !damageParts[i].transform.IsChildOf(debris.transform)) continue;
                    sectionLost[i] = true;
                    float m = sectionMass != null ? Read(sectionMass, damageParts[i], breakawayMasses[i]) : breakawayMasses[i];
                    debrisMass += m > 0f ? m : breakawayMasses[i];
                    if (i != index)
                        notifyParentDetached.Invoke(damageParts[i], new object[] { damageParts[index] });
                }
                if (debrisMass > 0f) debris.mass = debrisMass;
            }
            // 1.3.7: the tail hook leaves with the aft fuselage. Before the collider pairs below, so its own are among them.
            if (hookAssist)
                try { hookAssist.TailLost(); }
                catch (Exception e) { Debug.LogWarning("[Buccaneer] tail hook left behind by the tail: " + (e.InnerException ?? e).Message); }

            for (int i = 0; i < gears.Length; i++)
                if (gears[i].visibleWheel && gears[i].visibleWheel.IsChildOf(debris.transform)) StopLostGear(i);
            if (wingLossChanged) UpdateDamageVisuals();
            // The pairs are set here, in the LateUpdate that adopts the section, so they stand before the next physics step.
            debris.GetComponentsInChildren(false, debrisColliderBuffer);
            int stillAttached = 0;
            for (int a = 0; a < attachedColliders.Count; a++)
            {
                var attached = attachedColliders[a];
                // As before: enabled colliders of the attached aircraft that have not left with this or an earlier section.
                if (!attached || !attached.enabled || !attached.transform.IsChildOf(transform)) continue;
                attachedColliders[stillAttached++] = attached;
                for (int h = 0; h < debrisColliderBuffer.Count; h++)
                    if (debrisColliderBuffer[h].enabled) Physics.IgnoreCollision(debrisColliderBuffer[h], attached, true);
            }
            // Later adoptions in this pass only walk what is still attached.
            attachedColliders.RemoveRange(stillAttached, attachedColliders.Count - stillAttached);
            // Called on its own (editor checks): finish at once what UpdateBreakaways otherwise does once per pass.
            if (!inBreakawayPass)
            {
                HideSplitHingeCovers();
                FlushDetachedLods();
            }
        }

        // A two-bone cover whose bones ride on different rigid bodies would stretch between them
        // (wing debris and the flap or aileron that later broke off it). Hide it instead.
        // 1.0.3 crash cost: this ran every frame once any section was lost, and SkinnedMeshRenderer.bones allocates a new
        // array per call. The bones are cached once; the check runs when a section is adopted or a section joint breaks
        // (hingeCoversDirty), otherwise at most every HingeCoverCheckInterval s as a fallback.
        public const float HingeCoverCheckInterval = .5f;
        Transform[][] hingeCoverBones;
        bool hingeCoversDirty;
        float hingeCoverCheckAt;
        void HideSplitHingeCovers()
        {
            hingeCoversDirty = false;
            hingeCoverCheckAt = Time.time + HingeCoverCheckInterval;
            if (hingeCovers == null) return;
            if (hingeCoverBones == null || hingeCoverBones.Length != hingeCovers.Length)
                hingeCoverBones = hingeCovers.Select(c => c ? c.bones : Array.Empty<Transform>()).ToArray();
            for (int i = 0; i < hingeCovers.Length; i++)
            {
                var cover = hingeCovers[i];
                if (!cover || !cover.enabled) continue;
                var owner = cover.transform.GetComponentInParent<Rigidbody>();
                var bones = hingeCoverBones[i];
                for (int b = 0; b < bones.Length; b++)
                {
                    if (!bones[b] || bones[b].GetComponentInParent<Rigidbody>() == owner) continue;
                    cover.enabled = false;
                    break;
                }
            }
        }

        bool MarkWingLoss(int section, Transform wing)
        {
            if (wingLossTriggers == null) return false;
            for (int skin = 0; skin < wingLossTriggers.Length; skin++)
            {
                if (wingLossTriggers[skin] != section || sectionLost[skinSection[skin]] ||
                    !wingLossSkins[skin] || wing.parent != intactSkins[skin].transform) continue;
                if (exposedNacelles == null) exposedNacelles = new bool[wingLossTriggers.Length];
                exposedNacelles[skin] = true;
                fuselageWingDamage = true;
                if (previousDamageStates != null) previousDamageStates[skinSection[skin]] = -1;
                damageStatesReset = true;
                return true;
            }
            return false;
        }

        readonly HudTrim hudTrim = new HudTrim();   // 1.3.3: stock HUD weapon / countermeasure readouts off while flown

        void OnDestroy()
        {
            hudTrim.Restore();
            UnhookLiftArm();
            UnhookRwr();
            if (aircraft) bayLoadoutEvent?.RemoveEventHandler(aircraft, (Action)InvalidateBayOrder);
            if (aircraft && aircraftOnSetGearHandler != null) aircraftOnSetGear?.GetRemoveMethod(true)?.Invoke(aircraft, new object[] { aircraftOnSetGearHandler });
            CockpitShadows.Release(this);
            ownAirframeHider?.Dispose();
            bayCamErrors.Unhook();
            if (!Application.isPlaying) return;
            RescueCamera();
            foreach (var debris in debrisBodies)
                if (debris) Destroy(debris.gameObject);
        }

        // 1.2.1 (pilot: white screen and a dead game after waiting in a broken-off cockpit). The cockpit view parents the
        // game's camera pivot to Unit.cockpitViewPoint, which rides our crew capsule. Once the capsule has left, stock
        // removes the disabled aircraft after 30 s (Aircraft.WaitRemoveAircraft), and Aircraft.OnDestroy destroys every
        // part, the capsule included (we destroy the debris bodies too), so the main camera went with it. Stock cockpits
        // never leave their aircraft, so the game has no handler for this. Destroy is deferred to the end of the frame, so
        // here, before anything goes, a camera pivot inside this aircraft or one of its debris bodies is unparented and the
        // camera falls back to the free camera (SetFollowingUnit(null), as the game does with nothing to follow).
        // 1.3.5 (pilot's log: mission restart threw "ArgumentException ... Key: CI-22" in CameraChaseState.Initialize from our
        // RescueCamera): when the whole scene is torn down (restart, quit to menu) the camera manager is deactivated with the
        // aircraft it follows, and unparenting the pivot activated it again mid-teardown (CameraStateManager.OnEnable ->
        // Initialize, run a second time). Nothing needs rescuing then, so the rescue runs only while the scene stays loaded and
        // the camera manager is active.
        // 2026-12-21 (pilot's log: the rescue still ran in a mission restart's teardown, after "Start load scene MainMenu"):
        // the scene still reads loaded and the manager active at that point. A wreck is removed only after
        // Aircraft.WaitRemoveAircraft's 30 s of game time, so a teardown is told apart by the game being stopped (restart and
        // quit-to-menu run at time scale 0) or by our scene no longer being the active one (the menu scene took over).
        void RescueCamera()
        {
            try
            {
                if (!gameObject.scene.isLoaded || Time.timeScale <= 0f ||
                    UnityEngine.SceneManagement.SceneManager.GetActiveScene() != gameObject.scene) return;
                var camType = Type.GetType("CameraStateManager, Assembly-CSharp");
                var singleton = camType?.BaseType?.GetField("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var cam = singleton?.GetValue(null) as Component;
                if (!cam || cam is Behaviour manager && !manager.isActiveAndEnabled) return;
                var pivot = camType.GetField("cameraPivot", Fields)?.GetValue(cam) as Transform;
                var main = camType.GetField("mainCamera", Fields)?.GetValue(cam) as Camera;
                bool Inside(Transform t) => t && (t.IsChildOf(transform) || debrisBodies.Any(d => d && t.IsChildOf(d.transform)) ||
                                                 (crewCapsule && t.IsChildOf(crewCapsule.transform)));
                if (!Inside(pivot) && !(main && Inside(main.transform))) return;
                if (pivot) pivot.SetParent(null, true);
                if (main && main.transform.parent != pivot) main.transform.SetParent(pivot ? pivot : null, true);
                camType.GetMethod("SetFollowingUnit", Fields)?.Invoke(cam, new object[] { null });
                Debug.LogWarning("[Buccaneer] camera rescued from the removed SB-3 wreck; switched to the free camera.");
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] camera rescue failed: " + e.Message); }
        }

        // 1.2.1 (pilot: "Map, like stock"): a capsule that breaks off ends the flight as a stock escape capsule does. For
        // the local player, EscapeCapsule.StartEjection calls Player.ShowMap(5): after 5 s of unpaused time the map opens
        // with the mission-failed music and the game pauses. No death sound: the crew is alive. Local copy only, once.
        void ShowMapAfterCapsuleLoss()
        {
            try
            {
                var gm = Type.GetType("GameManager, Assembly-CSharp");
                var isLocal = gm?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(m => m.Name == "IsLocalAircraft" && m.GetParameters().Length == 1 &&
                                         m.GetParameters()[0].ParameterType.IsInstanceOfType(aircraft));
                if (isLocal == null || !(isLocal.Invoke(null, new object[] { aircraft }) is bool local) || !local) return;
                var player = aircraft.GetType().GetProperty("Player", Fields)?.GetValue(aircraft, null);
                if (player is UnityEngine.Object po ? !po : player == null) return;
                player.GetType().GetMethod("ShowMap", Fields, null, new[] { typeof(float) }, null)?.Invoke(player, new object[] { 5f });
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] map after cockpit loss failed: " + e.Message); }
        }

        public void UpdateDamageVisuals()
        {
            if (damageParts == null || damageParts.Length == 0 || !damageParts[0]) return;
            if (damageHP == null) damageHP = Field(damageParts[0], "hitPoints");
            if (damageHP == null) return;
            // 1.1.1 performance: every section's HP was read every frame. The stages are worked out again only when a read
            // found a changed value (ReadDamage: after a damage event, else every DamagePollInterval) or a stage was reset
            // (spawn, re-enable, wing loss). Outside play mode (editor checks) every call reads and evaluates.
            ReadDamage();
            if (Application.isPlaying && previousDamageStates != null && visualsVersion == damageVersion && !damageStatesReset) return;
            visualsVersion = damageVersion;
            damageStatesReset = false;
            if (previousDamageStates == null)
                previousDamageStates = Enumerable.Repeat(-1, damageParts.Length).ToArray();
            for (int part = 0; part < damageParts.Length; part++)
            {
                if (!damageParts[part]) continue;
                float hp = partHP[part];
                int state = hp <= CriticalSkinHP ? 4 : hp <= SevereSkinHP ? 3 : hp <= DamagedSkinHP ? 2 : hp <= LightSkinHP ? 1 : 0;
                if (part == fuselageHitIndex && fuselageWingDamage) state = Mathf.Max(state, 1);
                if (state == previousDamageStates[part]) continue;
                previousDamageStates[part] = state;
                hiddenInternalsDirty = true;
                if (Application.isPlaying) SetSkinStage(part, state);
                for (int skin = 0; skin < skinSection.Length; skin++)
                {
                    if (skinSection[skin] != part) continue;
                    var exposed = wingLossSkins != null && skin < wingLossSkins.Length ? wingLossSkins[skin] : null;
                    var critical = criticalSkins != null && skin < criticalSkins.Length ? criticalSkins[skin] : null;
                    var severe = severeSkins != null && skin < severeSkins.Length ? severeSkins[skin] : null;
                    var damaged = damagedSkins[skin];
                    var light = lightSkins != null && skin < lightSkins.Length ? lightSkins[skin] : null;
                    Renderer visible = exposed && exposedNacelles != null && exposedNacelles[skin] ? exposed :
                                       state >= 4 && critical ? critical :
                                       state >= 3 && severe ? severe : state >= 2 && damaged ? damaged :
                                       state >= 1 && light ? light : intactSkins[skin];
                    // A texture-damage skin keeps its intact mesh through Light..Critical (holes in the damage map) and
                    // shows the stage mesh, its dressing, beside it; only the exposed-engine skin replaces it.
                    bool textureDamage = TextureDamageSkin(skin);
                    if (intactSkins[skin]) intactSkins[skin].enabled = textureDamage ? !(exposed && visible == exposed) : visible == intactSkins[skin];
                    if (light) light.enabled = visible == light;
                    if (damaged) damaged.enabled = visible == damaged;
                    if (severe) severe.enabled = visible == severe;
                    if (critical) critical.enabled = visible == critical;
                    if (exposed) exposed.enabled = visible == exposed;
                }
            }
        }

        // 1.1.1 performance. This read 22 contributor rows and wrote every target every physics step. Game IL (0.34.6): only
        // AeroPart.ApplyDamage and AeroPart.Detach write wingEffectiveness, both behind events the runtime hears, so the
        // values are worked out again only after the damage picture changes (a changed HP read, a section adopted), and
        // every AeroDamageInterval as a fallback. The area of a surface whose sections are all gone is still zeroed every
        // step, because the flap schedule, the blowing and the gear write those areas continuously.
        public const float AeroDamageInterval = .25f;
        float aeroDamageAt;
        readonly List<Component> aeroLostTargets = new List<Component>();
        void ApplyDamageToAerodynamics()
        {
            if (damageHP == null || damageAeroParts == null || damageAeroParts.Length == 0) return;
            if (damageEffectiveness == null) damageEffectiveness = Field(damageAeroParts[0], "wingEffectiveness");
            if (damageEffectiveness == null) return;
            ReadDamage();
            if (Application.isPlaying && damageEventsBound && aeroVersion == damageVersion && Time.time < aeroDamageAt)
            {
                for (int k = 0; k < aeroLostTargets.Count; k++)
                {
                    var lost = aeroLostTargets[k];
                    if (!lost) continue;
                    WriteFloat(lostArea, lost, 0f);
                    WriteFloat(lostDrag, lost, 0f);
                }
                return;
            }
            aeroVersion = damageVersion;
            aeroDamageAt = Time.time + AeroDamageInterval;
            aeroLostTargets.Clear();
            // Each target's contributor rows are consecutive and their weights sum to one.
            for (int i = 0; i < damageAeroParts.Length;)
            {
                var target = damageAeroParts[i];
                float loss = 0f, missing = 0f;
                do
                {
                    int section = damageAeroSection[i];
                    var source = damageParts[section];
                    if (sectionLost != null && sectionLost[section]) missing += damageAeroWeight[i];
                    else if (source) loss += damageAeroWeight[i] * (1f - Mathf.Clamp01(partHP[section] * .01f));
                    i++;
                } while (i < damageAeroParts.Length && damageAeroParts[i] == target);
                if (target)
                {
                    float native = Mathf.Lerp(.5f, 1f, Mathf.Clamp01(Read(damageHP, target, 100f) * .01f));
                    WriteFloat(damageEffectiveness, target, native * Mathf.Clamp01(1f - missing - .5f * loss));
                    if (missing >= .999f)
                    {
                        if (lostArea == null) lostArea = Field(target, "wingArea");
                        if (lostDrag == null) lostDrag = Field(target, "dragArea");
                        WriteFloat(lostArea, target, 0f);
                        WriteFloat(lostDrag, target, 0f);
                        aeroLostTargets.Add(target);
                    }
                }
            }
        }

        // Exhaust backing glow (one renderer per jet, same order as jets).
        [SerializeField] Renderer[] exhaustGlow;
        public Color exhaustGlowColor = new Color(1f, .16f, .04f);
        public float exhaustGlowMax = 1.6f;
        MaterialPropertyBlock glowBlock;
        public void ConfigureExhaustGlow(Renderer[] renderers) { exhaustGlow = renderers; }

        // Native JetNozzle drives thrust, fuel, sound and the material. Animate its custom Spey
        // plume on a separate pivot so native Afterburner.Run can still add its own length flicker.
        [SerializeField] Component[] reheatNozzles;
        [SerializeField] Transform[] reheatPlumePivots, reheatNozzleOwners;
        [SerializeField] Renderer[] reheatFlames, reheatNozzleGlows, reheatFlameholders, reheatEngineGraphics;
        // 1.1.1 (pilot, 2026-12-01: "The afterburner glow in the exhaust shouldnt look different than the normal thrust glow, it
        // should have the same shape and then add that intensity to it"). In the jet pipe reheat only brightens the dry glow on
        // the exhaust backing: same renderer, map and colour, plus ReheatPipeGlowGain x the full-power dry glow at the capped
        // reheat level. The flameholder rings, the engine-glow disc and the native nozzle-glow disc (each its own shape) stay
        // off; the native stage still needs its nozzle-glow renderer, so that is kept, disabled. The plume aft of the exit is
        // unchanged.
        const float ReheatPipeGlowGain = 2f;
        // 1.1.1 night reheat (pilot: "especially at night"). The game raises exposure as the ambient light falls, so a fixed
        // emission reads several stops brighter at night. Flame, nozzle glow, flameholder and engine graphic all scale by
        // Lerp(1, ReheatNightLevel, darkness), darkness from the sun's elevation as for the cockpit flood (FloodDarkness).
        // If the sun cannot be read the daytime level is kept.
        public const float ReheatNightLevel = .6f, ReheatNightInterval = .5f, ReheatBrightnessCap = .25f;
        // 1.3.5 (pilot, 2026-12-21: "Take design of the afterburner flame we did for the A-55B and apply it here"; A55BReheat).
        // (1) The plume has its own day / night level, below the jet pipe's: ReheatDayLevel by day, ReheatPlumeNightLevel at
        //     night (A-55B DayLevel .25 / NightLevel .4, pilot 2026-12-15: "still too bright compared to stock"). The jet pipe
        //     glow keeps Lerp(1, ReheatNightLevel, darkness), the A-55B's PipeDayLevel 1 / PipeNightLevel .6.
        // (2) The flame colour runs as a real reheat flame's: _Temperature from ReheatTemperatureLightOff (faint blue-violet,
        //     lean) at light-off to ReheatTemperatureFull (amber) at full reheat, by amount ^ ReheatTemperatureCurve. It had held
        //     temperature x min(amount, 25 %): always the amber end.
        // (3) The jet pipe's reheat light takes the same course, ReheatBlueFlame at light-off to ReheatOrangeFlame at full
        //     (amount ^ ReheatTemperatureCurve), on top of the dry red glow (pilot, A-55B 2026-12-18: "a brighter orange/blue
        //     inside when afterburner is on like in real life").
        public const float ReheatDayLevel = .25f, ReheatPlumeNightLevel = .4f;
        public const float ReheatTemperatureLightOff = 1f, ReheatTemperatureFull = 0f, ReheatTemperatureCurve = .6f;
        public static readonly Color ReheatBlueFlame = new Color(.32f, .42f, 1f), ReheatOrangeFlame = new Color(1f, .48f, .14f);
        static readonly int TemperatureId = Shader.PropertyToID("_Temperature");
        float reheatNightGain = 1f, reheatDarkness, reheatNightClock = -1f;
        float[] reheatHot;   // per engine: amount ^ ReheatTemperatureCurve, the pipe glow's blue-to-orange share
        FieldInfo reheatGlowField;
        readonly Dictionary<object, float> reheatGlowBase = new Dictionary<object, float>();
        public static float ReheatNightGain(float darkness) => Mathf.Lerp(1f, ReheatNightLevel, Mathf.Clamp01(darkness));
        public static float ReheatPlumeLevel(float darkness) => Mathf.Lerp(ReheatDayLevel, ReheatPlumeNightLevel, Mathf.Clamp01(darkness));
        float ReheatGain()
        {
            if (!Application.isPlaying || Time.time < reheatNightClock) return reheatNightGain;
            reheatNightClock = Time.time + ReheatNightInterval;
            reheatDarkness = ReadSunElevation(out float elevation) ? Mathf.Clamp01(FloodDarkness(elevation)) : 0f;
            reheatNightGain = ReheatNightGain(reheatDarkness);
            return reheatNightGain;
        }
        const float ReheatMinLength = .45f, ReheatMinBrightness = .28f, ReheatShakeLength = .04f;
        const float ReheatShakeOffset = .006f, ReheatFlicker = .18f;
        FieldInfo reheatStagesField, reheatAmountField, reheatBrightnessField;
        MaterialPropertyBlock reheatBlock;
        Vector3[] reheatPivotRest, reheatPivotScale;
        Transform[] reheatNozzleParents;
        static readonly int BrightnessId = Shader.PropertyToID("_Brightness");

        public void ConfigureSpeyReheat(Component[] nozzles, Transform[] plumePivots, Renderer[] flames,
                                        Renderer[] nozzleGlows, Transform[] nozzleOwners, Renderer[] flameholders,
                                        Renderer[] engineGraphics)
        {
            reheatNozzles = nozzles;
            reheatPlumePivots = plumePivots;
            reheatFlames = flames;
            reheatNozzleGlows = nozzleGlows;
            reheatNozzleOwners = nozzleOwners;
            reheatFlameholders = flameholders;
            reheatEngineGraphics = engineGraphics;
        }

        // 1.0.3 open jet pipe (pilot: "Move and widen"). Since 1.0.3 a lost nozzle section no longer kills its engine, so reheat
        // can run with the nozzle gone; the plume, heat haze, exhaust and thrust point all hang on the Spey exhaust outlet at the
        // old exit plane, which left the flame floating behind the bare pipe. Once the nozzle section is gone the outlet slides
        // forward to the nozzle cut (the nozzle section's forward-most mesh extent, measured at spawn: about 0.63 m) and the
        // plume widens from the Spey exit (0.735 m) to the bare duct (0.890 m, the v.19 nozzle cut).
        const float OpenPipeWiden = .890f / .735f, OpenPipeGapMin = .1f, OpenPipeGapMax = 1.5f;
        float[] reheatCutGap;
        bool[] reheatOpenPipe;

        void CacheSpeyReheat()
        {
            if (reheatPlumePivots == null || reheatPlumePivots.Length == 0) return;
            reheatPivotRest = reheatPlumePivots.Select(pivot => pivot.localPosition).ToArray();
            reheatPivotScale = reheatPlumePivots.Select(pivot => pivot.localScale).ToArray();
            reheatNozzleParents = reheatNozzleOwners.Select(owner => owner.parent).ToArray();
            reheatOpenPipe = new bool[reheatPlumePivots.Length];
            reheatCutGap = new float[reheatPlumePivots.Length];
            for (int i = 0; i < reheatPlumePivots.Length; i++)
            {
                var pivot = reheatPlumePivots[i];
                var owner = i < reheatNozzleOwners.Length ? reheatNozzleOwners[i] : null;
                if (!pivot || !owner) continue;
                float exitZ = transform.InverseTransformPoint(pivot.position).z, cutZ = float.NegativeInfinity;
                foreach (var filter in owner.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    var r = filter.GetComponent<Renderer>();
                    if (!mesh || !r || r == (i < reheatNozzleGlows.Length ? reheatNozzleGlows[i] : null)) continue;
                    var b = mesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                        cutZ = Mathf.Max(cutZ, transform.InverseTransformPoint(filter.transform.TransformPoint(corner)).z);
                    }
                }
                float gap = cutZ - exitZ;
                reheatCutGap[i] = gap >= OpenPipeGapMin && gap <= OpenPipeGapMax ? gap : 0f;
            }
            Debug.Log($"[Buccaneer] open jet pipe: plume moves {string.Join(" / ", reheatCutGap.Select(g => g.ToString("F2")))} m forward and widens x{OpenPipeWiden:F2} once a nozzle section is gone.");
        }

        void OpenJetPipe(int index)
        {
            reheatOpenPipe[index] = true;
            var pivot = reheatPlumePivots[index];
            var outlet = pivot ? pivot.parent : null;
            if (!outlet || reheatCutGap[index] <= 0f) return;
            outlet.localPosition += outlet.parent.InverseTransformVector(transform.forward * reheatCutGap[index]);
            var s = reheatPivotScale[index];
            reheatPivotScale[index] = new Vector3(s.x * OpenPipeWiden, s.y * OpenPipeWiden, s.z);
        }

        static float ReheatNoise(float x, float y) => Mathf.Clamp01(Mathf.PerlinNoise(x, y)) * 2f - 1f;

        float UpdateSpeyReheat(int index, float time)
        {
            if (reheatNozzles == null || index >= reheatNozzles.Length || !reheatNozzles[index]) return 0f;
            if (reheatPivotRest == null) CacheSpeyReheat();
            var nozzle = reheatNozzles[index];
            var pivot = reheatPlumePivots[index];
            var flame = reheatFlames[index];
            var nozzleGlow = reheatNozzleGlows[index];
            var nozzleOwner = reheatNozzleOwners[index];
            var flameholder = reheatFlameholders[index];
            var engineGraphic = reheatEngineGraphics != null && index < reheatEngineGraphics.Length ? reheatEngineGraphics[index] : null;
            bool engineAttached = pivot && pivot.IsChildOf(transform);
            bool nozzleAttached = engineAttached && nozzleOwner && nozzleOwner.IsChildOf(transform) &&
                nozzleOwner.parent == reheatNozzleParents[index];
            if (nozzleGlow) nozzleGlow.enabled = false;
            if (flameholder) flameholder.enabled = false;
            if (engineGraphic) engineGraphic.enabled = false;
            if (engineAttached && !nozzleAttached && !reheatOpenPipe[index]) OpenJetPipe(index);

            reheatStagesField = reheatStagesField ?? Field(nozzle, "afterburners");
            var stages = ReadRef(reheatStagesField, nozzle) as IList;
            var stage = stages != null && stages.Count > 0 ? stages[0] : null;
            float amount = 0f;
            if (engineAttached && stage != null)
            {
                reheatAmountField = reheatAmountField ?? stage.GetType().GetField("afterburnerAmount", Fields);
                reheatBrightnessField = reheatBrightnessField ?? stage.GetType().GetField("flameBrightness", Fields);
                amount = Mathf.Clamp01(Read(reheatAmountField, stage));
            }

            bool lit = amount > .005f;
            float growth = Mathf.Pow(amount, .7f);
            // 1.1.1 (pilot: "don't scale the brightness up, just use the same brightness ... at 25% afterburner"). Brightness and
            // heat follow reheat only up to ReheatBrightnessCap; above it only the plume length grows.
            float shown = Mathf.Min(amount, ReheatBrightnessCap);
            float intensity = lit ? Mathf.Lerp(ReheatMinBrightness, 1f, Mathf.Pow(shown, .7f)) : 0f;
            float flicker = 1f;
            float night = ReheatGain();
            // Native Afterburner.Run writes the nozzle glow from each stage's nozzleGlowBrightness; scale the authored value.
            if (stages != null)
                for (int s = 0; s < stages.Count; s++)   // 1.2.1 code scan: indexed (foreach over IList allocated an enumerator per frame)
                {
                    var each = stages[s];
                    if (each == null) continue;
                    reheatGlowField = reheatGlowField ?? each.GetType().GetField("nozzleGlowBrightness", Fields);
                    if (reheatGlowField == null) break;
                    if (!reheatGlowBase.TryGetValue(each, out float glowBase))
                        reheatGlowBase[each] = glowBase = Read(reheatGlowField, each);
                    // Native emission = white x afterburnerAmount x nozzleGlowBrightness, so hold it at the capped level.
                    WriteFloat(reheatGlowField, each, glowBase * night * (amount > shown ? shown / amount : 1f));
                }
            intensity *= ReheatPlumeLevel(reheatDarkness);   // 1.3.5: the plume's own day / night level (A-55B)
            if (reheatHot == null || reheatHot.Length != reheatNozzles.Length) reheatHot = new float[reheatNozzles.Length];
            float hot = Mathf.Pow(amount, ReheatTemperatureCurve);
            reheatHot[index] = lit ? hot : 0f;
            if (pivot)
            {
                pivot.localScale = reheatPivotScale[index];
                pivot.localPosition = reheatPivotRest[index];
                if (lit)
                {
                    // The collar stays nozzle-sized as the jet length grows at light-off.
                    // Each engine has its own noise phase. Jitter stays inside the nozzle lip.
                    float seed = index * 17.3f;
                    float length = Mathf.Lerp(ReheatMinLength, 1f, growth);
                    length *= 1f + ReheatShakeLength * ReheatNoise(seed, time * 23f);
                    // 1.3.5 (S2.A v.115, A-55B): the plume is as wide as the variable nozzle's exit now (1 when closed)
                    float width = nozzleFlaps ? nozzleFlaps.ExitScale(index) : 1f;
                    pivot.localScale = Vector3.Scale(reheatPivotScale[index], new Vector3(width, width, length));
                    var lateral = new Vector3(ReheatNoise(time * 31f, seed + 3f), ReheatNoise(seed + 7f, time * 29f), 0f);
                    pivot.localPosition += pivot.parent.InverseTransformVector(pivot.rotation * lateral * ReheatShakeOffset);
                    flicker += ReheatFlicker * (.8f * ReheatNoise(time * 27f, index * 5.1f) + .2f * ReheatNoise(index * 9.7f, time * 61f));
                }
            }

            // 1.1.1 performance: with reheat off, the flame is hidden and its block was written at zero brightness; it is
            // written once on going out and then left until the flame lights again.
            if (reheatUnlit == null || reheatUnlit.Length != reheatNozzles.Length) reheatUnlit = new bool[reheatNozzles.Length];
            bool settled = !lit && reheatUnlit[index] && Application.isPlaying;
            reheatUnlit[index] = !lit;
            if (flame && settled)
            {
                if (flame.enabled) flame.enabled = false;
            }
            else if (flame)
            {
                if (!lit) flame.enabled = false;
                if (reheatBlock == null) reheatBlock = new MaterialPropertyBlock();
                flame.GetPropertyBlock(reheatBlock);
                reheatBlock.SetFloat(BrightnessId, Read(reheatBrightnessField, stage) * intensity * flicker);
                // 1.3.5 (A-55B): blue-violet at light-off to amber at full reheat; the block overrides native's
                // temperature x afterburnerAmount on the material.
                reheatBlock.SetFloat(TemperatureId, Mathf.Lerp(ReheatTemperatureLightOff, ReheatTemperatureFull, hot));
                flame.SetPropertyBlock(reheatBlock);
            }
            // The pipe glow's reheat share: 0 dry, 1 at the capped level, night-scaled like the flame, with the flame's flicker.
            return lit ? shown / ReheatBrightnessCap * night * flicker : 0f;
        }

        // 0.6.0 rotating bomb bay. The native BayDoor on a driver node supplies openAmount (2 s each way); the door
        // follows the Blender clip at that fraction.
        // 0.6.2: the bay opens only when a bay store is fired (pilot request; opening on selection left it open from spawn).
        // MountedMissile.Fire opens the bay (Hardpoint.SpringOpenBayDoors) and starts RailLaunch, which waits railDelay
        // before sliding the store and spawning the real bomb. Each bay store's railDelay is kept at the door's remaining
        // opening time, so the first release waits for the door and later ones go immediately while it is open.
        public float bayOpenSeconds = 2f, bayReleaseMargin = .1f;
        Component[] bayStores = Array.Empty<Component>();
        float bayStoreScan;
        // 1.3.1 (pilot): the 57mm cannon in the bay (SuperBuccaneer_gun_57mm_pod). BayGunFitted is 1 while a Gun rides the bay
        // door and 0 otherwise. It is derived again from what is on the door at every bay rescan (twice a second, and at once
        // when the aircraft's hierarchy changes, as it does when a loadout spawns or removes a mount); no event sets it, so
        // equipping and removing the gun in any order, any number of times, always ends in the state the door really holds.
        // Everything the gun changes reads only this value: the door is held fully open (snapped open, never turned with the
        // pod inside the fuselage, no winch run), the bay camera stays off, the bay screen shows the gun and its rounds, and
        // the gun's colliders are kept from touching the airframe. At 0 the bay behaves exactly as before.
        public int BayGunFitted { get; private set; }
        public bool BayCameraAllowed => BayGunFitted == 0;
        Component bayGun;
        int bayScanHierarchy = -1, bayGunColliderSignature;
        FieldInfo bayOpenAmountPrev, weaponAmmoField, weaponHardpointField, hardpointSpawnedField;
        EventInfo bayLoadoutEvent;
        readonly Dictionary<Component, int> bayStationRanks = new Dictionary<Component, int>();
        Component[] previousBayMembers = Array.Empty<Component>();
        int[] previousBayRanks = Array.Empty<int>();
        Component[] orderedBayStores = Array.Empty<Component>();
        void InvalidateBayOrder() { bayStoreScan = 0f; MarkOwnCollidersDirty(); }   // a loadout change brings new store colliders
        FieldInfo railDelayField;
        public float BayReleaseDelay(float openAmount) => openAmount >= .999f ? 0f : (1f - Mathf.Clamp01(openAmount)) * bayOpenSeconds + bayReleaseMargin;
        public Component[] FindBayStores() => bayDoorNode
            ? bayDoorNode.GetComponentsInChildren<Component>(true).Where(c => c && c.GetType().Name == "MountedMissile").ToArray()
            : Array.Empty<Component>();
        public void SetBayReleaseDelays(Component[] stores, float openAmount)
        {
            float delay = BayReleaseDelay(openAmount);
            foreach (var s in stores)
            {
                if (!s) continue;
                if (railDelayField == null) railDelayField = s.GetType().GetField("railDelay", Fields);
                railDelayField?.SetValue(s, delay);
            }
        }

        // 0.6.9 release queue (pilot: several bay stores released at the same moment). WeaponStation.LaunchMount fires one
        // store per WeaponInfo.fireInterval while the trigger is held, and RailLaunch reads railDelay at that moment. With one
        // shared "door remaining" delay, every store fired during the 2 s opening was released when the door finished.
        // Now each store fired gets a release slot: no earlier than the door being open, and at least the release spacing
        // after the previous store's release. Unfired stores are queued in the station's firing order so even two fired in
        // the same frame get different slots.
        public float bayReleaseSpacingMin = .25f;
        float bayNextSlot = float.NegativeInfinity;
        readonly HashSet<Component> bayFired = new HashSet<Component>();
        FieldInfo firedField, weaponInfoField, fireIntervalField, stationsField, stationWeaponsField;
        public static float QueuedDelay(float doorDelay, float now, float nextSlot, float spacing, int queuePosition)
            => Mathf.Max(doorDelay, Mathf.Max(nextSlot - now, 0f)) + queuePosition * spacing;
        public float BayReleaseSpacing(Component store)
        {
            float interval = 0f;
            if (store)
            {
                weaponInfoField = weaponInfoField ?? Field(store, "info");
                var info = weaponInfoField?.GetValue(store);
                if (info != null) { fireIntervalField = fireIntervalField ?? info.GetType().GetField("fireInterval", Fields); interval = Read(fireIntervalField, info); }
            }
            return Mathf.Max(bayReleaseSpacingMin, interval);
        }
        // Firing order of the bay stores: their index in the WeaponStation that holds them (the game fires that list in order).
        public Component[] BayFiringOrder(Component[] stores)
        {
            bayStationRanks.Clear();
            if (stores.Length == 0)
            {
                previousBayMembers = Array.Empty<Component>();
                previousBayRanks = Array.Empty<int>();
                return orderedBayStores = Array.Empty<Component>();
            }
            try
            {
                stationsField = stationsField ?? (aircraft ? Field(aircraft, "weaponStations") : null);
                if (stationsField?.GetValue(aircraft) is IEnumerable stations)
                    foreach (var station in stations)
                    {
                        if (station == null) continue;
                        stationWeaponsField = stationWeaponsField ?? station.GetType().GetField("Weapons", Fields);
                        if (!(stationWeaponsField?.GetValue(station) is IList weapons)) continue;
                        for (int i = 0; i < weapons.Count; i++)
                            if (weapons[i] is Component c && Array.IndexOf(stores, c) >= 0 && !bayStationRanks.ContainsKey(c))
                                bayStationRanks[c] = i;
                    }
            }
            catch (Exception) { }
            int Rank(Component store) => store && bayStationRanks.TryGetValue(store, out int rank) ? rank : int.MaxValue;
            bool same = previousBayMembers.Length == stores.Length;
            for (int i = 0; same && i < stores.Length; i++)
                same = ReferenceEquals(stores[i], previousBayMembers[i]) && previousBayRanks[i] == Rank(stores[i]);
            if (!same)
            {
                previousBayMembers = (Component[])stores.Clone();
                previousBayRanks = stores.Select(Rank).ToArray();
                orderedBayStores = stores.Where(s => s).OrderBy(Rank).ToArray();
            }
            return orderedBayStores;
        }
        public void QueueBayReleases(Component[] stores, float openAmount, float now)
        {
            QueueOrderedBayReleases(BayFiringOrder(stores), openAmount, now);
        }

        void QueueOrderedBayReleases(Component[] stores, float openAmount, float now)
        {
            float door = BayReleaseDelay(openAmount);
            int queue = 0;
            foreach (var s in stores)
            {
                if (!s) continue;
                if (railDelayField == null) railDelayField = Field(s, "railDelay");
                firedField = firedField ?? Field(s, "fired");
                bool fired = firedField != null && firedField.GetValue(s) is bool f && f;
                if (fired)
                {
                    // Its RailLaunch already took the delay set last frame: book that release time and keep it untouched.
                    if (bayFired.Add(s)) bayNextSlot = Mathf.Max(bayNextSlot, now + Read(railDelayField, s) + BayReleaseSpacing(s));
                    continue;
                }
                bayFired.Remove(s);
                railDelayField?.SetValue(s, QueuedDelay(door, now, bayNextSlot, BayReleaseSpacing(s), queue++));
            }
            // Keep the door open until the last queued store is away (BayDoor.OpenDoor sets its hold timer); each Fire only
            // holds it for doorOpenDuration from the trigger press, which a long queue can outlast.
            float lastRelease = bayNextSlot - bayReleaseSpacingMin;
            if (bayDoorDriver && lastRelease > now)
            {
                // OpenDoor overwrites openTimer, so only ever extend it (the game's own hold may already be longer).
                bayOpenTimer = bayOpenTimer ?? Field(bayDoorDriver, "openTimer");
                float wanted = lastRelease - now + 1f;
                if (Read(bayOpenTimer, bayDoorDriver) < wanted)
                {
                    bayOpenDoor = bayOpenDoor ?? bayDoorDriver.GetType().GetMethod("OpenDoor", Fields, null, new[] { typeof(float) }, null);
                    bayOpenDoor?.Invoke(bayDoorDriver, new object[] { wanted });
                }
            }
        }
        MethodInfo bayOpenDoor;
        FieldInfo bayOpenTimer;
        public float BayLastQueuedRelease => bayNextSlot - bayReleaseSpacingMin;
        public AnimationClip bayTrack;
        [SerializeField] Transform bayDoorNode;
        [SerializeField] Component bayDoorDriver;
        [SerializeField] Renderer bayShutGlow, bayOpenGlow;
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock bayLetterProperties;
        int bayLetterState = -1;
        FieldInfo bayOpenAmount;
        public void ConfigureBombBay(AnimationClip clip, Transform door, Component driver) { bayTrack = clip; bayDoorNode = door; bayDoorDriver = driver; }
        public void ConfigureBayPositionLights(Renderer shut, Renderer open)
        {
            bayShutGlow = shut;
            bayOpenGlow = open;
            bayLetterState = -1;
        }
        public float BayOpenAmount => bayDoorDriver ? Mathf.Clamp01(Read(bayOpenAmount ?? (bayOpenAmount = Field(bayDoorDriver, "openAmount")), bayDoorDriver)) : 0f;
        public Transform BayDoorNode => bayDoorNode;

        // 0.6.6 bay winch: start / loop / stop while the door turns, outside (3D) or in the cockpit (2D, low-passed).
        [SerializeField] AudioSource bayWinchOutside, bayWinchInside;
        [SerializeField] AudioClip bayWinchStart, bayWinchLoop, bayWinchStop;
        public float bayWinchVolume = .9f, bayWinchCockpitVolume = .55f;
        float bayLastAmount = -1f;
        bool bayWinchRunning;
        public void ConfigureBayWinch(AudioSource outside, AudioSource inside, AudioClip start, AudioClip loop, AudioClip stop)
        {
            bayWinchOutside = outside; bayWinchInside = inside; bayWinchStart = start; bayWinchLoop = loop; bayWinchStop = stop;
        }
        public AudioSource BayWinchOutside => bayWinchOutside;
        public AudioSource BayWinchInside => bayWinchInside;
        public static Vector2 WinchVolumes(bool cockpit, float outside, float inside) => cockpit ? new Vector2(0f, inside) : new Vector2(outside, 0f);
        public bool IsCockpitView()
        {
            if (!aircraft || !ResolveCockpitCamera(aircraft.GetType())) return false;
            var manager = ReadRef(camInstance, null) as UnityEngine.Object;
            if (!manager || FastRead.Int(camMode, null, -1) != 0) return false;
            return ReadRef(camFollowing, manager) is UnityEngine.Object following && following == aircraft;
        }
        void UpdateBayWinch(float amount)
        {
            if (!bayWinchOutside || !bayWinchInside) return;
            bool moving = bayLastAmount >= 0f && Mathf.Abs(amount - bayLastAmount) > 1e-4f;
            bayLastAmount = amount;
            var v = WinchVolumes(IsCockpitView(), bayWinchVolume, bayWinchCockpitVolume);
            bayWinchOutside.volume = v.x; bayWinchInside.volume = v.y;
            if (moving == bayWinchRunning) return;
            bayWinchRunning = moving;
            foreach (var s in new[] { bayWinchOutside, bayWinchInside })
            {
                if (moving)
                {
                    s.clip = bayWinchLoop; s.loop = true; s.Play();
                    if (bayWinchStart) s.PlayOneShot(bayWinchStart);
                }
                else
                {
                    s.Stop();
                    if (bayWinchStop) s.PlayOneShot(bayWinchStop);
                }
            }
        }

        // One walk over the door: its bombs (MountedMissile) and its gun, if one is fitted.
        void RescanBay()
        {
            bayStoreScan = .5f;
            bayScanHierarchy = transform.hierarchyCount;
            bayStores = FindBayStores();
            BayFit.Seat(bayStores, bayDoorNode);
            orderedBayStores = BayFiringOrder(bayStores);
            bayFired.RemoveWhere(s => !s || Array.IndexOf(bayStores, s) < 0);
            RefreshBayGun();
        }

        public Component FindBayGun()
        {
            if (!bayDoorNode) return null;
            foreach (var c in bayDoorNode.GetComponentsInChildren<Component>(true))
                if (c && c.GetType().Name == "Gun") return c;
            return null;
        }

        // Public for the editor check (Verify runs it without play mode).
        public void RefreshBayGun()
        {
            bayGun = FindBayGun();
            BayGunFitted = bayGun ? 1 : 0;
            if (BayGunFitted == 1) { HoldBayOpenForGun(); IgnoreBayGunColliders(); }
        }

        void HoldBayOpenForGun()
        {
            if (!bayDoorDriver) return;
            bayOpenAmount = bayOpenAmount ?? Field(bayDoorDriver, "openAmount");
            bayOpenAmountPrev = bayOpenAmountPrev ?? Field(bayDoorDriver, "openAmountPrev");
            bayOpenTimer = bayOpenTimer ?? Field(bayDoorDriver, "openTimer");
            if (bayOpenTimer != null && Read(bayOpenTimer, bayDoorDriver) < 1f) WriteFloat(bayOpenTimer, bayDoorDriver, 2f);
            if (bayOpenAmount != null && Read(bayOpenAmount, bayDoorDriver) < 1f)
            {
                WriteFloat(bayOpenAmount, bayDoorDriver, 1f);
                if (bayOpenAmountPrev != null) WriteFloat(bayOpenAmountPrev, bayDoorDriver, 1f);
                bayLastAmount = 1f;   // a snap, not a turn: no winch run
            }
        }

        // The gun mount's colliders (stock: a box on the root, a capsule on the pod) sit 5 mm under the turned door; they are
        // kept from touching any collider of this aircraft. Set again only when the aircraft's colliders or the gun change.
        void IgnoreBayGunColliders()
        {
            if (!bayGun) return;
            var all = AircraftColliders(.5f);
            int signature = OwnCollidersSignature() * 31 + bayGun.GetInstanceID();
            if (Application.isPlaying && signature == bayGunColliderSignature) return;
            bayGunColliderSignature = signature;
            GameObject mount = null;
            try
            {
                weaponHardpointField = weaponHardpointField ?? Field(bayGun, "hardpoint");
                var hardpoint = weaponHardpointField?.GetValue(bayGun);
                if (hardpoint != null)
                {
                    hardpointSpawnedField = hardpointSpawnedField ?? hardpoint.GetType().GetField("spawnedPrefab", Fields);
                    mount = hardpointSpawnedField?.GetValue(hardpoint) as GameObject;
                }
            }
            catch (Exception) { }
            var root = mount ? mount.transform : (bayGun.transform.parent ? bayGun.transform.parent : bayGun.transform);
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) IgnoreAgainst(c, all);
        }

        int BayGunAmmo()
        {
            if (!bayGun) return 0;
            weaponAmmoField = weaponAmmoField ?? Field(bayGun, "ammo");
            return FastRead.Int(weaponAmmoField, bayGun, 0);
        }

        void UpdateBombBay()
        {
            if (!bayDoorDriver) return;
            if (Application.isPlaying)
            {
                // Loadouts spawn and change at runtime; rescan the door twice a second, and at once when the hierarchy changes.
                bayStoreScan -= Time.deltaTime;
                if (bayStoreScan <= 0f || transform.hierarchyCount != bayScanHierarchy) RescanBay();
                if (BayGunFitted == 1) HoldBayOpenForGun();
            }
            // 0.6.3: the hangar selection preview (held, non-networked) shows the bay turned open with its stores.
            float amount = previewHeld ? 1f : BayOpenAmount;
            if (Application.isPlaying)
            {
                QueueOrderedBayReleases(orderedBayStores, amount, Time.time);
                if (!previewHeld) UpdateBayWinch(amount);
            }
            if (bayTrack && model && (!Application.isPlaying || amount != sampledBay))   // 1.0.3: only when the bay moves
            {
                bayTrack.SampleAnimation(model, bayTrack.length * amount);
                sampledBay = amount;
            }
            int state = amount == 0f ? 0 : amount == 1f ? 2 : 1;
            if (state == bayLetterState) return;
            bayLetterState = state;
            SetBayLetterEmission(bayShutGlow, state == 0 ? new Color(3f, .066f, .03f) : Color.black);
            SetBayLetterEmission(bayOpenGlow, state == 2 ? new Color(.077f, 2.4f, .384f) : Color.black);
        }

        void SetBayLetterEmission(Renderer letters, Color emission)
        {
            if (!letters) return;
            if (bayLetterProperties == null) bayLetterProperties = new MaterialPropertyBlock();
            letters.GetPropertyBlock(bayLetterProperties);
            bayLetterProperties.SetColor(EmissionColor, emission);
            letters.SetPropertyBlock(bayLetterProperties);
        }

        // Whole-gear nose steering pivot (COIN gear, 0.5.0).
        [SerializeField] Transform noseSteer;
        [SerializeField] Quaternion noseSteerRest = Quaternion.identity;
        public void ConfigureNoseSteering(Transform pivot) { noseSteer = pivot; noseSteerRest = pivot.localRotation; }

        void UpdateFlames()
        {
            if (flames == null || flameTwins == null) return;
            for (int i = 0; i < Mathf.Min(flames.Length, flameTwins.Length); i++)
            {
                if (!flames[i] || !flameTwins[i]) continue;
                flameTwins[i].enabled = flames[i].enabled;
                if (flameTwins[i].sharedMaterial != flames[i].sharedMaterial) flameTwins[i].sharedMaterial = flames[i].sharedMaterial;
            }
        }

        void PlayJettisonThump(Component canopy)
        {
            var clip = canopy ? Field(canopy, "ejectSound")?.GetValue(canopy) as AudioClip : null;
            if (!clip) return;
            if (!thump)
            {
                thump = gameObject.AddComponent<AudioSource>();
                thump.playOnAwake = false; thump.spatialBlend = 1f; thump.dopplerLevel = 0f;
                thump.minDistance = 40f; thump.maxDistance = 1500f; thump.rolloffMode = AudioRolloffMode.Logarithmic;
                try
                {
                    var soundManager = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SoundManager", false)).FirstOrDefault(t => t != null);
                    var instance = soundManager?.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                    var mixer = instance == null ? null : soundManager.GetField("EffectsMixer", Fields)?.GetValue(instance) as UnityEngine.Audio.AudioMixerGroup;
                    if (mixer) thump.outputAudioMixerGroup = mixer;
                }
                catch (Exception) { }
            }
            thump.PlayOneShot(clip, 1.6f);
        }
        [SerializeField] Transform[] controlHinges, droopHinges, trimHinges;
        [SerializeField] Quaternion[] controlRestRotations, droopRestRotations, trimRestRotations;
        [SerializeField] Vector3[] controlTravel, droopAxes, trimAxes;

        Gear[] gearBindings;
        Actuator[] controlBindings;
        Trim[] trimBindings;

        public Gear[] gears
        {
            get => gearBindings ?? (gearBindings = Enumerable.Range(0, gearStations?.Length ?? 0).Select(i => new Gear {
                station = gearStations[i], nativeWheel = nativeWheels[i], visibleWheel = visibleWheels[i],
                suspension = suspensions[i], wheelRest = wheelRestRotations[i], suspensionRest = suspensionRestPositions[i],
                suspensionInClip = suspensionClipFlags[i], tireRadius = tireRadii[i],
                strutAxis = strutAxes != null && i < strutAxes.Length ? strutAxes[i] : Vector3.zero
            }).ToArray());
            set
            {
                gearStations = value.Select(g => g.station).ToArray();
                nativeWheels = value.Select(g => g.nativeWheel).ToArray();
                visibleWheels = value.Select(g => g.visibleWheel).ToArray();
                suspensions = value.Select(g => g.suspension).ToArray();
                wheelRestRotations = value.Select(g => g.wheelRest).ToArray();
                suspensionRestPositions = value.Select(g => g.suspensionRest).ToArray();
                suspensionClipFlags = value.Select(g => g.suspensionInClip).ToArray();
                tireRadii = value.Select(g => g.tireRadius).ToArray();
                strutAxes = value.Select(g => g.strutAxis).ToArray();
                gearBindings = value;
            }
        }

        public void ConfigureGearBreaks(Transform[] roots, Transform[] strutDoors)
        {
            visibleGearRoots = roots;
            gearStrutDoors = strutDoors;
        }

        void BindGearBreaks()
        {
            if (visibleGearRoots == null || visibleGearRoots.Length != gears.Length) return;
            var onBreak = gears[0].station.GetType().GetEvent("onGearBreak", Fields);
            if (onBreak == null) return;
            var bind = typeof(Systems).GetMethod(nameof(BindGearBreak), Fields)
                .MakeGenericMethod(onBreak.EventHandlerType.GetGenericArguments()[0]);
            for (int i = 0; i < gears.Length; i++)
                if (gears[i].station) bind.Invoke(this, new object[] { onBreak, i });
        }

        void BindGearBreak<T>(EventInfo onBreak, int index) where T : Component
        {
            Action<T> handler = station =>
            {
                if (gears[index].lost) return;
                var hinge = Field(station, "gearHinge")?.GetValue(station) as Transform;
                FreeBrokenLegCollider(station, index);
                if (hinge)
                {
                    var visible = visibleGearRoots[index];
                    if (visible) visible.SetParent(hinge, true);
                    var strutDoor = gearStrutDoors[index];
                    // 1.0.3: a strut door already torn off by ground contact stays loose
                    if (strutDoor && !(doorBreaks?.IsLoose(strutDoor) ?? false)) strutDoor.SetParent(hinge, true);
                }
                StopLostGear(index);
            };
            onBreak.GetAddMethod(true).Invoke(gears[index].station, new object[] { handler });
        }

        // 1.1.1 (pilot: "when the front landing gear breaks off on the ground, the nose shoots upward"). onGearBreak runs at
        // the start of native BreakWheel, before it switches gearCollider on and frees the leg. That box (SuperBuccaneerGearDebris)
        // is fitted to the fully extended leg, so on the ground it starts below the surface by the strut's compression; the
        // ground pushes it up out of the terrain, and 2 cm above it sit the airframe colliders, so the nose was thrown up.
        // Shorten the box from the bottom by the compression and let it never touch its own aircraft (as for canopies and crew).
        // It is switched on here so the ignore pairs are set before the next physics step (native sets it on again, a no-op).
        void FreeBrokenLegCollider(Component station, int index)
        {
            if (!(Field(station, "gearCollider")?.GetValue(station) is BoxCollider box) || !box) return;
            float sink = Mathf.Clamp(Read(compression, station), 0f, .6f);
            float scale = Mathf.Abs(box.transform.lossyScale.y);
            if (sink > 0f && scale > 1e-4f)
            {
                float cut = Mathf.Min(sink / scale, box.size.y * .5f);
                box.size = new Vector3(box.size.x, box.size.y - cut, box.size.z);
                box.center += new Vector3(0f, cut * .5f, 0f);
            }
            box.enabled = true;
            IgnoreAgainst(box, AircraftColliders());
        }

        static void UnsubscribeGear(Component source, string eventName, Component station, string methodName)
        {
            if (!source) return;
            var nativeEvent = source.GetType().GetEvent(eventName, Fields);
            var method = station.GetType().GetMethod(methodName, Fields);
            if (nativeEvent != null && method != null)
                nativeEvent.GetRemoveMethod(true).Invoke(source, new object[] { Delegate.CreateDelegate(nativeEvent.EventHandlerType, station, method) });
        }

        void StopLostGear(int index)
        {
            var gear = gears[index];
            if (gear.lost) return;
            gear.lost = true;
            if (gear.station is Behaviour station && station)
            {
                station.enabled = false;
                groundHit?.SetValue(station, default(RaycastHit));
                compression?.SetValue(station, 0f);
                var dragPart = Field(station, "attachedPart")?.GetValue(station) as Component;
                if (dragPart) Field(dragPart, "dragArea")?.SetValue(dragPart, 0f);
                Field(station, "extendedDrag")?.SetValue(station, 0f);
                Field(station, "retractedDrag")?.SetValue(station, 0f);
                if (Field(station, "dust")?.GetValue(station) is ParticleSystem dust && dust)
                    dust.Stop();
                foreach (string sound in new[] { "tireNoiseSound", "tireSkidSound", "foldSoundSource" })
                    if (Field(station, sound)?.GetValue(station) is AudioSource audio && audio)
                        audio.Stop();
                UnsubscribeGear(aircraft, "onSetGear", station, "LandingGear_OnSetGear");
                UnsubscribeGear(dragPart, "OnDetach", station, "LandingGear_OnPartDetached");   // 0.35: one OnDetach event
            }
            if (index == 2)
            {
                if (landingLight) landingLight.enabled = false;
                if (landingLightBeam) landingLightBeam.enabled = false;
                if (landingLightLens) landingLightLens.enabled = false;
            }
            if (AllGearLost()) gearSettlePending = true;   // the last leg may have gone mid-move
        }

        // 1.1.1 fix (pilot: "if all 3 gear break off I can't use munitions since it tells me to raise gear but raise gear never
        // completes"). Game IL (0.34.6): WeaponStation.SafetyIsOn holds every gearSafety station while Aircraft.gearState is not
        // LockedRetracted, and only a LandingGear's own MoveGear finishes a move (Aircraft.SetGear(LockedRetracted /
        // LockedExtended) when its leg arrives). BreakWheel destroys that LandingGear and StopLostGear unsubscribes it, so with
        // every gear gone the state stays Retracting (or Extending) for good. Stock aircraft run the same code and have the same
        // dead end. Here, once no gear is left, a move the pilot or AI starts (onSetGear) is finished in the next LateUpdate, as
        // the gear would have: Retracting -> LockedRetracted, Extending -> LockedExtended. Nothing is changed while any gear is
        // left, and the pilot still commands the gear (a lost gear left down still needs gear up, which now completes).
        public const int GearStateRetracted = 1, GearStateExtended = 2, GearStateRetracting = 3, GearStateExtending = 4;
        bool gearSettlePending;
        FieldInfo aircraftGearState;
        MethodInfo aircraftSetGearState;
        EventInfo aircraftOnSetGear;
        Delegate aircraftOnSetGearHandler;

        bool AllGearLost()
        {
            if (gears == null || gears.Length == 0) return false;
            foreach (var gear in gears)
                if (gear != null && !gear.lost && gear.station) return false;
            return true;
        }

        void BindGearSettle()
        {
            if (!aircraft || aircraftOnSetGearHandler != null) return;
            var t = aircraft.GetType();
            aircraftGearState = FieldOf(t, "gearState");
            aircraftOnSetGear = t.GetEvent("onSetGear", Fields);
            aircraftSetGearState = aircraftGearState == null ? null
                : t.GetMethod("SetGear", Fields, null, new[] { aircraftGearState.FieldType }, null);
            if (aircraftSetGearState == null || aircraftOnSetGear == null)
            {
                Debug.LogWarning("[Buccaneer] gear settle not bound (Aircraft.gearState / SetGear / onSetGear); with every gear lost the gear state can stick.");
                return;
            }
            var handler = typeof(Systems).GetMethod(nameof(OnAircraftSetGear), Fields)
                .MakeGenericMethod(aircraftOnSetGear.EventHandlerType.GetGenericArguments()[0]);
            aircraftOnSetGearHandler = Delegate.CreateDelegate(aircraftOnSetGear.EventHandlerType, this, handler);
            aircraftOnSetGear.GetAddMethod(true).Invoke(aircraft, new object[] { aircraftOnSetGearHandler });
        }

        void OnAircraftSetGear<T>(T _)
        {
            if (AllGearLost()) gearSettlePending = true;   // read and settled in LateUpdate, outside the event's own call
        }

        void SettleGearWithoutGear()
        {
            gearSettlePending = false;
            if (aircraftSetGearState == null || !aircraft || !AllGearLost()) return;
            int state = Convert.ToInt32(aircraftGearState.GetValue(aircraft));
            int locked = state == GearStateRetracting ? GearStateRetracted : state == GearStateExtending ? GearStateExtended : 0;
            if (locked == 0) return;
            try { aircraftSetGearState.Invoke(aircraft, new[] { Enum.ToObject(aircraftGearState.FieldType, locked) }); }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] gear settle: " + (e.InnerException ?? e).Message); aircraftSetGearState = null; }
        }

        public Actuator[] actuators
        {
            get => controlBindings ?? (controlBindings = Enumerable.Range(0, controlHinges?.Length ?? 0).Select(i => new Actuator {
                hinge = controlHinges[i], rest = controlRestRotations[i],
                pitch = controlTravel[i].x, roll = controlTravel[i].y, yaw = controlTravel[i].z
            }).ToArray());
            set
            {
                controlHinges = value.Select(a => a.hinge).ToArray();
                controlRestRotations = value.Select(a => a.rest).ToArray();
                controlTravel = value.Select(a => new Vector3(a.pitch, a.roll, a.yaw)).ToArray();
                controlBindings = value;
            }
        }

        public Trim[] trim
        {
            get => trimBindings ?? (trimBindings = Enumerable.Range(0, trimHinges?.Length ?? 0).Select(i => new Trim {
                droop = droopHinges[i], trimTab = trimHinges[i], droopRest = droopRestRotations[i], tabRest = trimRestRotations[i],
                droopAxis = droopAxes[i], tabAxis = trimAxes[i]
            }).ToArray());
            set
            {
                droopHinges = value.Select(t => t.droop).ToArray();
                trimHinges = value.Select(t => t.trimTab).ToArray();
                droopRestRotations = value.Select(t => t.droopRest).ToArray();
                trimRestRotations = value.Select(t => t.tabRest).ToArray();
                droopAxes = value.Select(t => t.droopAxis).ToArray();
                trimAxes = value.Select(t => t.tabAxis).ToArray();
                trimBindings = value;
            }
        }
        static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo fold, compression, steer, groundHit, groundDepth, open, flap, aeroArea, jetSpool, jetThrust, mass, body, remote;
        FieldInfo controlInputs, throttle, brakeInput;
        FieldInfo pitchInput, rollInput, yawInput;
        float brakeExtension;
        bool massReady;
        Transform[] engineRotors;
        Renderer[] compressorBlur;
        Renderer[] compressorBlades;
        FieldInfo engineRpm, engineMaxRpm;
        Renderer landingLightLens;

        static FieldInfo Field(Component c, string name)
        {
            for (var type = c.GetType(); type != null; type = type.BaseType)
            {
                var f = type.GetField(name, Fields | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        // 1.1.1 performance: through FastRead (SuperBuccaneerPerformance.cs), which returns what FieldInfo.GetValue returned
        // without boxing the value.
        static float Read(FieldInfo field, object instance, float fallback = 0) => FastRead.Float(field, instance, fallback);
        static bool ReadFlag(FieldInfo field, object instance) => FastRead.Bool(field, instance);
        static bool ReadFlag(PropertyInfo property, object instance) => FastRead.Bool(property, instance);
        // 1.2.1 code scan: reference fields and float writes without FieldInfo.GetValue / SetValue (SuperBuccaneerPerformance.cs)
        static object ReadRef(FieldInfo field, object instance) => FastRead.Object(field, instance);
        static void WriteFloat(FieldInfo field, object instance, float value) => FastWrite.Float(field, instance, value);

        // The corresponding renderers provide world-space bounds extents for
        // submersion. This does not add contact geometry or change the meshes.
        static readonly string[] AeroSizeNames = {
            "Port wing physics", "Starboard wing physics",
            "Port flap \u00b7 Hinge", "Starboard flap \u00b7 Hinge",
            "Port aileron \u00b7 Hinge native X", "Starboard aileron \u00b7 Hinge native X",
            "Port elevator \u00b7 Hinge native X", "Starboard elevator \u00b7 Hinge native X",
            "Rudder \u00b7 Hinge native X", "Tailplane"
        };
        // 0.10.0 (Blender v.25 segmentation): each lifting surface's skin can be several section meshes; the dimensions are the
        // union of the listed renderers that exist ("Tailplane" is an empty now, its halves and tips carry the skin).
        static readonly string[][] AeroRendererNames = {
            new[] { "Port wing", "Port outer wing", "Port wingtip" }, new[] { "Starboard wing", "Starboard outer wing", "Starboard wingtip" },
            new[] { "Port flap" }, new[] { "Starboard flap" },
            new[] { "Port aileron", "Port aileron tip" }, new[] { "Starboard aileron", "Starboard aileron tip" },
            new[] { "Port elevator", "Port elevator tip" }, new[] { "Starboard elevator", "Starboard elevator tip" },
            new[] { "Rudder" },
            new[] { "Tailplane", "Port tailplane", "Starboard tailplane", "Port tailplane tip", "Starboard tailplane tip" }
        };

        public bool AeroDimensionsReady { get; private set; }
        public void InitializeAeroDimensions()
        {
            try
            {
                var aeroType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("AeroPart", false)).FirstOrDefault(t => t != null);
                if (aeroType == null) throw new InvalidOperationException("AeroPart type not found");
                var parts = GetComponentsInChildren(aeroType, true).Cast<Component>().ToArray();
                if (!model) throw new InvalidOperationException("model reference missing");
                // 2026-12-18 stock-style lift (SuperBuccaneerStockAero): the massed sections carry the lift and take their job
                // dimensions from their own colliders (UnitPart.Awake), as stock parts do; none of the old massless parts is left.
                if (!parts.Any(p => AeroSizeNames.Contains(p.name)))
                {
                    AeroDimensionsReady = true;
                    return;
                }
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                var selected = new Component[AeroSizeNames.Length];
                var geometry = new Bounds[AeroSizeNames.Length];
                for (int i = 0; i < selected.Length; i++)
                {
                    var matches = parts.Where(p => p.name == AeroSizeNames[i]).ToArray();
                    if (matches.Length != 1)
                        throw new InvalidOperationException(AeroSizeNames[i] + " matched " + matches.Length + " AeroParts");
                    selected[i] = matches[0];
                    var names = AeroRendererNames[i];
                    var surfaces = renderers.Where(r => names.Contains(r.name)).ToArray();
                    if (surfaces.Length == 0 || surfaces.Select(r => r.name).Distinct().Count() != surfaces.Length)
                        throw new InvalidOperationException(string.Join("/", names) + " matched " + surfaces.Length + " renderers");
                    var b = surfaces[0].bounds;
                    foreach (var r in surfaces) b.Encapsulate(r.bounds);
                    geometry[i] = b;
                }
                // 0.35: AeroPart.collisionSize moved to UnitPart.collisionExtents (still a Vector3 copied into the job fields once).
                var size = Field(selected[0], "collisionExtents") ?? Field(selected[0], "collisionSize");
                var area = Field(selected[0], "wingArea");
                var allocation = Field(selected[0], "JobFields");
                var isCreated = allocation?.FieldType.GetProperty("IsCreated", Fields);
                if (size == null || size.FieldType != typeof(Vector3) || area == null ||
                    allocation == null || isCreated == null)
                    throw new InvalidOperationException("required AeroPart fields or job allocation state unavailable");

                // Preflight every target before changing any. Never mutate a live
                // job or silently leave a stale copy after job initialization.
                var dimensions = new Vector3[selected.Length];
                for (int i = 0; i < selected.Length; i++)
                {
                    var part = selected[i];
                    if ((bool)isCreated.GetValue(allocation.GetValue(part), null))
                        throw new InvalidOperationException(part.name + " job was already allocated");
                    if (Read(area, part) <= 0)
                        throw new InvalidOperationException(part.name + " has no lifting area");
                    dimensions[i] = geometry[i].extents;
                    var d = dimensions[i];
                    if (float.IsNaN(d.x) || float.IsInfinity(d.x) || d.x <= 0 ||
                        float.IsNaN(d.y) || float.IsInfinity(d.y) || d.y <= 0 ||
                        float.IsNaN(d.z) || float.IsInfinity(d.z) || d.z <= 0)
                        throw new InvalidOperationException(part.name + " renderer has invalid world extents " + d);
                }
                for (int i = 0; i < selected.Length; i++)
                    size.SetValue(selected[i], dimensions[i]);
                Debug.Log("[Buccaneer] Initialized geometry-derived dimensions on " + selected.Length + " aerodynamic parts before job creation.");
                AeroDimensionsReady = true;
                liftArmParts = selected;   // 0.35: GameCompat.SplitLiftArm, from Start / Unit.onInitialize
            }
            catch (Exception e)
            {
                Debug.LogError("[Buccaneer] Aerodynamic dimension initialization failed; job dimensions may be invalid: " + e);
            }
        }

        public void ConfigureCanopies(Component[] native, Transform[] nodes, Vector3[] openOffsets)
        {
            canopies = native; canopyNodes = nodes;
            canopyParents = nodes.Select(n => n.parent).ToArray();
            canopyClosed = nodes.Select(n => n.localPosition).ToArray();
            canopyOpen = nodes.Select((n, i) => n.parent.InverseTransformVector(openOffsets[i])).ToArray();
        }

        public void ConfigureCanopyLatch(Transform latch)
        {
            canopyLatch = latch;
            canopyLatchRest = latch.localRotation;
        }

        public void ConfigureCrew(Component[] pilots, Renderer[] renderers) { crew = pilots; crewRenderers = renderers; }

        // 0.8.1 cockpit rudder pedals. The game's Cockpit component moves the stick and throttles but has no pedals, so each hinged
        // pedal node swings about its own local X from its rest rotation. pedalSigns is +1 where positive yaw (right rudder) pushes the
        // pedal forward and -1 where it lets it return.
        [SerializeField] Transform[] pedalNodes;
        [SerializeField] float[] pedalSigns;
        [SerializeField] Quaternion[] pedalRest;
        public float pedalDegrees = 14f;
        public void ConfigurePedals(Transform[] nodes, float[] signs)
        {
            pedalNodes = nodes; pedalSigns = signs; pedalRest = nodes.Select(n => n.localRotation).ToArray();
        }
        public void AnimatePedals(float yaw)
        {
            if (pedalNodes == null || pedalRest == null || pedalSigns == null) return;
            yaw = Mathf.Clamp(yaw, -1f, 1f);
            for (int i = 0; i < pedalNodes.Length && i < pedalRest.Length && i < pedalSigns.Length; i++)
                if (pedalNodes[i]) pedalNodes[i].localRotation = pedalRest[i] * Quaternion.AngleAxis(yaw * pedalDegrees * pedalSigns[i], Vector3.right);
        }

        void AnimateCanopies(float deltaTime)
        {
            if (canopyNodes == null || canopies == null) return;
            if (canopyOpenAmount == null && canopies.Length > 0 && canopies[0]) canopyOpenAmount = Field(canopies[0], "openAmount");
            for (int i = 0; i < canopyNodes.Length; i++)
            {
                var node = canopyNodes[i];
                if (!node) continue;
                if (debrisBodies.Count != 0 && !node.IsChildOf(transform)) continue;
                if (node.parent != canopyParents[i])
                {
                    if (canopyGone == null || canopyGone.Length != canopyNodes.Length) canopyGone = new bool[canopyNodes.Length];
                    if (!canopyGone[i] && Application.isPlaying) { canopyGone[i] = true; PlayJettisonThump(canopies[i]); }
                    continue; // jettisoned
                }
                float amount = Mathf.Clamp01(Read(canopyOpenAmount, canopies[i]));
                if (i == 0 && canopyLatch && canopyLatch.IsChildOf(transform))
                {
                    float release = Mathf.Clamp01(amount / CanopyLatchTravel);
                    canopyLatch.localRotation = canopyLatchRest * Quaternion.AngleAxis(CanopyLatchDegrees * release, Vector3.right);
                }
                float slide = Mathf.InverseLerp(CanopyLatchTravel, 1f, amount);
                node.localPosition = canopyClosed[i] + canopyOpen[i] * Mathf.SmoothStep(0f, 1f, slide);
            }
        }

        // 0.11.15 (pilot: still no vapor in 0.11.14). Up to 0.11.14 the sections were a serialized array of this class,
        // the only custom [Serializable] class on Systems. In the game none of the vapor code ever ran (no activation or
        // "vapor 5 s" line in any flight log, no exception), which means wingVapor arrived null: the custom class did not
        // survive loading from the Blueprinter bundle with the BepInEx-loaded runtime assembly, although the editor reopens
        // it. Serialize plain Unity arrays instead (as every other Systems binding does) and build the sections at runtime.
        // 1.0.3 (pilot: make it look like stock, from the same area): each entry is an unmodified stock Fighter1 wing vapor
        // emitter, a row of them across the area the 0.11.12 conformal shells covered (stations in SuperBuccaneerVapor.Stations),
        // each owned by the wing section it sits on. The shells and mist strips are retired.
        public sealed class WingVapor
        {
            public Transform owner;
            public ParticleSystem emitter;
            public bool outer;

            internal float density;
            // 1.1.1 performance: the renderer is looked up once; "idle" means the emitter has been stopped and its renderer
            // switched off, so nothing is touched again until there is vapor to show.
            internal ParticleSystemRenderer renderer;
            internal bool idle;
        }

        [SerializeField] ParticleSystem[] wingVortices;
        [SerializeField] Transform[] vortexOwners;
        [SerializeField] ParticleSystem transonicVapor;
        [SerializeField] Transform[] vaporOwners;
        [SerializeField] ParticleSystem[] vaporEmitters;
        [SerializeField] bool[] vaporOuter;
        [NonSerialized] WingVapor[] wingVapor;
        bool vaporBindingLogged;

        // Runtime sections from the serialized arrays (null when the prefab has no vapor bindings).
        public WingVapor[] VaporSections()
        {
            if (wingVapor != null) return wingVapor;
            int n = vaporEmitters?.Length ?? 0;
            if (n == 0 || vaporOwners == null || vaporOuter == null || vaporOwners.Length != n || vaporOuter.Length != n)
            {
                if (!vaporBindingLogged && Application.isPlaying)
                {
                    vaporBindingLogged = true;
                    Debug.LogWarning($"[Buccaneer] wing vapor: no section bindings (emitters {n}, owners {vaporOwners?.Length ?? -1}, flags {vaporOuter?.Length ?? -1}).");
                }
                return null;
            }
            wingVapor = new WingVapor[n];
            for (int i = 0; i < n; i++)
                wingVapor[i] = new WingVapor { owner = vaporOwners[i], emitter = vaporEmitters[i], outer = vaporOuter[i],
                                               renderer = vaporEmitters[i] ? vaporEmitters[i].GetComponent<ParticleSystemRenderer>() : null };
            if (!vaporBindingLogged && Application.isPlaying)
            {
                vaporBindingLogged = true;
                Debug.Log($"[Buccaneer] wing vapor: {wingVapor.Count(s => s.emitter)} of {n} stock emitters bound; AoA trigger matched to stock G " +
                          $"({VaporAlphaThreshold(200f):F1} deg at 200 m/s, {VaporAlphaThreshold(300f):F1} at 300).");
            }
            return wingVapor;
        }
        float vaporSampleTime = -1f;
        Vector3 vaporSampleVelocity, vaporMeasuredAccel;

        public void ConfigureWingVapor(ParticleSystem[] vortices, Transform[] tips, ParticleSystem cone, WingVapor[] wings)
        {
            wingVortices = vortices;
            vortexOwners = tips;
            transonicVapor = cone;
            vaporOwners = wings.Select(w => w.owner).ToArray();
            vaporEmitters = wings.Select(w => w.emitter).ToArray();
            vaporOuter = wings.Select(w => w.outer).ToArray();
            wingVapor = null;
        }

        // 1.1.1 performance. The trigger has been AoA alone since the stock-G match, so the acceleration sampling that fed the
        // retired G schedule is gone (it also boxed a Vector3 every frame). What is left per frame for an aircraft with no
        // vapor showing is the speed, the AoA and a table lookup; the eight emitters are not touched while idle. Emission is
        // also held off while no camera can see the aircraft at VaporMinScreenHeight or more (ViewRelevance: every game
        // camera that rendered last frame, zoom included); the density keeps following the trigger meanwhile, so the vapor is
        // at the right strength the frame the aircraft is seen again.
        public const float VaporMinScreenHeight = .003f;
        bool vaporAllIdle;
        void UpdateWingVapor(float dt)
        {
            if (VaporSections() == null) return;
            if (!airframe) airframe = GetComponent<Rigidbody>();
            Vector3 velocity = airframe ? airframe.velocity : Vector3.zero;
            // 0.11.14: altitude above sea level. The game's floating origin moves sea level off local y = 0 (Datum.LocalSeaY),
            // so the raw local height can read far too high or low and switch the altitude taper on or off wrongly.
            // Read only when the trigger is met (DriveWingVapor asks for it).
            DriveWingVapor(Vector3.zero, Physics.gravity, velocity, float.NaN, dt);
        }

        // 1.1.1 AI altitude: the static getter is bound once as a delegate (PropertyInfo.GetValue boxed the float on every
        // call, and the low-level AI now asks every physics step); reflection stays as the fallback.
        static PropertyInfo localSeaY;
        static Func<float> localSeaYGetter;
        static bool localSeaYResolved;
        float LocalSeaY()
        {
            if (!localSeaYResolved && aircraft)
            {
                localSeaYResolved = true;
                var datum = aircraft.GetType().Assembly.GetType("Datum");
                localSeaY = datum?.GetProperty("LocalSeaY", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var getter = localSeaY?.GetGetMethod(true);
                try { if (getter != null && getter.ReturnType == typeof(float)) localSeaYGetter = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), getter); }
                catch (Exception) { localSeaYGetter = null; }
            }
            try
            {
                float y = localSeaYGetter != null ? localSeaYGetter() : localSeaY != null && localSeaY.GetValue(null) is float v ? v : 0f;
                return float.IsNaN(y) ? 0f : y;
            }
            catch { return 0f; }
        }

        // 0.11.14 (pilot: nothing visible in 5 G+ turns). 0.11.12 built the inner shells over 3.5-7.5 G and the outer over
        // 4.5-8.5 G, so a 5 G turn reached only 0.24 / 0.03 core alpha before the soft-particle fade. Now the inner shells
        // build over 3.5-5.5 G and the outer over 4.0-6.0 G (0.64 / 0.38 core alpha at 5 G). Since 1.0.3 that density is the share of the stock emission rate.
        // Retired in 1.1.1 (the G schedule); kept only so the public members stay as before (compare-runtime-dll).
        public const float VaporInnerOnset = 3.5f, VaporOuterOnset = 4.0f, VaporBuild = 2.0f;
        // Stock wing vapor (Fighter1 wingVapor_L, same on every stock jet) emits 100 puffs/s.
        public const float VaporRate = 100f;

        // 1.1.1 (pilot: "tied to AoA instead of G force like it is in the stock game"). Native VaporEffect.FixedUpdate passes
        // alpha = TargetCalc.GetAngleOnAxis(forward, velocity, right) (AoA in degrees) and Unit.speed to VaporEmitter.Emit, which
        // fires while |alpha| > alphaThresholdVelocity.Evaluate(speed). The local-space wing vapor on Fighter1 and Multirole1 has
        // the keys below (read from the stock prefabs, tangents included): never below 130 m/s, 22.7 deg at 140 m/s, 10.3 deg from
        // 249 m/s (clamped beyond). Every section uses it; the emission builds over VaporAoaBuild degrees past the threshold.
        // 1.1.1 (pilot: "decrease leniency of AoA trigger by 1.5 degrees") put the onset 1.5 deg past the threshold; with the
        // stock-G mapping below that made vapor unreachable, so the margin is 0 again (pilot chose the stock-G match).
        public const float VaporAoaBuild = 1.5f, VaporAoaMargin = 0f;
        static AnimationCurve vaporAlphaThreshold, vaporStockLift, vaporOwnLift;
        // The stock curve as the stock jets use it (degrees AoA by speed in m/s; above 90 = never).
        public static float VaporStockAlphaThreshold(float speed)
        {
            if (vaporAlphaThreshold == null)
                vaporAlphaThreshold = new AnimationCurve(
                    new Keyframe(129.85464f, 199.80775f, -3.5771852f, -3.5771852f),
                    new Keyframe(140.20013f, 22.66912f, -.221962f, -.221962f),
                    new Keyframe(249.17062f, 10.306133f, -.00021368459f, -.00021368459f))
                { preWrapMode = WrapMode.ClampForever, postWrapMode = WrapMode.ClampForever };
            return vaporAlphaThreshold.Evaluate(speed);
        }

        // 1.1.1 (pilot: "match stock G feel"). The stock threshold is tuned for Fighter1: its wing (Fighter1_wing lift curve,
        // 10,830 kg at half fuel over 49.9 m2 of lifting area) reaches it only near its 9 G limit at about 200 m/s, and the SB-3
        // (18,436 kg at half fuel over 66.76 m2, 7.5 G limit) would need over 9 G at the same AoA, so it never fired. The SB-3
        // threshold is the AoA at which our wing makes the stock threshold's lift coefficient scaled by wing loading and by the
        // G-limit ratio: vapor shows at the same share of the G limit as on Fighter1. Both lift curves are copied from the
        // assets (keys and tangents); the editor check fails if ours drifts from BuccaneerFlightParameters.
        public const float VaporStockWingLoading = 10830f / 49.9f, VaporStockGLimit = 9f;
        public const float VaporOwnWingLoading = 18436f / 66.764f, VaporOwnGLimit = 7.5f;
        public const float VaporLiftScale = VaporOwnWingLoading / VaporStockWingLoading * (VaporOwnGLimit / VaporStockGLimit);
        public const float VaporOwnStallAlpha = .27925268f;
        public static AnimationCurve VaporStockLift() => vaporStockLift ?? (vaporStockLift = new AnimationCurve(
            new Keyframe(0f, 0f, 2.6907985f, 2.6907985f),
            new Keyframe(.3f, .95f, .00077290804f, .00077290804f),
            new Keyframe(.785f, 1.1f, -.026717909f, -.026717909f),
            new Keyframe(1.57f, 0f, -1.810663f, -1.810663f)));
        public static AnimationCurve VaporOwnLift() => vaporOwnLift ?? (vaporOwnLift = new AnimationCurve(
            new Keyframe(0f, .09f, 5.347606f, 4.3926764f),
            new Keyframe(.10471976f, .55f, 4.3926764f, 4.20169f),
            new Keyframe(.20943952f, .99f, 4.20169f, 3.294508f),
            new Keyframe(.27925268f, 1.22f, 3.294508f, -1.7188736f)));
        public static float VaporAlphaThreshold(float speed)
        {
            float stock = VaporStockAlphaThreshold(speed);
            if (stock >= 90f) return stock;
            float cl = VaporStockLift().Evaluate(stock * Mathf.Deg2Rad) * VaporLiftScale;
            var own = VaporOwnLift();
            float lo = 0f, hi = VaporOwnStallAlpha;
            if (own.Evaluate(hi) <= cl) return hi * Mathf.Rad2Deg;
            for (int i = 0; i < 24; i++)
            {
                float mid = .5f * (lo + hi);
                if (own.Evaluate(mid) < cl) lo = mid; else hi = mid;
            }
            return .5f * (lo + hi) * Mathf.Rad2Deg;
        }

        // 1.1.1 performance: VaporAlphaThreshold costs three curve evaluations and a 24-step bisection, and ran every frame
        // on every aircraft. The runtime reads it from a table instead: exact values at every VaporTableStep of speed between
        // the stock curve's first and last key, filled as each speed is first flown and shared by every SB-3, with linear
        // interpolation between neighbours. Below the first key there is no vapor (stock: never below 130 m/s) and above the
        // last the curve is flat. The editor check compares the table with the exact function.
        public const float VaporTableStep = .125f, VaporTableFrom = 129.75f, VaporTableSmoothFrom = 141f, VaporTableTo = 249.25f, VaporNever = 90f;
        static float[] vaporThresholdTable;
        static float vaporThresholdFlat = float.NaN;
        static float VaporTableNode(int i)
        {
            float value = vaporThresholdTable[i];
            if (float.IsNaN(value)) vaporThresholdTable[i] = value = VaporAlphaThreshold(VaporTableFrom + i * VaporTableStep);
            return value;
        }
        public static float VaporAlphaThresholdCached(float speed)
        {
            if (!(speed >= VaporTableFrom)) return 200f;   // below the stock curve's first key (and NaN): never
            // Between the first two stock keys the threshold swings through tens of degrees within a few m/s, too steep
            // for the table; the exact function is used there (a band an aircraft only passes through).
            if (speed < VaporTableSmoothFrom) return VaporAlphaThreshold(speed);
            if (speed >= VaporTableTo)
            {
                if (float.IsNaN(vaporThresholdFlat)) vaporThresholdFlat = VaporAlphaThreshold(VaporTableTo + 1f);
                return vaporThresholdFlat;
            }
            if (vaporThresholdTable == null)
            {
                vaporThresholdTable = new float[Mathf.RoundToInt((VaporTableTo - VaporTableFrom) / VaporTableStep) + 2];
                for (int k = 0; k < vaporThresholdTable.Length; k++) vaporThresholdTable[k] = float.NaN;
            }
            float at = (speed - VaporTableFrom) / VaporTableStep;
            int i = Mathf.Min((int)at, vaporThresholdTable.Length - 2);
            float a = VaporTableNode(i), b = VaporTableNode(i + 1);
            // Next to the "never" branch (stock threshold of 90 deg or more) the exact value is used, not a blend with it.
            if (a >= VaporNever || b >= VaporNever) return VaporAlphaThreshold(speed);
            return a + (b - a) * (at - i);
        }

        static float VaporRamp(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        static float FollowVapor(float current, float target, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / (target > current ? .10f : .18f)));

        static void StopVapor(ParticleSystem particles)
        {
            if (!particles) return;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            if (!renderer.enabled) return;
            renderer.enabled = false;
            if (particles.isPlaying || particles.particleCount > 0)
                particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        // accel and gravity are no longer used (the trigger is AoA); the parameters stay for the editor checks. A NaN
        // altitude means "read it when needed".
        void DriveWingVapor(Vector3 accel, Vector3 gravity, Vector3 velocity, float altitude, float dt)
        {
            bool play = Application.isPlaying;
            // The tip trails and the cone are the game's own emitters; they are only ever stopped here, for the hangar
            // preview or once their owner has left, so there is nothing to look at while neither can be the case.
            if (!play || previewHeld || debrisBodies.Count != 0)
            {
                if (previewHeld) StopVapor(transonicVapor);
                for (int i = 0; i < wingVortices.Length; i++)
                {
                    if (previewHeld || !vortexOwners[i] || !vortexOwners[i].IsChildOf(transform))
                        StopVapor(wingVortices[i]);
                }
            }

            float sqrSpeed = velocity.sqrMagnitude;
            float air = 0f;
            // Stock: never below the curve's first key (about 130 m/s).
            if (sqrSpeed >= VaporTableFrom * VaporTableFrom)
            {
                float speed = Mathf.Sqrt(sqrSpeed);
                float forward = Vector3.Dot(velocity, transform.forward);
                // AoA in the pitch plane, either sign (stock takes |alpha|).
                float aoa = Mathf.Abs(Mathf.Atan2(-Vector3.Dot(velocity, transform.up), forward) * Mathf.Rad2Deg);
                float threshold = VaporAlphaThresholdCached(speed) + VaporAoaMargin;
                if (aoa > threshold && forward > 0f)
                {
                    air = VaporRamp(threshold, threshold + VaporAoaBuild, aoa);
                    if (float.IsNaN(altitude)) altitude = transform.position.y - LocalSeaY();
                    air *= (1f - .85f * VaporRamp(0f, 8000f, altitude)) * (1f - VaporRamp(8000f, 11000f, altitude));
                    if (float.IsNaN(air)) air = 0f;
                }
            }
            // Nothing asked for, nothing showing, nobody lost: the common case costs only the lines above.
            if (air <= 0f && vaporAllIdle && play && !previewHeld && debrisBodies.Count == 0) return;

            bool seen = !play || visualHeight >= VaporMinScreenHeight;
            bool allIdle = true;
            foreach (var section in wingVapor)
            {
                if (section == null || !section.emitter) continue;
                bool attached = !previewHeld && section.owner && (debrisBodies.Count == 0 && play || section.owner.IsChildOf(transform));
                if (!attached)
                {
                    section.density = 0f;
                    if (!section.idle || !play)
                    {
                        var idle = section.emitter.emission;
                        idle.rateOverTime = 0f;
                        StopVapor(section.emitter);
                        section.idle = true;
                    }
                    continue;
                }
                float target = air;
                section.density = FollowVapor(section.density, target, dt);
                if (section.density < .001f && target < .001f) section.density = 0f;
                UpdateVaporEmitter(section, velocity, seen);
                if (!section.idle) allIdle = false;
            }
            vaporAllIdle = allIdle;
        }

        // As the native VaporEmitter runs a local-space emitter: turn it against the airflow (LookRotation(-velocity)) and keep
        // it playing while triggered. Here the section's density sets the share of the stock rate. Puffs already out finish
        // their stock 0.10-0.25 s life. An emitter with no vapor to show, or that no camera can see, is stopped once, its
        // renderer goes off when its last puff has gone, and it is then left alone (idle) until there is vapor to show.
        void UpdateVaporEmitter(WingVapor section, Vector3 velocity, bool seen)
        {
            var particles = section.emitter;
            if (section.density < .01f || !seen)
            {
                if (section.idle && Application.isPlaying) return;
                var renderer = section.renderer ? section.renderer : (section.renderer = particles.GetComponent<ParticleSystemRenderer>());
                var off = particles.emission;
                off.rateOverTime = 0f;
                if (particles.isEmitting) particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                if (renderer.enabled && particles.particleCount == 0) renderer.enabled = false;
                section.idle = !renderer.enabled && !particles.isEmitting;
                return;
            }
            section.idle = false;
            var shown = section.renderer ? section.renderer : (section.renderer = particles.GetComponent<ParticleSystemRenderer>());
            var emission = particles.emission;
            emission.rateOverTime = VaporRate * section.density;
            if (velocity.sqrMagnitude > 1f) particles.transform.rotation = Quaternion.LookRotation(-velocity);
            if (!shown.enabled) shown.enabled = true;
            if (!particles.isEmitting) particles.Play(false);
        }

        void UpdateCrew()
        {
            if (crew == null || crewRenderers == null) return;
            for (int i = 0; i < Mathf.Min(crew.Length, crewRenderers.Length); i++)
            {
                if (!crew[i] || !crewRenderers[i]) continue;
                if (pilotEjected == null) pilotEjected = Field(crew[i], "ejected");
                bool gone = ReadFlag(pilotEjected, crew[i]);
                if (gone) crewRenderers[i].enabled = false;
            }
        }

        // Every collider that belongs to this aircraft. In Complex Physics the jointed hit hulls and the crew capsule are
        // unparented from the root, and broken sections ride on debris bodies, so walk each of those as well.
        // 1.1.1 performance: one shared set and buffer instead of a new set and some 30 new arrays per call, searched once
        // per frame and physics step however many callers ask (crew, canopies, a broken leg, gear doors and each ejecting
        // collider asked separately). It is searched again in the next frame or step, or at once when marked dirty (a
        // section adopted, a loadout change, unit initialisation, a physics-mode change), so stores, seats, re-parented
        // debris and rebuilt colliders are picked up as before. Parts still under the root are covered by the root's own
        // search and are not walked a second time. Callers must not change the returned set.
        readonly HashSet<Collider> ownColliders = new HashSet<Collider>();
        readonly List<Collider> ownColliderBuffer = new List<Collider>(64);
        int ownCollidersFrame = -1, ownCollidersSignature;
        float ownCollidersFixedTime = -1f, ownCollidersTime = float.NegativeInfinity;
        bool ownCollidersDirty = true, ownCollidersSigned;
        void MarkOwnCollidersDirty() { ownCollidersDirty = true; }
        HashSet<Collider> AircraftColliders(float maxAge = 0f)
        {
            bool samePass = ownCollidersFrame == Time.frameCount && ownCollidersFixedTime == Time.fixedTime;
            if (Application.isPlaying && !ownCollidersDirty && ownColliders.Count > 0 &&
                (samePass || Time.time - ownCollidersTime <= maxAge)) return ownColliders;
            ownCollidersDirty = false;
            ownCollidersSigned = false;
            ownCollidersFrame = Time.frameCount; ownCollidersFixedTime = Time.fixedTime; ownCollidersTime = Time.time;
            ownColliders.Clear();
            GatherColliders(transform, null);
            if (damageParts != null)
                foreach (var part in damageParts)
                    if (part) GatherColliders(part.transform, transform);
            if (crewCapsule) GatherColliders(crewCapsule.transform, transform);
            foreach (var debris in debrisBodies)
                if (debris) GatherColliders(debris.transform, transform);
            return ownColliders;
        }

        void GatherColliders(Transform from, Transform coveredBy)
        {
            if (coveredBy && from.IsChildOf(coveredBy)) return;
            from.GetComponentsInChildren(true, ownColliderBuffer);
            for (int i = 0; i < ownColliderBuffer.Count; i++) ownColliders.Add(ownColliderBuffer[i]);
        }

        // Order-independent state of the current set: which colliders, on which bodies, enabled and active.
        int OwnCollidersSignature()
        {
            if (ownCollidersSigned) return ownCollidersSignature;
            int signature = ownColliders.Count;
            foreach (var c in ownColliders)
                if (c) signature += ColliderState(c) * 16777619;
            ownCollidersSigned = true;
            return ownCollidersSignature = signature;
        }

        static int IgnoreAgainst(Collider own, IEnumerable<Collider> others)
        {
            int n = 0;
            if (!own || !own.enabled || !own.gameObject.activeInHierarchy) return 0;
            foreach (var other in others)
            {
                if (!other || other == own || !other.enabled || !other.gameObject.activeInHierarchy) continue;
                Physics.IgnoreCollision(own, other, true);
                n++;
            }
            return n;
        }

        // The crew hit capsules sit inside the forward hull and the cockpit; they only exist for the game's hit traces
        // (Unit.RegisterHit linecasts, which IgnoreCollision does not affect), never for contacts with the airframe.
        // 1.1.1 performance: like the hull pairs, the crew pairs are set again only when the aircraft's colliders, their
        // bodies or their enabled state differ from when they were last set (this ran three to four times per spawn).
        int crewIgnoreSignature;
        bool crewIgnoreSigned;
        void IgnoreCrewCollisions()
        {
            if (crewColliders == null) return;
            var all = AircraftColliders();
            int signature = OwnCollidersSignature();
            if (Application.isPlaying && crewIgnoreSigned && signature == crewIgnoreSignature) return;
            crewIgnoreSignature = signature;
            crewIgnoreSigned = true;
            foreach (var c in crewColliders) IgnoreAgainst(c, all);
        }

        void UpdateCrewCapsule()
        {
            if (!crewCapsule || !Application.isPlaying) return;
            if (crewRb == null) crewRb = Field(crewCapsule, "rb");
            var rb = ReadRef(crewRb, crewCapsule) as Rigidbody;
            if (!airframe) airframe = GetComponent<Rigidbody>();
            var root = airframe;
            if (rb && rb != root && rb != crewBodyConfigured)
            {
                // Complex Physics gave the capsule its own body (welded to the forward hull). It has no volume of its
                // own, so give it a box-like inertia for the two seats and keep its CoM on the hull's CoM node.
                crewBodyConfigured = rb;
                rb.centerOfMass = Vector3.zero;
                rb.inertiaTensorRotation = Quaternion.identity;
                rb.inertiaTensor = crewCapsuleInertia;
                IgnoreCrewCollisions();   // 1.2.1: no log line (it repeated on every Complex Physics pass)
            }
            if (previewHeld && rb && rb != root && !rb.isKinematic)
            {
                rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true;
            }
            if (!previewHeld && rb && rb != root && !PartDetached(crewCapsule))
                StiffenCapsuleWeld(rb);   // 1.0.1
        }

        // 1.0.3 crewless airframe (players: the aircraft could still be flown after the cockpit broke off). Stock aircraft keep
        // the cockpit on the core, so the game never expects it to leave. Once Aircraft.cockpit is detached (0.34.6 IL),
        // PilotPlayerState.PlayerAxisControls stops reading the stick and throttle and Pilot.Fire stops firing, but
        // Aircraft.FilterInputs still runs the fly-by-wire against CockpitRB() (now the falling capsule), the unit stays live,
        // and an AI keeps steering the airframe through AutopilotPlane.AutoAim (its EjectionCheck wants 12 % of the aircraft
        // gone). Once the capsule has separated, the rest of the airframe becomes a wreck that nobody flies:
        //   - the controls are cut where they were (pilot: "just go off the inputs", like a stock dead pilot, whose state
        //     stops writing inputs): the fly-by-wire is switched off and pitch, roll, yaw and throttle are held at their
        //     values from the separation step, so the surfaces stay put and the engines keep their setting;
        //   - an AI crew ejects (Aircraft.StartEjectionSequence). A player ejects with the usual key. The game disables the
        //     unit (and reports the kill) once, on pilot 0's death or at the end of the ejection; until 1.2.1 it was also
        //     disabled here, which made a second kill report (see WreckAirframe).
        // Ejecting runs only on the copy with server or authority; the control hold runs on every copy.
        // 1.0.3 fix (pilot: "Plane is still controllable after cockpit detaches"): PilotPlayerState.PlayerControls runs every
        // frame (UpdateState) without a cockpit check and keeps writing the player's throttle (PlayerThrottleAxis1Controls)
        // and brake, which is our airbrake airborne; the hold rewrote only the throttle and only in FixedUpdate, so the
        // engines and airbrake still followed the player. The hold now covers the brake too and is written again in
        // LateUpdate, after the game's Update and before the next physics step.
        bool airframeWrecked;
        float heldPitch, heldRoll, heldYaw, heldThrottle, heldBrake;
        void UpdateCrewlessAirframe()
        {
            if (!crewCapsule || !aircraft || !Application.isPlaying) return;
            if (!airframeWrecked)
            {
                if (!PartDetached(crewCapsule)) return;
                airframeWrecked = true;
                WreckAirframe();
                ShowMapAfterCapsuleLoss();
            }
            HoldControls();
        }

        void WreckAirframe()
        {
            var type = aircraft.GetType();
            var filter = FieldOf(type, "controlsFilter")?.GetValue(aircraft);
            var fbw = filter != null ? FieldOf(filter.GetType(), "flyByWire")?.GetValue(filter) : null;
            if (fbw != null) FieldOf(fbw.GetType(), "Enabled")?.SetValue(fbw, false);

            var inputs = controlInputs?.GetValue(aircraft);
            if (inputs != null)
            {
                heldPitch = pitchInput?.GetValue(inputs) is float p ? p : 0f;
                heldRoll = rollInput?.GetValue(inputs) is float r ? r : 0f;
                heldYaw = yawInput?.GetValue(inputs) is float y ? y : 0f;
                heldThrottle = throttle?.GetValue(inputs) is float t ? t : 0f;
                heldBrake = brakeInput?.GetValue(inputs) is float b ? b : 0f;
            }

            if (isServer == null) isServer = type.GetProperty("IsServer", Fields);
            if (hasAuthority == null) hasAuthority = type.GetProperty("HasAuthority", Fields);
            bool server = isServer?.GetValue(aircraft, null) is bool s && s;
            bool authority = hasAuthority?.GetValue(aircraft, null) is bool a && a;
            if (!server && !authority) return;
            // 1.2.1 (pilot: "Still getting instances of double killfeed for the SB-3 when I die once"). Aircraft.ServerDisableUnit
            // calls ReportKilled on every call, and Pilot.ApplyDamage (0.34.6 IL) calls DisableUnit when pilot 0 dies without
            // checking Unit.disabled. So disabling the airframe here, while the pilot in the falling capsule was still alive,
            // reported the kill once now and again when the capsule hit the ground (1.1.1 only covered the opposite order). The
            // game disables the aircraft itself, once: on pilot 0's death or at the end of the ejection sequence (which checks
            // disabled). So the wreck is no longer disabled here; an AI crew is still told to eject.
            if (FieldOf(type, "disabled")?.GetValue(aircraft) is bool already && already) return;
            object player = null;
            try { player = type.GetProperty("Player", Fields)?.GetValue(aircraft, null); } catch { }
            bool hasPlayer = player is UnityEngine.Object unityPlayer ? (bool)unityPlayer : player != null;
            if (!hasPlayer) MethodOf(type, "StartEjectionSequence")?.Invoke(aircraft, null);
        }

        // With the fly-by-wire off and the player's axes skipped, nothing else writes these; the hold only stops an AI
        // (until its crew is out) or the low-level AI throttle cap from moving the wreck's controls.
        void HoldControls()
        {
            var inputs = ReadRef(controlInputs, aircraft);
            if (inputs == null) return;
            WriteFloat(pitchInput, inputs, heldPitch);
            WriteFloat(rollInput, inputs, heldRoll);
            WriteFloat(yawInput, inputs, heldYaw);
            WriteFloat(throttle, inputs, heldThrottle);
            WriteFloat(brakeInput, inputs, heldBrake);
        }

        // 1.0.3: gear doors tear off on ground contact (SuperBuccaneerGearDoors.cs).
        GearDoorBreakaway doorBreaks;
        FieldInfo doorRadarAlt;
        // 1.1.1 performance: one delegate for the aircraft's life (a new one was allocated every eligible physics step).
        // The set changes as sections and crew leave; it is searched again at most once a second, or when marked dirty.
        Func<HashSet<Collider>> doorOwnColliders;
        HashSet<Collider> DoorOwnColliders() => AircraftColliders(1f);
        void InitGearDoors()
        {
            doorBreaks = new GearDoorBreakaway(transform);
            doorOwnColliders = DoorOwnColliders;
            if (aircraft) doorRadarAlt = FieldOf(aircraft.GetType(), "radarAlt");
            Debug.Log($"[Buccaneer] gear doors: {doorBreaks.Count} of {GearDoorBreakaway.DoorNames.Length} bound; tear off at {GearDoorBreakaway.BreakSpeed:F0} m/s ground contact.");
        }
        void UpdateGearDoors()
        {
            if (doorBreaks == null || doorBreaks.Count == 0) return;
            float radarAlt = doorRadarAlt != null && aircraft ? Read(doorRadarAlt, aircraft) : 0f;
            doorBreaks.Update(radarAlt, doorOwnColliders);
        }

        // 1.0.3 nozzle loss costs thrust, never the engine (pilot: "make the rear exhaust only do at most -20% to engine power
        // if it breaks off", then 40 %: without its convergent nozzle the Spey exhausts through the wider jet pipe, so pipe
        // pressure and jet velocity fall and dry thrust drops sharply; reheat, which opens the nozzle anyway, gets the same
        // flat cut for simplicity). The nozzle section hulls are no longer Turbojet.criticalParts (SuperBuccaneerDamage), so their
        // damage and detach no longer lower the engine's condition or kill it. Instead each engine's dry thrust
        // (Turbojet.maxThrust) and reheat thrust (every afterburner stage's thrust) scale by
        // 1 - NozzleThrustLoss x (100 - nozzle HP) / 100, the full NozzleThrustLoss once the nozzle section is gone. The loss
        // only grows; fuel flow is unchanged. Runs on every copy (thrust is applied on the local sim only).
        // 1.0.3 intake likewise (pilot: "The intake actually isnt even part of the whole engine so it also shouldn't be a
        // critical piece ... if it breaks off it should lower max engine performance by 20%", scaling with intake HP): the
        // intake hulls left Turbojet.criticalParts too. The losses add: 1 - sum(loss x damage), -60 % with both gone.
        // One line per section in ThrustLossSections.
        public const float NozzleThrustLoss = .4f, IntakeThrustLoss = .2f;
        public const string NozzleHullSuffix = " nozzle section - Hit Hull", IntakeHullSuffix = " intake section - Hit Hull";
        static readonly KeyValuePair<string, float>[] ThrustLossSections =
        {
            new KeyValuePair<string, float>(NozzleHullSuffix, NozzleThrustLoss),
            new KeyValuePair<string, float>(IntakeHullSuffix, IntakeThrustLoss),
        };
        bool nozzleLossResolved;
        Component[][] nozzleHulls;
        float[] nozzleFactor;
        List<KeyValuePair<object, float>>[] nozzleStages;
        FieldInfo nozzleHP, nozzleStageThrust;
        int[][] nozzleHullIndex;

        void ResolveNozzleLoss()
        {
            nozzleLossResolved = true;
            if (jets == null || jets.Length == 0 || damageParts == null) return;
            int n = jets.Length, bound = 0;
            nozzleHulls = new Component[n][];
            nozzleFactor = new float[n];
            nozzleStages = new List<KeyValuePair<object, float>>[n];
            for (int i = 0; i < n; i++)
            {
                nozzleFactor[i] = 1f;
                nozzleStages[i] = new List<KeyValuePair<object, float>>();
                var jet = jets[i];
                if (!jet) continue;
                string side = jet.name.EndsWith("_L") ? "Port" : jet.name.EndsWith("_R") ? "Starboard" : null;
                if (side == null) continue;
                var hulls = ThrustLossSections.Select(s => damageParts.FirstOrDefault(p => p && p.name == side + s.Key)).ToArray();
                var any = hulls.FirstOrDefault(h => h);
                if (!any) continue;
                nozzleHP = nozzleHP ?? Field(any, "hitPoints");
                if (nozzleHP == null) continue;
                nozzleHulls[i] = hulls;
                if (Field(jet, "nozzles")?.GetValue(jet) is Array nozzles)
                    foreach (var nz in nozzles)
                    {
                        if (!(nz is Component nozzle) || !nozzle) continue;
                        if (!(Field(nozzle, "afterburners")?.GetValue(nozzle) is IList stages)) continue;
                        foreach (var stage in stages)
                        {
                            if (stage == null) continue;
                            nozzleStageThrust = nozzleStageThrust ?? stage.GetType().GetField("thrust", Fields);
                            if (nozzleStageThrust != null) nozzleStages[i].Add(new KeyValuePair<object, float>(stage, Read(nozzleStageThrust, stage)));
                        }
                    }
                bound += hulls.Count(h => h);
            }
            Debug.Log($"[Buccaneer] section thrust loss: {bound} of {n * ThrustLossSections.Length} sections bound; lost " +
                      string.Join(", ", ThrustLossSections.Select(s => s.Key.Replace(" - Hit Hull", "").Trim() + $" -{s.Value:P0}")) + ", additive.");
        }

        void UpdateNozzleLoss()
        {
            if (!nozzleLossResolved) ResolveNozzleLoss();
            if (nozzleHulls == null) return;
            if (nozzleHullIndex == null)
            {
                // 1.2.1 code scan: each hull's damageParts index, found once (was Array.IndexOf per hull every physics step)
                nozzleHullIndex = new int[nozzleHulls.Length][];
                for (int i = 0; i < nozzleHulls.Length; i++)
                {
                    var hulls = nozzleHulls[i];
                    if (hulls == null) continue;
                    nozzleHullIndex[i] = new int[hulls.Length];
                    for (int s = 0; s < hulls.Length; s++)
                        nozzleHullIndex[i][s] = ReferenceEquals(hulls[s], null) || damageParts == null ? -1 : Array.IndexOf(damageParts, hulls[s]);
                }
            }
            for (int i = 0; i < nozzleHulls.Length; i++)
            {
                var hulls = nozzleHulls[i];
                if (hulls == null || !jets[i]) continue;
                float factor = 1f;
                for (int s = 0; s < hulls.Length; s++)
                {
                    var hull = hulls[s];
                    if (ReferenceEquals(hull, null)) continue;
                    bool gone = !hull || PartDetached(hull);
                    if (!gone)
                    {
                        int k = nozzleHullIndex[i][s];
                        gone = k >= 0 && sectionLost != null && k < sectionLost.Length && sectionLost[k];
                    }
                    float damage = gone ? 1f : Mathf.Clamp01((100f - Read(nozzleHP, hull, 100f)) / 100f);
                    factor -= ThrustLossSections[s].Value * damage;
                }
                factor = Mathf.Max(factor, 0f);
                if (factor >= nozzleFactor[i] - 1e-4f) continue;
                nozzleFactor[i] = factor;
                ApplyDryThrust(i);
                foreach (var stage in nozzleStages[i]) WriteFloat(nozzleStageThrust, stage.Key, stage.Value * factor);
            }
        }

        // 1.0.1 stiffer crew-capsule weld (pilot: "lets try to make it stiffer"). The 1.0.1 dev jolt log caught the capsule
        // body (360 kg, welded by one FixedJoint, carries the camera and the measured pilot G) jerking 2.5-4.3 G against the
        // core for one step in 4.6-6.4 G turns, about 1 mm of movement, while the core itself stayed smooth. The weld's joints
        // now solve with the hull treated CapsuleWeldHullWeight times heavier (connectedMassScale), so the correction lands on
        // the capsule and it follows its hull, and the capsule body gets more solver iterations. Masses, break strength and
        // separation are unchanged.
        public const float CapsuleWeldHullWeight = 5f;
        // Perf pass: lowered from 30/12 -> 22/2 (PhysX applies the island's max solverIterations to all 55 joints;
        // 22/2 cuts solver passes from 42 to 24 (-43%) while keeping 9G hull drift under 150 mm and the capsule weld stiff).
        public const int CapsuleSolverIterations = 22, CapsuleVelocityIterations = 2;
        Rigidbody capsuleWeldBody;
        void StiffenCapsuleWeld(Rigidbody rb)
        {
            if (!rb || rb == capsuleWeldBody) return;
            var joints = rb.GetComponents<Joint>();
            if (joints.Length == 0) return;   // CreateJoints has not run yet; try again next step
            capsuleWeldBody = rb;
            rb.solverIterations = Mathf.Max(rb.solverIterations, CapsuleSolverIterations);
            rb.solverVelocityIterations = Mathf.Max(rb.solverVelocityIterations, CapsuleVelocityIterations);
            foreach (var j in joints)
            {
                j.massScale = 1f;
                j.connectedMassScale = 1f / CapsuleWeldHullWeight;
            }
            // 1.2.1: no log line (it repeated on every Complex Physics pass)
        }

        // 1.0.1 negative-G limit (pilot: "limit the negative G limit ... to -3 to prevent wing snapping"). Native FlyByWire has
        // one limit: the stick commands a pitch rate of input x gLimitPositive x 9.81 / V both ways, so full forward stick asked
        // for about 1 - 7.5 = -6.5 G upright, past the wing's negative ultimate (wingNegativeStrength 0.45 x the 9.5 G full-load
        // ultimate, about -4.3 G). Body load factor n = q V / g + up.y, so while the filtered stick is forward this sets
        // gLimitPositive to (3 + up.y): -3 G at full forward stick, upright (4.0) or inverted (2.0); pulling keeps the prefab
        // value. It is written for the next physics step (one step behind the stick's sign, at a near-zero input when it
        // changes). The stock flight-assist toggle (Aircraft.TogglePitchLimiter) turns the fly-by-wire off, and with it this limit.
        // Revised the same day (pilot: "change the limit to -3.5G for negative, 8G for positive"): both directions are now body
        // load limits, (8 - up.y) when pulling (8 G in a level turn, upright or inverted) and (3.5 + up.y) when pushing; the
        // prefab's 7.5 (about 7.5 + up.y G) is no longer used while the fly-by-wire is on.
        public const float FbwNegativeGLimit = -3.5f, FbwPositiveGLimit = 8f;
        object fbwInstance; FieldInfo fbwEnabledField, fbwGLimitField, fbwSmoothedField, fbwAssistField;
        float fbwBaseLimit = -1f, fbwWritten = -1f, fbwRetry; bool fbwResolved;
        public const float FbwDirectionBand = .3f, FbwStickDeadband = .05f, FbwLimitSlew = 15f;
        public const bool FbwLimitPulls = false;
        FieldInfo fbwRawField; bool fbwPushing;
        void UpdateNegativeGLimit()
        {
            if (!Application.isPlaying || !aircraft || previewHeld) return;
            if (ReadFlag(remote, aircraft)) return;
            if (fbwInstance == null && Time.time >= fbwRetry)
            {
                // 1.0.1 fix: the first test DLL looked for ControlsFilter under this transform and logged "fly-by-wire not
                // found". Aircraft.FilterInputs reaches it through Aircraft.controlsFilter and passes Aircraft.flightAssist
                // (the stock toggle), so bind through those, and retry once a second until the filter exists.
                fbwRetry = Time.time + 1f;
                string why;
                try
                {
                    var filterField = Field(aircraft, "controlsFilter");
                    var filter = filterField?.GetValue(aircraft) as Component;
                    if (!filter)
                    {
                        var filterType = aircraft.GetType().Assembly.GetType("ControlsFilter");
                        filter = filterType != null ? aircraft.transform.root.GetComponentInChildren(filterType, true) : null;
                    }
                    var fbwField = filter ? Field(filter, "flyByWire") : null;
                    var instance = fbwField?.GetValue(filter);
                    var t = instance?.GetType();
                    fbwEnabledField = t?.GetField("Enabled", Fields); fbwGLimitField = t?.GetField("gLimitPositive", Fields);
                    fbwSmoothedField = t?.GetField("inputsSmoothed", Fields); fbwRawField = t?.GetField("rawInputs", Fields);
                    fbwAssistField = Field(aircraft, "flightAssist");
                    why = filterField == null ? "no Aircraft.controlsFilter field" : !filter ? "controlsFilter not set yet" : instance == null ? "flyByWire is null"
                        : t.IsValueType ? "flyByWire is a struct" : fbwEnabledField == null || fbwGLimitField == null || fbwSmoothedField == null ? "FlyByWire fields missing" : null;
                    if (why == null) fbwInstance = instance;
                }
                catch (Exception e) { why = "bind failed: " + e.Message; }
                if (fbwInstance != null)
                    Debug.Log($"[Buccaneer] negative-G limit: fly-by-wire push limited to {FbwNegativeGLimit:F1} G, pulls {(FbwLimitPulls ? $"limited to +{FbwPositiveGLimit:F1} G" : "unchanged")} (prefab gLimitPositive {Read(fbwGLimitField, fbwInstance):F1}, " +
                              $"flight assist {(fbwAssistField != null ? fbwAssistField.GetValue(aircraft) : "?")}); the flight-assist toggle bypasses it; " +
                              (WingCapacityG(out float p0, out float n0) ? $"wing breaks at {n0:F1} / +{p0:F1} G at {AttachedMass() / 1000f:F1} t." : "wing capacity unknown."));
                else if (!fbwResolved)
                    Debug.Log($"[Buccaneer] negative-G limit: fly-by-wire not bound yet ({why}); retrying every second.");
                fbwResolved = true;
            }
            if (fbwInstance == null) return;
            float current = Read(fbwGLimitField, fbwInstance, 0f);
            if (fbwBaseLimit < 0f || Mathf.Abs(current - fbwWritten) > 1e-4f) fbwBaseLimit = current;   // prefab value, or a game re-tune
            // 1.2.1 code scan: same reads without boxing (every physics step). A missing or non-bool assist field counts as on.
            bool on = ReadFlag(fbwEnabledField, fbwInstance) &&
                      (fbwAssistField == null || FastRead.Bool(fbwAssistField, aircraft, true));
            float raw = FastRead.Value(fbwRawField, fbwInstance, out Vector3 rv) ? rv.x : float.NaN;
            float upY = Vector3.Dot(transform.up, Vector3.up);
            // Test flights 4-6 (pilot: "both broke again past 3.5g"): with the limit bound and flight assist on, no stick-based
            // line ever fired (the first two builds also read the push sign the wrong way round, then inputsSmoothed.x never
            // passed 0.25). So the direction now comes from the measured load, not the stick: the body load below the 1 G line
            // (n < up.y - 0.3) means the fly-by-wire is pushing, above it (n > up.y + 0.3) pulling, and in between the last
            // state is kept. The symmetric gLimitPositive then gets 3.5 + up.y while pushing and 8 - up.y while pulling. The
            // limit only shrinks the commanded rate on the side the aircraft is already on, so the switch never reverses it.
            // Test flight 7 (pilot: "the new changes prevent tearing but now the flight model is super janky"). The trace showed
            // inputsSmoothed.x at 0.00 throughout, so every stick-gated build had missed the push; FlyByWire.rawInputs.x is the
            // stick, +1 full forward, -1 full back. The load-based switch stepped gLimitPositive between about 7 and 4.5 whenever
            // the load crossed the band, often with the stick held hard over, which steps the commanded pitch rate and jerks
            // the elevator. Now the side comes from the raw stick (kept through a 0.05 dead band), where the commanded rate
            // passes through zero, and the written limit slews at FbwLimitSlew per second instead of stepping. The load-based
            // reading is the fallback if rawInputs is missing.
            bool wasPushing = fbwPushing;
            if (!float.IsNaN(raw))
            {
                if (raw > FbwStickDeadband) fbwPushing = true;
                else if (raw < -FbwStickDeadband) fbwPushing = false;
            }
            else if (wingLoadG < upY - FbwDirectionBand) fbwPushing = true;
            else if (wingLoadG > upY + FbwDirectionBand) fbwPushing = false;
            // Pilot: "better, but previously it swapped like butter". The slew also delayed the pull limit for about 0.17 s
            // after every push-to-pull reversal. A stick reversal changes side at the 0.05 dead band, where the commanded rate
            // is near zero, so the new side's limit is applied at once; the slew stays for the slow up.y drift and the
            // load-based fallback.
            bool stickReversal = !float.IsNaN(raw) && fbwPushing != wasPushing;
            // Pilot: "not a fan of the new fly by wire, its so stiff on the turn ... Is there no other way we can limit the
            // negative Gs to -3.5?". Pulling now keeps the prefab limit untouched (1.0.0 behaviour, about 7.5 + up.y G);
            // only a forward stick gets the -3.5 G body-load limit. FbwLimitPulls brings back the +8 G body-load pull limit.
            float target = !on || !fbwPushing && !FbwLimitPulls ? fbwBaseLimit
                : fbwPushing ? Mathf.Max(.5f, -FbwNegativeGLimit + upY) : Mathf.Max(.5f, FbwPositiveGLimit - upY);
            float limit = !on || stickReversal ? target : Mathf.MoveTowards(current, target, FbwLimitSlew * Time.fixedDeltaTime);
            if (Mathf.Abs(limit - current) > 1e-4f) WriteFloat(fbwGLimitField, fbwInstance, limit);
            fbwWritten = limit;
        }

        void UpdateEjectionClearance()
        {
            if (!Application.isPlaying || !aircraft || previewHeld) return;
            HashSet<Collider> all = null;
            // Jettisoned canopies: the native sequence enables ejectionCollider after reparenting the canopy node.
            if (canopies != null)
                foreach (var canopy in canopies)
                {
                    if (!canopy) continue;
                    if (canopyCollider == null) canopyCollider = Field(canopy, "ejectionCollider");
                    var c = ReadRef(canopyCollider, canopy) as Collider;
                    if (!c) continue;
                    if (!c.enabled) { ejectionIgnored.Remove(c); continue; }
                    if (ejectionIgnored.Contains(c)) continue;
                    if (all == null) all = AircraftColliders();
                    IgnoreAgainst(c, all);
                    ejectionIgnored.Add(c);
                }

            if (aircraftEjectedField == null) aircraftEjectedField = Field(aircraft, "ejected");
            bool aircraftEjected = ReadFlag(aircraftEjectedField, aircraft);
            int ejectedCrew = EjectedCrewCount();
            bool newEjection = ejectedCrew > lastEjectedCrew || (aircraftEjected && !aircraftEjectionSeen);
            if (newEjection) ejectionWatchUntil = Time.time + 10f;
            aircraftEjectionSeen = aircraftEjected;
            lastEjectedCrew = ejectedCrew;
            if (ejectionWatchUntil < 0f || Time.time > ejectionWatchUntil) return;

            // Ejecting crew: PilotDismounted rides the seat rail with its colliders off and switches the seat and pilot
            // colliders on at the top of the rail. Catch each one as soon as it exists and again whenever it re-enables.
            // A canopy can be jettisoned long before a pilot ejects. Each new pilot
            // extends the discovery window, including the second seat on a remote aircraft.
            if (pilotDismountedType == null)
            {
                pilotDismountedType = aircraft.GetType().Assembly.GetType("PilotDismounted");
                if (pilotDismountedType == null) return;
                dismountedCockpit = pilotDismountedType.GetProperty("cockpitPart", Fields);
                dismountedSeat = pilotDismountedType.GetField("ejectionSeat", Fields);
            }
            crewDismounts.RemoveAll(pd => !pd);
            if (crewDismounts.Count < Mathf.Max(ejectedCrew, aircraftEjected ? 1 : 0))
            {
                float now = Time.fixedTime;
                // PilotDismounted.Setup sets cockpitPart and calls Pilot.SetEjected before firing the seat.
                // Refresh on that edge; otherwise share discoveries across aircraft at most ten times a second.
                if (now < dismountScanAt || now - dismountScanAt >= .1f || (newEjection && now != dismountScanAt))
                {
                    dismountCandidates = UnityEngine.Object.FindObjectsOfType(pilotDismountedType);
                    dismountScanAt = now;
                }
                foreach (var found in dismountCandidates)
                {
                    var pd = found as Component;
                    if (!pd || crewDismounts.Contains(pd)) continue;
                    var part = dismountedCockpit?.GetValue(pd) as Component;
                    if (!part) continue;
                    if (partParentUnit == null) partParentUnit = Field(part, "parentUnit");
                    if (!(partParentUnit?.GetValue(part) is Component owner) || owner != aircraft) continue;
                    crewDismounts.Add(pd);
                    crewDismountCollidersAt = -1f;
                }
            }
            if (crewDismounts.Count == 0) return;

            bool seatChanged = crewDismountSeats.Count != crewDismounts.Count;
            for (int i = 0; !seatChanged && i < crewDismounts.Count; i++)
                seatChanged = (ReadRef(dismountedSeat, crewDismounts[i]) as Component) != crewDismountSeats[i];
            if (seatChanged || Time.time >= crewDismountCollidersAt)
            {
                crewDismountColliders.Clear();
                crewDismountSeats.Clear();
                foreach (var pd in crewDismounts)
                {
                    crewDismountColliders.AddRange(pd.GetComponentsInChildren<Collider>(true));
                    var seat = dismountedSeat?.GetValue(pd) as Component;
                    crewDismountSeats.Add(seat);
                    if (!seat) continue;
                    if (seatColliderField == null) seatColliderField = Field(seat, "seatCollider");
                    if (seatColliderField?.GetValue(seat) is Collider sc && sc) crewDismountColliders.Add(sc);
                    crewDismountColliders.AddRange(seat.GetComponentsInChildren<Collider>(true));
                }
                crewDismountCollidersAt = Time.time + CrewDismountColliderRefresh;
            }
            foreach (var c in crewDismountColliders)
            {
                if (!c) continue;
                if (!c.enabled || !c.gameObject.activeInHierarchy) { ejectionIgnored.Remove(c); continue; }
                if (ejectionIgnored.Contains(c)) continue;
                if (all == null) all = AircraftColliders();
                IgnoreAgainst(c, all);
                ejectionIgnored.Add(c);
            }
        }

        int EjectedCrewCount()
        {
            int n = 0;
            if (crew != null)
                foreach (var pilot in crew)
                {
                    if (!pilot) continue;
                    if (pilotEjected == null) pilotEjected = Field(pilot, "ejected");
                    bool ejected = ReadFlag(pilotEjected, pilot);
                    if (ejected) n++;
                }
            return n;
        }

        void OnEnable()
        {
            hiddenInternalsDirty = true;
            previousDamageStates = null;
            overheadViewed = false;
            InvalidateBayOrder();
            // 1.1.1 performance: every cached or event-driven state starts over when the aircraft is (re)enabled.
            cockpitViewedLast = false;
            gearStowedPosed = false;
            vaporAllIdle = false;
            damageReadPending = detachDirty = breakDirty = true;
            selfHullSigned = crewIgnoreSigned = false;
            exhaustRateShown = null;
            reheatUnlit = null;
            if (wingVapor != null) foreach (var section in wingVapor) if (section != null) section.idle = false;
        }

        System.Collections.Generic.List<AudioSource> repairedAudio;

        void Awake()
        {
            InitializeAeroDimensions();
            // 0.35: audio sources the 0.34.6 prefab does not carry, built before the game's first use of them
            if (Application.isPlaying)
            {
                GameCompat.BindMasslessParts(aircraft);       // before the first physics-mode switch unparents them
                CaptureSpawnPoses();
                CaptureDeck();
                gameObject.AddComponent<SpawnRealign>().systems = this;
                repairedAudio = GameCompat.RepairAudio(aircraft, jets);
                GameCompat.RepairWarningLights(aircraft);
                GameCompat.FillStockTextures(aircraft);
            }
            engineRotors = new[] { "Port Engine rotor", "Starboard Engine rotor" }
                .Select(name => model.GetComponentsInChildren<Transform>(true).Single(t => t.name == name)).ToArray();
            compressorBlur = new Renderer[engineRotors.Length];
            compressorBlades = new Renderer[engineRotors.Length];
            for (int i = 0; i < engineRotors.Length; i++)
            {
                var renderers = engineRotors[i].GetComponentsInChildren<Renderer>(true);
                compressorBlur[i] = renderers.SingleOrDefault(r => r.name.EndsWith("Compressor blur disc", StringComparison.Ordinal));
                compressorBlades[i] = renderers.SingleOrDefault(r => r.name.Contains("Compressor blades 01."));
            }
            if (jets != null && jets.Length > 0 && jets[0])
            {
                engineRpm = Field(jets[0], "rpm");
                engineMaxRpm = Field(jets[0], "maxRPM");
            }
            var lens = landingLight ? landingLight.transform.Find("Landing light lens") : null;
            landingLightLens = lens ? lens.GetComponent<Renderer>() : null;
            if (gears != null && gears.Length != 0 && gears[0]?.station)
            {
                fold = Field(gears[0].station, "foldAmount");
                compression = Field(gears[0].station, "compressionDistance");
                steer = Field(gears[0].station, "steeringAngle");
                groundHit = Field(gears[0].station, "hit");
                groundDepth = Field(gears[0].station, "groundDepth");
                BindGearBreaks();
                if (Application.isPlaying) BindGearSettle();
            }
            if (brake) open = Field(brake, "openAmount");
            if (highLift) flap = Field(highLift, "position");
            if (jets != null && jets.Length != 0 && jets[0])
            {
                jetThrust = Field(jets[0], "maxThrust");
                jetSpool = Field(jets[0], "thrustRatio");
            }
            if (blownWings != null && blownWings.Length != 0 && blownWings[0])
                aeroArea = Field(blownWings[0], "wingArea");
            if (massParts != null && massParts.Length > 0 && massParts[0])
            {
                mass = Field(massParts[0], "mass");
                body = Field(massParts[0], "rb");
            }
            if (aircraft)
            {
                remote = Field(aircraft, "<remoteSim>k__BackingField");
                aircraftAccel = Field(aircraft, "accel");
                controlInputs = Field(aircraft, "controlInputs");
                throttle = controlInputs?.FieldType.GetField("throttle", Fields);
                brakeInput = controlInputs?.FieldType.GetField("brake", Fields);
                pitchInput = controlInputs?.FieldType.GetField("pitch", Fields);
                rollInput = controlInputs?.FieldType.GetField("roll", Fields);
                yawInput = controlInputs?.FieldType.GetField("yaw", Fields);
            }
            IgnoreSelfHullCollisions();
            IgnoreCrewCollisions();
            HookUnitInitialize();
        }

        // Hangar selection preview: AircraftSelectionMenu.SpawnPreview spawns the aircraft with Unit.networked = false,
        // moves every collider to the ignore-collisions layer and splits jointed parts into separate rigidbodies on the
        // first frame. Hold that preview still on its settled-gear spawn pose instead of simulating it.
        FieldInfo networkedField;
        bool previewHeld;
        void FreezePreviewBodies()
        {
            foreach (var r in GetComponentsInChildren<Rigidbody>(true))
            {
                if (!r || r.isKinematic) continue;
                r.velocity = Vector3.zero; r.angularVelocity = Vector3.zero; r.isKinematic = true;
            }
            if (damageParts == null) return;
            for (int i = 0; i < damageParts.Length; i++)
            {
                var p = damageParts[i];
                if (!p || !p.TryGetComponent<Rigidbody>(out var r) || r.isKinematic) continue;
                r.velocity = Vector3.zero; r.angularVelocity = Vector3.zero; r.isKinematic = true;
            }
        }
        void HoldPreview()
        {
            if (previewHeld || !aircraft || !Application.isPlaying) return;
            if (networkedField == null) networkedField = Field(aircraft, "networked");
            // 1.2.1 code scan: read without boxing (this runs every physics step for the aircraft's whole life)
            if (networkedField == null || networkedField.FieldType != typeof(bool) || ReadFlag(networkedField, aircraft)) return;
            FreezePreviewBodies();
            previewHeld = true;
        }

        // 0.6.5: the held (kinematic) hangar preview settles on its springs like a simulated one, so it sags as the loadout
        // adds weight. Static compression per gear = load share x weight / spring rate (nose share from the centre of mass
        // between the nose and main wheels); the held aircraft is eased down and pitched until the native gear compressions
        // match, within limits in case the gear does not read the ground in the preview.
        public float previewSagRate = 4f, previewSinkLimit = .35f, previewPitchLimit = 3f;
        float previewSink, previewPitch, previewPivotZ;
        FieldInfo springField;
        public static Vector2 StaticCompression(float mass, float comZ, float noseZ, float mainZ, float noseSpring, float mainSpring)
        {
            float share = Mathf.Clamp01((comZ - mainZ) / (noseZ - mainZ));
            float weight = mass * 9.81f;
            return new Vector2(share * weight / Mathf.Max(1f, noseSpring), (1f - share) * weight / 2f / Mathf.Max(1f, mainSpring));
        }
        public bool PreviewLoad(out float total, out float comZ)
        {
            total = 0; comZ = 0;
            if (mass == null || massParts == null || massCenters == null) return false;
            float z = 0;
            for (int i = 0; i < massParts.Length; i++)
            {
                if (!massParts[i] || i >= massCenters.Length || !massCenters[i]) continue;
                float w = Read(mass, massParts[i]);
                total += w; z += transform.InverseTransformPoint(massCenters[i].position).z * w;
            }
            if (total < 100f) return false;
            comZ = z / total;
            return true;
        }
        public Vector2 PreviewTargets()
        {
            if (gears == null || gears.Length < 3 || !gears[2].station || !PreviewLoad(out float total, out float comZ)) return Vector2.zero;
            if (springField == null) springField = Field(gears[0].station, "springRate");
            float noseZ = transform.InverseTransformPoint(gears[2].nativeWheel.position).z;
            float mainZ = (transform.InverseTransformPoint(gears[0].nativeWheel.position).z + transform.InverseTransformPoint(gears[1].nativeWheel.position).z) / 2f;
            return StaticCompression(total, comZ, noseZ, mainZ, Read(springField, gears[2].station), Read(springField, gears[0].station));
        }
        void PreviewSettle(float dt)
        {
            if (compression == null || gears == null || gears.Length < 3) return;
            var target = PreviewTargets();
            if (target == Vector2.zero) return;
            float nose = Read(compression, gears[2].station);
            float main = (Read(compression, gears[0].station) + Read(compression, gears[1].station)) / 2f;
            float step = Mathf.Clamp01(previewSagRate * dt);
            float sink = Mathf.Clamp(previewSink + (target.y - main) * step, -previewSinkLimit, previewSinkLimit) - previewSink;
            float noseZ = transform.InverseTransformPoint(gears[2].nativeWheel.position).z;
            float mainZ = (transform.InverseTransformPoint(gears[0].nativeWheel.position).z + transform.InverseTransformPoint(gears[1].nativeWheel.position).z) / 2f;
            float wanted = Mathf.Atan2((target.x - nose) - (target.y - main), Mathf.Max(1f, noseZ - mainZ)) * Mathf.Rad2Deg * step;   // + = nose down
            float pitch = Mathf.Clamp(previewPitch + wanted, -previewPitchLimit, previewPitchLimit) - previewPitch;
            previewSink += sink; previewPitch += pitch; previewPivotZ = mainZ;
            if (deckGearHeld)
            {
                WriteFloat(compression, gears[0].station, Read(compression, gears[0].station) + sink); WriteFloat(compression, gears[1].station, Read(compression, gears[1].station) + sink);
                WriteFloat(compression, gears[2].station, nose + sink + Mathf.Tan(pitch * Mathf.Deg2Rad) * (noseZ - mainZ));
            }
            var pivot = transform.TransformPoint(new Vector3(0f, 0f, mainZ));
            transform.position -= transform.up * sink;
            transform.RotateAround(pivot, transform.right, pitch);
        }

        // 1.1.1 performance: every mass part's mass and detached flag, read once per physics step and shared by the mass
        // sync, the wing loads and the root-impact rating (each read them all again). Each user keeps its own membership
        // rule: the mass sync counts parts riding the root body, the other two every part still attached to the unit.
        public const float SimpleMassCentreInterval = .5f;
        float simpleTotalApplied = -1f, simpleCentreAt = -1f;
        Vector3 simpleCoMApplied;
        bool[] massOnRoot;
        float[] massNow;
        bool[] massGone;
        float massReadAt = -1f, massAttachedNow;
        int massReadFrame = -1;
        void ReadMasses()
        {
            int n = massParts.Length;
            if (massNow == null || massNow.Length != n) { massNow = new float[n]; massGone = new bool[n]; massReadFrame = -1; }
            if (Application.isPlaying && massReadAt == Time.fixedTime && massReadFrame == Time.frameCount) return;
            massReadAt = Time.fixedTime; massReadFrame = Time.frameCount;
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                var part = massParts[i];
                massGone[i] = !part || PartDetached(part);
                massNow[i] = part ? Read(mass, part) : 0f;
                if (part && !massGone[i]) total += massNow[i];
            }
            massAttachedNow = total;
        }

        void SyncAirframeMass(bool force)
        {
            if (mass == null || body == null || !aircraft || massParts == null || massParts.Length == 0 || !massParts[0] ||
                ReadFlag(remote, aircraft))
                return;
            if (aircraftSimplePhysics == null) aircraftSimplePhysics = Field(aircraft, "simplePhysics");
            bool isSimple = ReadFlag(aircraftSimplePhysics, aircraft);
            if (!isSimple && (lastSimplePhysics || force))
            {
                MarkOwnCollidersDirty();   // a new Complex Physics pass: bodies are rebuilt
                IgnoreSelfHullCollisions();
                IgnoreCrewCollisions();
                crewBodyConfigured = null;   // a new Complex Physics pass rebuilds the capsule body
                capsuleWeldBody = null;      // and its joints (1.0.1 weld stiffening is reapplied)
            }
            lastSimplePhysics = isSimple;

            var rb = ReadRef(body, massParts[0]) as Rigidbody;
            if (!rb) return;

            if (!isSimple)
            {
                // Complex Physics: root rb carries only the core AeroPart (dry core + core fuel + hardpoint stores).
                // The 28 outer hit hulls carry their own dry + fuel mass on their own jointed Rigidbodies.
                // Zero-mass parts in SetComplexPhysics() overwrite root rb.mass to 0 and ResetCenterOfMass(), so
                // immediately restore core mass, core CoM, and scaled core inertia tensor.
                float coreMass = Read(mass, massParts[0]);
                if (coreMass < 100f || massCenters == null || massCenters.Length == 0 || !massCenters[0]) return;
                Vector3 coreCoM = rb.transform.InverseTransformPoint(massCenters[0].position);
                if (!force && massReady && !massWasSimple && Mathf.Abs(rb.mass - coreMass) < .05f &&
                    (rb.centerOfMass - coreCoM).sqrMagnitude < 1e-4f)
                    return;
                float scale = Mathf.Max(.25f, coreMass / Mathf.Max(100f, coreDryMass));
                rb.mass = coreMass;
                rb.centerOfMass = coreCoM;
                rb.inertiaTensorRotation = Quaternion.identity;
                rb.inertiaTensor = new Vector3(54000f, 80000f, 31000f) * scale;
                massReady = true;
                massWasSimple = false;
                return;
            }

            // Simple Physics (> 10 km LOD): sum all attached massParts merged onto root rb.
            ReadMasses();
            if (massOnRoot == null || massOnRoot.Length != massParts.Length) massOnRoot = new bool[massParts.Length];
            float total = 0f;
            for (int i = 0; i < massParts.Length; i++)
            {
                bool counted = !massGone[i] && massCenters[i] && ReadRef(body, massParts[i]) as Rigidbody == rb;
                massOnRoot[i] = counted;
                if (counted) total += massNow[i];
            }
            if (total < 100f) return;
            // The centre is worked out again when the summed mass changes (fuel, stores, a part lost or re-bodied), when the
            // body's own values no longer match what was written, and every SimpleMassCentreInterval in case a part's
            // centre moved; between those the 30 transform reads per step are skipped.
            if (!force && massReady && massWasSimple && total == simpleTotalApplied && Time.fixedTime < simpleCentreAt &&
                Mathf.Abs(rb.mass - total) < .05f && (rb.centerOfMass - simpleCoMApplied).sqrMagnitude < 1e-4f)
                return;
            Vector3 moment = Vector3.zero;
            var rbTransform = rb.transform;
            for (int i = 0; i < massParts.Length; i++)
                if (massOnRoot[i]) moment += rbTransform.InverseTransformPoint(massCenters[i].position) * massNow[i];
            Vector3 targetCoM = moment / total;
            simpleTotalApplied = total; simpleCoMApplied = targetCoM; simpleCentreAt = Time.fixedTime + SimpleMassCentreInterval;
            if (!force && massReady && massWasSimple && Mathf.Abs(rb.mass - total) < .05f &&
                (rb.centerOfMass - targetCoM).sqrMagnitude < 1e-4f)
                return;
            rb.mass = total;
            rb.centerOfMass = targetCoM;
            rb.inertiaTensorRotation = Quaternion.identity;
            rb.inertiaTensor = new Vector3(218000f, 284000f, 94000f) * (total / 14806f);
            massReady = true;
            massWasSimple = true;
        }

        // 1.0.3 impact damage on the root body (pilot: belly contacts "killed" the aircraft). Native AeroPart.OnCollisionEnter
        // (0.34.6 IL) rates a contact as |impulse| / fixedDeltaTime / (rb.mass x 9.81) g against the part's own body, then
        // deals (g - threshold) x multiplier. In Complex Physics the root body carries only the core (about 3.6 t dry), but a
        // belly contact on it has to stop the whole jointed airframe (20-25 t), so the core and the parts riding the root read
        // several times the real g. Each part on the root body gets threshold x ratio and multiplier / ratio, ratio = attached
        // mass / root body mass, which rates the contact against the whole aircraft's weight: (g / ratio - threshold) x
        // multiplier. In Simple Physics the root carries everything and the ratio is 1. Parts on their own body, or
        // detached, keep their authored values. The core-impact mirror copies the corrected damage. Updated 4 times a second.
        public const float RootImpactInterval = .25f;
        Dictionary<Component, Vector2> impactBase;
        Dictionary<Component, float> impactRatioApplied;
        FieldInfo impactDamageField, impactThresholdField, impactMultiplierField, partRbField;
        float rootImpactClock;
        void ScaleRootImpactDamage()
        {
            rootImpactClock -= Time.fixedDeltaTime;
            if (rootImpactClock > 0f) return;
            rootImpactClock = RootImpactInterval;
            if (mass == null || massParts == null || massParts.Length == 0 || !massParts[0]) return;
            var root = GetComponent<Rigidbody>();
            if (!root || root.mass <= 0f) return;
            if (impactBase == null)
            {
                impactDamageField = Field(massParts[0], "impactDamage");
                partRbField = Field(massParts[0], "rb");
                var probe = impactDamageField?.GetValue(massParts[0]);
                if (probe == null || partRbField == null) { impactBase = new Dictionary<Component, Vector2>(); return; }
                impactThresholdField = probe.GetType().GetField("threshold", Fields);
                impactMultiplierField = probe.GetType().GetField("multiplier", Fields);
                impactBase = new Dictionary<Component, Vector2>();
                impactRatioApplied = new Dictionary<Component, float>();
                if (impactThresholdField == null || impactMultiplierField == null) return;
                foreach (var p in massParts.Concat(damageParts ?? Array.Empty<Component>()))
                {
                    if (!p || impactBase.ContainsKey(p)) continue;
                    var d = impactDamageField.GetValue(p);
                    if (d == null) continue;
                    impactBase[p] = new Vector2(Read(impactThresholdField, d), Read(impactMultiplierField, d));
                    impactRatioApplied[p] = 1f;
                }
            }
            if (impactBase.Count == 0) return;

            ReadMasses();
            float total = massAttachedNow;
            float ratio = Mathf.Max(1f, total / root.mass);
            foreach (var kv in impactBase)
            {
                var p = kv.Key;
                if (!p || kv.Value.x <= 0f) continue;   // a threshold of 0 or less switches native impact damage off
                bool onRoot = ReadRef(partRbField, p) as Rigidbody == root && !PartDetached(p);
                float r = onRoot ? ratio : 1f;
                if (Mathf.Abs(impactRatioApplied[p] - r) < .01f) continue;
                var d = impactDamageField.GetValue(p);
                if (d == null) continue;
                WriteFloat(impactThresholdField, d, kv.Value.x * r);
                WriteFloat(impactMultiplierField, d, kv.Value.y / r);
                impactRatioApplied[p] = r;
            }
        }

        // 0.11.15 Annex carrier elevator shift: retired in 1.2.1 (code scan). The Annex carrier left the spawn hangars in
        // 0.11.35 (land hangars only), so the runtime shift never fired; it still reflected on the spawning hangar for the
        // first second of every spawn. The constants stay for the retired editor sweep (SuperBuccaneerCarrier).
        public const string CarrierElevatorUnit = "AssaultCarrier1";
        public const float CarrierElevatorShiftAft = 1.0f;

        void FixedUpdate()
        {
            UpdateElevatorBlc();
            ApplyDamageToAerodynamics();
            HoldPreview();
            if (previewHeld) { FreezePreviewBodies(); UpdateCrewCapsule(); if (!PreviewAligning) PreviewSettle(Time.fixedDeltaTime); return; }
            UpdateSpawnHold();
            SyncAirframeMass(false);
            ScaleRootImpactDamage();
            UpdateCrewCapsule();
            UpdateCrewlessAirframe();
            UpdateGearDoors();
            UpdateNozzleLoss();
            UpdateEjectionClearance();
            UpdateWingLoads(Time.fixedDeltaTime);
            UpdateNegativeGLimit();
            TrackDebrisReference(Time.fixedDeltaTime);
            UpdateDebrisGuard();
        }

        // 1.3.5 spawn hold (users and pilot, game 0.35: at some Inverno airbases a hangar spawn tore the nose off (Baftan) or
        // broke the gear (Pathara); Kramenka was clean). The gear probe saw the bad spawns start with no floor under any wheel
        // (every gear ray hit nothing), the airframe pushed 12 cm up within one step and the radome section off at -1.7 HP,
        // and the floor found 0.53 m below the bump stops five steps later: the hangar's colliders were not there for the
        // first physics steps. So a ground spawn (authority copy, gear down, nearly still) holds every body of the aircraft
        // kinematic from its first physics step until all gear stations still attached have read ground for
        // SpawnHoldGroundSteps steps in a row, or SpawnHoldMaxSeconds have passed (then one fail-safe warning). Bodies the
        // physics-mode switch creates during the hold are held too; only the bodies this hold froze are released.
        public const float SpawnHoldMaxSeconds = 3f, SpawnHoldMaxSpeed = 2f;
        public const int SpawnHoldGroundSteps = 3;
        int spawnHoldState;   // 0 not decided, 1 holding, 2 done
        int spawnHoldGrounded, spawnRealignSteps;
        float spawnHoldUntil;
        readonly List<Rigidbody> spawnHeld = new List<Rigidbody>(48);

        // 1.3.5 spawn realign (pilot, Inverno shelters; gear probe v4, 2026-12-20). The hold alone did not help: on the bad
        // spawns the root body alone was moved between the spawn frame and the first physics step, while the sections (off
        // the root since the physics-mode switch) stayed on the correct spawn pose. Baftan: root 0.31 m right, 0.16 m down
        // and 0.35 m forward, into the shelter's front door (radome to 8.75 HP when the joints pulled it back). Pathara:
        // 0.36 m down, each main gear read 0.45 m of compression on its first step (limit 0.4) and all three legs broke.
        // What writes the root there is not known; other spawns show 0 to 5 cm. So each section's pose in the root's frame
        // is kept from Awake, and during the hold the root is put back on the pose its sections agree on. SpawnRealign
        // (its own component, run before every other script) does this ahead of LandingGear.FixedUpdate.
        public const float SpawnRealignMin = .005f, SpawnRealignMax = 2f, SpawnRealignAgree = .03f;
        Vector3[] spawnLocalPos;
        Quaternion[] spawnLocalRot;
        Vector3[] spawnImplied;
        Quaternion[] spawnImpliedRot;
        float[] spawnSort;
        bool spawnRealignWarned;
        float spawnHoldStepAt = -1f;
        internal bool SpawnHoldDone => spawnHoldState == 2;

        void CaptureSpawnPoses()
        {
            if (damageParts == null) return;
            spawnLocalPos = new Vector3[damageParts.Length];
            spawnLocalRot = new Quaternion[damageParts.Length];
            spawnImplied = new Vector3[damageParts.Length];
            spawnImpliedRot = new Quaternion[damageParts.Length];
            spawnSort = new float[damageParts.Length];
            var inverse = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < damageParts.Length; i++)
            {
                if (!damageParts[i]) continue;
                spawnLocalPos[i] = inverse * (damageParts[i].transform.position - transform.position);
                spawnLocalRot[i] = inverse * damageParts[i].transform.rotation;
            }
        }

        float SpawnMedian(int n, int axis)
        {
            for (int i = 0; i < n; i++) spawnSort[i] = spawnImplied[i][axis];
            Array.Sort(spawnSort, 0, n);
            return spawnSort[n / 2];
        }

        void RealignSpawnRoot()
        {
            if (spawnLocalPos == null || damageParts == null) return;
            if (!airframe) airframe = GetComponent<Rigidbody>();
            int n = 0;
            for (int i = 0; i < damageParts.Length; i++)
            {
                var p = damageParts[i];
                if (!p || p.transform == transform || p.transform.IsChildOf(transform)) continue;   // rides the root
                if (!p.TryGetComponent<Rigidbody>(out var r) || r == airframe) continue;
                spawnImpliedRot[n] = p.transform.rotation * Quaternion.Inverse(spawnLocalRot[i]);
                spawnImplied[n] = p.transform.position - spawnImpliedRot[n] * spawnLocalPos[i];
                n++;
            }
            if (n < 3) return;
            // the pose most sections agree on (median; a section that has moved since Awake, a flap, does not count)
            var pose = new Vector3(SpawnMedian(n, 0), SpawnMedian(n, 1), SpawnMedian(n, 2));
            int agree = 0, nearest = 0;
            for (int i = 0; i < n; i++)
            {
                float d = (spawnImplied[i] - pose).magnitude;
                if (d <= SpawnRealignAgree) agree++;
                if (d < (spawnImplied[nearest] - pose).magnitude) nearest = i;
            }
            if (agree < 3 || agree * 2 < n) return;   // sections not on one pose: not a fresh spawn
            var rotation = spawnImpliedRot[nearest];
            float off = (transform.position - pose).magnitude;
            if (off < SpawnRealignMin && Quaternion.Angle(transform.rotation, rotation) < .05f || off > SpawnRealignMax) return;
            transform.SetPositionAndRotation(pose, rotation);
            if (airframe) { airframe.position = pose; airframe.rotation = rotation; }
            if (spawnRealignWarned) return;
            spawnRealignWarned = true;
            Debug.LogWarning($"[Buccaneer] spawn: the airframe body was {off:0.00} m off its {n} sections; put back on their pose.");
        }

        // The spawn menu's preview has no authority, so the spawn hold never took it: at Borealis (Inverno; pilot, 2026-12-21: "no
        // landing gear in the spawn menu") the root was off its sections at the first physics step as in the Inverno spawns, the
        // wheels read over their limit and LandingGear broke all three. SpawnRealign calls this before LandingGear's step: the
        // preview is held and its root put back for its first PreviewRealignSteps; only then does it settle on its springs.
        public const int PreviewRealignSteps = 25;
        int previewSteps;
        bool PreviewAligning => previewHeld && previewSteps < PreviewRealignSteps;
        internal bool RealignPreview()
        {
            HoldPreview();
            if (!PreviewAligning) return false;
            previewSteps++; spawnHoldState = 2; FreezePreviewBodies();
            if (!CarryPreview()) RealignSpawnRoot();
            else if (previewOnShip && previewSteps == DeckGearSteps) HoldDeckGear();
            return true;
        }

        // The preview on a ship under way (pilot, 2026-12-21: "SB3 is drifting in annex carrier spawn preview. other planes dont"). The
        // game gives its preview the deck's speed and lets it ride on its wheels; ours is held kinematic, so the ship sailed out from
        // under it. Awake (the preview is created on the deck point the menu just hit) keeps the pose of the root and of every part in
        // the frame of the moving body under it; the held preview is put on that pose each frame and physics step (SpawnRealign, before
        // every other script), with its settling on top.
        // On land the frame is the game's Datum.origin, which moves with the floating origin (pilot, 2026-12-21: on land, at every airbase,
        // the plane "just slowly drifts away from main spot", the carrier immune): there the root used to be moved on from wherever it was
        // each step, so anything that shifted it stayed. Its LandingGear keeps running there, since nothing moves under it.
        const int DeckLayers = 1 << 6 | 1 << 11;       // PhysicsLayers.Statics, Ships: what the menu's own ray hits
        const int DeckGearSteps = 3;
        Transform previewDeck; bool previewOnShip; Vector3 deckPos; Quaternion deckRot; Transform[] deckParts; Vector3[] deckPartPos; Quaternion[] deckPartRot; bool deckGearHeld;
        void CaptureDeck()
        {
            if (!Physics.Raycast(transform.position + Vector3.up, Vector3.down, out var below, 6f, DeckLayers, QueryTriggerInteraction.Ignore)) return;
            var ship = below.rigidbody; previewOnShip = ship;
            previewDeck = ship ? ship.transform : aircraft ? aircraft.GetType().Assembly.GetType("Datum")?.GetProperty("origin", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null) as Transform : null;
            if (!previewDeck) return;
            Vector3 at = ship ? ship.position : previewDeck.position; var turned = ship ? ship.rotation : previewDeck.rotation;       // the body's own pose: its transform lags it between physics steps
            var frame = Quaternion.Inverse(turned); var own = Quaternion.Inverse(transform.rotation);
            deckPos = frame * (transform.position - at); deckRot = frame * transform.rotation;
            deckParts = (damageParts ?? new Component[0]).Concat(massParts ?? new Component[0]).Concat(new[] { crewCapsule }).Where(p => p && p.transform != transform)
                .Select(p => p.transform).Distinct().OrderBy(TransformDepth).ToArray();      // a parent before its children
            deckPartPos = deckParts.Select(p => own * (p.position - transform.position)).ToArray(); deckPartRot = deckParts.Select(p => own * p.rotation).ToArray();
        }
        internal bool CarryPreview()
        {
            if (!previewHeld || !previewDeck) return false;
            var deck = previewDeck; var rotation = deck.rotation * deckRot; var position = deck.position + deck.rotation * deckPos;
            Still(transform); transform.SetPositionAndRotation(position, rotation);
            transform.position -= transform.up * previewSink;
            transform.RotateAround(transform.TransformPoint(new Vector3(0f, 0f, previewPivotZ)), transform.right, previewPitch);
            for (int i = 0; i < deckParts.Length; i++)
            {
                var p = deckParts[i];
                if (!p || p.IsChildOf(transform)) continue;      // rides the root
                Still(p); p.SetPositionAndRotation(position + rotation * deckPartPos[i], rotation * deckPartRot[i]);
            }
            return true;
        }
        // an interpolated body would draw at its own old poses instead of the deck's
        static void Still(Transform t) { if (t.TryGetComponent<Rigidbody>(out var r) && r.interpolation != RigidbodyInterpolation.None) r.interpolation = RigidbodyInterpolation.None; }
        // Held bodies read as standing still in the world, so LandingGear would roll the wheels and their noise at the ship's speed. Once
        // it has read the deck, it is switched off; PreviewSettle carries its compression on.
        void HoldDeckGear()
        {
            if (gears == null || gears.Length < 3) return;
            deckGearHeld = true;
            foreach (var g in gears)
            {
                if (g == null || !(g.station is Behaviour station) || !station) continue;
                station.enabled = false;
                foreach (var name in new[] { "tireNoiseSound", "tireSkidSound" }) if (Field(station, name)?.GetValue(station) is AudioSource sound && sound) sound.Stop();
            }
        }

        internal void UpdateSpawnHold()
        {
            if (spawnHoldState == 2 || !Application.isPlaying || !aircraft) return;
            if (spawnHoldStepAt == Time.fixedTime) return;   // once a step: SpawnRealign calls it first, FixedUpdate after
            spawnHoldStepAt = Time.fixedTime;
            if (spawnHoldState == 0)
            {
                if (!airframe) airframe = GetComponent<Rigidbody>();
                bool authority = (ReadFlag(isServer, aircraft) || ReadFlag(hasAuthority, aircraft)) && !ReadFlag(remote, aircraft);
                bool still = airframe && airframe.velocity.magnitude < SpawnHoldMaxSpeed;
                bool gearDown = fold != null && compression != null && SpawnHoldStations() > 0 && Read(fold, FirstStation()) < .01f;
                // a ship under way carries the spawn with it: no hold, but the root goes back on its sections' pose for the first steps
                if (authority && !still && gearDown && spawnRealignSteps < SpawnHoldGroundSteps) { spawnRealignSteps++; RealignSpawnRoot(); return; }
                if (!authority || !still || !gearDown) { spawnHoldState = 2; return; }
                spawnHoldState = 1;
                spawnHoldUntil = Time.fixedTime + SpawnHoldMaxSeconds;
            }
            RealignSpawnRoot();
            int stations = SpawnHoldStations();
            int grounded = 0;
            for (int i = 0; i < gears.Length; i++)
                if (gears[i] != null && !gears[i].lost && gears[i].station && Read(compression, gears[i].station) > .001f) grounded++;
            spawnHoldGrounded = stations > 0 && grounded == stations ? spawnHoldGrounded + 1 : 0;
            if (spawnHoldGrounded >= SpawnHoldGroundSteps) { ReleaseSpawnHold(); return; }
            if (Time.fixedTime >= spawnHoldUntil)
            {
                ReleaseSpawnHold();
                Debug.LogWarning($"[Buccaneer] spawn hold: {grounded} of {stations} gear on the ground after {SpawnHoldMaxSeconds:0} s; released.");
                return;
            }
            HoldSpawnBody(airframe);
            if (damageParts != null)
                foreach (var p in damageParts) if (p && p.TryGetComponent<Rigidbody>(out var r)) HoldSpawnBody(r);
            if (massParts != null)
                foreach (var p in massParts) if (p && p.TryGetComponent<Rigidbody>(out var r)) HoldSpawnBody(r);
        }

        int SpawnHoldStations()
        {
            int n = 0;
            if (gears != null)
                for (int i = 0; i < gears.Length; i++) if (gears[i] != null && !gears[i].lost && gears[i].station) n++;
            return n;
        }

        Component FirstStation()
        {
            for (int i = 0; i < gears.Length; i++) if (gears[i] != null && !gears[i].lost && gears[i].station) return gears[i].station;
            return null;
        }

        void HoldSpawnBody(Rigidbody r)
        {
            if (!r || r.isKinematic) return;
            r.velocity = Vector3.zero;
            r.angularVelocity = Vector3.zero;
            r.isKinematic = true;
            spawnHeld.Add(r);
        }

        void ReleaseSpawnHold()
        {
            spawnHoldState = 2;
            foreach (var r in spawnHeld)
            {
                if (!r) continue;
                r.isKinematic = false;
                r.velocity = Vector3.zero;
                r.angularVelocity = Vector3.zero;
            }
            spawnHeld.Clear();
        }

        // 1.2.1 debris energy guard (pilot: crash pieces fly "ridiculously far/high compared to stock planes"). Our sections
        // are jointed to each other in closed loops (each tailplane to the fin and to the other tailplane, tensor joints),
        // and the editor crash probe (SuperBuccaneerDamage.CrashProbe) caught such a group coming loose with the PhysX solver
        // adding energy: the tail group left at up to 800 m/s and reached 1 km. It is chaotic (the same setup also ran
        // clean), so no joint rating removes it. For DebrisGuardSeconds after a section leaves, its body may move no faster
        // than DebrisSpeedMargin x the fastest the aircraft moved shortly before (decaying DebrisRefDecay m/s per s) and climb
        // no faster than the aircraft's recent climb + DebrisClimbMargin. A piece shot off in flight keeps its momentum; only
        // impossible launches are cut. Protective fail-safe; no logging.
        public const float DebrisGuardSeconds = 6f, DebrisSpeedMargin = 1.1f, DebrisClimbMargin = 20f, DebrisRefDecay = 20f, DebrisMinSpeedCap = 20f;
        float debrisRefSpeed, debrisRefClimb;
        readonly List<(Rigidbody body, float until, float speedCap, float climbCap)> debrisGuard = new List<(Rigidbody, float, float, float)>(8);

        void TrackDebrisReference(float dt)
        {
            if (!airframe) airframe = GetComponent<Rigidbody>();
            if (!airframe) return;
            var v = airframe.velocity;
            debrisRefSpeed = Mathf.Max(v.magnitude, debrisRefSpeed - DebrisRefDecay * dt);
            debrisRefClimb = Mathf.Max(v.y, debrisRefClimb - DebrisRefDecay * dt);
        }

        void GuardDebris(Rigidbody body)
        {
            if (!body || !Application.isPlaying) return;
            for (int i = 0; i < debrisGuard.Count; i++) if (debrisGuard[i].body == body) return;
            debrisGuard.Add((body, Time.fixedTime + DebrisGuardSeconds, Mathf.Max(debrisRefSpeed * DebrisSpeedMargin, DebrisMinSpeedCap),
                             Mathf.Max(debrisRefClimb, 0f) + DebrisClimbMargin));
        }

        void UpdateDebrisGuard()
        {
            for (int i = debrisGuard.Count - 1; i >= 0; i--)
            {
                var g = debrisGuard[i];
                if (!g.body || Time.fixedTime > g.until) { debrisGuard.RemoveAt(i); continue; }
                var v = g.body.velocity;
                var guarded = GuardVelocity(v, g.speedCap, g.climbCap);
                if (guarded != v) g.body.velocity = guarded;
            }
        }

        public static Vector3 GuardVelocity(Vector3 v, float speedCap, float climbCap)
        {
            if (v.y > climbCap) v.y = climbCap;
            float s = v.magnitude;
            return s > speedCap ? v * (speedCap / s) : v;
        }

        // ---------------------------------------------------------------- 0.11.18 wing structure and flex
        // The native wing lift acts on the core body (the lift AeroParts are massless), so the wing joints only ever carry the
        // sections' own inertia and can never fail from G. This models the bending at four stations (port root, port outer cut,
        // starboard root, starboard outer cut): lift outboard of the station (elliptic share of n x W / 2, capped by what the wing
        // can lift at this speed) minus the inertia of every section outboard of it (dry + fuel + pylon stores, the parts' native
        // mass). Above wingLimitRatio of the ultimate moment the station's hull takes overstress damage (native HP, so the
        // damage stages and the breakaway follow); at the ultimate it fails. The same root moment bends the outer wing visually.
        [SerializeField] Component[] wingStationParts;
        [SerializeField] float[] wingStationX, wingStationLiftFraction, wingStationLiftArm, wingStationUltimate;
        [SerializeField] Component[] wingLoadParts;
        [SerializeField] Transform[] wingLoadCenters;
        [SerializeField] int[] wingLoadStation;
        [SerializeField] Transform[] wingFlexSections;
        [SerializeField] Vector3[] wingFlexPivots, wingFlexAxes, wingFlexRestPositions;
        [SerializeField] Quaternion[] wingFlexRestRotations;
        [SerializeField] float[] wingFlexDegreesAtLimit;
        [SerializeField] int[] wingFlexStation;
        public float wingLimitRatio = 1f / 1.5f, wingNegativeStrength = .45f, wingDamageRate = .3f, wingStallSpeed = 62.5f;
        public float wingFailureHold = .1f, wingLoadLag = .12f, wingFlexLag = .08f;
        Transform[] wingFlexParents;
        int[] wingLoadMassIndex;
        float[] wingStationRatio, wingStationDamage, wingStationOverTime, wingFlexShown;
        bool[] wingStationFailed;
        Vector3 wingLoadVelocity; float wingLoadTime = -1f, wingLoadG = 1f;
        public float WingLoadFactor => wingLoadG;
        public float WingStationRatio(int station) => wingStationRatio != null && station >= 0 && station < wingStationRatio.Length ? wingStationRatio[station] : 0f;

        public void ConfigureWingLoads(Component[] stationParts, float[] stationX, float[] liftFraction, float[] liftArm, float[] ultimate,
                                       Component[] loadParts, Transform[] loadCenters, int[] loadStation)
        {
            wingStationParts = stationParts; wingStationX = stationX; wingStationLiftFraction = liftFraction; wingStationLiftArm = liftArm;
            wingStationUltimate = ultimate; wingLoadParts = loadParts; wingLoadCenters = loadCenters; wingLoadStation = loadStation;
        }

        public void ConfigureWingFlex(Transform[] sections, Vector3[] pivots, Vector3[] axes, float[] degreesAtLimit, int[] station)
        {
            wingFlexSections = sections; wingFlexPivots = pivots; wingFlexAxes = axes; wingFlexDegreesAtLimit = degreesAtLimit; wingFlexStation = station;
            wingFlexRestPositions = sections.Select(t => t.localPosition).ToArray();
            wingFlexRestRotations = sections.Select(t => t.localRotation).ToArray();
        }

        // Lift the wing actually makes: n x W x g, but never more than the wing can lift at this speed (1 g at the stall speed).
        public static float WingLift(float loadFactor, float mass, float speed, float stallSpeed)
        {
            float demand = loadFactor * mass * 9.81f;
            float available = mass * 9.81f * (speed * speed) / Mathf.Max(1f, stallSpeed * stallSpeed);
            return loadFactor >= 0f ? Mathf.Min(demand, available) : Mathf.Max(demand, -.6f * available);
        }

        // Bending moment at a station (N m, + = tips up): the side's lift share outboard of the station minus the inertia of the
        // outboard masses at their arms from the station.
        public static float WingStationMoment(float loadFactor, float sideLift, float liftFraction, float liftArm, float[] masses, float[] arms)
        {
            float moment = sideLift * liftFraction * liftArm;
            for (int i = 0; i < masses.Length; i++) moment -= loadFactor * 9.81f * masses[i] * arms[i];
            return moment;
        }

        float AttachedMass()
        {
            if (mass == null || massParts == null) return 0f;
            ReadMasses();   // shared with the mass sync within a physics step
            return massAttachedNow;
        }

        bool PartGone(Component part) => !part || PartDetached(part);
        // 0.35: UnitPart.detachedFromUnit is gone; see GameCompat.PartDetached.
        static bool PartDetached(Component part) => GameCompat.PartDetached(part);

        void UpdateWingLoads(float dt)
        {
            int count = wingStationParts?.Length ?? 0;
            if (count == 0 || wingStationUltimate == null || wingStationUltimate.Length != count || !aircraft || mass == null) return;
            if (wingStationRatio == null || wingStationRatio.Length != count)
            {
                wingStationRatio = new float[count]; wingStationDamage = new float[count];
                wingStationOverTime = new float[count]; wingStationFailed = new bool[count];
                Debug.Log($"[Buccaneer] wing structure: {count} stations bound (ultimate {string.Join(" / ", wingStationUltimate.Select(u => (u / 1e6f).ToString("F2")))} MN m), " +
                          $"{wingFlexSections?.Length ?? 0} flex sections, {wingLoadParts?.Length ?? 0} load parts.");
            }
            if (!airframe) airframe = GetComponent<Rigidbody>();
            if (!airframe || airframe.isKinematic || dt <= 0f) { wingLoadTime = -1f; return; }
            // Load factor from the core body's own velocity change (physics steps, 0.12 s lag), not the cockpit's spiky native
            // acceleration.
            var velocity = airframe.velocity;
            if (wingLoadTime < 0f) { wingLoadVelocity = velocity; wingLoadTime = Time.fixedTime; return; }
            float step = Time.fixedTime - wingLoadTime;
            if (step <= 0f) return;
            var accelG = (velocity - wingLoadVelocity) / (9.81f * step);
            wingLoadVelocity = velocity; wingLoadTime = Time.fixedTime;
            float n = LoadFactor(accelG, Physics.gravity, transform.up);
            if (float.IsNaN(n) || float.IsInfinity(n) || Mathf.Abs(n) > 40f) return;
            wingLoadG = Mathf.Lerp(wingLoadG, n, 1f - Mathf.Exp(-step / Mathf.Max(.01f, wingLoadLag)));

            bool canDamage = (ReadFlag(isServer, aircraft) || ReadFlag(hasAuthority, aircraft)) && !ReadFlag(remote, aircraft) && !previewHeld;
            // 1.1.1 performance: on a copy that can never deal the overstress damage (a remote aircraft), the station
            // ratios only bend the wing visually, so they are worked out only while a camera can see that. The load factor
            // above keeps running, so the bend is right from the first frame the aircraft is seen again.
            if (!canDamage && !visualNear) return;
            float total = AttachedMass();
            if (total < 1000f) return;
            float sideLift = .5f * WingLift(wingLoadG, total, velocity.magnitude, wingStallSpeed);
            int loads = wingLoadParts?.Length ?? 0;
            if (wingLoadMassIndex == null || wingLoadMassIndex.Length != loads)
            {
                // Where a load part is also a mass part, its mass and detached flag come from this step's shared read.
                wingLoadMassIndex = new int[loads];
                for (int j = 0; j < loads; j++) wingLoadMassIndex[j] = Array.IndexOf(massParts, wingLoadParts[j]);
            }
            for (int k = 0; k < count; k++)
            {
                var stationPart = wingStationParts[k];
                if (PartGone(stationPart)) { wingStationRatio[k] = 0f; continue; }
                float moment = sideLift * wingStationLiftFraction[k] * wingStationLiftArm[k];
                for (int j = 0; j < loads; j++)
                {
                    if (wingLoadStation[j] != k || !wingLoadCenters[j]) continue;
                    int m = wingLoadMassIndex[j];
                    if (m >= 0 ? massGone[m] : PartGone(wingLoadParts[j])) continue;
                    float arm = Mathf.Abs(transform.InverseTransformPoint(wingLoadCenters[j].position).x) - wingStationX[k];
                    moment -= wingLoadG * 9.81f * (m >= 0 ? massNow[m] : Read(mass, wingLoadParts[j])) * arm;
                }
                float ultimate = wingStationUltimate[k] * (moment >= 0f ? 1f : wingNegativeStrength);
                float ratio = moment / Mathf.Max(1f, ultimate);
                wingStationRatio[k] = moment >= 0f ? ratio : -ratio;
                float over = (Mathf.Abs(ratio) - wingLimitRatio) / (1f - wingLimitRatio);
                if (!canDamage || wingStationFailed[k]) continue;
                if (over > 0f && wingDamageRate > 0f)
                {
                    // 0.11.19 (pilot: stock aircraft have no G damage, so keep it gentle): a flat wingDamageRate HP/s anywhere
                    // between limit and ultimate load (was cubic, 1-29 HP/s). The ultimate failure is unchanged.
                    // 0.11.35: the rate is 0 (overstress damage removed, pilot), so this block is skipped.
                    wingStationDamage[k] += wingDamageRate * step;
                }
                wingStationOverTime[k] = Mathf.Abs(ratio) >= 1f ? wingStationOverTime[k] + step : 0f;
                if (wingStationOverTime[k] >= wingFailureHold)
                {
                    wingStationFailed[k] = true;
                    ApplyStructuralDamage(stationPart, 1000f);
                    wingStationDamage[k] = 0f;
                }
                else if (wingStationDamage[k] >= .5f)
                {
                    ApplyStructuralDamage(stationPart, wingStationDamage[k]);
                    wingStationDamage[k] = 0f;
                }
            }
        }

        // 1.0.1: the load factors at which the weakest attached station reaches its ultimate, for the current mass and speed
        // (the same moment model as UpdateWingLoads, evaluated at +1 G; linear in G while lift is not speed-capped). The
        // pilot's -3.5 G test snapped both wings at -3.7 / -3.8 G (27 t, full load), inside the -4.3 G first estimated.
        public bool WingCapacityG(out float positive, out float negative)
        {
            positive = float.PositiveInfinity; negative = float.NegativeInfinity;
            int count = wingStationParts?.Length ?? 0;
            if (count == 0 || wingStationUltimate == null || wingStationUltimate.Length != count || mass == null) return false;
            float total = AttachedMass();
            if (total < 1000f) return false;
            if (!airframe) airframe = GetComponent<Rigidbody>();
            float speed = airframe ? Mathf.Max(airframe.velocity.magnitude, 200f) : 200f;
            float sideLift = .5f * WingLift(1f, total, speed, wingStallSpeed);
            bool any = false;
            for (int k = 0; k < count; k++)
            {
                if (PartGone(wingStationParts[k])) continue;
                float moment = sideLift * wingStationLiftFraction[k] * wingStationLiftArm[k];
                for (int j = 0; j < (wingLoadParts?.Length ?? 0); j++)
                {
                    if (wingLoadStation[j] != k || PartGone(wingLoadParts[j]) || !wingLoadCenters[j]) continue;
                    float arm = Mathf.Abs(transform.InverseTransformPoint(wingLoadCenters[j].position).x) - wingStationX[k];
                    moment -= 9.81f * Read(mass, wingLoadParts[j]) * arm;
                }
                if (moment <= 0f) continue;
                positive = Mathf.Min(positive, wingStationUltimate[k] / moment);
                negative = Mathf.Max(negative, -wingStationUltimate[k] * wingNegativeStrength / moment);
                any = true;
            }
            return any;
        }

        // Impact damage ignores armour (UnitPart.TakeDamage / Aircraft.Damage), as the core-impact mirror uses it.
        void ApplyStructuralDamage(Component part, float amount)
        {
            if (takeDamageMethod == null && clientDamageMethod == null) return;
            try
            {
                bool server = isServer != null && isServer.GetValue(aircraft, null) is bool s && s;
                if (server && takeDamageMethod != null)
                    takeDamageMethod.Invoke(part, new object[] { 0f, 0f, 1f, 0f, amount, persistentIdNone });
                else if (clientDamageMethod != null && damageInfoType != null && sectionId != null)
                    clientDamageMethod.Invoke(aircraft, new object[] { sectionId.GetValue(part), Activator.CreateInstance(damageInfoType, new object[] { 0f, 0f, 0f, amount }) });
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] wing structural damage failed: " + e.Message); }
        }

        // Visual flex: each outer section and tip turns about its cut (pivot and chordwise axis in its parent's space) by its
        // angle at limit load x (root moment / limit moment). A section that has broken away is left to the breakaway code.
        public void PoseWingFlex(int side, float limitFraction)
        {
            if (wingFlexSections == null || wingFlexRestPositions == null) return;
            if (wingFlexParents == null || wingFlexParents.Length != wingFlexSections.Length)
                wingFlexParents = wingFlexSections.Select(t => t ? t.parent : null).ToArray();
            for (int i = 0; i < wingFlexSections.Length; i++)
            {
                var t = wingFlexSections[i];
                if (!t || wingFlexStation[i] != side || t.parent != wingFlexParents[i]) continue;
                var turn = Quaternion.AngleAxis(wingFlexDegreesAtLimit[i] * limitFraction, wingFlexAxes[i]);
                t.localRotation = turn * wingFlexRestRotations[i];
                t.localPosition = wingFlexPivots[i] + turn * (wingFlexRestPositions[i] - wingFlexPivots[i]);
            }
        }

        void UpdateWingFlex(float dt)
        {
            if (wingFlexSections == null || wingFlexStation == null) return;
            int stations = wingStationParts?.Length ?? 0;
            if (wingFlexShown == null || wingFlexShown.Length != stations) wingFlexShown = new float[stations];
            for (int k = 0; k < stations; k++)
            {
                if (!wingFlexStation.Contains(k)) continue;
                float target = PartGone(wingStationParts[k]) || wingStationRatio == null ? 0f
                    : Mathf.Clamp(wingStationRatio[k] / wingLimitRatio * (wingStationRatio[k] >= 0f ? 1f : wingNegativeStrength), -1.5f, 1.6f);
                wingFlexShown[k] = Mathf.Lerp(wingFlexShown[k], target, dt > 0f ? 1f - Mathf.Exp(-dt / wingFlexLag) : 1f);
                PoseWingFlex(k, wingFlexShown[k]);
            }
        }

        // 0.5.6: drooped ailerons act as outboard plain flaps. The game treats each aileron as a separate plate whose
        // angle of attack includes its full tilt; it peaks at 16 deg, so the old 8 deg aero droop was already past stall at
        // rotation. Model the camber gain as a small tilt plus extra area (like the native flap's deployedArea); the
        // visible panel droops further. Estimates until flown.
        public float aileronDroopVisual = 20f, aileronDroopAero = 4f, aileronDroopAreaGain = .4f;
        [SerializeField] Component[] aileronParts;
        [SerializeField] float[] aileronBaseAreas;
        float highLiftNow;
        public void ConfigureAileronDroop(Component[] parts, float baseArea)
        {
            aileronParts = parts; aileronBaseAreas = parts.Select(_ => baseArea).ToArray();
        }

        // ---------------------------------------------------------------- 0.9.0 boundary layer control (BLC)
        // Buccaneer-style blowing. HP-compressor bleed from both Speys feeds one cross-connected manifold (an engine failure
        // halves the pressure on both sides, no asymmetry). The valves open with the flap/droop schedule, which the native
        // HighLiftDevice runs from airspeed (fully out below 73 m/s, in above 106 m/s); duct pressure follows engine RPM, so
        // full blowing needs high RPM on the approach (the airbrake balances the drag). blowing = flap x pressure drives:
        //   wing leading-edge blowing : fixed-wing lift/airfoil-drag area x (1 + blcWingGain x blowing)
        //   blown flaps               : native deployed-area factor (deployedArea, 1.35) + blcFlapGain x blowing
        //   blown drooped ailerons    : area x (1 + aileronDroopAreaGain x flap + blcAileronGain x blowing)
        //   tailplane leading-edge slot: fixed-tailplane lift normal tilted by -blcTailIncidence x blowing (more download)
        //   bleed                     : each engine's dry maxThrust x (1 - blcBleedThrustLoss x valve x pressure)
        // The game's lift is CL x q x wingArea x wingEffectiveness and its airfoil drag CD x q x wingArea x wingEffectiveness,
        // so area is the lever (effectiveness above 1 would turn the parasite term into thrust). Estimates until flown.
        public bool blcEnabled = true;
        public float blcRpmOnset = .60f, blcRpmFull = .88f;      // engine RPM / max RPM (idle is 1000/3000 = .33)
        public float blcValveOnset = .05f, blcValveFull = .25f;  // flap position at which the valves start / are fully open
        public float blcResponse = 3f;                           // 1/s, duct pressure response to RPM
        public float blcWingGain = .30f, blcFlapGain = .45f, blcAileronGain = .25f, blcTailIncidence = 2f, blcBleedThrustLoss = .10f;
        public float blcElevatorGain = .10f;
        [NonSerialized] public float blcValve, blcPressure, blcBlowing;
        [SerializeField] Transform blcTailNormal;
        [SerializeField] Quaternion blcTailNormalRest;
        [SerializeField] Component[] blownElevators;
        [SerializeField] float elevatorBaseArea;
        Component[] highLiftDevices;
        FieldInfo hlDeployed, hlRetracted, hlFactor;
        // 2026-12-18 stock-style lift (SuperBuccaneerStockAero): the fixed wing's lift sits on the wing sections, one base area
        // each (share x wingAreaPerSide); empty means every blown wing part takes wingAreaPerSide (the old one-part wing).
        [SerializeField] float[] blownWingBaseAreas;
        public void ConfigureBlownWings(Component[] wings, float[] baseAreas)
        {
            blownWings = wings;
            blownWingBaseAreas = baseAreas;
        }

        public void ConfigureBlc(Transform tailNormal, Component[] elevators, float area)
        {
            blcTailNormal = tailNormal;
            blcTailNormalRest = tailNormal ? tailNormal.localRotation : Quaternion.identity;
            blownElevators = elevators;
            elevatorBaseArea = area;
        }

        void UpdateElevatorBlc()
        {
            float area = elevatorBaseArea * (1f + blcElevatorGain * blcBlowing);
            foreach (var elevator in blownElevators ?? Array.Empty<Component>())
                if (elevator) WriteFloat(aeroArea, elevator, area);
        }
        public static float BlcPressureFromRpm(float rpmFraction, float onset, float full) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(onset, full, rpmFraction));
        public static float BlcValve(float flapAmount, float onset, float full) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(onset, full, flapAmount));

        // Target pressure from the engines (mean of each engine's contribution: a dead engine adds nothing).
        float BlcTargetPressure()
        {
            if (jets == null || jets.Length == 0 || engineRpm == null || engineMaxRpm == null) return 0f;
            float sum = 0f; int n = 0;
            foreach (var jet in jets)
            {
                if (!jet) continue;
                float rpm = Mathf.Max(0f, Read(engineRpm, jet)), max = Mathf.Max(1f, Read(engineMaxRpm, jet, 1f));
                sum += BlcPressureFromRpm(rpm / max, blcRpmOnset, blcRpmFull); n++;
            }
            return n == 0 ? 0f : sum / jets.Length;
        }

        void ApplyDryThrust(int index)
        {
            if (!jets[index] || jetThrust == null) return;
            float damage = nozzleFactor == null ? 1f : nozzleFactor[index];
            float bleed = 1f - blcBleedThrustLoss * blcValve * blcPressure;
            WriteFloat(jetThrust, jets[index], dryThrust * damage * bleed);
        }

        void UpdateBlc(float flapAmount, float deltaTime)
        {
            blcValve = blcEnabled ? BlcValve(flapAmount, blcValveOnset, blcValveFull) : 0f;
            float target = blcValve > 0f ? BlcTargetPressure() : 0f;
            blcPressure = deltaTime > 0f ? Mathf.MoveTowards(blcPressure, target, blcResponse * deltaTime) : target;
            blcBlowing = Mathf.Clamp01(flapAmount) * blcPressure * (blcValve > 0f ? 1f : 0f);
            for (int w = 0; w < (blownWings?.Length ?? 0); w++)
            {
                var wing = blownWings[w];
                // 2026-12-18 stock-style lift: each wing's area is spread over its three sections, so each carries its own base.
                float wingBase = blownWingBaseAreas != null && w < blownWingBaseAreas.Length ? blownWingBaseAreas[w] : wingAreaPerSide;
                if (wing) WriteFloat(aeroArea, wing, wingBase * (1f + blcWingGain * blcBlowing));
            }
            for (int i = 0; i < (jets?.Length ?? 0); i++) ApplyDryThrust(i);
            if (highLiftDevices == null)
            {
                var type = highLift ? highLift.GetType() : null;
                highLiftDevices = type != null ? GetComponentsInChildren(type, true).Cast<Component>().ToArray() : Array.Empty<Component>();
                if (highLiftDevices.Length > 0)
                {
                    hlDeployed = Field(highLiftDevices[0], "partAreaDeployed");
                    hlRetracted = Field(highLiftDevices[0], "partAreaRetracted");
                    hlFactor = Field(highLiftDevices[0], "deployedArea");
                }
            }
            foreach (var device in highLiftDevices)
            {
                if (!device || hlDeployed == null || hlRetracted == null) continue;
                float clean = Read(hlRetracted, device);
                if (clean <= 0f) continue;   // the device's Start has not run yet
                WriteFloat(hlDeployed, device, clean * (Read(hlFactor, device, 1.35f) + blcFlapGain * blcBlowing));
            }
            if (blcTailNormal) blcTailNormal.localRotation = blcTailNormalRest * Quaternion.AngleAxis(-blcTailIncidence * blcBlowing, Vector3.right);
        }

        // 0.11.29 runway flap hold (pilot, 2026-11-29). Native HighLiftDevice.FixedUpdate targets
        // 1 - max(0, speed - speedDeployed) / (speedRetracted - speedDeployed) and moves at most 1 per second, so it starts pulling
        // the flaps (and with them the BLC valves) at 73 m/s, below the 76-94 m/s at which the nose comes up. While any wheel
        // carries weight (compression > 15 mm) below speedRetracted, flaps and blowing are held fully out; after liftoff the hold
        // fades over RunwayFlapRelease seconds. A hold h turns the native target into Lerp(scheduled, 1, h) by widening the window:
        // speedRetracted' = speedDeployed + (speedRetracted - speedDeployed) / (1 - h).
        public const float RunwayFlapRelease = 8f;
        [NonSerialized] public float runwayFlapHold;
        float[] hlNativeDeployed, hlNativeRetracted;
        FieldInfo hlSpeedDeployed, hlSpeedRetracted, unitSpeed;
        public static float HoldRetractedSpeed(float deployed, float retracted, float hold) =>
            hold >= .999f ? 1e6f : deployed + (retracted - deployed) / (1f - Mathf.Clamp01(hold));
        void UpdateRunwayFlaps(float flapAmount, float deltaTime)
        {
            if (!Application.isPlaying || highLiftDevices == null || highLiftDevices.Length == 0 || !highLiftDevices[0]) return;
            if (hlNativeDeployed == null)
            {
                hlSpeedDeployed = Field(highLiftDevices[0], "speedDeployed");
                hlSpeedRetracted = Field(highLiftDevices[0], "speedRetracted");
                if (hlSpeedDeployed == null || hlSpeedRetracted == null) { highLiftDevices = Array.Empty<Component>(); return; }
                hlNativeDeployed = highLiftDevices.Select(d => Read(hlSpeedDeployed, d)).ToArray();
                hlNativeRetracted = highLiftDevices.Select(d => Read(hlSpeedRetracted, d)).ToArray();
                unitSpeed = aircraft ? FieldOf(aircraft.GetType(), "speed") : null;
            }
            bool weightOnWheels = false;
            foreach (var gear in gears ?? Array.Empty<Gear>())
                weightOnWheels |= gear != null && !gear.lost && gear.station && Read(compression, gear.station) > .015f;
            float speed = Read(unitSpeed, aircraft);
            bool hold = weightOnWheels && speed < hlNativeRetracted[0];
            runwayFlapHold = hold ? 1f : Mathf.MoveTowards(runwayFlapHold, 0f, deltaTime / RunwayFlapRelease);
            for (int i = 0; i < highLiftDevices.Length; i++)
                if (highLiftDevices[i]) WriteFloat(hlSpeedRetracted, highLiftDevices[i], HoldRetractedSpeed(hlNativeDeployed[i], hlNativeRetracted[i], runwayFlapHold));
        }

        // ---------------------------------------------------------------- 0.9.0 (Blender v.22) cockpit lamps
        // Each lamp is a thin emissive quad over its unlit lens; lit = renderer enabled (as the stock CockpitWarningLights does).
        //   FLAPS : flap position above lampFlapsOn
        //   BLC   : blowing above lampBlcOn
        //   HOOK  : the stock tail hook is down (TailHook.deployed or deployedAmount; the game lowers it itself 30-120 m above
        //           the ground, below 100 m/s and descending). The hook store is spawned after Awake, so it is looked up once a second.
        //   BRAKE : tail airbrake open above lampBrakeOn
        //   ENG FIRE L/R (Turbojet on engine_L / engine_R): steady once the game has called that engine's fire, i.e. once it has
        //           failed (operable false). The game's engine fire is Turbojet.KillEngine (condition 0 or a critical part
        //           detached): it plays the warning audio and posts the engine's failureMessage ("LEFT/RIGHT ENGINE FIRE") to the
        //           damage indicator. 1.0.3 (pilot: "ENG FIRE light should also only go off when the game triggers engine fire,
        //           its currently going off if ANY engine dmg happens"): damage alone (condition below 1) no longer flashes it.
        //           Turbojet.engineFire is never set or read by the game (0.34.6 IL), so it is not read. A lamp stays dark
        //           until its engine has been seen running, so an uninitialised engine (hangar preview) does not light it.
        // The gear lever needs no code: "gearLever slide" is a track of the gear clip that Pose samples (down at 0, up at 90 of 120).
        // Aircraft.SetCockpitRenderers switches every cockpitRenderers entry on in the cockpit view and off outside it, so the lamps
        // and the missile-warning row are kept out of that list; they follow lampHost (the dash, which is in it) instead: dark
        // whenever the dash is hidden.
        [SerializeField] Renderer lampFlaps, lampBlc, lampHook, lampBrake, lampFireL, lampFireR, lampHost;
        [SerializeField] Renderer[] lampFollowers;
        [SerializeField] Component jetLeft, jetRight;
        public float lampFlapsOn = .05f, lampBlcOn = .5f, lampBrakeOn = .05f, lampHookOn = .05f, lampFlashHz = 2f;
        // lampFlashHz is unused since 1.0.3 and lampHookOn since 1.2.1 (both kept: serialized fields)
        FieldInfo jetOperable;
        bool fireArmedL, fireArmedR;
        public void ConfigureLamps(Renderer flaps, Renderer blc, Renderer hook, Renderer brakeLamp, Renderer fireL, Renderer fireR, Component left, Component right,
                                   Renderer host, Renderer[] followers)
        {
            lampFlaps = flaps; lampBlc = blc; lampHook = hook; lampBrake = brakeLamp; lampFireL = fireL; lampFireR = fireR;
            jetLeft = left; jetRight = right; lampHost = host; lampFollowers = followers;
        }
        static void Show(Renderer r, bool on) { if (r && r.enabled != on) r.enabled = on; }
        // HOOK (1.3.6, pilot, 2026-12-22: "add a HOOK light to the right of BRAKE"): lit while the tail hook is down. lampHook is the older lamp, RWR since 1.3.2
        [SerializeField] Renderer lampTailHook;
        HookAssist hookAssist;
        public void ConfigureTailHookLamp(Renderer lamp) => lampTailHook = lamp;
        // The AOA indexer on the windscreen frame shows what the game's own HUD indexer (0.35 AoAIndexer) shows (pilot, 2026-12-22: "can we change ours
        // to match what the values outputted there are?"): green on top = slow, yellow = on speed, red at the bottom = fast; lit unless the gear is
        // locked up, 1 m up or more, at 70 % throttle or less. e = (angle of attack - target) / range: slow over 1/3, fast under -1/3, on speed within 2/3.
        // 0.35 has two HUDs with an indexer each and different angles: the flat one (AoAIndexer on AircraftParameters.HUDExtras, 9 / 3 degrees on the
        // FS-12's, ours) and the physical one (PhysicalAoAIndexer on physicalHUDExtras, 7 / 3.5 on every aircraft). The lamps use the angles of the HUD
        // that is up (HUDModeManager.CurrentMode, which the player can switch in flight).
        [SerializeField] Renderer lampAoaFast, lampAoaOnSpeed, lampAoaSlow;
        public const float AoaTarget = 9f, AoaRange = 3f, AoaPhysicalTarget = 7f, AoaPhysicalRange = 3.5f, AoaMostThrottle = .7f, AoaLeastHeight = 1f;
        public const int GearLockedUp = 1;     // LandingGear.GearState.LockedRetracted
        public static bool AoaIndexerOn(int gearState, float height, float throttle) => gearState != GearLockedUp && height >= AoaLeastHeight && throttle <= AoaMostThrottle;
        public const int HudPhysical = 1;      // HUDMode.Physical3D
        float aoaTarget = AoaTarget, aoaRange = AoaRange, aoaPhysicalTarget = AoaPhysicalTarget, aoaPhysicalRange = AoaPhysicalRange;
        bool aoaBound;
        FieldInfo aoaGearState, aoaHeight, aoaCockpit, aoaBody, aoaHudManager, aoaHudMode;
        public void ConfigureAoaLamps(Renderer fast, Renderer onSpeed, Renderer slow)
        {
            lampAoaFast = fast; lampAoaOnSpeed = onSpeed; lampAoaSlow = slow;
        }
        public static void AoaIndexerBands(float aoaDeg, float target, float range, out bool fast, out bool onSpeed, out bool slow)
        {
            float e = (aoaDeg - target) / range;
            fast = e < -.3333f; onSpeed = Mathf.Abs(e) < .666667f; slow = e > .3333f;
        }
        void BindAoaIndexer()
        {
            aoaBound = true;
            var t = aircraft.GetType();
            aoaGearState = FieldOf(t, "gearState"); aoaHeight = FieldOf(t, "radarAlt"); aoaCockpit = FieldOf(t, "cockpit");
            if (aoaCockpit != null) aoaBody = FieldOf(aoaCockpit.FieldType, "rb");
            var manager = Type.GetType("NuclearOption.PhysicalHUD.HUDModeManager, Assembly-CSharp");
            if (manager != null)
            {
                aoaHudManager = manager.BaseType?.GetField("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                aoaHudMode = FieldOf(manager, "<CurrentMode>k__BackingField");
            }
            try
            {
                var parameters = t.GetMethod("GetAircraftParameters", Fields, null, Type.EmptyTypes, null)?.Invoke(aircraft, null);
                if (parameters == null) return;
                ReadAoaAngles(parameters, "HUDExtras", "AoAIndexer", "AoARange", ref aoaTarget, ref aoaRange);
                ReadAoaAngles(parameters, "physicalHUDExtras", "NuclearOption.PhysicalHUD.PhysicalAoAIndexer", "aoaRange", ref aoaPhysicalTarget, ref aoaPhysicalRange);
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] AOA indexer keeps the stock angles: " + e.Message); }
        }
        static void ReadAoaAngles(object parameters, string extrasField, string indexerType, string rangeField, ref float target, ref float range)
        {
            var hud = FieldOf(parameters.GetType(), extrasField)?.GetValue(parameters) as GameObject;
            var type = Type.GetType(indexerType + ", Assembly-CSharp"); var indexer = hud && type != null ? hud.GetComponentInChildren(type, true) : null;
            if (!indexer) return;
            float t = Read(FieldOf(type, "targetAoA"), indexer), r = Read(FieldOf(type, rangeField), indexer);
            if (r > .01f) { target = t; range = r; }
        }
        bool PhysicalHudUp() => ReadRef(aoaHudManager, null) is UnityEngine.Object manager && manager && FastRead.Int(aoaHudMode, manager, 0) == HudPhysical;
        void UpdateAoaIndexer(bool live)
        {
            if (!lampAoaFast && !lampAoaOnSpeed && !lampAoaSlow) return;
            bool fast = false, onSpeed = false, slow = false;
            if (live && !previewHeld && aircraft)
            {
                if (!aoaBound) BindAoaIndexer();
                var inputs = ReadRef(controlInputs, aircraft);
                if (aoaGearState != null && aoaHeight != null && aoaBody != null && inputs != null &&
                    AoaIndexerOn(FastRead.Int(aoaGearState, aircraft, GearLockedUp), Read(aoaHeight, aircraft), Read(throttle, inputs, 1f)) &&
                    ReadRef(aoaCockpit, aircraft) is Component cockpit && cockpit && ReadRef(aoaBody, cockpit) is Rigidbody body && body)
                {
                    Vector3 v = cockpit.transform.InverseTransformDirection(body.velocity);
                    bool physical = PhysicalHudUp();
                    AoaIndexerBands(Mathf.Atan2(v.y, v.z) * -Mathf.Rad2Deg, physical ? aoaPhysicalTarget : aoaTarget, physical ? aoaPhysicalRange : aoaRange, out fast, out onSpeed, out slow);
                }
            }
            Show(lampAoaFast, fast); Show(lampAoaOnSpeed, onSpeed); Show(lampAoaSlow, slow);
        }

        // 0.11.8 (Blender v.30) accelerometer on the starboard coaming: the needle shows the normal load factor (G along the
        // aircraft's up axis, +1 in level flight), -3 to +9 G. The game's Aircraft.gForce is the magnitude of the kinematic
        // acceleration (0 in level flight, unsigned), so the reading is built from Aircraft.accel instead (cockpit rigidbody
        // velocity change per FixedUpdate, in g, without gravity): n = dot(accel - gravity / 9.81, up). The needle turns about
        // gMeterAxis (its parent's dial normal) by gMeterDegreesPerG per G from its exported 1 G pose, with a short lag
        // (gMeterLag seconds) like a damped instrument.
        [SerializeField] Transform gMeterNeedle;
        [SerializeField] Quaternion gMeterRest = Quaternion.identity;
        [SerializeField] Vector3 gMeterAxis = Vector3.forward;
        public float gMeterDegreesPerG = 23f, gMeterMin = -3f, gMeterMax = 9f, gMeterLag = .12f;
        FieldInfo aircraftAccel;
        float gMeterShown = 1f;
        public float IndicatedG => gMeterShown;
        public void ConfigureAccelerometer(Transform needle, Vector3 axisInParent, float degreesPerG)
        {
            gMeterNeedle = needle; gMeterRest = needle ? needle.localRotation : Quaternion.identity;
            gMeterAxis = axisInParent.normalized; gMeterDegreesPerG = degreesPerG;
        }
        public static float LoadFactor(Vector3 accelG, Vector3 gravity, Vector3 up) => Vector3.Dot(accelG - gravity / 9.81f, up);
        public void PoseAccelerometer(float g)
        {
            if (!gMeterNeedle) return;
            float shown = Mathf.Clamp(g, gMeterMin, gMeterMax);
            gMeterNeedle.localRotation = Quaternion.AngleAxis(gMeterDegreesPerG * (shown - 1f), gMeterAxis) * gMeterRest;
        }
        // 1.1.1 performance: called only in this aircraft's cockpit view; "snap" (the frame the view is entered) shows the
        // present load at once.
        void UpdateAccelerometer(float deltaTime, bool snap = false)
        {
            if (!gMeterNeedle || !aircraft) return;
            if (debrisBodies.Count != 0 && !gMeterNeedle.IsChildOf(transform)) return;
            if (aircraftAccel == null) aircraftAccel = Field(aircraft, "accel");
            float target = 1f;
            if (FastRead.Value(aircraftAccel, aircraft, out Vector3 accel)) target = LoadFactor(accel, Physics.gravity, transform.up);
            if (float.IsNaN(target) || float.IsInfinity(target)) target = 1f;
            gMeterShown = snap ? target : Mathf.Lerp(gMeterShown, target, gMeterLag > 0f ? 1f - Mathf.Exp(-deltaTime / gMeterLag) : 1f);
            PoseAccelerometer(gMeterShown);
        }

        // 0.9.1 cockpit flood light (the dash sits under the coaming and fuselage, mostly in shadow): a small shadowless point light
        // that is on whenever the dash is shown.
        [SerializeField] Light cockpitFlood;
        public void ConfigureFlood(Light flood) { cockpitFlood = flood; floodDayIntensity = flood ? flood.intensity : 0f; }

        // 0.11.29 night flood. The game's ExposureController sets URP ColorAdjustments.postExposure every 0.1 s to
        // LerpUnclamped(maxExposure, minExposure, LevelInfo.GetAmbientLight() / lightSensitivity) (CameraStateManager fields):
        // minExposure in daylight, maxExposure at night, so a light of fixed intensity shows 2^(EV - minExposure) times brighter
        // at night. The flood cancels that gain and fades to a dim amber glow (the stock COIN's intlight1 colour):
        //   darkness  = InverseLerp(minExposure, maxExposure, EV)
        //   intensity = day x 2^-(EV - minExposure) x Lerp(1, FloodNightLevel, darkness)
        // If the exposure cannot be read the flood keeps its daytime intensity.
        // 0.11.34: .12 -> .096 with the brighter daytime flood (SuperBuccaneerReview.FloodIntensity .3 -> .375), so full night is unchanged.
        //
        // 0.11.35 (pilot: the cockpit is still dark in daytime). The 0.11.29 model was wrong: the game never reaches minExposure
        // (-5 EV) in daylight. Its target is 0.5 - 5.5 x ambient / lightSensitivity, and the 0.11.34 flights logged -0.6 to 0 EV
        // on daytime spawns, so darkness read 0.8-1.0 and the flood ran at 0.1-1.3 % of its daytime intensity all day. Day and
        // night now come from the sun's elevation (LevelInfo.sun), the exposure is only logged, and the night level is a plain
        // share of the daytime intensity:
        //   darkness = InverseLerp(SunDayElevation, SunNightElevation, sun elevation)   (0 above +8 deg, 1 below -4 deg)
        //   flood    = floodDayIntensity x Lerp(1, FloodNightLevel, darkness)            (dim amber at night)
        //   fill     = fillDayIntensity x (1 - darkness)                                  (daylight only)
        // The fill is a second shadowless point light in the middle of the cockpit on the flood's rendering layer, so the side
        // consoles, throttles and stick (outside the flood's cone) are lit too. If the sun cannot be read, both keep daytime.
        public const float FloodNightLevel = .06f, FloodUpdateInterval = .1f, SunDayElevation = 8f, SunNightElevation = -4f;
        public static readonly Color FloodDayColor = new Color(1f, .93f, .82f), FloodNightColor = new Color(.84f, .65f, .40f);
        [SerializeField] float floodDayIntensity;
        [SerializeField] Light cockpitFill;
        [SerializeField] float fillDayIntensity;
        public void ConfigureFill(Light fill) { cockpitFill = fill; fillDayIntensity = fill ? fill.intensity : 0f; }
        float floodClock = -1f, levelSearchClock = -1f;
        static bool levelLookupDone;
        static FieldInfo levelSun;
        static Type levelInfoType;
        UnityEngine.Object levelInfo;
        public static float FloodDarkness(float sunElevation) => Mathf.InverseLerp(SunDayElevation, SunNightElevation, sunElevation);
        public static float FloodGain(float darkness) => Mathf.Lerp(1f, FloodNightLevel, Mathf.Clamp01(darkness));
        public static float FillGain(float darkness) => 1f - Mathf.Clamp01(darkness);
        bool ReadSunElevation(out float elevation)
        {
            elevation = 0f;
            if (!aircraft) return false;
            if (!levelLookupDone)
            {
                levelLookupDone = true;
                try
                {
                    levelInfoType = aircraft.GetType().Assembly.GetType("LevelInfo", false);
                    levelSun = levelInfoType?.GetField("sun", Fields);
                }
                catch (Exception) { levelSun = null; }
            }
            if (levelSun == null) return false;
            if (!levelInfo && Time.time >= levelSearchClock)
            {
                levelSearchClock = Time.time + 2f;
                levelInfo = FindObjectOfType(levelInfoType);
            }
            var sun = levelInfo ? levelSun.GetValue(levelInfo) as Light : null;
            if (!sun) return false;
            elevation = Mathf.Asin(Mathf.Clamp(-sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            return true;
        }
        void UpdateFlood(bool live)
        {
            if (!cockpitFlood) return;
            if (cockpitFlood.enabled != live) cockpitFlood.enabled = live;
            bool fillLive = live && cockpitFill;
            if (cockpitFill && cockpitFill.enabled != fillLive) cockpitFill.enabled = fillLive;
            if (!live || !Application.isPlaying || Time.time < floodClock) return;
            floodClock = Time.time + FloodUpdateInterval;
            float day = floodDayIntensity > 0f ? floodDayIntensity : cockpitFlood.intensity;
            float fillDay = cockpitFill ? (fillDayIntensity > 0f ? fillDayIntensity : cockpitFill.intensity) : 0f;
            if (!ReadSunElevation(out float elevation))
            {
                cockpitFlood.intensity = day; cockpitFlood.color = FloodDayColor;
                if (cockpitFill) cockpitFill.intensity = fillDay;
                return;
            }
            float darkness = FloodDarkness(elevation);
            float gain = FloodGain(darkness), fillGain = FillGain(darkness);
            cockpitFlood.intensity = day * gain;
            cockpitFlood.color = Color.Lerp(FloodDayColor, FloodNightColor, darkness);
            if (cockpitFill) cockpitFill.intensity = fillDay * fillGain;
        }

        // 0.9.1 throttle levers: Cockpit.Throttle.Animate turns each pivot throttle x range in Update; this LateUpdate overrides it with a
        // longer travel and an afterburner gate. Dry power runs 0 -> throttleMil (0.88, full dry thrust: Turbojet.throttleRemap) over
        // throttleMilDegrees, the lever holds at MIL up to throttleAfterburnerStart (0.90, where JetNozzle afterburners start), then the
        // afterburner range (0.90 -> 1) adds throttleAfterburnerDegrees. The v.22 grips clear the dash up to about 98 deg.
        [SerializeField] Transform[] throttlePivots;
        public float throttleMil = .88f, throttleAfterburnerStart = .9f, throttleMilDegrees = 60f, throttleAfterburnerDegrees = 20f;
        public void ConfigureThrottleLevers(Transform[] pivots) { throttlePivots = pivots; }
        // 1.1.1 (Blender v.78, Cockpit v.21, pilot): the levers are sliders. With throttleSlideMil > 0 each pivot slides from its
        // rest position along throttleSlideAxis (a unit vector in the pivot's parent space) instead of turning: throttleSlideMil
        // metres to MIL, held to throttleAfterburnerStart, then throttleSlideAfterburner more through the afterburner, so the grip
        // crosses the console's amber reheat mark where the afterburners light. Native Cockpit.Throttle is set to neither rotate
        // nor move (SuperBuccaneerSync.ConfigureControls), so nothing fights the slide.
        [SerializeField] Vector3[] throttleRestPositions;
        [SerializeField] Vector3 throttleSlideAxis;
        public float throttleSlideMil, throttleSlideAfterburner;
        public void ConfigureThrottleSlide(Vector3 axisInParent, float milMetres, float afterburnerMetres)
        {
            throttleRestPositions = new Vector3[throttlePivots.Length];
            for (int i = 0; i < throttlePivots.Length; i++) throttleRestPositions[i] = throttlePivots[i].localPosition;
            throttleSlideAxis = axisInParent.normalized; throttleSlideMil = milMetres; throttleSlideAfterburner = afterburnerMetres;
        }
        public static float ThrottleLeverAngle(float throttle, float mil, float abStart, float milDegrees, float abDegrees)
        {
            throttle = Mathf.Clamp01(throttle);
            if (throttle <= mil) return milDegrees * throttle / Mathf.Max(mil, 1e-4f);
            if (throttle <= abStart) return milDegrees;
            return milDegrees + abDegrees * (throttle - abStart) / Mathf.Max(1f - abStart, 1e-4f);
        }
        public void AnimateThrottleLevers(float throttle)
        {
            if (throttlePivots == null) return;
            if (throttleSlideMil > 0f && throttleRestPositions != null && throttleRestPositions.Length == throttlePivots.Length)
            {
                float d = ThrottleLeverAngle(throttle, throttleMil, throttleAfterburnerStart, throttleSlideMil, throttleSlideAfterburner);
                for (int i = 0; i < throttlePivots.Length; i++)
                    if (throttlePivots[i]) { throttlePivots[i].localPosition = throttleRestPositions[i] + throttleSlideAxis * d; throttlePivots[i].localRotation = Quaternion.identity; }
                return;
            }
            float angle = ThrottleLeverAngle(throttle, throttleMil, throttleAfterburnerStart, throttleMilDegrees, throttleAfterburnerDegrees);
            foreach (var pivot in throttlePivots) if (pivot) pivot.localEulerAngles = new Vector3(angle, 0f, 0f);
        }
        bool FireLamp(Component jet, ref bool armed)
        {
            if (!jet) return false;
            if (jetOperable == null) jetOperable = Field(jet, "operable");
            bool running = ReadFlag(jetOperable, jet);
            if (running) armed = true;
            return armed && !running;
        }
        // 1.0.3: lampHost (the dash) is in cockpitRenderers, which Aircraft.SetCockpitRenderers switches on only in this
        // aircraft's own cockpit view; AI, remote aircraft and the hangar preview never have it on.
        internal bool CockpitViewed => Application.isPlaying && lampHost && lampHost.enabled;

        // RWR (ported from SB-10 Evictor, replacing the unused HOOK lamp): hooks Aircraft.onRadarWarning.
        // Passive grey ping: quick blink (0.2 s); yellow detected ping: steady amber (1.0 s); red target lock:
        // flashes bright red at 4 Hz and loops the synthesized 1200 Hz / 8 Hz pulsed RWR lock tone on SoundManager.RadarWarningMixer
        // for the local pilot only, dropping as soon as Unit.CheckIsTarget(aircraft) reports false.
        public float rwrBlink = .2f, rwrDetected = 1f, rwrFlashHz = 4f, rwrTargetHold = 2.5f, rwrLockCheck = .25f;
        public float rwrToneHz = 1200f, rwrTonePulses = 8f, rwrToneDuty = .55f, rwrToneVolume = .35f;
        Delegate rwrHandler;
        FieldInfo rwrField, rwrIsTarget, rwrDetectedField, rwrEmitter;
        float rwrBlinkUntil = -1f, rwrDetectedUntil = -1f, rwrTargetUntil = -1f, rwrNextCheck;
        readonly Dictionary<object, float> rwrLastTarget = new Dictionary<object, float>();
        readonly Dictionary<object, float> rwrLocks = new Dictionary<object, float>();
        readonly List<object> rwrDrop = new List<object>();
        MethodInfo rwrCheckIsTarget, rwrIsLocal;
        AudioSource rwrSource;
        bool rwrLooked;
        MaterialPropertyBlock rwrMpb;
        static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int PropColor = Shader.PropertyToID("_Color");
        static readonly int PropEmissionColor = Shader.PropertyToID("_EmissionColor");

        static FieldInfo FindFieldUp(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Fields);
                if (f != null) return f;
            }
            return null;
        }

        void InitRwr()
        {
            if (rwrHandler != null || !aircraft) return;
            try
            {
                var ev = FindFieldUp(aircraft.GetType(), "onRadarWarning");
                if (ev != null && ev.FieldType.IsGenericType)
                {
                    var arg = System.Linq.Expressions.Expression.Parameter(ev.FieldType.GetGenericArguments()[0], "w");
                    var call = System.Linq.Expressions.Expression.Call(
                        System.Linq.Expressions.Expression.Constant(this),
                        typeof(Systems).GetMethod(nameof(RadarPing), Fields),
                        System.Linq.Expressions.Expression.Convert(arg, typeof(object)));
                    var handler = System.Linq.Expressions.Expression.Lambda(ev.FieldType, call, arg).Compile();
                    ev.SetValue(aircraft, Delegate.Combine(ev.GetValue(aircraft) as Delegate, handler));
                    rwrHandler = handler; rwrField = ev;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] Could not hook Aircraft.onRadarWarning: " + e.Message); }
        }

        void UnhookRwr()
        {
            if (rwrHandler != null && rwrField != null && aircraft)
            {
                try { rwrField.SetValue(aircraft, Delegate.Remove(rwrField.GetValue(aircraft) as Delegate, rwrHandler)); } catch { }
                rwrHandler = null;
            }
            if (rwrSource && rwrSource.isPlaying) rwrSource.Stop();
        }

        void RadarPing(object w)
        {
            float now = Time.time;
            rwrBlinkUntil = Mathf.Max(rwrBlinkUntil, now + rwrBlink);
            if (w == null) return;
            if (rwrIsTarget == null)
            {
                var wt = w.GetType();
                rwrIsTarget = wt.GetField("isTarget", Fields);
                rwrDetectedField = wt.GetField("detected", Fields);
                rwrEmitter = wt.GetField("emitter", Fields);
            }
            if (rwrDetectedField?.GetValue(w) is bool d && d)
            {
                rwrDetectedUntil = Mathf.Max(rwrDetectedUntil, now + rwrDetected);
                rwrBlinkUntil = Mathf.Max(rwrBlinkUntil, now + rwrDetected);
            }
            if (!(rwrIsTarget?.GetValue(w) is bool t) || !t) return;
            var em = rwrEmitter?.GetValue(w) ?? this;
            float hold = rwrTargetHold;
            if (rwrLastTarget.TryGetValue(em, out var last) && now - last < 10f) hold = Mathf.Max(hold, (now - last) * 1.5f);
            rwrLastTarget[em] = now;
            rwrLocks[em] = now + hold;
            rwrTargetUntil = Mathf.Max(rwrTargetUntil, now + hold);
        }

        void UpdateRwrLocks()
        {
            if (rwrLocks.Count == 0 || Time.time < rwrNextCheck) return;
            rwrNextCheck = Time.time + rwrLockCheck;
            rwrDrop.Clear();
            float until = -1f;
            foreach (var kv in rwrLocks)
            {
                bool keep = Time.time < kv.Value;
                if (keep && kv.Key is Component c)
                {
                    if (!c) keep = false;
                    else
                    {
                        if (rwrCheckIsTarget == null || !rwrCheckIsTarget.DeclaringType.IsInstanceOfType(c))
                            rwrCheckIsTarget = c.GetType().GetMethod("CheckIsTarget", Fields, null, new[] { aircraft.GetType().BaseType ?? aircraft.GetType() }, null)
                                               ?? c.GetType().GetMethods(Fields).FirstOrDefault(m => m.Name == "CheckIsTarget" && m.GetParameters().Length == 1);
                        try { if (rwrCheckIsTarget != null && rwrCheckIsTarget.Invoke(c, new object[] { aircraft }) is bool still && !still) keep = false; }
                        catch { }
                    }
                }
                if (keep) until = Mathf.Max(until, kv.Value); else rwrDrop.Add(kv.Key);
            }
            foreach (var k in rwrDrop) rwrLocks.Remove(k);
            rwrTargetUntil = rwrLocks.Count > 0 ? until : Mathf.Min(rwrTargetUntil, Time.time);
        }

        // Every SB-3 hears of its own locks; only the player's sounds, so only that one builds the source, and all share one clip.
        static AudioClip rwrClip; bool rwrLocal; float rwrLocalNext;
        void UpdateRwrTone()
        {
            bool locked = Application.isPlaying && aircraft && Time.time < rwrTargetUntil;
            if (!locked) { if (rwrSource && rwrSource.isPlaying) rwrSource.Stop(); return; }
            var asm = aircraft.GetType().Assembly;
            const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            if (!rwrLooked)
            {
                rwrLooked = true;
                rwrIsLocal = asm.GetType("GameManager")?.GetMethods(StaticAny).FirstOrDefault(m => m.Name == "IsLocalAircraft" && m.GetParameters().Length == 1);
            }
            if (rwrIsLocal == null) return;
            if (Time.time >= rwrLocalNext)
            {
                rwrLocalNext = Time.time + .25f;
                try { rwrLocal = rwrIsLocal.Invoke(null, new object[] { aircraft }) is bool b && b; }
                catch { rwrLocal = false; }
            }
            if (!rwrLocal) { if (rwrSource && rwrSource.isPlaying) rwrSource.Stop(); return; }
            if (!rwrSource)
            {
                rwrSource = gameObject.AddComponent<AudioSource>();
                if (!rwrClip) rwrClip = CreateRwrLockTone();
                rwrSource.clip = rwrClip;
                rwrSource.loop = true;
                rwrSource.playOnAwake = false;
                rwrSource.spatialBlend = 0f;
                rwrSource.volume = rwrToneVolume;
                var sm = asm.GetType("SoundManager");
                if (sm != null)
                    foreach (var f in sm.GetFields(StaticAny))
                        if (sm.IsAssignableFrom(f.FieldType) && f.GetValue(null) is UnityEngine.Object smi && smi)
                        {
                            if (FindFieldUp(sm, "RadarWarningMixer")?.GetValue(smi) is UnityEngine.Audio.AudioMixerGroup g)
                                rwrSource.outputAudioMixerGroup = g;
                            break;
                        }
            }
            if (!rwrSource.isPlaying) rwrSource.Play();
        }

        AudioClip CreateRwrLockTone()
        {
            const int rate = 44100;
            int period = Mathf.Max(1, Mathf.RoundToInt(rate / rwrTonePulses));
            int on = Mathf.RoundToInt(period * rwrToneDuty);
            var data = new float[period];
            float ramp = rate * .004f;   // 4 ms edges, no clicks
            for (int i = 0; i < on; i++)
            {
                float env = Mathf.Min(1f, Mathf.Min(i, on - 1 - i) / ramp);
                float ph = 2f * Mathf.PI * rwrToneHz * i / rate;
                data[i] = env * (.8f * Mathf.Sin(ph) + .2f * Mathf.Sin(3f * ph));
            }
            var clip = AudioClip.Create("SB3 RWR lock", period, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void UpdateRwr(bool live)
        {
            if (Application.isPlaying)
            {
                UpdateRwrLocks();
                UpdateRwrTone();
            }
            if (!lampHook) return;
            if (!live) { Show(lampHook, false); return; }
            float now = Time.time;
            bool locked = now < rwrTargetUntil;
            bool detected = now < rwrDetectedUntil;
            bool ping = now < rwrBlinkUntil;
            bool on = locked ? (Mathf.FloorToInt(now * rwrFlashHz * 2f) % 2 == 0) : ping;
            Show(lampHook, on);
            if (on)
            {
                if (rwrMpb == null) rwrMpb = new MaterialPropertyBlock();
                Color col = locked ? new Color(1f, .14f, .06f) : detected ? new Color(1f, .64f, .06f) : new Color(.92f, .86f, .68f);
                float em = locked ? 3.2f : detected ? 2.5f : 1.9f;
                rwrMpb.SetColor(PropBaseColor, col);
                rwrMpb.SetColor(PropColor, col);
                rwrMpb.SetColor(PropEmissionColor, col * em);
                lampHook.SetPropertyBlock(rwrMpb);
            }
        }

        // ---------------------------------------------------------------- 2026-12-17 0.35 boot-up (docs/sb3-boot-sequence-design.md)
        // The stock BootHandler on our tac screen runs the boot (ignition off until the first throttle input, boot text, screens
        // pulse on). The SB-3's own instruments follow the same state: game BootHandler.IsBooting (set in its Start once a boot
        // runs, cleared when the sequence ends) and Aircraft.Ignition. Cold: strip, lamps and bay screen dark. The first
        // BootLampTestSeconds after the ignition comes on: lamp test (every lamp and LED cell lit). Then dark until the boot ends.
        public const float BootLampTestSeconds = 1f;
        const int BootReady = 0, BootCold = 1, BootLampTest = 2, BootStarting = 3;
        static FieldInfo bootingField; static bool bootingBound;
        FieldInfo ignitionField; bool ignitionSeen; float ignitionAt = -1f; int lastBootPhase;

        int BootPhase()
        {
            if (!Application.isPlaying || !aircraft) return BootReady;
            if (!bootingBound)
            {
                bootingBound = true;
                bootingField = Type.GetType("BootHandler, Assembly-CSharp", false)?.GetField("IsBooting", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (bootingField == null || !(bootingField.GetValue(null) is bool booting) || !booting) { bootStarted = bootOffSeen = false; bootSeenAt = missedSince = -1f; return BootReady; }
            ignitionField = ignitionField ?? FieldOf(aircraft.GetType(), "Ignition");
            bool ignition = ignitionField != null && ignitionField.GetValue(aircraft) is bool on && on;
            if (bootSeenAt < 0f) bootSeenAt = Time.time;
            if (!ignition) { bootOffSeen = true; if (!bootStarted) StartMissedThrottle(); ignitionSeen = false; return BootCold; }
            // on a server someone else runs, the ignition the boot has just switched off still reads on until the server answers
            if (!bootOffSeen && Time.time - bootSeenAt < BootOffWait) return BootCold;
            bootStarted = true; missedSince = -1f;
            if (!ignitionSeen) { ignitionSeen = true; ignitionAt = Time.time; }
            return Time.time - ignitionAt < BootLampTestSeconds ? BootLampTest : BootStarting;
        }

        // Spawning with the throttle already above zero: the game raises PilotPlayerState.OnFirstThrottleUse once, at the first
        // reading above zero, and never repeats it. The stock BootHandler listens from its Start; a reading in the spawn frame
        // before that goes to nobody and the boot waits forever. That state is unmistakable: booting, the pilot's latch
        // (hasUsedThrottle) set, and the ignition never on since the boot began (OnThrottleInit turns it on at once). Then the
        // handler's own OnThrottleInit is called, as the event would have. Never again once the ignition has been on, so an engine
        // switched off during the boot stays off. A client sees the ignition come on only after the server's answer, so there the
        // state must hold for MissedHold: a second call would switch the engines off again.
        const float BootOffWait = 3f, MissedHold = 2f; bool bootOffSeen; float bootSeenAt = -1f, missedSince = -1f;
        bool bootStarted; float missedThrottleNext; Component bootHandler; FieldInfo bootPilotField, throttleLatchField;
        void StartMissedThrottle()
        {
            if (Time.time < missedThrottleNext) return;
            missedThrottleNext = Time.time + .25f;
            try
            {
                if (!bootHandler) bootHandler = FindObjectOfType(bootingField.DeclaringType) as Component;
                if (!bootHandler) return;
                bootPilotField = bootPilotField ?? Field(bootHandler, "pilotState");
                var state = bootPilotField?.GetValue(bootHandler); if (state == null) return;
                throttleLatchField = throttleLatchField ?? FieldOf(state.GetType(), "hasUsedThrottle");
                if (!(throttleLatchField?.GetValue(state) is bool used) || !used) { missedSince = -1f; return; }
                if (missedSince < 0f) missedSince = Time.time;
                if (!ReadFlag(isServer, aircraft) && Time.time - missedSince < MissedHold) return;
                bootStarted = true;
                bootHandler.GetType().GetMethod("OnThrottleInit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(bootHandler, new object[] { false });
            }
            catch (Exception e) { bootStarted = true; Debug.LogWarning("[Buccaneer] throttle start: " + e.Message); }
        }
        // For the idle screens' start-up (BootTerminal): seconds since the ignition came on, negative while cold, NaN when no boot runs.
        internal float BootSeconds { get { int p = BootPhase(); return p == BootReady ? float.NaN : p == BootCold ? -1f : Time.time - ignitionAt; } }
        // For the lower screens (SuperBuccaneerLowerScreens.cs).
        internal float AirbrakeOpen { get; private set; }
        internal float SeaAltitude => transform.position.y - LocalSeaY();
        internal const int LegDown = 0, LegMoving = 1, LegUp = 2, LegLost = 3;
        internal int GearLeg(int i)
        {
            var g = gears != null && i < gears.Length ? gears[i] : null;
            if (g == null || g.lost || !g.station) return LegLost;
            float up = Read(fold, g.station); return up <= .005f ? LegDown : up >= .995f ? LegUp : LegMoving;
        }

        // The phase for this frame; on the way back to ready the overhead strip and bay screen are redrawn at once.
        int UpdateBootPhase()
        {
            int phase = BootPhase();
            if (phase == BootReady && lastBootPhase != BootReady) { overheadViewed = false; overheadNext = 0f; bayScreenNext = 0f; }
            lastBootPhase = phase;
            return phase;
        }

        // Lamp test: every digit cell shows 8 and every text cell 8 (the text atlas has its own index for it); else all blank.
        void ShowBootCells(bool lit)
        {
            int textEight = LedTextChars.IndexOf('8');
            foreach (var cells in new[] { ledFlares, ledLaserOn, ledLaserAvail, ledWeaponQty, bayScreenQty })
                if (cells != null) foreach (var r in cells) SetLedCell(r, lit ? 8 : LedBlank, false);
            foreach (var cells in new[] { ledWeaponName, bayScreenName })
                if (cells != null) foreach (var r in cells) SetLedCell(r, lit ? textEight : 0, true);
            SetLedCell(ledLaserSlash, lit ? LedSlash : LedBlank, false);
        }

        void UpdateLamps(float flapAmount, float airbrake)
        {
            bool live = Application.isPlaying && (!lampHost || lampHost.enabled);
            UpdateFlood(live);
            if (lampHost && !lampHost.enabled)
                foreach (var r in lampFollowers ?? Array.Empty<Renderer>()) Show(r, false);
            int boot = live ? UpdateBootPhase() : BootReady;
            if (boot != BootReady)
            {
                bool test = boot == BootLampTest;
                foreach (var lamp in new[] { lampFlaps, lampBlc, lampBrake, lampFireL, lampFireR, lampHook, lampTailHook, lampAoaFast, lampAoaOnSpeed, lampAoaSlow }) Show(lamp, test);
                ShowBootCells(test);
                if (powerNeedle) powerNeedle.localRotation = powerNeedleRest * Quaternion.AngleAxis((test ? .5f : -.5f) * 2f * powerNeedleSweep, powerNeedleAxis);
                return;
            }
            Show(lampFlaps, live && flapAmount > lampFlapsOn);
            Show(lampBlc, live && blcBlowing > lampBlcOn);
            Show(lampBrake, live && airbrake > lampBrakeOn);
            Show(lampTailHook, live && hookAssist && hookAssist.Down);
            UpdateRwr(live);
            Show(lampFireL, live && FireLamp(jetLeft, ref fireArmedL));
            Show(lampFireR, live && FireLamp(jetRight, ref fireArmedR));
            UpdateAoaIndexer(live);
        }

        // 1.0.3 performance: SampleAnimation rebinds and writes every curve of a clip over the whole model, and it ran for the
        // gear, airbrake and bay clips every frame on every SB-3 (AI included). In flight these tracks sit still, so the
        // runtime samples a clip only when its time has changed. The gear loop adds the suspension slide (and, on a nose gear
        // without a steer node, the steering yaw) on top of the clip pose of gear_*_unsprung and axle_*; those poses are
        // captured after each gear sample and put back on frames that skip it, so the offsets never accumulate. No native
        // component writes a clip-driven transform (LandingGear moves Fold state, Axle and Wheel spin; BayDoor its driver).
        // Pose (public, used by the editor) still samples every call.
        float sampledGear = float.NaN, sampledBrake = float.NaN, sampledBay = float.NaN;
        [NonSerialized] Vector3[] gearClipSuspension;
        [NonSerialized] Quaternion[] gearClipAxle;
        FieldInfo aileronAreaField;

        public void Pose(float retraction, float airbrake, float highLiftAmount)
        {
            SampleTracks(retraction, airbrake, true);
            PoseHighLift(highLiftAmount);
        }

        void SampleTracks(float retraction, float airbrake, bool force)
        {
            retraction = Mathf.Clamp01(retraction); airbrake = Mathf.Clamp01(airbrake);
            if (model && gearTrack && (force || retraction != sampledGear))
            {
                gearTrack.SampleAnimation(model, gearTrack.length * retraction);
                sampledGear = retraction;
                CaptureGearClipPose();
            }
            else RestoreGearClipPose();
            if (model && brakeTrack && (force || airbrake != sampledBrake))
            {
                brakeTrack.SampleAnimation(model, brakeTrack.length * airbrake);
                sampledBrake = airbrake;
            }
        }

        bool GearClipPoseLive(Gear g) =>
            g != null && !g.lost && g.suspension && g.visibleWheel && g.visibleWheel.parent &&
            (debrisBodies.Count == 0 || (g.suspension.IsChildOf(transform) && g.visibleWheel.IsChildOf(transform)));

        void CaptureGearClipPose()
        {
            int n = gears?.Length ?? 0;
            if (gearClipSuspension == null || gearClipSuspension.Length != n) { gearClipSuspension = new Vector3[n]; gearClipAxle = new Quaternion[n]; }
            for (int i = 0; i < n; i++)
            {
                var g = gears[i];
                if (!GearClipPoseLive(g)) continue;
                gearClipSuspension[i] = g.suspension.localPosition;
                gearClipAxle[i] = g.visibleWheel.parent.localRotation;
            }
        }

        void RestoreGearClipPose()
        {
            if (gearClipSuspension == null || gears == null || gearClipSuspension.Length != gears.Length) return;
            for (int i = 0; i < gears.Length; i++)
            {
                var g = gears[i];
                if (!GearClipPoseLive(g)) continue;
                if (g.suspensionInClip) g.suspension.localPosition = gearClipSuspension[i];
                g.visibleWheel.parent.localRotation = gearClipAxle[i];
            }
        }

        void PoseHighLift(float highLiftAmount)
        {
            highLiftNow = Mathf.Clamp01(highLiftAmount);
            for (int i = 0; i < (aileronParts?.Length ?? 0); i++)
            {
                if (!aileronParts[i]) continue;
                if (aileronAreaField == null || !aileronAreaField.DeclaringType.IsInstanceOfType(aileronParts[i]))
                    aileronAreaField = aileronParts[i].GetType().GetField("wingArea", Fields);
                WriteFloat(aileronAreaField, aileronParts[i], aileronBaseAreas[i] * (1f + aileronDroopAreaGain * highLiftNow + blcAileronGain * blcBlowing));
            }
            foreach (var link in trim ?? Array.Empty<Trim>())
            {
                if (link == null || !link.droop || !link.trimTab) continue;
                if (debrisBodies.Count == 0 || link.droop.IsChildOf(transform))
                    link.droop.localRotation = link.droopRest * Quaternion.AngleAxis(aileronDroopAero * highLiftAmount, link.droopAxis);
                // tabAxis points trailing-edge down. Bias up for rotation with landing flap deployed.
                if (debrisBodies.Count == 0 || link.trimTab.IsChildOf(transform))
                    link.trimTab.localRotation = link.tabRest * Quaternion.AngleAxis(-4f * highLiftAmount, link.tabAxis);
            }
            for (int i = 0; i < (flapNormals?.Length ?? 0); i++)
                if (flapNormals[i] && (debrisBodies.Count == 0 || flapNormals[i].IsChildOf(transform)))
                    flapNormals[i].localRotation = flapNormalRest[i] * Quaternion.AngleAxis(12f * highLiftAmount, Vector3.right);
        }

        public static float RollScale(float airspeed, float referenceSpeed, float maxScale, float minScale)
        {
            if (airspeed < 1f) return maxScale;
            return Mathf.Clamp(referenceSpeed / airspeed, minScale, maxScale);
        }

        // Visual panels rotate around the same pivot as the aerodynamic actuator, with independent display travel.
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("rollVisuals")] Transform[] controlVisuals;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("rollVisualRestPositions")] Vector3[] controlVisualRestPositions;
        [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("rollVisualRestRotations")] Quaternion[] controlVisualRestRotations;
        float[] controlVisualAngles;
        public void ConfigureControlVisuals()
        {
            controlVisuals = actuators.Select(a => a.pitch != 0f || a.roll != 0f
                ? a.hinge.Cast<Transform>().Single(t => t.name.EndsWith(" \u00b7 Hinge", StringComparison.Ordinal))
                : null).ToArray();
            controlVisualRestPositions = controlVisuals.Select(v => v ? v.localPosition : Vector3.zero).ToArray();
            controlVisualRestRotations = controlVisuals.Select(v => v ? v.localRotation : Quaternion.identity).ToArray();
        }

        public void DriveControls(float pitch, float roll, float yaw, float deltaTime, float airspeed = -1f)
        {
            if (!airframe) airframe = GetComponent<Rigidbody>();
            if (airspeed < 0f) airspeed = airframe ? airframe.velocity.magnitude : 0f;
            float rollScale = RollScale(airspeed, rollReferenceSpeed, rollMaxScale, rollMinScale);
            // Stability Assist sends smaller pitch commands at speed. Make them readable on the model within the authored travel.
            float pitchVisualGain = Mathf.Lerp(1f, 2.5f, Mathf.InverseLerp(140f, 280f, airspeed));
            float visiblePitch = Mathf.Clamp(pitch * pitchVisualGain, -1f, 1f);
            var list = actuators ?? Array.Empty<Actuator>();
            if (controlVisualAngles == null || controlVisualAngles.Length != list.Length) controlVisualAngles = new float[list.Length];
            for (int i = 0; i < list.Length; i++)
            {
                var actuator = list[i];
                if (actuator == null || !actuator.hinge) continue;
                if (debrisBodies.Count != 0 && !actuator.hinge.IsChildOf(transform)) continue;
                float demand = pitch * actuator.pitch + roll * actuator.roll * rollScale + yaw * actuator.yaw;
                actuator.angle = Mathf.MoveTowards(actuator.angle, demand, 75f * deltaTime);
                actuator.hinge.localRotation = actuator.rest * Quaternion.AngleAxis(actuator.angle, Vector3.right);
                var visual = controlVisuals != null && i < controlVisuals.Length ? controlVisuals[i] : null;
                if (!visual || visual.parent != actuator.hinge) continue;
                float shown = visiblePitch * actuator.pitch + roll * actuator.roll * rollMaxScale + yaw * actuator.yaw;
                controlVisualAngles[i] = Mathf.MoveTowards(controlVisualAngles[i], shown, 75f * deltaTime);
                // Visible droop beyond the aerodynamic droop, about the same hinge axis (the actuator's X is the droop X).
                float droopSign = 0f;
                foreach (var link in trim ?? Array.Empty<Trim>())
                    if (link != null && link.droop == actuator.hinge.parent) droopSign = Mathf.Sign(link.droopAxis.x);
                float droopExtra = (aileronDroopVisual - aileronDroopAero) * highLiftNow * droopSign;
                var extra = Quaternion.AngleAxis(controlVisualAngles[i] - actuator.angle + droopExtra, Vector3.right);
                visual.localPosition = extra * controlVisualRestPositions[i];
                visual.localRotation = extra * controlVisualRestRotations[i];
            }
        }

        // 0.5.4: first-spawn cockpit view. CameraCockpitState.EnterState sets the main camera's near clip to 0.2 m, but the
        // aircraft selection menu is destroyed right after the spawn and its OnDestroy sets it to 1 m. Stock cockpits draw
        // their interior with the separate cockpit camera, but this canopy, windshield frame and coaming are on the main
        // camera, so everything within 1 m of the eye vanished until the view was changed. Restore 0.2 m while the main
        // camera is in cockpit mode on this aircraft.
        // 0.11.28: at 0.2 m the canopy still peeked open at the screen edges. With a wide field of view, a point well off the
        // view axis has a small view depth, and the sliding canopy's top bar is 0.275 m above the eye (Blender v.54), before
        // the game's head motion (up to 0.15 m with G, 0.15 m seat raise, 0.2 m lean). In this cockpit the main camera
        // now uses 0.05 m and is set back to the game's 0.2 m on leaving it, unless another camera state has set its own.
        public const float CockpitNearClip = .05f, StockCockpitNearClip = .2f;
        static FieldInfo camInstance, camMode, camFollowing, camMain;
        static bool camLookupDone;
        Camera nearClipCamera;
        public static bool ResolveCockpitCamera(Type anyGameType)
        {
            if (camLookupDone) return camInstance != null && camMode != null && camFollowing != null && camMain != null;
            camLookupDone = true;
            try
            {
                var asm = anyGameType.Assembly;
                var manager = asm.GetType("CameraStateManager", false);
                var singleton = asm.GetType("SceneSingleton`1", false);
                if (manager == null || singleton == null) return false;
                var statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                camInstance = singleton.MakeGenericType(manager).GetField("i", statics);
                camMode = manager.GetField("cameraMode", statics);
                camFollowing = manager.GetField("followingUnit", Fields);
                camMain = manager.GetField("mainCamera", Fields);
            }
            catch (Exception) { camInstance = null; }
            return camInstance != null && camMode != null && camFollowing != null && camMain != null;
        }

        void KeepCockpitNearClip()
        {
            if (!aircraft || !ResolveCockpitCamera(aircraft.GetType())) return;
            var manager = ReadRef(camInstance, null) as UnityEngine.Object;
            bool inCockpit = manager && FastRead.Int(camMode, null, -1) == 0 &&
                             ReadRef(camFollowing, manager) is UnityEngine.Object following && following == aircraft;
            var camera = manager ? ReadRef(camMain, manager) as Camera : null;
            CockpitShadows.Keep(this, inCockpit && camera);   // 0.11.41: fine sun shadows in this cockpit (SuperBuccaneerViewFixes.cs)
            if (!inCockpit || !camera)
            {
                // Leaving this cockpit: hand back the game's cockpit value if no other camera state has changed it since.
                if (nearClipCamera && Mathf.Abs(nearClipCamera.nearClipPlane - CockpitNearClip) < 1e-4f)
                    nearClipCamera.nearClipPlane = StockCockpitNearClip;
                nearClipCamera = null;
                return;
            }
            if (Mathf.Abs(camera.nearClipPlane - CockpitNearClip) < 1e-4f) return;
            camera.nearClipPlane = CockpitNearClip;
            nearClipCamera = camera;
        }

        public float airbrakeOpenRate = .75f, airbrakeCloseRate = 1.5f;
        // 1.1.1 (pilot, 2026-12-01: "Pressing B shouldnt activate the airbrake midair, stock planes don't do that"): the airbrake
        // opens only at zero throttle, as on stock aircraft; the Brake input is the wheel brake alone.
        public static float TailBrakeTarget(float throttle) => throttle <= .001f ? 1f : 0f;

        void UpdateTailBrake(float deltaTime)
        {
            var inputs = ReadRef(controlInputs, aircraft);
            if (inputs == null || !brake || open == null) return;
            float target = TailBrakeTarget(Read(throttle, inputs, 1f));
            // 0.6.7 (pilot): deploy 50% slower, 1.5 -> 0.75 of full travel per second (0.67 s -> 1.33 s); retraction unchanged.
            brakeExtension = Mathf.MoveTowards(brakeExtension, target, deltaTime * (target > brakeExtension ? airbrakeOpenRate : airbrakeCloseRate));
            WriteFloat(open, brake, brakeExtension);
        }

        // Use each native engine's RPM, including idle and shutdown spool-down.
        public void AnimateEngineRotors(float deltaTime)
        {
            if (engineRotors == null || jets == null || engineRpm == null || engineMaxRpm == null) return;
            for (int i = 0; i < Mathf.Min(engineRotors.Length, jets.Length); i++)
            {
                if (!engineRotors[i] || !jets[i]) continue;
                if (debrisBodies.Count != 0 && !engineRotors[i].IsChildOf(transform)) continue;
                float rpm = Mathf.Max(0f, Read(engineRpm, jets[i]));
                float maximum = Mathf.Max(1f, Read(engineMaxRpm, jets[i], 1f));
                float rpmFraction = Mathf.Clamp01(rpm / maximum);
                float speedDegrees = 1800f * rpmFraction;
                if (compressorBlur[i] && compressorBlades[i])
                {
                    // Hysteresis keeps the visual state stable near the changeover.
                    bool blurred = rpmFraction >= (compressorBlur[i].enabled ? .34f : .42f);
                    compressorBlur[i].enabled = blurred;
                    compressorBlades[i].enabled = !blurred;
                }
                engineRotors[i].Rotate(Vector3.right, speedDegrees * Mathf.Max(0f, deltaTime), Space.Self);
            }
        }
        // 1.1.1 performance: visual relevance of this aircraft, once per frame. visualHeight is the largest share of any
        // game camera's view height the airframe took last frame (ViewRelevance; 0 when no camera has it in its widened
        // frustum, 1 when unknown); visualNear is true from VisualNearScreenHeight up. Only drawing detail asks these:
        // wing vapor, wing flex, rotor spin, the pipe glow and the tip-fragment followers. Controls, gear, flaps, doors,
        // lights, flames and every simulation step run regardless.
        public const float VisualNearScreenHeight = .003f, RotorScreenHeight = .02f, VisualRadius = 16f;
        float visualHeight = 1f;
        bool visualNear = true;
        internal bool VisualNear => visualNear;
        public NozzleFlaps nozzleFlaps;   // 1.3.5 (S2.A v.115) the variable F-4 nozzle; the plume follows its exit
        int visualLayers;
        void UpdateVisualRelevance()
        {
            if (visualLayers == 0) visualLayers = 1 | (1 << gameObject.layer);
            visualHeight = ViewRelevance.ScreenHeight(transform.position, VisualRadius, visualLayers);
            visualNear = visualHeight >= VisualNearScreenHeight;
        }

        // 1.1.1 performance: the cockpit view this frame, and whether it was entered this frame. The needles, pedals and
        // throttle levers are cockpitRenderers, drawn only in this aircraft's own cockpit view, so they are posed only then;
        // on entry the smoothed needles jump to the present value instead of sweeping up from a stale one.
        bool cockpitViewedLast;
        bool gearStowedPosed;
        float[] exhaustRateShown;
        bool[] reheatUnlit;

        void LateUpdate()
        {
            if (airframeWrecked && Application.isPlaying) HoldControls();   // 1.0.3: after PilotPlayerState.PlayerControls
            bool play = Application.isPlaying;
            bool viewed = !play || CockpitViewed;
            bool viewEntered = play && viewed && !cockpitViewedLast;
            cockpitViewedLast = viewed;
            if (play) UpdateVisualRelevance();
            UpdateDamageVisuals();
            if (play)
            {
                UpdateDamageShadows();
                UpdateBreakaways();
                if (hiddenInternalsDirty) UpdateHiddenInternals();
                UpdateSensorFailures();
                if (gearSettlePending) SettleGearWithoutGear();
                UpdateCanopyCrack();
                if (visualNear) UpdateWingFlex(Time.deltaTime);
                UpdateWingVapor(Time.deltaTime);
            }
            Gear drivingGear = null;
            var gearList = gears;
            if (gearList != null)
                for (int i = 0; i < gearList.Length; i++)
                    if (gearList[i] != null && !gearList[i].lost && gearList[i].station) { drivingGear = gearList[i]; break; }
            if (drivingGear != null) gearRetraction = Read(fold, drivingGear.station, gearRetraction);
            float retraction = gearRetraction;
            float flapAmount = Mathf.Clamp01(Read(flap, highLift));
            if (play) UpdateTailBrake(Time.deltaTime);
            UpdateBlc(flapAmount, play ? Time.deltaTime : 0f);
            UpdateRunwayFlaps(flapAmount, Time.deltaTime);
            float brakeOpen = Read(open, brake); AirbrakeOpen = brakeOpen;
            SampleTracks(retraction, brakeOpen, !play);   // 1.0.3: clips only when they move
            PoseHighLift(flapAmount);
            UpdateLamps(flapAmount, brakeOpen);
            if (play && viewed) UpdateAccelerometer(Time.deltaTime, viewEntered);
            if (play) { UpdateOverhead(); UpdateLandingCamView(); hudTrim.Update(aircraft); }
            UpdateBombBay();
            if (play) { UpdateBayScreen(); if (viewed) UpdateAltimeter(viewEntered); }
            var inputs = ReadRef(controlInputs, aircraft);
            if (inputs != null && play)
            {
                float yawNow = Read(yawInput, inputs);
                DriveControls(Read(pitchInput, inputs), Read(rollInput, inputs), yawNow, Time.deltaTime);
                if (viewed)
                {
                    AnimatePedals(yawNow);
                    AnimateThrottleLevers(Read(throttle, inputs));
                }
            }
            float weight = Mathf.Clamp01((.18f - retraction) / .18f);
            // 1.1.1 performance: with the gear fully up the weight is 0, so the loop below adds no suspension travel or
            // steering and only repeats "landing light off". It runs once in that state and then waits for the gear to move.
            bool gearStowed = play && retraction >= .995f;
            bool poseGear = !(gearStowed && gearStowedPosed);
            gearStowedPosed = gearStowed;
            if (poseGear && noseSteer && (debrisBodies.Count == 0 || noseSteer.IsChildOf(transform)) &&
                gears.Length > 2 && !gears[2].lost && gears[2].station)
            {
                // gearSteer_F is not in the gear clip, so set it absolutely every frame: rest pose, then native steering yaw.
                noseSteer.localRotation = noseSteerRest;
                noseSteer.rotation = Quaternion.AngleAxis(Read(steer, gears[2].station) * weight, transform.up) * noseSteer.rotation;
            }
            foreach (var g in poseGear ? gearList ?? Array.Empty<Gear>() : Array.Empty<Gear>())
            {
                if (g.lost || !g.station || !g.suspension || !g.visibleWheel || !g.nativeWheel) continue;
                if (debrisBodies.Count != 0 && (!g.visibleWheel.IsChildOf(transform) || !g.suspension.IsChildOf(transform))) continue;
                if (!g.suspensionInClip) g.suspension.localPosition = g.suspensionRest;
                float travel = Mathf.Clamp(Read(compression, g.station), 0, .60f);
                if (travel > 0 && !deckGearHeld && g.tireRadius > 0 && FastRead.Value(groundHit, g.station, out RaycastHit hit) && hit.collider)
                {
                    float normalTravel = Vector3.Dot(transform.up, hit.normal);
                    if (normalTravel > .5f)
                    {
                        float clearance = Vector3.Dot(g.visibleWheel.position - hit.point, hit.normal);
                        float target = g.tireRadius - Read(groundDepth, g.station);
                        travel = Mathf.Max(travel, (target - clearance) / normalTravel);
                    }
                }
                // Slide along the strut/spring axis; native compression is a vertical distance.
                var axis = transform.up;
                float rise = 1f;
                if (g.strutAxis.sqrMagnitude > .5f && g.suspension.parent)
                {
                    var along = g.suspension.parent.TransformDirection(g.strutAxis).normalized;
                    float dot = Vector3.Dot(along, transform.up);
                    if (dot > .3f) { axis = along; rise = dot; }
                }
                g.suspension.position += axis * (travel * weight / rise);
                float heading = Read(steer, g.station) * weight;
                var axle = g.visibleWheel.parent;
                if (g == gears[2] && noseSteer)
                {
                    // 0.5.0: the whole COIN nose gear yaws about the vertical axis through gearSteer_F (set before this loop).
                    g.visibleWheel.localRotation = g.wheelRest * g.nativeWheel.localRotation;
                    bool deployed = Read(fold, g.station, retraction) < .12f;
                    if (landingLight) landingLight.enabled = deployed;
                    if (landingLightBeam) landingLightBeam.enabled = deployed;
                    if (landingLightLens) landingLightLens.enabled = deployed;
                }
                else if (g == gears[2] && landingLight && landingLight.transform.parent == axle)
                {
                    // Pose restores the authored axle rotation each frame before adding steering.
                    axle.rotation = Quaternion.AngleAxis(heading, transform.up) * axle.rotation;
                    g.visibleWheel.localRotation = g.wheelRest * g.nativeWheel.localRotation;
                    bool deployed = Read(fold, g.station, retraction) < .12f;
                    landingLight.enabled = deployed;
                    if (landingLightBeam) landingLightBeam.enabled = deployed;
                    if (landingLightLens) landingLightLens.enabled = deployed;
                }
                else
                {
                    var up = axle.InverseTransformDirection(transform.up);
                    g.visibleWheel.localRotation = Quaternion.AngleAxis(heading, up) * g.wheelRest * g.nativeWheel.localRotation;
                    if (g == gears[2] && landingLight) {
                        bool deployed = retraction < .12f;
                        landingLight.enabled = deployed;
                        if (landingLightBeam) landingLightBeam.enabled = deployed;
                        if (landingLightLens) landingLightLens.enabled = deployed;
                    }
                }
            }
            if (play)
            {
                // The compressor faces show only down the intakes at close range.
                if (visualHeight >= RotorScreenHeight) AnimateEngineRotors(Time.deltaTime);
                KeepCockpitNearClip();
            }
            AnimateCanopies(Time.deltaTime);
            UpdateCrew();
            UpdateFlames();
            int jetCount = jets?.Length ?? 0;
            if (exhaustRateShown == null || exhaustRateShown.Length != jetCount)
            {
                exhaustRateShown = new float[jetCount];
                for (int i = 0; i < jetCount; i++) exhaustRateShown[i] = -1f;
            }
            for (int i = 0; i < jetCount; i++)
            {
                if (!jets[i]) continue;
                float spool = Mathf.Clamp01(Read(jetSpool, jets[i]));
                float reheat = UpdateSpeyReheat(i, Time.timeSinceLevelLoad);
                if (visualNear && exhaustGlow != null && i < exhaustGlow.Length && exhaustGlow[i])
                {
                    // Dark tailpipe backing: no glow at idle/0% throttle rising to a low red glow at 100%; reheat adds to the
                    // same glow (ReheatPipeGlowGain x its full-power level at the capped reheat level).
                    if (glowBlock == null) glowBlock = new MaterialPropertyBlock();
                    exhaustGlow[i].GetPropertyBlock(glowBlock);
                    // 1.3.5 (A-55B): the reheat share is coloured blue at light-off to orange at full reheat.
                    float hotShare = reheatHot != null && i < reheatHot.Length ? reheatHot[i] : 1f;
                    var reheatColour = Color.Lerp(ReheatBlueFlame, ReheatOrangeFlame, hotShare);
                    glowBlock.SetColor(EmissionColor, exhaustGlowColor * (exhaustGlowMax * spool * spool) +
                                                      reheatColour * (exhaustGlowMax * ReheatPipeGlowGain * reheat));
                    exhaustGlow[i].SetPropertyBlock(glowBlock);
                }
                if (exhausts != null && i < exhausts.Length && exhausts[i])
                {
                    // The smoke trail stays behind in the world, so it is never gated on visibility; the rate is written
                    // when it has moved by 0.1 puffs/s (of 28) or reaches either end.
                    float rate = Mathf.Lerp(0f, 28f, spool);
                    float last = exhaustRateShown[i];
                    if (!play || last < 0f || Mathf.Abs(rate - last) >= .1f || (rate != last && (rate <= 0f || rate >= 28f)))
                    {
                        var emission = exhausts[i].emission;
                        emission.rateOverTime = rate;
                        exhaustRateShown[i] = rate;
                    }
                }
            }
            // 0.9.0: blowing (wing area, flap area, aileron area, tail slot and bleed thrust) moved to UpdateBlc.
            if (visualNear) UpdateFollowers();
        }

        // 0.10.0 (Blender v.25 segmentation): the aileron and elevator tip fragments hang on their own Group/Mount/Hinge chains
        // under the tip sections, with mounts in the same frame as the original surfaces' mounts. Each fragment hinge takes the
        // composed local pose of the original chain below its mount (aileron droop or elevator trim, the actuator node and the
        // visible hinge), so both fragments show one command and meet through full travel.
        [SerializeField] Transform[] followerTargets, followerSources, followerBases;
        public void ConfigureFollowers(Transform[] targets, Transform[] sources, Transform[] bases)
        {
            followerTargets = targets; followerSources = sources; followerBases = bases;
        }
        public int FollowerCount => followerTargets?.Length ?? 0;
        public void UpdateFollowers()
        {
            if (followerTargets == null || followerSources == null || followerBases == null) return;
            int n = Mathf.Min(followerTargets.Length, Mathf.Min(followerSources.Length, followerBases.Length));
            for (int i = 0; i < n; i++)
            {
                var target = followerTargets[i]; var source = followerSources[i]; var stop = followerBases[i];
                if (!target || !source || !stop) continue;
                if (debrisBodies.Count != 0 && (!target.IsChildOf(transform) || !source.IsChildOf(transform))) continue;
                var m = Matrix4x4.identity;
                var x = source;
                while (x && x != stop) { m = Matrix4x4.TRS(x.localPosition, x.localRotation, x.localScale) * m; x = x.parent; }
                if (x != stop) continue;      // not below its base (detached or rebuilt): leave the fragment where it is
                target.localPosition = m.GetColumn(3);
                target.localRotation = m.rotation;
                target.localScale = m.lossyScale;
            }
        }

        // ---------------------------------------------------------------- 0.11.20 overhead displays and landing camera
        // Blender v.48 overhead strip: FLARES (3 digits), LASER DES (lased / available, 2 + '/' + 2), WPN SELECT (10-character
        // dot-matrix short name over a 3-digit QTY) and POWER (needle, capacitor charge). Each LED cell is its own renderer with
        // UV 0..1; the cell shown is set through _BaseMap_ST in a property block (base and emission maps share it in URP Lit).
        // Digit atlas BuccaneerLedDigits: 4 x 4 cells, row 0 at the top: 0-9, blank, '-', '/'. Text atlas BuccaneerLedText:
        // 8 x 8 cells in LedTextChars order. Plain serialized arrays only (0.11.15 rule).
        [SerializeField] Renderer[] ledFlares, ledLaserOn, ledLaserAvail, ledWeaponName, ledWeaponQty;
        [SerializeField] Renderer ledLaserSlash;
        [SerializeField] Transform powerNeedle;
        [SerializeField] Vector3 powerNeedleAxis = Vector3.forward;
        [SerializeField] Quaternion powerNeedleRest = Quaternion.identity;
        [SerializeField] float powerNeedleSweep = 60f;
        [SerializeField] RenderTexture landingCamTexture;
        // 1.3.3 (pilot: "make the Flares display toggle between showing FLARES or POWER ... POWER as a percent", "it should behave
        // just like stock does where it switches based on what is selected"): as the stock HUD countermeasure readout
        // (CountermeasureIndicator, read from 0.35 IL) the FLARES screen follows CountermeasureManager.GetActiveCountermeasure:
        // a FlareEjector shows FLARES and the flare count, anything else (the jammer) shows POWER and the charge in percent
        // (PowerSupply.GetCharge x 100, rounded, as the stock "{0:F0}%"). The title swaps by material on the screen's display
        // slot (cmFlaresTitle / cmPowerTitle); the POWER face carries a lit '%' after the three digit cells.
        [SerializeField] Renderer cmScreen;
        [SerializeField] int cmScreenSlot = 1;
        [SerializeField] Material cmFlaresTitle, cmPowerTitle;
        // 1.3.3 (pilot: "fix the power widget on the dash, it's not correctly reflecting power 0-100"): 0.35 PowerSupply's full
        // charge is maxCharge + extraCapacitance (GetCharge divides by both; capacitor stores add to the second), and the needle
        // divided by maxCharge alone, so it pinned at 100 % until the charge fell below the base capacity.
        FieldInfo powerExtraField, cmManagerField;
        MethodInfo cmActive;
        Type flareEjectorType;
        int shownCmMode = -1, shownPower = int.MinValue;   // -1 unknown, 0 FLARES, 1 POWER
        UnityEngine.Material[] cmSlots;
        public void ConfigureCountermeasureScreen(Renderer screen, int slot, Material flaresTitle, Material powerTitle)
        { cmScreen = screen; cmScreenSlot = slot; cmFlaresTitle = flaresTitle; cmPowerTitle = powerTitle; }
        void ShowCountermeasureTitle(bool power)
        {
            if (!cmScreen || !cmFlaresTitle || !cmPowerTitle) return;
            if (cmSlots == null) cmSlots = cmScreen.sharedMaterials;
            if (cmScreenSlot < 0 || cmScreenSlot >= cmSlots.Length) return;
            cmSlots[cmScreenSlot] = power ? cmPowerTitle : cmFlaresTitle;
            cmScreen.sharedMaterials = cmSlots;
        }
        // 1.3.3 (pilot: "the ammo / flare / weapon select screen needs to refresh much faster since that's the source of truth now
        // for flares and ammo"): the strip and the bay stores page read 20 times a second (were 0.1 s and 0.25 s); a cell is
        // still only rewritten when its value changes (ledShown), so the faster rate costs almost nothing.
        public const float StoresReadoutSeconds = .05f;
        public const string LedTextChars = " ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-./()";
        public const int LedBlank = 10, LedDash = 11, LedSlash = 12, LedTextColumns = 10;
        static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        MaterialPropertyBlock ledBlock;
        readonly System.Collections.Generic.Dictionary<Renderer, int> ledShown = new System.Collections.Generic.Dictionary<Renderer, int>();
        float overheadNext, landingCamNext;
        bool overheadBound, overheadViewed;
        int shownFlares = int.MinValue, shownLaserOn = int.MinValue, shownLaserAvail = int.MinValue, shownQty = int.MinValue;
        string shownWeaponName;
        Component flareEjector, powerSupply, weaponManagerC, targetCamC;
        MethodInfo flareAmmo, laserGetter, laserMax;
        FieldInfo powerCharge, powerMaxField, lasedList, currentStation, stationInfo, stationAmmo, infoShortName, tcCam, tcUiCam, tcMode;
        RenderTexture stockCamTexture;
        public float PowerShown { get; private set; }

        public void ConfigureOverhead(Renderer[] flares, Renderer[] laserOn, Renderer slash, Renderer[] laserAvail, Renderer[] weaponName,
                                      Renderer[] weaponQty, Transform needle, Vector3 needleAxis, float needleSweep, RenderTexture landingTexture)
        {
            ledFlares = flares; ledLaserOn = laserOn; ledLaserSlash = slash; ledLaserAvail = laserAvail; ledWeaponName = weaponName;
            ledWeaponQty = weaponQty; powerNeedle = needle; powerNeedleAxis = needleAxis; powerNeedleSweep = needleSweep;
            powerNeedleRest = needle ? needle.localRotation : Quaternion.identity; landingCamTexture = landingTexture;
        }

        static FieldInfo FieldOf(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return f;
            }
            return null;
        }
        static MethodInfo MethodOf(Type type, string name) =>
            type?.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);

        void SetLedCell(Renderer r, int cell, bool text)
        {
            if (!r) return;
            if (ledShown.TryGetValue(r, out var shown) && shown == cell) return;
            ledShown[r] = cell;
            if (ledBlock == null) ledBlock = new MaterialPropertyBlock();
            r.GetPropertyBlock(ledBlock);
            int cols = text ? 8 : 4; float s = 1f / cols;
            ledBlock.SetVector(BaseMapST, new Vector4(s, s, (cell % cols) * s, 1f - (cell / cols + 1) * s));
            r.SetPropertyBlock(ledBlock);
        }

        // A WeaponInfo's display label: its shortName, or (1.3.1) its weaponName when shortName is blank, as on the stock 57mm
        // cannon ("57mm Cannon" shows as 57MMCANNON), or the asset name.
        FieldInfo infoWeaponName;
        string WeaponLabel(UnityEngine.Object info)
        {
            if (!info) return "";
            if (infoShortName == null || !infoShortName.DeclaringType.IsInstanceOfType(info)) infoShortName = FieldOf(info.GetType(), "shortName");
            if (infoWeaponName == null || !infoWeaponName.DeclaringType.IsInstanceOfType(info)) infoWeaponName = FieldOf(info.GetType(), "weaponName");
            string label = infoShortName?.GetValue(info) as string;
            if (string.IsNullOrWhiteSpace(label)) label = infoWeaponName?.GetValue(info) as string;
            return string.IsNullOrWhiteSpace(label) ? info.name : label;
        }

        // Right-aligned, blank leading digits; a value that does not fit shows all nines.
        public static int[] LedDigits(int value, int cells)
        {
            var result = new int[cells];
            int max = (int)Math.Pow(10, cells) - 1;
            string s = Math.Max(0, Math.Min(value, max)).ToString();
            for (int i = 0; i < cells; i++)
            {
                int k = i - (cells - s.Length);
                result[i] = k < 0 ? LedBlank : s[k] - '0';
            }
            return result;
        }

        // Upper case; names over ten characters lose spaces and brackets ("ALND-4 (20kt)" -> "ALND-420KT"), then are cut; centred.
        public static int[] LedText(string text, int cells)
        {
            string t = (text ?? "").ToUpperInvariant().Trim();
            if (t.Length > cells) t = t.Replace(" ", "").Replace("(", "").Replace(")", "");
            if (t.Length > cells) t = t.Substring(0, cells);
            int pad = (cells - t.Length) / 2;
            var result = new int[cells];
            for (int i = 0; i < cells; i++)
            {
                int k = i - pad;
                result[i] = k >= 0 && k < t.Length ? Math.Max(0, LedTextChars.IndexOf(t[k])) : 0;
            }
            return result;
        }

        void ShowNumber(Renderer[] cells, int value)
        {
            if (cells == null || cells.Length == 0) return;
            var d = LedDigits(value, cells.Length);
            for (int i = 0; i < cells.Length; i++) SetLedCell(cells[i], d[i], false);
        }

        void BindOverhead()
        {
            overheadBound = true;
            if (!aircraft) return;
            var asm = aircraft.GetType().Assembly;
            var flareType = asm.GetType("FlareEjector"); var powerType = asm.GetType("PowerSupply");
            flareEjector = flareType != null ? GetComponentInChildren(flareType, true) : null;
            powerSupply = powerType != null ? GetComponentInChildren(powerType, true) : null;
            flareAmmo = MethodOf(flareType, "GetAmmo");
            powerCharge = FieldOf(powerType, "charge"); powerMaxField = FieldOf(powerType, "maxCharge"); powerExtraField = FieldOf(powerType, "extraCapacitance");
            flareEjectorType = flareType;
            for (var t = aircraft.GetType(); t != null && cmManagerField == null; t = t.BaseType)
                cmManagerField = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(f => f.FieldType.Name == "CountermeasureManager");
            cmActive = cmManagerField != null ? MethodOf(cmManagerField.FieldType, "GetActiveCountermeasure") : null;
            weaponManagerC = FieldOf(aircraft.GetType(), "weaponManager")?.GetValue(aircraft) as Component;
            currentStation = weaponManagerC ? FieldOf(weaponManagerC.GetType(), "currentWeaponStation") : null;
            laserGetter = MethodOf(aircraft.GetType(), "GetLaserDesignator");
            Debug.Log($"[Buccaneer] overhead displays: flares {(flareEjector && flareAmmo != null ? "bound" : "MISSING")}, " +
                      $"countermeasure select {(cmActive != null ? "bound" : "MISSING")}, FLARES/POWER titles {(cmScreen && cmFlaresTitle && cmPowerTitle ? "bound" : "MISSING")}, laser {(laserGetter != null ? "bound" : "MISSING")}, " +
                      $"weapon {(currentStation != null ? "bound" : "MISSING")}, power {(powerSupply && powerCharge != null ? "bound" : "MISSING")}; " +
                      $"{(ledFlares?.Length ?? 0) + (ledLaserOn?.Length ?? 0) + (ledLaserAvail?.Length ?? 0) + (ledWeaponName?.Length ?? 0) + (ledWeaponQty?.Length ?? 0) + (ledLaserSlash ? 1 : 0)} LED cells, " +
                      $"needle {(powerNeedle ? "bound" : "MISSING")}, landing camera texture {(landingCamTexture ? landingCamTexture.width + "x" + landingCamTexture.height : "MISSING")}.");
        }

        // for the master screen's damage picture: a section by the owner name of the damage panel's layout; hit points, NaN once it is gone
        internal float AttachedMassNow => AttachedMass();
        internal int DamageVersion => damageVersion;
        internal int SectionIndex(string owner)
        {
            if (damageParts == null) return -1; if (owner == "Fuselage" && fuselageHitIndex >= 0) return fuselageHitIndex;
            for (int i = 0; i < damageParts.Length; i++) if (damageParts[i] && damageParts[i].name == owner + " - Hit Hull") return i;
            return -1;
        }
        internal bool SectionLost(int i) => i >= 0 && sectionLost != null && i < sectionLost.Length && sectionLost[i];
        internal Transform SectionVisual(int i) => i >= 0 && breakawayRoots != null && i < breakawayRoots.Length ? breakawayRoots[i] : null;
        internal float SectionHP(int i)
        {
            if (i < 0 || partHP == null || i >= partHP.Length) return 100f;
            return !damageParts[i] || (sectionLost != null && i < sectionLost.Length && sectionLost[i]) ? float.NaN : partHP[i];
        }

        // for the readouts over the panels (SuperBuccaneerReadouts.cs): what UpdateOverhead last read
        internal bool StripReady => lastBootPhase == BootReady && overheadBound; internal bool StripTest => lastBootPhase == BootLampTest;
        internal bool JammerSelected => shownCmMode == 1; internal int FlaresNow => Mathf.Max(0, shownFlares); internal int LaserOnNow => Mathf.Max(0, shownLaserOn); internal int LaserMaxNow => Mathf.Max(0, shownLaserAvail);
        internal string WeaponNow => shownWeaponName; internal int WeaponQtyNow => shownQty; internal UnityEngine.Object WeaponInfoNow { get; private set; }     // quantity int.MinValue: no weapon station

        void UpdateOverhead()
        {
            if (!CockpitViewed) { overheadViewed = false; return; }
            if (lastBootPhase != BootReady) return;   // 0.35 boot: UpdateLamps holds the strip dark or in its lamp test
            if (overheadViewed && Time.time < overheadNext) return;
            bool refresh = !overheadViewed;
            overheadViewed = true;
            overheadNext = Time.time + StoresReadoutSeconds;
            if (!overheadBound) BindOverhead();
            try
            {
                float full = Read(powerMaxField, powerSupply, 0f) + Read(powerExtraField, powerSupply, 0f);
                PowerShown = full > 0f ? Mathf.Clamp01(Read(powerCharge, powerSupply, 0f) / full) : 0f;
                var manager = cmManagerField?.GetValue(aircraft);
                var active = manager != null && cmActive != null ? cmActive.Invoke(manager, null) as Component : null;
                int mode = active && flareEjectorType != null && !flareEjectorType.IsInstanceOfType(active) ? 1 : 0;
                if (refresh || mode != shownCmMode)
                {
                    ShowCountermeasureTitle(mode == 1);
                    shownCmMode = mode; shownFlares = int.MinValue; shownPower = int.MinValue;
                }
                if (mode == 1)
                {
                    int percent = Mathf.RoundToInt(PowerShown * 100f);
                    if (percent != shownPower) { ShowNumber(ledFlares, percent); shownPower = percent; }
                }
                else
                {
                    int flares = flareEjector && flareAmmo != null ? Convert.ToInt32(flareAmmo.Invoke(flareEjector, null)) : 0;
                    if (flares != shownFlares) { ShowNumber(ledFlares, flares); shownFlares = flares; }
                }

                int on = 0, avail = 0;
                var designator = laserGetter?.Invoke(aircraft, null) as Component;
                if (designator)
                {
                    if (lasedList == null || lasedList.DeclaringType == null || !lasedList.DeclaringType.IsInstanceOfType(designator))
                    { lasedList = FieldOf(designator.GetType(), "lasedTargets"); laserMax = MethodOf(designator.GetType(), "GetMaxTargets"); }
                    on = lasedList?.GetValue(designator) is System.Collections.ICollection list ? list.Count : 0;
                    avail = laserMax != null ? Convert.ToInt32(laserMax.Invoke(designator, null)) : 0;
                }
                if (refresh || on != shownLaserOn) { ShowNumber(ledLaserOn, on); shownLaserOn = on; }
                SetLedCell(ledLaserSlash, LedSlash, false);
                if (refresh || avail != shownLaserAvail) { ShowNumber(ledLaserAvail, avail); shownLaserAvail = avail; }

                object station = currentStation != null && weaponManagerC ? currentStation.GetValue(weaponManagerC) : null;
                string name = ""; int qty = 0; bool any = station != null; if (!any) WeaponInfoNow = null;
                if (any)
                {
                    if (stationInfo == null) { stationInfo = FieldOf(station.GetType(), "WeaponInfo"); stationAmmo = FieldOf(station.GetType(), "Ammo"); }
                    WeaponInfoNow = stationInfo?.GetValue(station) as UnityEngine.Object; name = WeaponLabel(WeaponInfoNow);
                    qty = stationAmmo?.GetValue(station) is int a ? a : 0;
                }
                if (refresh || name != shownWeaponName)
                {
                    var text = LedText(name, ledWeaponName?.Length ?? 0);
                    for (int i = 0; i < text.Length; i++) SetLedCell(ledWeaponName[i], text[i], true);
                    shownWeaponName = name;
                }
                int quantity = any ? qty : int.MinValue;
                if (refresh || quantity != shownQty)
                {
                    if (any) ShowNumber(ledWeaponQty, qty);
                    else if (ledWeaponQty != null) foreach (var r in ledWeaponQty) SetLedCell(r, LedBlank, false);
                    shownQty = quantity;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] overhead displays: " + e.Message); overheadNext = Time.time + 5f; }
            if (powerNeedle)
                powerNeedle.localRotation = powerNeedleRest * Quaternion.AngleAxis((PowerShown - .5f) * 2f * powerNeedleSweep, powerNeedleAxis);
        }

        // The native TargetCam renders into the stock 360 x 240 target window texture. Our tac screen shows the landing view
        // (0.11.20) and, since 0.11.33, the targeting view too in a wider 424 x 240 window that fills the black block beside
        // it, so the camera and its UI camera always render into landingCamTexture (both windows' RawImage texture; only one
        // window shows at a time). The UI overlay is laid out by the UI camera at the texture's aspect.
        void UpdateLandingCamView()
        {
            if (!landingCamTexture || !aircraft || targetCamFailed) return;
            if (!targetCamC)
            {
                if (Time.time < landingCamNext) return;
                landingCamNext = Time.time + .5f;
                targetCamC = FieldOf(aircraft.GetType(), "targetCam")?.GetValue(aircraft) as Component;
                if (!targetCamC) return;
                tcCam = FieldOf(targetCamC.GetType(), "cam"); tcUiCam = FieldOf(targetCamC.GetType(), "UICam"); tcMode = FieldOf(targetCamC.GetType(), "currentMode");
                tcCanvasTarget = FieldOf(targetCamC.GetType(), "canvasObjectTarget"); tcCanvasLanding = FieldOf(targetCamC.GetType(), "canvasObjectLanding");
            }
            var cam = ReadRef(tcCam, targetCamC) as Camera;
            if (!cam || tcMode == null) return;
            var ui = ReadRef(tcUiCam, targetCamC) as Camera;
            if (cam.targetTexture && cam.targetTexture != landingCamTexture) stockCamTexture = cam.targetTexture;
            var want = landingCamTexture;
            if (cam.targetTexture != want) { GameCompat.EnsureDepth(want); cam.targetTexture = want; cam.ResetAspect(); }
            if (ui && ui.targetTexture != want) { ui.targetTexture = want; ui.ResetAspect(); }
            // 0.11.41: in target mode only; 0.11.42: both target modes (0 forward, 1 rear: TargetCam.Update moves the camera to
            // camMountRear, under our aft fuselage by the airbrake, when the target is over 135 deg off the nose), not landing (2)
            ownAirframeHider?.Track(cam, FastRead.Int(tcMode, targetCamC, 0) != 2);
            if ((!fitCanvasTarget || !fitCanvasLanding) && Time.time >= canvasFitNext)
            {
                canvasFitNext = Time.time + .25f;
                FitWindowCanvas(tcCanvasTarget, ref fitCanvasTarget);
                FitWindowCanvas(tcCanvasLanding, ref fitCanvasLanding);
            }
        }

        // 1.2.1: stock TargetScreenUI / LandingScreenUI place target boxes, CCIP and landing markers at WorldToScreenPoint pixels
        // x scaleVector (1, 1) under a bottom-left anchor, right only at canvas scale factor 1. The stock canvases scale with
        // screen size from 360 x 240 matching width, so on our 424 x 240 window the factor was 1.178 and the red box sat 17.8 %
        // farther from the bottom-left corner than its target. Matching height gives factor 1 (a 424 x 240 canvas, stock text size).
        FieldInfo tcCanvasTarget, tcCanvasLanding;
        GameObject fitCanvasTarget, fitCanvasLanding;
        float canvasFitNext;
        void FitWindowCanvas(FieldInfo field, ref GameObject done)
        {
            if (done || field == null || !targetCamC) return;
            var go = field.GetValue(targetCamC) as GameObject;
            if (!go) return;
            foreach (var c in go.GetComponents<Component>())
            {
                if (!c || c.GetType().FullName != "UnityEngine.UI.CanvasScaler") continue;
                var match = c.GetType().GetProperty("matchWidthOrHeight");
                if (match == null) break;
                match.SetValue(c, 1f, null);
                done = go;
                return;
            }
            done = go;   // no scaler: nothing to fit, stop polling this one
        }

        // ---------------------------------------------------------------- 1.0.3 canopy glass cracks
        // Stock (0.34.6 IL): Canopy subscribes to its attachedPart's onApplyDamage on the local aircraft and sets
        // renderer.material._Cracked_Amount = sqrt(1 - clamp01((HP - glassDamageLimit) / (glassDamageThreshold - glassDamageLimit)))
        // on its glassRenderers, which on every stock aircraft are the inner canopy_int panes (threshold 100, limit 60). Our
        // canopies' attachedPart is the crew capsule cockpit_F, which has no collider and never takes damage, so the native
        // handler never runs. The runtime follows the forward fuselage hull's HP instead, with the same curve, on the four
        // inner panes through one property block (no material instances). _Cracks_Tiling per pane matches the stock
        // trainer's crack size: our windscreen UVs are about three times denser than stock (SuperBuccaneerCanopyCrack).
        public const float CrackStartHP = 100f, CrackFullHP = 60f;
        [SerializeField] Component crackHull;
        [SerializeField] Renderer[] crackPanes;
        [SerializeField] float[] crackTiling;
        float crackShown = -1f;
        MaterialPropertyBlock crackBlock;
        static readonly int CrackedAmountId = Shader.PropertyToID("_Cracked_Amount"), CracksTilingId = Shader.PropertyToID("_Cracks_Tiling");

        public void ConfigureCanopyCrack(Component hull, Renderer[] panes, float[] tiling)
        {
            crackHull = hull; crackPanes = panes; crackTiling = tiling;
        }
        public Component CrackHull => crackHull;
        public Renderer[] CrackPanes => crackPanes;
        public float[] CrackTiling => crackTiling;

        public static float CrackAmount(float hp) =>
            Mathf.Sqrt(1f - Mathf.Clamp01((hp - CrackFullHP) / (CrackStartHP - CrackFullHP)));

        void UpdateCanopyCrack()
        {
            if (crackPanes == null || crackPanes.Length == 0 || !crackHull || !CockpitViewed) return;   // the panes draw only in the cockpit view
            if (crackHp == null) crackHp = Field(crackHull, "hitPoints");
            float amount = CrackAmount(Read(crackHp, crackHull, 100f));
            if (Mathf.Abs(amount - crackShown) < .002f) return;
            crackShown = amount;
            if (crackBlock == null) crackBlock = new MaterialPropertyBlock();
            for (int i = 0; i < crackPanes.Length; i++)
            {
                var pane = crackPanes[i];
                if (!pane) continue;
                pane.GetPropertyBlock(crackBlock);
                crackBlock.SetFloat(CrackedAmountId, amount);
                float tiling = crackTiling != null && i < crackTiling.Length ? crackTiling[i] : 0f;
                if (tiling > 0f) crackBlock.SetVector(CracksTilingId, new Vector4(tiling, tiling, 0f, 0f));
                pane.SetPropertyBlock(crackBlock);
            }
        }
        FieldInfo crackHp;

        // ---------------------------------------------------------------- 0.11.33 sensor failures
        // Pilot: "when the nose breaks the radar should stop working", "also have radar disable when the nose is critical damage",
        // "when the cockpit is severely damaged, the target camera should stop working". Stock Radar (a TargetDetector whose part
        // is Radome section - Hit Hull) switches off only from that part's onApplyDamage with hitPoints <= 0 or detached, so a
        // joint break (onPartDetached, no damage event) or a radome at its Critical stage left it running (0.34.6 IL). It now
        // fails at the radome's Critical skin stage (RadarFailHP) or once the radome leaves the airframe, by the stock path:
        // FactionHQ.DeregisterRadar when shared, then TargetDetector.DisableTargetDetector (onDisabled, Destroy).
        // The TargetCam fails once the crew capsule hull reaches its Severe stage (TargetCamFailHP) or leaves: both tac-screen
        // camera windows are switched off through TargetCam.onCamToggle, the camera and its UI camera stop, the window texture is
        // cleared, then the stock TargetCam_OnDetach runs (Destroy; since 1.3.3 the BSOD only when the capsule has left, see SpreadBlueScreen). The same clean-up
        // follows a stock TargetCam loss (its radome detached), which destroys the component but leaves its camera rendering.
        // The landing view is the same camera and goes with it; the laser designator and the bay camera are separate and stay.
        // 1.1.1 fix (pilot: "target cam stays on after unit destroyed ... or after nose fell off"): the stock TargetCam makes its
        // camera under camMountForward on the nose; TargetCam_OnDetach (nose or cockpit off) destroys the component and leaves
        // that camera rendering from the falling nose, and TargetCam_OnUnitDisable stops it but leaves the window on its last
        // frame. Both were meant to be caught here, but the sensors were looked up once, under the root, in the first
        // LateUpdate: on an air-spawned aircraft the parts are already off the root by then (complex physics), so radar and
        // target camera both bound MISSING (Night Strike, 2026-12-01) and nothing failed. They now bind through the game's own
        // fields (Unit.radar, Aircraft.targetCam), then the root and every hull, retrying once a second (SensorBindTries); the
        // camera is read from the TargetCam when it fails, so a component the stock path destroyed still gives it up.
        public const float RadarFailHP = CriticalSkinHP, TargetCamFailHP = SevereSkinHP;
        public const string RadarHullName = "Radome section - Hit Hull", CapsuleHullName = "Forward fuselage section - Hit Hull";
        public const int SensorBindTries = 10;
        bool sensorsResolved, radarFailed, targetCamFailed;
        int sensorTries;
        float sensorRetryAt;
        Component sensorRadar, sensorRadarPart, sensorCapsule, sensorTargetCam;
        FieldInfo sensorHP, sensorCamField, sensorUiCamField;
        public bool RadarFailed => radarFailed;
        public bool TargetCamFailed => targetCamFailed;

        static MethodInfo MethodIn(Type type, string name, int parameters)
        {
            for (var t = type; t != null; t = t.BaseType)
                foreach (var m in t.GetMethods(Fields | BindingFlags.DeclaredOnly))
                    if (m.Name == name && m.GetParameters().Length == parameters) return m;
            return null;
        }

        static void ClearRenderTexture(RenderTexture rt)
        {
            if (!rt) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt; GL.Clear(true, true, Color.black); RenderTexture.active = prev;
        }

        // A component of this type on the airframe: under the root, else under any hull (an air-spawned aircraft's parts are
        // off the root before its first frame).
        Component FindOnAirframe(Type type)
        {
            if (type == null) return null;
            var found = GetComponentInChildren(type, true);
            if (found) return found;
            foreach (var part in damageParts ?? Array.Empty<Component>())
                if (part && (found = part.GetComponentInChildren(type, true))) return found;
            // 2026-12-18: the radar and the TargetCam sit on the donor "nose" node under the crew capsule cockpit_F, a massed
            // sub-part that is a body of its own in complex physics and is not a hit section; it is in massParts. Air-spawned
            // AI SB-3s ("SB TEST DMG", 5 of 6) logged "target camera MISSING" without this.
            foreach (var part in massParts ?? Array.Empty<Component>())
                if (part && (found = part.GetComponentInChildren(type, true))) return found;
            return null;
        }

        void ResolveSensors()
        {
            if (!aircraft) { sensorsResolved = true; return; }
            if (Time.time < sensorRetryAt) return;
            sensorRetryAt = Time.time + 1f;
            var asm = aircraft.GetType().Assembly;
            var radarType = asm.GetType("Radar");
            var camType = asm.GetType("TargetCam");
            if (ReferenceEquals(sensorRadar, null) && radarType != null)
            {
                var own = FieldOf(aircraft.GetType(), "radar")?.GetValue(aircraft) as Component;   // set by Radar.Awake
                sensorRadar = own && radarType.IsInstanceOfType(own) ? own : FindOnAirframe(radarType);
                if (sensorRadar) sensorRadarPart = FieldOf(radarType, "part")?.GetValue(sensorRadar) as Component;
                else sensorRadar = null;
            }
            if (ReferenceEquals(sensorCapsule, null)) sensorCapsule = damageParts?.FirstOrDefault(p => p && p.name == CapsuleHullName);
            if (ReferenceEquals(sensorTargetCam, null) && camType != null)
            {
                sensorCamField = FieldOf(camType, "cam"); sensorUiCamField = FieldOf(camType, "UICam");
                var own = FieldOf(aircraft.GetType(), "targetCam")?.GetValue(aircraft) as Component;   // set by TargetCam.Initialize
                sensorTargetCam = own ? own : FindOnAirframe(camType);
                if (!sensorTargetCam) sensorTargetCam = null;
            }
            var probe = sensorRadarPart ? sensorRadarPart : sensorCapsule;
            if (probe && sensorHP == null) sensorHP = Field(probe, "hitPoints");
            // 2026-12-21 (pilot's log, "SB TEST DMG": every AI SB-3 bound "target camera MISSING"): 0.35 TargetCam.Initialize
            // stops at Identity.HasAuthority, so a copy without authority (AI, other players) never makes the camera and has
            // nothing to shut down. Only an authority copy waits for it.
            bool camExpected = ReadFlag(hasAuthority, aircraft);
            bool bound = sensorRadar && sensorCapsule && (sensorTargetCam || !camExpected);
            if (!bound && ++sensorTries < SensorBindTries) return;
            sensorsResolved = true;
            Debug.Log($"[Buccaneer] sensor failures bound: radar {(sensorRadar ? "on " + (sensorRadarPart ? sensorRadarPart.name : "NO PART") : "MISSING")} " +
                      $"(fails at {RadarFailHP} HP or detached), target camera {(sensorTargetCam ? "found" : camExpected ? "MISSING" : "none (no authority)")} " +
                      $"(fails at {TargetCamFailHP} HP of {(sensorCapsule ? sensorCapsule.name : "MISSING " + CapsuleHullName)}).");
        }

        internal bool SectionGone(Component part)
        {
            if (!part) return true;
            if (PartDetached(part)) return true;
            int i = damageParts != null ? Array.IndexOf(damageParts, part) : -1;
            return i >= 0 && sectionLost != null && i < sectionLost.Length && sectionLost[i];
        }

        void UpdateSensorFailures()
        {
            if (!aircraft || previewHeld) return;
            if (!sensorsResolved) ResolveSensors();

            if (!radarFailed && sensorRadarPart)
            {
                if (!sensorRadar) radarFailed = true;   // the stock damage path already shut it off
                else if (SectionGone(sensorRadarPart) || Read(sensorHP, sensorRadarPart, 100f) <= RadarFailHP) FailRadar();
            }

            if (!targetCamFailed && !ReferenceEquals(sensorTargetCam, null))
            {
                if (!sensorTargetCam)
                {
                    // destroyed by the stock path (nose or cockpit detached, unit disabled); clean up what it leaves
                    FailTargetCam(sensorTargetCam, false);
                    return;
                }
                if (!ReferenceEquals(sensorCapsule, null))
                {
                    bool capsuleGone = SectionGone(sensorCapsule);
                    if (capsuleGone || Read(sensorHP, sensorCapsule, 100f) <= TargetCamFailHP)
                        FailTargetCam(sensorTargetCam, true, capsuleGone);
                }
            }
        }

        void FailRadar()
        {
            radarFailed = true;
            try
            {
                var t = sensorRadar.GetType();
                var unit = FieldOf(t, "attachedUnit")?.GetValue(sensorRadar);
                bool shared = FieldOf(t, "shared")?.GetValue(sensorRadar) is bool s && s;
                var hq = unit?.GetType().GetProperty("NetworkHQ", Fields)?.GetValue(unit, null) as UnityEngine.Object;
                if (shared && hq) MethodIn(hq.GetType(), "DeregisterRadar", 1)?.Invoke(hq, new object[] { sensorRadar });
                var disable = MethodIn(t, "DisableTargetDetector", 0);
                if (disable != null) disable.Invoke(sensorRadar, null);
                else { ((Behaviour)sensorRadar).enabled = false; Destroy(sensorRadar); }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Buccaneer] radar failure: " + (e.InnerException ?? e).Message);
                if (sensorRadar) Destroy(sensorRadar);
            }
        }

        // 1.3.3 blue screen (pilot: "have the 3 screens turn blue with the same error text like stock planes do if the nose falls
        // off"): game 0.35 TargetCam_OnDetach (nose or cockpit off) sets targetScreenRenderer.material = GameAssets.BSOD, which the
        // editor points at our master screen; that fills slot 0 only, so every other slot takes the same material here. A
        // capsule merely at its Severe stage (still attached) fails the camera without the blue screen.
        void SpreadBlueScreen(Component tc)
        {
            // a TargetCam the stock path destroyed still holds its managed fields
            var screen = !ReferenceEquals(tc, null) ? FieldOf(tc.GetType(), "targetScreenRenderer")?.GetValue(tc) as Renderer : null;
            if (!screen) return;
            var mats = screen.sharedMaterials;
            if (mats.Length < 2 || !mats[0] || !mats[0].name.StartsWith("BSOD", StringComparison.Ordinal)) return;
            for (int i = 1; i < mats.Length; i++) mats[i] = mats[0];
            screen.sharedMaterials = mats;
        }

        void FailTargetCam(Component tc, bool alive, bool blueScreen = true)
        {
            targetCamFailed = true;
            // read before anything is destroyed; a destroyed TargetCam's managed fields still hold its cameras
            var sensorCam = sensorCamField?.GetValue(tc) as Camera;
            var sensorUiCam = sensorUiCamField?.GetValue(tc) as Camera;
            try
            {
                var t = tc.GetType();
                // hide both tac-screen camera windows (TacScreen listens to onCamToggle; camMode 0 target, 2 landing)
                if (FieldOf(t, "onCamToggle")?.GetValue(tc) is Delegate toggle)
                {
                    var argType = toggle.GetType().GetGenericArguments()[0];
                    var en = argType.GetField("enabled", Fields); var mode = argType.GetField("camMode", Fields);
                    foreach (int m in new[] { 0, 2 })
                    {
                        object arg = Activator.CreateInstance(argType);
                        en?.SetValue(arg, false);
                        mode?.SetValue(arg, mode.FieldType.IsEnum ? Enum.ToObject(mode.FieldType, m) : (object)m);
                        try { toggle.DynamicInvoke(arg); }
                        catch (Exception e) { Debug.LogWarning("[Buccaneer] target camera window off: " + (e.InnerException ?? e).Message); }
                    }
                }
                if (alive)
                {
                    ((Behaviour)tc).enabled = false;
                    if (!blueScreen) FieldOf(t, "targetScreenRenderer")?.SetValue(tc, null);
                    var detach = MethodIn(t, "TargetCam_OnDetach", 1);
                    if (detach != null) detach.Invoke(tc, new[] { FieldOf(t, "attachedPart")?.GetValue(tc) });
                    else Destroy(tc);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Buccaneer] target camera failure: " + (e.InnerException ?? e).Message);
                if (alive && tc) Destroy(tc);
            }
            if (sensorCam) sensorCam.enabled = false;
            if (sensorUiCam) sensorUiCam.enabled = false;
            ClearRenderTexture(landingCamTexture); ClearRenderTexture(stockCamTexture);
            if (blueScreen) SpreadBlueScreen(tc);
        }

        // ---------------------------------------------------------------- 0.11.24 bay camera, bay screen and radar altimeter
        // Blender v.51 (Cockpit v.12). The bay screen on the dash top row shows the belly camera (camMountBay, a small fairing just
        // aft of the bay, looking forward along the belly) from the moment the bay starts opening until bayCamHold seconds after
        // it shuts; the mod's own camera renders into bayCamTexture (the screen's emission map) only then. With the bay shut the
        // screen shows the bay store's short name and how many are left on the door (BAY STORES / QTY), in the overhead LED
        // atlases. The LED cells and labels are moved behind the display while the camera shows (renderers stay enabled: they
        // are in cockpitRenderers, which the game switches with the view). The altimeter needle shows Unit.radarAlt on a
        // piecewise dial: 0-100 m linear over -135..-45 deg, 100 m-1 km and 1-10 km logarithmic over 90 deg each.
        [SerializeField] Transform bayCamMount;
        [SerializeField] Quaternion bayCamLocalRotation = Quaternion.identity;
        [SerializeField] float bayCamFov = 80f, bayCamHold = 2f;
        [SerializeField] RenderTexture bayCamTexture;
        [SerializeField] Renderer[] bayScreenName, bayScreenQty;
        [SerializeField] Transform[] bayScreenIdle;
        [SerializeField] Vector3[] bayScreenIdleRest;
        [SerializeField] Vector3[] bayScreenIdleHidden;
        [SerializeField] Transform altNeedle;
        [SerializeField] Vector3 altNeedleAxis = Vector3.forward;
        [SerializeField] Quaternion altNeedleRest = Quaternion.identity;
        Camera bayCam;
        float bayCamUntil = -1f, bayScreenNext;
        bool bayCamOn, bayScreenCleared;
        // 1.0.1 bay camera fix: URP settings copied from the native target camera, and a fail-safe that shuts the camera off
        // if "RenderTexture.Create failed" keeps arriving while it is on (SuperBuccaneerBayCamera.cs).
        readonly RenderTextureErrorWatch bayCamErrors = new RenderTextureErrorWatch();
        bool bayCamFailed;
        int bayCamStockMask;
        float bayCamMaskNext;

        // Adds the layers our airframe and stores use to the bay camera's culling mask (stores change as they are fired).
        void UpdateBayCamMask()
        {
            if (!bayCam || Time.time < bayCamMaskNext) return;
            bayCamMaskNext = Time.time + 2f;
            int own = BayCameraSetup.AircraftLayers(transform);
            int mask = bayCamStockMask | own;
            if (bayCam.cullingMask != mask) bayCam.cullingMask = mask;
        }
        FieldInfo altRadarField;
        public float AltShown { get; private set; }
        public bool BayCameraOn => bayCamOn;

        public void ConfigureBayCamera(Transform mount, Quaternion localRotation, float fov, RenderTexture texture, Renderer[] name, Renderer[] qty,
                                       Transform[] idle, Vector3[] idleHidden)
        {
            bayCamMount = mount; bayCamLocalRotation = localRotation; bayCamFov = fov; bayCamTexture = texture;
            bayScreenName = name; bayScreenQty = qty; bayScreenIdle = idle; bayScreenIdleHidden = idleHidden;
            bayScreenIdleRest = idle != null ? idle.Select(t => t ? t.localPosition : Vector3.zero).ToArray() : null;
        }
        public void ConfigureAltimeter(Transform needle, Vector3 axis)
        {
            altNeedle = needle; altNeedleAxis = axis; altNeedleRest = needle ? needle.localRotation : Quaternion.identity;
        }
        // Dial angle in degrees clockwise from 12 o'clock for a radar altitude in metres.
        public static float AltimeterDegrees(float metres) =>
            metres <= 100f ? -135f + .9f * Mathf.Max(metres, 0f) : Mathf.Min(135f, -45f + 90f * Mathf.Log10(metres / 100f));
        public void PoseAltimeter(float metres)
        {
            if (altNeedle) altNeedle.localRotation = altNeedleRest * Quaternion.AngleAxis(AltimeterDegrees(metres) + 135f, altNeedleAxis);
        }

        Camera EnsureBayCam()
        {
            if (bayCam || !bayCamMount) return bayCam;
            var go = new GameObject("Bay camera (runtime)");
            Camera stock = null;
            try
            {
                if (!targetCamC && aircraft) targetCamC = FieldOf(aircraft.GetType(), "targetCam")?.GetValue(aircraft) as Component;
                if (targetCamC) stock = FieldOf(targetCamC.GetType(), "cam")?.GetValue(targetCamC) as Camera;
            }
            catch (Exception) { }
            bayCam = go.AddComponent<Camera>();
            if (stock) bayCam.CopyFrom(stock);
            go.transform.SetParent(bayCamMount, false);
            var s = bayCamMount.lossyScale;
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = bayCamLocalRotation;
            go.transform.localScale = new Vector3(1f / Mathf.Max(1e-6f, s.x), 1f / Mathf.Max(1e-6f, s.y), 1f / Mathf.Max(1e-6f, s.z));
            GameCompat.EnsureDepth(bayCamTexture);   // Unity 6 render graph: a camera output needs a depth buffer
            bayCam.targetTexture = bayCamTexture; bayCam.fieldOfView = bayCamFov; bayCam.nearClipPlane = .05f;
            bayCam.farClipPlane = Mathf.Max(bayCam.farClipPlane, 8000f); bayCam.ResetAspect(); bayCam.enabled = false;
            BayCameraSetup.Configure(stock, bayCam);
            bayCamStockMask = bayCam.cullingMask;
            // nothing near the camera may be culled away: no occlusion culling, no per-layer cull distances (far plane only)
            bayCam.useOcclusionCulling = false;
            bayCam.layerCullDistances = new float[32];   // (layerCullSpherical is built-in pipeline only; Unity 6 warns on it)
            return bayCam;
        }

        void ClearBayTexture()
        {
            if (!bayCamTexture) return;
            var prev = RenderTexture.active;
            RenderTexture.active = bayCamTexture; GL.Clear(true, true, Color.black); RenderTexture.active = prev;
        }

        void SetBayCamera(bool on)
        {
            bayCamOn = on;
            var cam = on ? EnsureBayCam() : bayCam;
            if (on) { bayCamErrors.Hook(); bayCamMaskNext = 0f; UpdateBayCamMask(); }
            if (cam) cam.enabled = on;
            bayCamErrors.On = on && cam;
            if (!on) ClearBayTexture();
            if (bayScreenIdle != null)
                for (int i = 0; i < bayScreenIdle.Length; i++)
                    if (bayScreenIdle[i] && bayScreenIdleRest != null && i < bayScreenIdleRest.Length)
                        bayScreenIdle[i].localPosition = on && bayScreenIdleHidden != null && i < bayScreenIdleHidden.Length ? bayScreenIdleHidden[i] : bayScreenIdleRest[i];
        }

        void UpdateBayScreen()
        {
            if (!bayScreenCleared) { bayScreenCleared = true; ClearBayTexture(); }
            if (lastBootPhase != BootReady) { if (bayCamOn) SetBayCamera(false); return; }   // 0.35 boot: the bay screen stays dark
            float open = previewHeld ? 0f : BayOpenAmount;
            // 1.3.1: with the 57mm gun fitted the door stays open, but the bay camera stays off (pilot).
            if (open > 0f && BayCameraAllowed) bayCamUntil = Time.time + bayCamHold;
            else if (!BayCameraAllowed) bayCamUntil = -1f;
            if (bayCamOn && !bayCamFailed && bayCamErrors.Tripped)
            {
                bayCamFailed = true;
                Debug.LogWarning($"[Buccaneer] bay camera fail-safe: {bayCamErrors.WhileOn} render-texture errors with it on ({bayCamErrors.WhileOff} with it off); " +
                                 "bay camera off for the rest of this flight, the bay screen shows the stores page.");
            }
            // 1.0.3 performance: the bay camera and the stores page are only seen on this aircraft's own cockpit screen, so they
            // run only in its cockpit view (every AI and remote SB-3 used to render a scene camera on each bomb run).
            bool viewed = CockpitViewed;
            bool want = viewed && BayCameraAllowed && !bayCamFailed && Time.time < bayCamUntil && bayCamMount && bayCamTexture;
            if (want != bayCamOn) SetBayCamera(want);
            if (want) UpdateBayCamMask();
            if (want || !viewed || Time.time < bayScreenNext) return;
            bayScreenNext = Time.time + StoresReadoutSeconds;
            try
            {
                string name = ""; int left = 0; bool any = false;
                if (BayGunFitted == 1 && bayGun)
                {
                    // 1.3.1: the bay gun page: its name and rounds left.
                    any = true;
                    weaponInfoField = weaponInfoField ?? Field(bayGun, "info");
                    name = WeaponLabel(weaponInfoField?.GetValue(bayGun) as UnityEngine.Object);
                    left = BayGunAmmo();
                }
                else
                    foreach (var s in bayStores)
                    {
                        if (!s) continue;
                        any = true;
                        firedField = firedField ?? Field(s, "fired");
                        if (!(firedField != null && firedField.GetValue(s) is bool f && f)) left++;
                        if (name.Length == 0)
                        {
                            weaponInfoField = weaponInfoField ?? Field(s, "info");
                            name = WeaponLabel(weaponInfoField?.GetValue(s) as UnityEngine.Object);
                        }
                    }
                if (!any) name = "EMPTY";
                var text = LedText(name, bayScreenName?.Length ?? 0);
                for (int i = 0; i < text.Length; i++) SetLedCell(bayScreenName[i], text[i], true);
                ShowNumber(bayScreenQty, left);
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] bay screen: " + e.Message); bayScreenNext = Time.time + 5f; }
        }

        // 1.1.1 performance: called only in this aircraft's cockpit view; "snap" (the frame the view is entered) shows the
        // present height at once.
        void UpdateAltimeter(bool snap = false)
        {
            if (!altNeedle || !aircraft) return;
            altRadarField = altRadarField ?? FieldOf(aircraft.GetType(), "radarAlt");
            float h = Read(altRadarField, aircraft, 0f);
            AltShown = snap ? h : Mathf.Lerp(AltShown, h, 1f - Mathf.Exp(-Time.deltaTime * 8f));
            PoseAltimeter(AltShown);
        }
    }

    // 0.11.23: a child of a scaled hit hull at unit world scale. It lives on the hull itself, so it keeps working after the
    // section breaks off as debris or the aircraft root is disabled. When the hull's child count changes it moves any new
    // stock DamageParticles child under itself, keeping the effect's world pose and local scale. When the game later
    // detaches the effect into the world, its local scale stays the authored one instead of becoming the hull's 100.
    // Runtime-created only: no serialized fields (0.11.15 rule).
    public sealed class UnitScaleEffectAnchor : MonoBehaviour
    {
        public const string AnchorName = "Damage effects (unit scale)";
        internal bool wasMirrored;
        Transform hull;
        Type particlesType;
        int childCount = -1;

        public static UnitScaleEffectAnchor Attach(Transform hull, Type particlesType)
        {
            var s = hull.lossyScale;
            if (Mathf.Abs(s.x) < 1e-6f || Mathf.Abs(s.y) < 1e-6f || Mathf.Abs(s.z) < 1e-6f) return null;
            if (Mathf.Abs(s.x - 1f) < 0.01f && Mathf.Abs(s.y - 1f) < 0.01f && Mathf.Abs(s.z - 1f) < 0.01f) return null;
            var existing = hull.Find(AnchorName);
            if (existing && existing.TryGetComponent<UnitScaleEffectAnchor>(out var old)) return old;
            var go = new GameObject(AnchorName) { layer = hull.gameObject.layer };
            var t = go.transform;
            t.SetParent(hull, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            // 1.0.1 (pilot: "the smoke gets momentarily inverted in color"): lit smoke under a mirrored transform takes its
            // light from the wrong side. lossyScale cannot show a mirror hidden in a rotated, scaled FBX chain, so check the
            // anchor's world matrix and flip one axis if its determinant is negative.
            bool mirrored = t.localToWorldMatrix.determinant < 0f;
            if (mirrored) t.localScale = Vector3.Scale(t.localScale, new Vector3(-1f, 1f, 1f));
            var anchor = go.AddComponent<UnitScaleEffectAnchor>();
            anchor.wasMirrored = mirrored;
            anchor.hull = hull;
            anchor.particlesType = particlesType;
            anchor.Adopt();
            return anchor;
        }

        void LateUpdate()
        {
            if (!hull || hull.childCount == childCount) return;
            Adopt();
        }

        // 1.0.3 crash cost: no log line per adoption (every hit that spawned fragments logged one).
        void Adopt()
        {
            for (int c = hull.childCount - 1; c >= 0; c--)
            {
                var child = hull.GetChild(c);
                if (child == transform || !child.GetComponent(particlesType)) continue;
                var position = child.position;
                var rotation = child.rotation;
                var scale = child.localScale;
                child.SetParent(transform, false);
                child.SetPositionAndRotation(position, rotation);
                child.localScale = scale;
            }
            childCount = hull.childCount;
        }
    }
}

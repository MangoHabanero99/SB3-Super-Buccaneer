using System;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    // 0.35 compatibility helpers. The game changed several internals the mod reaches by reflection; each helper here names
    // what 0.34.6 had and what 0.35 has, so a later game update can be checked against one place.
    internal static class GameCompat
    {
        const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // 0.34.6: UnitPart.detachedFromUnit (bool field). 0.35: the field is gone; UnitPart.IsDetached() returns
        // attachInfo.Detached, and attachInfo is a struct (so a boxed copy of it can never be written back).
        interface IDetachedReader { bool IsDetached(Component part); }

        sealed class DetachedReader<T> : IDetachedReader where T : Component
        {
            readonly Func<T, bool> read;
            public DetachedReader(MethodInfo method) { read = (Func<T, bool>)Delegate.CreateDelegate(typeof(Func<T, bool>), method); }
            public bool IsDetached(Component part) { var typed = part as T; return typed != null && read(typed); }
        }

        static IDetachedReader detachedReader;
        static bool detachedTried;

        public static bool PartDetached(Component part)
        {
            if (!part) return false;
            if (detachedReader == null)
            {
                if (detachedTried) return false;
                detachedTried = true;
                for (var type = part.GetType(); type != null && detachedReader == null; type = type.BaseType)
                {
                    var method = type.GetMethod("IsDetached", Declared, null, Type.EmptyTypes, null);
                    if (method != null && method.ReturnType == typeof(bool))
                        detachedReader = (IDetachedReader)Activator.CreateInstance(typeof(DetachedReader<>).MakeGenericType(type), method);
                }
                if (detachedReader == null)
                {
                    Debug.LogWarning("[Buccaneer] UnitPart.IsDetached not found; section loss is not detected.");
                    return false;
                }
            }
            return detachedReader.IsDetached(part);
        }

        // ---- Audio and engine sources (0.35) ----
        // 0.34.6: Turbojet.turbineAudio / turbineMaxPitch, JetNozzle.thrustAudio / thrustMaxVolume / directionalVolumeMult / camDistance.
        // 0.35 replaced them with Turbojet.turbineSpoolAudio / turbineIntakeAudio (+ clips, pitch and volume), JetNozzle.thrustAudioVolume,
        // Afterburner.distantSource / interiorSound / exteriorSound, and seven Aircraft air-noise sources plus Aircraft.nozzles; the
        // game dereferences all of them every FixedUpdate, so a prefab built for 0.34.6 floods the log with NullReferenceExceptions.
        // The prefab still carries the old names (their values are dropped on load), so at spawn this builds the new sources from a
        // stock jet's, once per aircraft. Remove it when the prefab is rebuilt against the 0.35 assemblies.
        static readonly string[] AircraftSources =
        {
            "distantAudio", "turbineAirAudio", "intakeAirAudio", "intakeAirDistantAudio",
            "exhaustAirMinAudio", "exhaustAirMaxAudio", "exhaustAirDistantAudio",
        };

        static readonly string[] AircraftScalars =
        {
            "useDirectionalAudio", "turbineAirBasePitch", "turbineAirPitchRange", "flightSoundVolume",
        };

        static readonly string[] AircraftClips = { "turbineAirInteriorSound", "turbineAirExteriorSound" };

        internal static FieldInfo Fld(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        static T Get<T>(object owner, string name)
        {
            var field = owner == null ? null : Fld(owner.GetType(), name);
            return field != null && field.GetValue(owner) is T value ? value : default(T);
        }

        static void Set(object owner, string name, object value)
        {
            var field = owner == null ? null : Fld(owner.GetType(), name);
            if (field != null && (value == null || field.FieldType.IsInstanceOfType(value))) field.SetValue(owner, value);
        }

        static AudioSource CloneSource(AudioSource template, Transform parent, string name, Component owner)
        {
            if (!template) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var copy = go.AddComponent<AudioSource>();
            copy.clip = template.clip;
            copy.outputAudioMixerGroup = template.outputAudioMixerGroup;
            copy.volume = template.volume;
            copy.pitch = template.pitch;
            copy.loop = template.loop;
            copy.priority = template.priority;
            copy.spatialBlend = template.spatialBlend;
            copy.spread = template.spread;
            copy.dopplerLevel = template.dopplerLevel;
            copy.minDistance = template.minDistance;
            copy.maxDistance = template.maxDistance;
            copy.rolloffMode = template.rolloffMode;
            copy.reverbZoneMix = template.reverbZoneMix;
            copy.panStereo = template.panStereo;
            copy.bypassEffects = template.bypassEffects;
            copy.bypassListenerEffects = template.bypassListenerEffects;
            copy.bypassReverbZones = template.bypassReverbZones;
            copy.ignoreListenerPause = template.ignoreListenerPause;
            copy.ignoreListenerVolume = template.ignoreListenerVolume;
            if (template.rolloffMode == AudioRolloffMode.Custom)
                copy.SetCustomCurve(AudioSourceCurveType.CustomRolloff, template.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            copy.SetCustomCurve(AudioSourceCurveType.SpatialBlend, template.GetCustomCurve(AudioSourceCurveType.SpatialBlend));
            copy.SetCustomCurve(AudioSourceCurveType.Spread, template.GetCustomCurve(AudioSourceCurveType.Spread));
            copy.SetCustomCurve(AudioSourceCurveType.ReverbZoneMix, template.GetCustomCurve(AudioSourceCurveType.ReverbZoneMix));
            var low = template.GetComponent<AudioLowPassFilter>();
            if (low) { var f = go.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = low.cutoffFrequency; f.lowpassResonanceQ = low.lowpassResonanceQ; }
            var high = template.GetComponent<AudioHighPassFilter>();
            if (high) { var f = go.AddComponent<AudioHighPassFilter>(); f.cutoffFrequency = high.cutoffFrequency; f.highpassResonanceQ = high.highpassResonanceQ; }
            if (copy.loop && copy.clip) copy.Play();
            return copy;
        }

        // Stock aircraft to copy from, the T/A-30 trainer (the SB-3's 0.34.6 engine donor) first. Each source is taken from the
        // first of them that has it: the trainer has no afterburner and no distant engine source.
        static System.Collections.Generic.List<Component> donors;

        static System.Collections.Generic.List<Component> Donors(Component aircraft)
        {
            if (donors != null) return donors;
            donors = new System.Collections.Generic.List<Component>();
            var encyclopedia = aircraft.GetType().Assembly.GetType("Encyclopedia", false);
            var instance = encyclopedia?.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
            var list = Get<System.Collections.IEnumerable>(instance, "aircraft");
            if (list == null) { donors = null; return new System.Collections.Generic.List<Component>(); }
            foreach (var definition in list)
            {
                var prefab = Get<GameObject>(definition, "unitPrefab");
                if (!prefab) continue;
                var donor = prefab.GetComponent(aircraft.GetType());
                var jet = donor ? FirstJet(donor) : null;
                if (jet == null) continue;
                // Donors are chosen by having the 0.35 sources, not by name: a prefab built for 0.34.6 (ours, the A-55B, anyone
                // else's mod jet) has none of the aircraft's air-noise sources and none of the engine's spool / intake sources,
                // so it drops out whoever made it. A stock 0.35 prefab needs only one of them: requiring both the turbine air and
                // the spool source dropped the stock UFO, the only donor of one source (13 -> 12 built, 2026-12-18 log).
                if (!System.Linq.Enumerable.Any(AircraftSources, n => Get<AudioSource>(donor, n)) &&
                    !Get<AudioSource>(jet, "turbineSpoolAudio") && !Get<AudioSource>(jet, "turbineIntakeAudio")) continue;
                if (Get<string>(definition, "code") == "T/A-30") donors.Insert(0, donor); else donors.Add(donor);
            }
            return donors;
        }

        static Component FirstJet(Component aircraft)
        {
            var jetType = aircraft.GetType().Assembly.GetType("Turbojet", false);
            return jetType == null ? null : aircraft.GetComponentInChildren(jetType, true);
        }

        static object FirstNozzle(Component aircraft) => Get<Array>(FirstJet(aircraft), "nozzles")?.GetValue(0);

        static object FirstBurner(Component aircraft)
        {
            var jetType = aircraft.GetType().Assembly.GetType("Turbojet", false);
            if (jetType == null) return null;
            foreach (var jet in aircraft.GetComponentsInChildren(jetType, true))
            {
                var nozzles = Get<Array>(jet, "nozzles");
                if (nozzles == null) continue;
                foreach (var nozzle in nozzles)
                {
                    var burners = Get<Array>(nozzle, "afterburners");
                    if (burners != null && burners.Length != 0 && burners.GetValue(0) != null) return burners.GetValue(0);
                }
            }
            return null;
        }

        // The first donor whose part (picked by `part`) has `name` set; the part is returned so scalars come from the same jet.
        static object FromDonors(Component aircraft, Func<Component, object> part, string name, out string donorName)
        {
            foreach (var donor in Donors(aircraft))
            {
                var owner = part(donor);
                var field = owner == null ? null : Fld(owner.GetType(), name);
                var value = field?.GetValue(owner);
                if (value is UnityEngine.Object unityObject ? (bool)unityObject : value != null) { donorName = donor.name; return owner; }
            }
            donorName = null;
            return null;
        }

        // Awake: build every missing source before the game's own Awake/Start code and the first cockpit-sound switch use them.
        public static System.Collections.Generic.List<AudioSource> RepairAudio(Component aircraft, Component[] jets)
        {
            var built = new System.Collections.Generic.List<AudioSource>();
            if (!aircraft) return built;
            var type = aircraft.GetType();
            if (Fld(type, "turbineAirAudio") == null) return built;              // 0.34.6: nothing to repair
            var used = new System.Collections.Generic.HashSet<string>();
            int missing = 0;

            AudioSource Build(object target, Transform parent, Func<Component, object> part, string name)
            {
                if (target == null || Get<AudioSource>(target, name)) return null;
                var owner = FromDonors(aircraft, part, name, out var from);
                var source = owner == null ? null : CloneSource(Get<AudioSource>(owner, name), parent, "Audio " + name, aircraft);
                if (source) { Set(target, name, source); built.Add(source); used.Add(from); }
                else missing++;
                return source;
            }

            void Copy(object target, Func<Component, object> part, string name, bool onlyIfUnset)
            {
                if (target == null) return;
                var current = Fld(target.GetType(), name)?.GetValue(target);
                bool unset = current == null || (current is UnityEngine.Object o && !o) || (current is float f && f == 0f);
                if (onlyIfUnset && !unset) return;
                var owner = FromDonors(aircraft, part, name, out var from);
                if (owner != null) { Set(target, name, Fld(owner.GetType(), name).GetValue(owner)); used.Add(from); }
            }

            Func<Component, object> self = d => d, jetOf = FirstJet, nozzleOf = FirstNozzle, burnerOf = FirstBurner;

            bool fresh = !Get<AudioSource>(aircraft, "turbineAirAudio");
            foreach (var name in AircraftSources) Build(aircraft, aircraft.transform, self, name);
            // Scalars go with the turbine-air source they tune, so they come from the same donor (never mixed); once only.
            if (fresh)
            {
                var owner = FromDonors(aircraft, self, "turbineAirAudio", out var from);
                if (owner != null)
                {
                    foreach (var name in AircraftScalars) Set(aircraft, name, Fld(type, name)?.GetValue(owner));
                    foreach (var name in AircraftClips) Set(aircraft, name, Fld(type, name)?.GetValue(owner));
                }
            }

            var nozzleType = type.Assembly.GetType("JetNozzle", false);
            var nozzles = new System.Collections.Generic.List<object>();
            if (jets != null)
            {
                foreach (var jet in jets)
                {
                    if (!jet) continue;
                    Build(jet, jet.transform, jetOf, "turbineSpoolAudio");
                    Build(jet, jet.transform, jetOf, "turbineIntakeAudio");
                    foreach (var name in new[] { "interiorSpoolSound", "exteriorSpoolSound", "turbineAudioBasePitch", "turbineAudioPitchRange", "turbineAudioVolume" })
                        Copy(jet, jetOf, name, true);
                    var own = Get<Array>(jet, "nozzles");
                    if (own != null) foreach (var nozzle in own) if (nozzle != null && !nozzles.Contains(nozzle)) nozzles.Add(nozzle);
                }
            }
            if (nozzleType != null && nozzles.Count != 0 && (Get<Array>(aircraft, "nozzles")?.Length ?? 0) == 0)
            {
                var array = Array.CreateInstance(nozzleType, nozzles.Count);
                for (int i = 0; i < nozzles.Count; i++) array.SetValue(nozzles[i], i);
                Set(aircraft, "nozzles", array);
            }
            foreach (var nozzle in nozzles)
            {
                Copy(nozzle, nozzleOf, "thrustAudioVolume", true);
                var burners = Get<Array>(nozzle, "afterburners");
                if (burners == null) continue;
                var parent = nozzle is Component c ? c.transform : aircraft.transform;
                foreach (var burner in burners)
                {
                    if (burner == null) continue;
                    Build(burner, parent, burnerOf, "distantSource");
                    // The cockpit switch swaps source.clip for these; keep the SB-3's own reheat sound inside and out.
                    var ownClip = Get<AudioSource>(burner, "source")?.clip;
                    foreach (var name in new[] { "interiorSound", "exteriorSound" })
                    {
                        if (Get<AudioClip>(burner, name)) continue;
                        if (ownClip) Set(burner, name, ownClip); else Copy(burner, burnerOf, name, true);
                    }
                    // 0.35 no longer has the stock clip "afterburner" the prefab's reheat source pointed at
                    var burnerSource = Get<AudioSource>(burner, "source");
                    if (burnerSource && !burnerSource.clip)
                    {
                        burnerSource.clip = Get<AudioClip>(burner, "exteriorSound");
                        if (burnerSource.clip && burnerSource.loop && burnerSource.isActiveAndEnabled) burnerSource.Play();
                    }
                    Copy(burner, burnerOf, "afterburnerVolume", true);
                }
                // 0.35 has no stock material "engineglow_blue", the SB-3 nozzle glow particles' material
                var glow = Get<ParticleSystem>(nozzle, "glow");
                var glowRenderer = glow ? glow.GetComponent<ParticleSystemRenderer>() : null;
                if (glowRenderer && !glowRenderer.sharedMaterial)
                    foreach (var donor in Donors(aircraft))
                    {
                        var stockGlow = Get<ParticleSystem>(FirstNozzle(donor), "glow");
                        var stockRenderer = stockGlow ? stockGlow.GetComponent<ParticleSystemRenderer>() : null;
                        if (stockRenderer && stockRenderer.sharedMaterial) { glowRenderer.sharedMaterial = stockRenderer.sharedMaterial; used.Add(donor.name); break; }
                    }
            }
            if (built.Count != 0 || missing != 0)
                Debug.Log("[Buccaneer] 0.35 audio repair: built " + built.Count + " sources from " + string.Join(", ", used) +
                    (missing != 0 ? "; " + missing + " not found on any stock jet" : "") + ".");
            return built;
        }

        // Start: the game's Awakes register sources for doppler whether they are set or not; add ours once and drop the nulls.
        public static void RegisterRepairedAudio(Component aircraft, System.Collections.Generic.List<AudioSource> built)
        {
            var doppler = Get<System.Collections.IList>(aircraft, "dopplerSounds");
            if (doppler == null) return;
            for (int i = doppler.Count - 1; i >= 0; i--) if (!(doppler[i] as AudioSource)) doppler.RemoveAt(i);
            if (built != null) foreach (var source in built) if (source && !doppler.Contains(source)) doppler.Add(source);
        }
        // ---- Simplified-physics lift point (0.35, pilot's log 2026-12-17: 90,350 "trying to apply force ... at too great a
        // distance" lines, then an SB-3 at 1e13 m) ----
        // AeroPart.centerOfLift is our lever arm from the aircraft's centre of mass to the surface, in metres in the lift
        // transform's axes (SuperBuccaneerBuilder.Area). The job takes a copy once, in GetOrCreateJobField (from
        // AeroPart_OnInitialize), and turns it into torque by rotation only (AeroJob_Math: force x -(rotation * arm)), as
        // intended. 0.35 Simplified physics (AeroPart.ApplyJobFields, simplePhysics) instead reads the component's field live
        // and pushes the root body at liftNormal.TransformPoint(centerOfLift): that point takes the lift transform's scale
        // (ours sit under the model's 100x import, so a 6 m arm landed 600 m out), and even at scale 1 it would add the arm to a
        // point that already is the surface. The game logs the distance but applies the force anyway.
        // Fix: once the game has made a part's job copy (AeroPart_OnInitialize, run from Unit.onInitialize), zero the
        // component's field: the complex job keeps its arm; the simplified push lands on liftNormal.position, which is the
        // right moment about the root body. Never create the job copy ourselves: OnInitialize sets airfoilID just before it
        // creates the copy, and an early copy kept the wrong airfoil (1.3.3 first try: every AI SB-3 tore apart at spawn).
        // Systems calls this from Start and again from Unit.onInitialize (subscribed in Start, so after every AeroPart's own
        // handler). Returns how many arm-carrying parts still have no job (remote copies never get one).
        static FieldInfo liftArm, liftJobFields;
        static PropertyInfo liftJobCreated;
        public static int SplitLiftArm(System.Collections.Generic.IList<Component> parts, ref int moved)
        {
            int waiting = 0;
            try
            {
                if (parts == null || parts.Count == 0 || !parts[0]) return 0;
                if (liftArm == null)
                {
                    for (var t = parts[0].GetType(); t != null && (liftArm == null || liftJobFields == null); t = t.BaseType)
                    {
                        liftArm = liftArm ?? t.GetField("centerOfLift", Declared);
                        liftJobFields = liftJobFields ?? t.GetField("JobFields", Declared);
                    }
                    liftJobCreated = liftJobFields?.FieldType.GetProperty("IsCreated", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (liftArm == null || liftArm.FieldType != typeof(Vector3) || liftJobCreated == null)
                    { liftArm = null; Debug.LogWarning("[Buccaneer] 0.35 lift arm: AeroPart fields not found; Simplified physics keeps the scaled lift point."); return 0; }
                }
                foreach (var part in parts)
                {
                    if (!part || (Vector3)liftArm.GetValue(part) == Vector3.zero) continue;
                    if (!(bool)liftJobCreated.GetValue(liftJobFields.GetValue(part), null)) { waiting++; continue; }
                    liftArm.SetValue(part, Vector3.zero);
                    moved++;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Buccaneer] 0.35 lift arm failed: " + e.Message); }
            return waiting;
        }

        // ---- Massless parts (0.35) ----
        // 0.34.6 AeroPart.CreateRB left a part alone when it had no mass (it rode its parent's body). 0.35 CreateRB first
        // unparents every attached AeroPart (SetParent(null)) and only then gives the massed ones a Rigidbody; a massless part
        // is left standing in the world and writes its zero mass, damping and centre of mass onto the root body it shares.
        // The SB-3 has massless lift and control parts (the "Hinge native" control surfaces, wing physics, the all-moving
        // tailplane), the fuselage hull, the engines and nozzles, the nose and the gear stations. Each is put back under its
        // authored parent at every physics-mode switch (Aircraft.onSetPhysicsLod, fired after the switch in complex mode and
        // before the merge in simple mode, and by the spawn-menu preview).
        const int HingeJointFlag = 20;   // 0.35 CreateJoints: solverIterations at or above this builds a HingeJoint

        sealed class RidingPart
        {
            internal Component part;
            internal Transform parent;
            internal Vector3 position;
            internal Quaternion rotation;
            internal Vector3 scale;
        }

        public static void BindMasslessParts(Component aircraft)
        {
            if (!aircraft) return;
            var aeroType = aircraft.GetType().Assembly.GetType("AeroPart", false);
            var physicsEvent = aircraft.GetType().GetEvent("onSetPhysicsLod", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (aeroType == null || physicsEvent == null) return;                // 0.34.6: CreateRB leaves massless parts alone
            var root = aircraft.GetComponent(aeroType);
            var riders = new System.Collections.Generic.List<RidingPart>();
            foreach (var part in aircraft.GetComponentsInChildren(aeroType, true))
            {
                if (part == root || Get<float>(part, "mass") != 0f || !part.transform.parent) continue;
                riders.Add(new RidingPart { part = part, parent = part.transform.parent, position = part.transform.localPosition, rotation = part.transform.localRotation, scale = part.transform.localScale });
            }
            // 0.35 AeroPart.CreateJoints treats PartJoint.solverIterations >= 20 as "make a sprung HingeJoint" (spring
            // iterations x 100, damper iterations x 0.5, break force x 100, unbreakable torque); 0.34.6 built the same fixed
            // joint for every value and only copied a value other than 6 to the part's body. The SB-3's 26 main structural
            // joints carry 22 (the perf pass's solver count), so 0.35 turned the airframe into weak unbreakable hinges that
            // flail and fling sections in a crash. They are set to 19 before the first switch, and each switch to complex
            // physics puts the authored count back on the part's body, which is all 0.34.6 did with it.
            var iterations = new System.Collections.Generic.List<(Component part, int count)>();
            foreach (var part in aircraft.GetComponentsInChildren(aeroType, true))
            {
                int highest = 0;
                var joints = Get<Array>(part, "joints");
                if (joints != null)
                    foreach (var joint in joints)
                    {
                        if (joint == null) continue;
                        int count = Get<int>(joint, "solverIterations");
                        if (count < HingeJointFlag) continue;
                        highest = Math.Max(highest, count);
                        Set(joint, "solverIterations", HingeJointFlag - 1);
                    }
                if (highest != 0) iterations.Add((part, highest));
            }
            if (riders.Count == 0 && iterations.Count == 0) return;
            Action restore = () =>
            {
                foreach (var rider in riders)
                {
                    if (!rider.part || !rider.parent || PartDetached(rider.part)) continue;
                    var t = rider.part.transform;
                    if (t.parent == rider.parent) continue;
                    t.SetParent(rider.parent, false);
                    t.localPosition = rider.position;
                    t.localRotation = rider.rotation;
                    // CreateRB unparents with worldPositionStays, which turns the local scale into the world scale (x100 under
                    // the FBX nodes); SetParent(.., false) keeps it, so the authored scale has to be put back too.
                    t.localScale = rider.scale;
                }
                // The root body's mass, centre of mass and inertia are put back by Systems' mass pass (it already undid the
                // same zero-mass overwrite in 0.34.6), so only the transforms are restored here.
                if (Get<bool>(aircraft, "simplePhysics")) return;
                foreach (var (part, count) in iterations)
                {
                    var body = part ? Get<Rigidbody>(part, "rb") : null;
                    if (body && body.gameObject == part.gameObject && body.solverIterations < count) body.solverIterations = count;
                }
            };
            physicsEvent.AddEventHandler(aircraft, restore);
            Debug.Log("[Buccaneer] 0.35 physics: " + riders.Count + " massless parts ride their authored parent through physics-mode switches; " + iterations.Count + " parts keep fixed joints (solver iterations restored on their bodies).");
        }

        // ---- Cockpit warning lights (0.35) ----
        // 0.35 CockpitWarningLights.Update lights a terrain-warning lamp (terrainWarningRenderer) and needs a warning clip;
        // with no lamp it throws every frame before it reaches the missile-warning lights. The SB-3 cockpit has no such lamp
        // yet, so it gets an empty renderer (nothing to draw) and the stock clip.
        public static void RepairWarningLights(Component aircraft)
        {
            var type = aircraft ? aircraft.GetType().Assembly.GetType("CockpitWarningLights", false) : null;
            if (type == null || Fld(type, "terrainWarningRenderer") == null) return;
            foreach (var lights in aircraft.GetComponentsInChildren(type, true))
            {
                if (!Get<Renderer>(lights, "terrainWarningRenderer"))
                {
                    var go = new GameObject("Terrain warning lamp (none)");
                    go.transform.SetParent(lights.transform, false);
                    var lamp = go.AddComponent<MeshRenderer>();
                    lamp.enabled = false;
                    Set(lights, "terrainWarningRenderer", lamp);
                }
                if (!Get<AudioClip>(lights, "terrainWarningClip"))
                    foreach (var donor in Donors(aircraft))
                    {
                        var stock = donor.GetComponentInChildren(type, true);
                        var clip = stock ? Get<AudioClip>(stock, "terrainWarningClip") : null;
                        if (clip) { Set(lights, "terrainWarningClip", clip); break; }
                    }
            }
        }

        // ---- Stock textures that 0.35 renamed (0.35) ----
        // Blueprinter resolves stock textures by name; 0.35 has no canopyGrime or scratches_detail, so the inner canopy panes
        // (shader canopy_int) lost those maps. Empty texture slots on materials with a shader listed here are filled from the
        // same slots of the first stock aircraft material on that shader (the trainer's first). One line per shader.
        // A material that takes the stock maps also takes the stock material's own values (intensity, tiling, colour), which
        // were tuned for those maps; the listed properties stay ours (the canopy crack is driven per pane at runtime).
        static readonly (string shader, string[] keep)[] FillFromStockShaders =
        {
            ("canopy_int", new[] { "_Cracks_Tiling", "_Cracked_Amount", "_Grime_Tiling" }),     // our panes' UV0 has its own density
        };

        public static void FillStockTextures(Component aircraft)
        {
            if (!aircraft) return;
            int slots = 0, materials = 0;
            var donorNames = new System.Collections.Generic.HashSet<string>();
            foreach (var (shaderName, keep) in FillFromStockShaders)
            {
                Material donor = null;
                foreach (var stock in Donors(aircraft))
                {
                    foreach (var renderer in stock.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (var m in renderer.sharedMaterials)
                            if (m && m.shader && m.shader.name.IndexOf(shaderName, StringComparison.OrdinalIgnoreCase) >= 0) { donor = m; break; }
                        if (donor) break;
                    }
                    if (donor) break;
                }
                if (!donor) continue;
                var seen = new System.Collections.Generic.HashSet<Material>();
                foreach (var renderer in aircraft.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in renderer.sharedMaterials)
                    {
                        if (!m || !m.shader || !seen.Add(m) || m.shader.name.IndexOf(shaderName, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        int filled = 0;
                        foreach (var property in donor.GetTexturePropertyNames())
                        {
                            if (!m.HasProperty(property) || m.GetTexture(property) || !donor.GetTexture(property)) continue;
                            m.SetTexture(property, donor.GetTexture(property));
                            m.SetTextureScale(property, donor.GetTextureScale(property));
                            m.SetTextureOffset(property, donor.GetTextureOffset(property));
                            filled++;
                        }
                        if (filled == 0) continue;
                        slots += filled; materials++; donorNames.Add(donor.name);
                        foreach (var property in donor.GetPropertyNames(MaterialPropertyType.Float))
                            if (m.HasProperty(property) && Array.IndexOf(keep, property) < 0) m.SetFloat(property, donor.GetFloat(property));
                        foreach (var property in donor.GetPropertyNames(MaterialPropertyType.Vector))
                            if (m.HasProperty(property) && Array.IndexOf(keep, property) < 0) m.SetVector(property, donor.GetVector(property));
                    }
            }
            if (slots != 0) Debug.Log("[Buccaneer] 0.35 stock textures: filled " + slots + " empty slots (and took the stock values) on " + materials + " materials from " + string.Join(", ", donorNames) + ".");
        }
        // ---- Default loadout (0.35) ----
        // 0.34.6 took AircraftParameters.loadouts[1] (Loadout.weapons, one WeaponMount per hardpoint set) as the default; 0.35
        // has one AircraftParameters.DefaultPlayerLoadout (Loadout._mounts = InspectorMount { WeaponMount, CargoLoad }, read
        // through Loadout.mounts = runtimeMounts, built lazily from _mounts). The 0.34.6-built parameters arrive with it empty,
        // so once Blueprinter has put the SB-3 in the encyclopedia it is rebuilt here (polled by the BepInEx plugin). One line
        // per hardpoint set by its mount asset name; a set not listed starts empty. Keep in step with
        // SuperBuccaneerReview.DefaultLoadout (editor).
        const string JsonKey = "SuperBuccaneerS1A_Local";
        static readonly (string set, string mount)[] DefaultLoadout =
        {
            ("Weapon Bay", "SuperBuccaneer_bomb_500_internalx4_flat"),
            ("Inner Wing Pylons", "SuperBuccaneer_AGM_heavy_triple"),
            ("Middle Wing Pylons", "SuperBuccaneer_Rocket2_4Podx3"),
            ("Outer Left Wing Pylon", "SuperBuccaneer_AGM1_double"),
            ("Outer Right Wing Pylon", "SuperBuccaneer_AGM1_double"),
            ("Tail Hook", "SuperBuccaneer_TailHook"),
        };
        static UnityEngine.Object loadoutDoneFor;

        // ---- physical HUD extras (0.35, 1.3.3) ----
        // Pilot, 2026-12-17 (relayed by the SB-10 session, confirmed here: "Yes"): "can you also ensure the HUD is part of the
        // startup sequence like it is for stock planes?". 0.35 IL: BootHandler.Start hides the physical HUD (PhysicalHMDCenter,
        // PhysicalHUDCenter) only when HUDModeManager.IsPhysical3D and PhysicalHUDRoot.LoadingScreen is set; TryStartHUD (our
        // last boot line, {hud_start}) shows it again with the loading screen's startup animation. The loading screen comes with
        // AircraftParameters.physicalHUDExtras (new in 0.35; Aircraft.SetupLocalPlayerAndUI instantiates it, else Resources
        // "<aircraftName>_PhysicalHUDExtras"). Ours were authored on 0.34.6: the field is empty and "Super Buccaneer S.1A" has no
        // resource, so the boot never touched the HUD. Our parameters take the physical extras of the stock jet whose legacy
        // HUDExtras we already use (Fighter1's; by name if no match), set before a spawn reads them. One log line.
        static UnityEngine.Object hudExtrasDoneFor;
        /// <summary>The SB-3's AircraftParameters, once FillPhysicalHudExtras has met them in the encyclopedia.</summary>
        internal static UnityEngine.Object OwnParameters() => hudExtrasDoneFor;
        const string HudDonor = "Fighter1";

        /// <summary>Gives the SB-3's parameters a stock jet's physical HUD extras when it has none; true when nothing is left to do.</summary>
        public static bool FillPhysicalHudExtras()
        {
            var encyclopedia = Type.GetType("Encyclopedia, Assembly-CSharp", false);
            var instance = encyclopedia?.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
            var list = Get<System.Collections.IEnumerable>(instance, "aircraft");
            if (list == null) return false;
            UnityEngine.Object ours = null;
            var others = new System.Collections.Generic.List<UnityEngine.Object>();
            foreach (var definition in list)
            {
                var parameters = Get<UnityEngine.Object>(definition, "aircraftParameters");
                if (!parameters) continue;
                if (Get<string>(definition, "jsonKey") == JsonKey) ours = parameters; else others.Add(parameters);
            }
            if (!ours) return false;
            if (ours == hudExtrasDoneFor) return true;
            var field = Fld(ours.GetType(), "physicalHUDExtras");
            if (field == null || field.GetValue(ours) as GameObject) { hudExtrasDoneFor = ours; return true; }   // 0.34.6, or authored
            var legacy = Get<GameObject>(ours, "HUDExtras");
            UnityEngine.Object donor = null;
            foreach (var p in others) if (legacy && Get<GameObject>(p, "HUDExtras") == legacy && field.GetValue(p) as GameObject) { donor = p; break; }
            if (!donor) foreach (var p in others) if (Get<string>(p, "aircraftName") == HudDonor) { donor = p; break; }
            if (!donor) return false;                                    // the stock jets are not in the encyclopedia yet
            var extras = field.GetValue(donor) as GameObject;
            string name = Get<string>(donor, "aircraftName") ?? HudDonor;
            if (!extras) extras = Resources.Load<GameObject>(name + "_PhysicalHUDExtras") ?? Resources.Load<GameObject>("PhysicalHUDExtras/" + name + "_PhysicalHUDExtras");
            hudExtrasDoneFor = ours;
            if (!extras) { Debug.LogWarning("[Buccaneer] 0.35 physical HUD: no stock extras found; the boot cannot start the physical HUD."); return true; }
            field.SetValue(ours, extras);
            Debug.Log($"[Buccaneer] 0.35 physical HUD: {name}'s extras ({extras.name}); the boot hides the HUD and starts it at the last line.");
            return true;
        }
        /// <summary>Fills the SB-3's DefaultPlayerLoadout once its definition is in the encyclopedia; true when nothing is left to do.</summary>
        public static bool ApplyDefaultLoadout()
        {
            var encyclopedia = Type.GetType("Encyclopedia, Assembly-CSharp", false);
            var instance = encyclopedia?.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
            var list = Get<System.Collections.IEnumerable>(instance, "aircraft");
            if (list == null) return false;
            foreach (var definition in list)
            {
                if (Get<string>(definition, "jsonKey") != JsonKey) continue;
                var parameters = Get<UnityEngine.Object>(definition, "aircraftParameters");
                var prefab = Get<GameObject>(definition, "unitPrefab");
                if (!parameters || !prefab) return false;
                if (parameters == loadoutDoneFor) return true;
                var fDefault = Fld(parameters.GetType(), "DefaultPlayerLoadout");
                if (fDefault == null) { loadoutDoneFor = parameters; return true; }           // 0.34.6: loadouts[1] still works
                var loadout = fDefault.GetValue(parameters);
                if (loadout == null) { loadout = Activator.CreateInstance(fDefault.FieldType); fDefault.SetValue(parameters, loadout); }
                var fInspector = Fld(loadout.GetType(), "_mounts");
                var fRuntime = Fld(loadout.GetType(), "runtimeMounts");
                var inspector = fInspector?.GetValue(loadout) as System.Collections.IList;
                if (inspector == null || fRuntime == null) { loadoutDoneFor = parameters; return true; }
                foreach (var entry in inspector) if (Get<UnityEngine.Object>(entry, "WeaponMount")) { loadoutDoneFor = parameters; return true; }   // authored for 0.35

                var asm = parameters.GetType().Assembly;
                var managerType = asm.GetType("WeaponManager", false);
                var manager = managerType == null ? null : prefab.GetComponentInChildren(managerType, true);
                var sets = Get<Array>(manager, "hardpointSets");
                if (sets == null) return false;
                var inspectorType = inspector.GetType().GetGenericArguments()[0];
                var runtime = (System.Collections.IList)Activator.CreateInstance(fRuntime.FieldType);
                var mountType = runtime.GetType().GetGenericArguments()[0];
                var weaponMountType = asm.GetType("WeaponMount", false);
                var mountCtor = weaponMountType == null ? null : mountType.GetConstructor(new[] { weaponMountType });
                var empty = mountType.GetField("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) ?? Activator.CreateInstance(mountType);
                var fInspectorMount = inspectorType.GetField("WeaponMount", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mountCtor == null || fInspectorMount == null) { loadoutDoneFor = parameters; return true; }
                inspector.Clear();
                int filled = 0;
                var missing = new System.Collections.Generic.List<string>();
                foreach (var set in sets)
                {
                    string setName = Get<string>(set, "name"), want = null;
                    foreach (var line in DefaultLoadout) if (line.set == setName) { want = line.mount; break; }
                    UnityEngine.Object pick = null;
                    if (want != null && Get<System.Collections.IEnumerable>(set, "weaponOptions") is System.Collections.IEnumerable options)
                        foreach (var option in options)
                            if (option is UnityEngine.Object o && o && o.name == want) { pick = o; break; }
                    if (want != null && !pick) missing.Add(setName + ": " + want);
                    var entry = Activator.CreateInstance(inspectorType);
                    fInspectorMount.SetValue(entry, pick);
                    inspector.Add(entry);
                    runtime.Add(pick ? mountCtor.Invoke(new object[] { pick }) : empty);
                    if (pick) filled++;
                }
                fRuntime.SetValue(loadout, runtime);
                loadoutDoneFor = parameters;
                Debug.Log("[Buccaneer] 0.35 default loadout: " + filled + " of " + sets.Length + " hardpoint sets filled" +
                          (missing.Count > 0 ? "; not offered: " + string.Join("; ", missing.ToArray()) : "") + ".");
                return true;
            }
            return false;
        }

        // ---- Stock assets 0.35 renamed (2026-12-21 ship review) ----
        // Blueprinter finds stock assets by name. 0.35 has no "bulletImpact1" (UnitPart.hitSound: a bullet hit on the SB-3 made no
        // sound), and split the 57mm gun's "cannonHit_50mm_dusty" / "ShellSplash_1kg" into dirt, concrete, armour and water effects
        // (the bay gun's shells hit the ground and the sea without a trace). The empty fields of our prefabs take the values the stock
        // jets' parts and the stock gun of the same mount have now, once, before anything spawns. Polled by the plugin.
        static readonly (string ours, string stock)[] GunMounts = { ("SuperBuccaneer_gun_57mm_pod", "gun_57mm_pod") };
        static readonly string[] ImpactEffects = { "impactEffectGround", "impactEffectConcrete", "impactEffectArmor", "impactEffectWater" };
        static UnityEngine.Object renamedDoneFor; static int renamedTries;

        /// <summary>True when nothing is left to do.</summary>
        public static bool FillRenamedAssets()
        {
            if (renamedDoneFor) return true;
            var encyclopedia = Type.GetType("Encyclopedia, Assembly-CSharp", false); if (encyclopedia == null) return false;
            var instance = encyclopedia.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
            var aircraft = Get<System.Collections.IEnumerable>(instance, "aircraft"); var mounts = Get<System.Collections.IEnumerable>(instance, "weaponMounts"); if (aircraft == null || mounts == null) return false;
            var asm = encyclopedia.Assembly; Type part = asm.GetType("UnitPart", true), gun = asm.GetType("Gun", true);
            GameObject ours = null; AudioClip hit = null;
            foreach (var definition in aircraft)
            {
                var prefab = Get<GameObject>(definition, "unitPrefab"); if (!prefab) continue;
                if (Get<string>(definition, "jsonKey") == JsonKey) { ours = prefab; continue; }
                if (!hit) foreach (var p in prefab.GetComponentsInChildren(part, true)) { var clip = Get<AudioClip>(p, "hitSound"); if (clip && clip.name == "bulletImpact_interior") { hit = clip; break; } }     // most stock parts; the cockpits have their own
            }
            if (!ours) return false;                                     // Blueprinter has not added the SB-3 yet
            if (++renamedTries > 30) throw new Exception("no stock ones found");     // a minute later still nothing: renamed again
            if (!hit) return false;
            foreach (var p in ours.GetComponentsInChildren(part, true)) if (!Get<AudioClip>(p, "hitSound")) Set(p, "hitSound", hit);
            foreach (var (mine, stock) in GunMounts)
            {
                GameObject to = null, from = null;
                foreach (var m in mounts)
                {
                    if (!(m is UnityEngine.Object mount) || !mount) continue;
                    if (mount.name == mine) to = Get<GameObject>(m, "prefab"); else if (mount.name == stock) from = Get<GameObject>(m, "prefab");
                }
                if (!to || !from) return false;
                var source = from.GetComponentInChildren(gun, true);
                foreach (var g in to.GetComponentsInChildren(gun, true)) foreach (var effect in ImpactEffects) if (!Get<GameObject>(g, effect)) Set(g, effect, Get<GameObject>(source, effect));
            }
            renamedDoneFor = ours; return true;
        }

        // ---- The game's shaders on materials only a script points at (2026-12-23) ----
        // Blueprinter swaps the game's shader into a prefab's materials through its renderers alone. The screen pages' line and text
        // materials and the POWER title are only in fields of our scripts, so they kept the editor's copy of the shader; on the A-55B
        // such pages were missing at dawn. Once a session, on the prefab's shared materials. Polled by the plugin.
        static UnityEngine.Object shadersDoneFor;
        /// <summary>True when nothing is left to do.</summary>
        public static bool UseGameShaders()
        {
            if (shadersDoneFor) return true;
            var encyclopedia = Type.GetType("Encyclopedia, Assembly-CSharp", false);
            var instance = encyclopedia?.GetProperty("i", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
            var aircraft = Get<System.Collections.IEnumerable>(instance, "aircraft"); if (aircraft == null) return false;
            GameObject ours = null; foreach (var definition in aircraft) if (Get<string>(definition, "jsonKey") == JsonKey) ours = Get<GameObject>(definition, "unitPrefab");
            if (!ours) return false;
            foreach (var c in ours.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!c || c.GetType().Assembly != typeof(GameCompat).Assembly) continue;
                foreach (var f in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType == typeof(Material)) GameShader(f.GetValue(c) as Material);
                    else if (f.FieldType == typeof(Material[]) && f.GetValue(c) is Material[] all) foreach (var m in all) GameShader(m);
            }
            shadersDoneFor = ours; return true;
        }
        static void GameShader(Material m)
        {
            if (!m || !m.shader) return;
            var game = Shader.Find(m.shader.name); if (!game || game == m.shader) return;
            var keywords = m.shaderKeywords; int queue = m.rawRenderQueue; var glow = m.globalIlluminationFlags; bool instancing = m.enableInstancing, both = m.doubleSidedGI;
            m.shader = game; m.shaderKeywords = keywords; m.renderQueue = queue; m.globalIlluminationFlags = glow; m.enableInstancing = instancing; m.doubleSidedGI = both;
        }

        // ---- Camera output textures (Unity 6) ----
        // The render graph refuses a camera output texture without a depth buffer ("the output Render Texture must have a
        // depth buffer", once a frame with a stack trace: the bay-camera lag spike). The SB-3's camera textures are bundle
        // assets made colour-only for 0.34.6; they get a 24-bit depth-stencil buffer, same size and colour format.
        public static void EnsureDepth(RenderTexture texture)
        {
            if (!texture || texture.depth != 0) return;
            bool created = texture.IsCreated();
            if (created) texture.Release();
            texture.depth = 24;
            if (created) texture.Create();
        }
    }
}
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

        // Stock aircraft to copy from, by key. Each source is taken from the first that has it: the trainer (the SB-3's 0.34.6 engine
        // donor) has no afterburner and no distant engine source, and one source only the UFO has (2026-12-18 log).
        static readonly string[] DonorKeys = { "trainer", "UFO", "Fighter1" };
        static System.Collections.Generic.List<Component> donors;

        static System.Collections.Generic.List<Component> Donors(Component aircraft)
        {
            if (donors != null) return donors;
            var found = new System.Collections.Generic.List<Component>();
            foreach (var key in DonorKeys)
            {
                var prefab = Get<GameObject>(AircraftBy(key), "unitPrefab");
                var donor = prefab ? prefab.GetComponent(aircraft.GetType()) : null;
                if (donor && FirstJet(donor)) found.Add(donor);
            }
            if (found.Count > 0) donors = found;   // none: the encyclopedia is not loaded yet
            return found;
        }

        /// <summary>An aircraft definition by its key; null while the encyclopedia is not loaded or has none.</summary>
        static UnityEngine.Object AircraftBy(string jsonKey)
        {
            var instance = Type.GetType("Encyclopedia, Assembly-CSharp", false)?.GetProperty("i", AnyStatic)?.GetValue(null, null);
            if (Get<System.Collections.IEnumerable>(instance, "aircraft") is System.Collections.IEnumerable list)
                foreach (var d in list) if (d is UnityEngine.Object o && o && Get<string>(d, "jsonKey") == jsonKey) return o;
            return null;
        }
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>The game's one object of a type that is a scene singleton (its static `i`), or null.</summary>
        internal static UnityEngine.Object Single(Type type) => type?.BaseType?.GetField("i", AnyStatic)?.GetValue(null) as UnityEngine.Object;

        /// <summary>The tac screen the game has made for this aircraft's own cockpit (Cockpit.tacScreen), or null.</summary>
        internal static Component TacScreen(Component aircraft)
        {
            var part = Get<Component>(aircraft, "cockpit"); var type = Type.GetType("Cockpit, Assembly-CSharp", false);
            var tac = part && type != null ? Get<Component>(part.GetComponentInChildren(type, true), "tacScreen") : null;
            return tac ? tac : null;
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
        const string JsonKey = "SuperBuccaneerS1A_Local";

        // ---- physical HUD extras (0.35, 1.3.3) ----
        // Pilot, 2026-12-17 (relayed by the SB-10 session, confirmed here: "Yes"): "can you also ensure the HUD is part of the
        // startup sequence like it is for stock planes?". 0.35 IL: BootHandler.Start hides the physical HUD (PhysicalHMDCenter,
        // PhysicalHUDCenter) only when HUDModeManager.IsPhysical3D and PhysicalHUDRoot.LoadingScreen is set; TryStartHUD (our
        // last boot line, {hud_start}) shows it again with the loading screen's startup animation. The loading screen comes with
        // AircraftParameters.physicalHUDExtras (new in 0.35; Aircraft.SetupLocalPlayerAndUI instantiates it, else Resources
        // "<aircraftName>_PhysicalHUDExtras"). Ours were authored on 0.34.6: the field is empty and "Super Buccaneer S.1A" has no
        // resource, so the boot never touched the HUD. Our parameters take the physical extras of the FS-12, whose legacy
        // HUDExtras we already use, set before a spawn reads them. One log line.
        static UnityEngine.Object hudExtrasDoneFor;
        /// <summary>The SB-3's AircraftParameters, once FillPhysicalHudExtras has met them in the encyclopedia.</summary>
        internal static UnityEngine.Object OwnParameters() => hudExtrasDoneFor;
        const string HudDonor = "Fighter1";

        /// <summary>Gives the SB-3's parameters the FS-12's physical HUD extras when it has none; true when nothing is left to do.</summary>
        public static bool FillPhysicalHudExtras()
        {
            var ours = Get<UnityEngine.Object>(AircraftBy(JsonKey), "aircraftParameters"); if (!ours) return false;
            if (ours == hudExtrasDoneFor) return true;
            var field = Fld(ours.GetType(), "physicalHUDExtras");
            if (field != null && !(field.GetValue(ours) as GameObject))   // neither 0.34.6 nor authored
            {
                var donor = Get<UnityEngine.Object>(AircraftBy(HudDonor), "aircraftParameters"); if (!donor) return false;
                var extras = field.GetValue(donor) as GameObject; if (extras) field.SetValue(ours, extras);
                if (extras) Debug.Log($"[Buccaneer] 0.35 physical HUD: the FS-12's extras ({extras.name}); the boot hides the HUD and starts it at the last line.");
                else Debug.LogWarning("[Buccaneer] 0.35 physical HUD: no stock extras found; the boot cannot start the physical HUD.");
            }
            hudExtrasDoneFor = ours; return true;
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
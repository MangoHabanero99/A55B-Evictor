// Game 0.35 compatibility (2026-12-17, pilot: "getting the A-55B compatible for 0.35"). Game 0.35 is Unity 6 and changed several
// internals the A-55B runtime reaches by reflection, while the A-55B bundle is still built against the 0.34.6 assemblies (no
// Unity 6 Blueprinter editor yet). Each helper names what 0.34.6 had and what 0.35 has, so the next game update is checked here.
//   PartDetached   0.34.6 UnitPart.detachedFromUnit (bool field) is gone in 0.35; UnitPart.IsDetached() exists in both.
//   MountOf        0.34.6 Hardpoint.mount / HardpointSet.weaponMount were a WeaponMount; 0.35 has Hardpoint.mount and
//                  HardpointSet.mount as a Loadout.Mount struct that holds the WeaponMount.
//   RepairAudio    0.35 replaced the engine and air-noise sound sources (Turbofan.turbineAudio, JetNozzle.thrustAudio, ...) with
//                  new ones the 0.34.6 prefab does not carry; the game dereferences them every frame (Aircraft.UpdateAudio,
//                  Turbofan.Animate, Afterburner.Run) and at spawn (Aircraft.OnStartClient -> SetCockpitSounds, which then aborts
//                  the local player's cockpit setup). Called from A55BAirframe.Awake, i.e. after the game's own Awake and before
//                  the network spawn; builds the new sources from a stock jet with the same engine type (the AB-4 for the
//                  A-55B's Turbofans). Remove it when the prefab is rebuilt against the 0.35 assemblies.
// One log line per spawn, nothing per frame.
using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BCompat
    {
        // 0.35 lays its cloud haze over the scene before the see-through things are drawn, so those stay clear of it (pilot, 2026-12-22: "the
        // added PALA/BDF decals over the skin arent affected by fog"). What lies on the game's own layer PhysicsLayers.PreCloud is drawn before
        // the haze (VolumetricCloudFeature.PreCloudObjectsPass). A renderer the game has put on another layer (the loadout preview) keeps it.
        static int preCloud = -2;
        internal static void UnderTheHaze(Renderer[] renderers)
        {
            if (preCloud == -2)
            {
                var v = Type.GetType("PhysicsLayers, Assembly-CSharp")?.GetField("PreCloud", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                preCloud = v is int n && n > 0 && n < 32 ? n : -1;
            }
            if (preCloud < 0 || renderers == null) return;
            foreach (var r in renderers) if (r && r.gameObject.layer == 0) r.gameObject.layer = preCloud;
        }
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- detached parts ----
        interface IDetachedReader { bool IsDetached(Component part); }
        sealed class DetachedReader<T> : IDetachedReader where T : Component
        {
            readonly Func<T, bool> read;
            public DetachedReader(MethodInfo method) { read = (Func<T, bool>)Delegate.CreateDelegate(typeof(Func<T, bool>), method); }
            public bool IsDetached(Component part) { var typed = part as T; return typed != null && read(typed); }
        }
        static IDetachedReader detachedReader; static bool detachedTried;

        /// <summary>True once the part has come off its unit (UnitPart.IsDetached()); false for a missing or non-part component.</summary>
        // 2026-12-18 (code review): the method is resolved from the game's UnitPart by name, not from the first caller's type, so
        // one caller passing a component that is not a part cannot switch detection off for every aircraft (it just reads false).
        public static bool PartDetached(Component part)
        {
            if (!part) return false;
            if (detachedReader == null)
            {
                if (detachedTried) return false;
                detachedTried = true;
                var unitPart = Type.GetType("UnitPart, Assembly-CSharp", false);
                var method = unitPart?.GetMethod("IsDetached", Any, null, Type.EmptyTypes, null);
                if (method == null || method.ReturnType != typeof(bool) || method.IsStatic)
                {
                    Debug.LogWarning("A-55B: UnitPart.IsDetached not found; section loss is not detected.");
                    return false;
                }
                detachedReader = (IDetachedReader)Activator.CreateInstance(typeof(DetachedReader<>).MakeGenericType(unitPart), method);
            }
            return detachedReader.IsDetached(part);
        }

        // ---- mounts ----
        static FieldInfo mountWeaponField; static Type mountType;
        /// <summary>The WeaponMount behind a Hardpoint.mount / HardpointSet.mount value (0.35: a Loadout.Mount struct), or null when empty.</summary>
        public static UnityEngine.Object MountOf(object value)
        {
            if (value == null) return null;
            if (value is UnityEngine.Object o) return o ? o : null;
            var t = value.GetType();
            if (t != mountType) { mountType = t; mountWeaponField = t.GetField("WeaponMount", Any); }
            var m = mountWeaponField?.GetValue(value) as UnityEngine.Object;
            return m ? m : null;
        }

        /// <summary>A hardpoint's mount field: "mount" (Hardpoint, both versions; HardpointSet in 0.35) or "weaponMount" (HardpointSet in 0.34.6).</summary>
        public static FieldInfo MountField(Type t)
        {
            return Fld(t, "mount") ?? Fld(t, "weaponMount");
        }

        // ---- audio (0.35) ----
        static readonly string[] AircraftSources =
        {
            "distantAudio", "turbineAirAudio", "intakeAirAudio", "intakeAirDistantAudio",
            "exhaustAirMinAudio", "exhaustAirMaxAudio", "exhaustAirDistantAudio",
        };
        static readonly string[] AircraftScalars = { "useDirectionalAudio", "turbineAirBasePitch", "turbineAirPitchRange", "flightSoundVolume" };
        static readonly string[] AircraftClips = { "turbineAirInteriorSound", "turbineAirExteriorSound" };
        static readonly string[] EngineSources = { "turbineSpoolAudio", "turbineIntakeAudio" };
        static readonly string[] EngineValues = { "interiorSpoolSound", "exteriorSpoolSound", "turbineAudioBasePitch", "turbineAudioPitchRange", "turbineAudioVolume" };

        internal static FieldInfo Fld(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }
        static T Get<T>(object owner, string name) { var f = owner == null ? null : Fld(owner.GetType(), name); return f != null && f.GetValue(owner) is T v ? v : default(T); }
        static void Set(object owner, string name, object value)
        {
            var f = owner == null ? null : Fld(owner.GetType(), name);
            if (f != null && (value == null ? !f.FieldType.IsValueType : f.FieldType.IsInstanceOfType(value))) f.SetValue(owner, value);
        }

        static AudioSource CloneSource(AudioSource template, Transform parent, string name, Component unit)
        {
            if (!template) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var copy = go.AddComponent<AudioSource>();
            copy.playOnAwake = false;
            copy.clip = template.clip;
            copy.outputAudioMixerGroup = template.outputAudioMixerGroup;
            copy.volume = template.volume; copy.pitch = template.pitch; copy.loop = template.loop; copy.priority = template.priority;
            copy.spatialBlend = template.spatialBlend; copy.spread = template.spread; copy.dopplerLevel = template.dopplerLevel;
            copy.minDistance = template.minDistance; copy.maxDistance = template.maxDistance; copy.rolloffMode = template.rolloffMode;
            copy.reverbZoneMix = template.reverbZoneMix; copy.panStereo = template.panStereo;
            copy.bypassEffects = template.bypassEffects; copy.bypassListenerEffects = template.bypassListenerEffects;
            copy.bypassReverbZones = template.bypassReverbZones;
            copy.ignoreListenerPause = template.ignoreListenerPause; copy.ignoreListenerVolume = template.ignoreListenerVolume;
            if (template.rolloffMode == AudioRolloffMode.Custom)
                copy.SetCustomCurve(AudioSourceCurveType.CustomRolloff, template.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            copy.SetCustomCurve(AudioSourceCurveType.SpatialBlend, template.GetCustomCurve(AudioSourceCurveType.SpatialBlend));
            copy.SetCustomCurve(AudioSourceCurveType.Spread, template.GetCustomCurve(AudioSourceCurveType.Spread));
            copy.SetCustomCurve(AudioSourceCurveType.ReverbZoneMix, template.GetCustomCurve(AudioSourceCurveType.ReverbZoneMix));
            var low = template.GetComponent<AudioLowPassFilter>();
            if (low) { var f = go.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = low.cutoffFrequency; f.lowpassResonanceQ = low.lowpassResonanceQ; }
            var high = template.GetComponent<AudioHighPassFilter>();
            if (high) { var f = go.AddComponent<AudioHighPassFilter>(); f.cutoffFrequency = high.cutoffFrequency; f.highpassResonanceQ = high.highpassResonanceQ; }
            // Unit.RegisterDopplerSound adds to Unit.dopplerSounds (built in Unit's constructor), as the game does for its own sources
            var register = unit.GetType().GetMethod("RegisterDopplerSound", Any, null, new[] { typeof(AudioSource) }, null);
            if (register != null) try { register.Invoke(unit, new object[] { copy }); } catch (Exception) { }
            if (copy.loop && copy.clip) copy.Play();
            return copy;
        }

        // whether a component type is an engine (has turbineSpoolAudio and nozzles), worked out once per type
        static readonly Dictionary<Type, bool> engineTypes = new Dictionary<Type, bool>();
        static Component[] Engines(Component aircraft)
        {
            var list = new List<Component>();
            foreach (var c in aircraft.GetComponentsInChildren<Component>(true))
            {
                if (!c) continue;
                var t = c.GetType();
                if (!engineTypes.TryGetValue(t, out bool engine)) engineTypes[t] = engine = Fld(t, "turbineSpoolAudio") != null && Fld(t, "nozzles") != null;
                if (engine) list.Add(c);
            }
            return list.ToArray();
        }

        // ---- per-session caches of what the stock prefabs give us (2026-12-18 code review) ----
        // The sound donor, the stock aircraft prefabs, the materials they use and the glass donors are the same for every A-55B
        // spawn, so they are found once per encyclopedia instance (a new instance clears them) instead of at every spawn.
        static object cacheFor;
        static void CacheFor(object encyclopedia)
        {
            if (ReferenceEquals(encyclopedia, cacheFor)) return;
            cacheFor = encyclopedia;
            donorSearched = false; donorAircraft = null; donorJet = null; donorEngine = null;
            stockPrefabs = null; stockMaterials = null; glassDonors.Clear();
            terrainClipSearched = false; terrainClip = null;
        }
        static bool donorSearched; static Component donorAircraft, donorJet; static Type donorEngine;

        // a stock aircraft whose prefab carries the 0.35 sources; same engine type first, the AB-4 before the others
        static Component FindDonor(Component aircraft, Type engineType, out Component jet)
        {
            var instance = EncyclopediaInstance();
            CacheFor(instance);
            if (donorSearched && donorEngine == engineType) { jet = donorJet; return donorAircraft; }
            jet = null;
            var list = Get<IEnumerable>(instance, "aircraft");
            if (list == null) return null;   // not cached: the encyclopedia is not there yet
            Component best = null, bestJet = null; int bestScore = -1;
            foreach (var definition in list)
            {
                var prefab = Get<GameObject>(definition, "unitPrefab");
                var key = Get<string>(definition, "jsonKey") ?? "";
                if (!prefab || key.IndexOf("A55B", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Buccaneer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var donor = prefab.GetComponent(aircraft.GetType());
                if (!donor || !Get<AudioSource>(donor, "turbineAirAudio")) continue;
                var engines = Engines(donor);
                if (engines.Length == 0 || !Get<AudioSource>(engines[0], "turbineSpoolAudio")) continue;
                int score = (engineType != null && engines[0].GetType() == engineType ? 2 : 0) + (Get<string>(definition, "code") == "AB-4" ? 1 : 0);
                if (score > bestScore) { best = donor; bestJet = engines[0]; bestScore = score; }
            }
            donorSearched = true; donorEngine = engineType; donorAircraft = best; donorJet = bestJet;
            jet = bestJet;
            return best;
        }

        /// <summary>Builds the 0.35 sound sources the 0.34.6-built prefab lacks; returns the number built (0 on 0.34.6 or a rebuilt prefab).</summary>
        public static int RepairAudio(Component aircraft)
        {
            if (!aircraft) return 0;
            var type = aircraft.GetType();
            if (Fld(type, "turbineAirAudio") == null) return 0;          // 0.34.6: nothing to repair
            if (Get<AudioSource>(aircraft, "turbineAirAudio")) return 0;  // already built, or the prefab carries them
            var jets = Engines(aircraft);
            var donor = FindDonor(aircraft, jets.Length > 0 ? jets[0].GetType() : null, out var donorJet);
            if (!donor || !donorJet) { Debug.LogWarning("A-55B 0.35 audio: no stock jet to copy the engine sound sources from; engine sound stays off."); return 0; }

            int built = 0;
            foreach (var name in AircraftSources)
            {
                if (Get<AudioSource>(aircraft, name)) continue;
                var source = CloneSource(Get<AudioSource>(donor, name), aircraft.transform, "Audio " + name, aircraft);
                if (source) { Set(aircraft, name, source); built++; }
            }
            foreach (var name in AircraftScalars) Set(aircraft, name, Fld(type, name)?.GetValue(donor));
            foreach (var name in AircraftClips) Set(aircraft, name, Fld(type, name)?.GetValue(donor));

            var donorNozzle = Get<Array>(donorJet, "nozzles")?.GetValue(0);
            var donorBurners = Get<Array>(donorNozzle, "afterburners");
            var donorBurner = donorBurners != null && donorBurners.Length != 0 ? donorBurners.GetValue(0) : null;
            var nozzles = new List<object>();
            foreach (var jet in jets)
            {
                foreach (var name in EngineSources)
                    if (!Get<AudioSource>(jet, name))
                    {
                        var source = CloneSource(Get<AudioSource>(donorJet, name), jet.transform, "Audio " + name, aircraft);
                        if (source) { Set(jet, name, source); built++; }
                    }
                foreach (var name in EngineValues)
                {
                    var f = Fld(jet.GetType(), name); if (f == null) continue;
                    var current = f.GetValue(jet);
                    if (current == null || (current is UnityEngine.Object uo && !uo) || (current is float x && x == 0f))
                        Set(jet, name, Fld(donorJet.GetType(), name)?.GetValue(donorJet));
                }
                var own = Get<Array>(jet, "nozzles");
                if (own != null) foreach (var nozzle in own) if (nozzle != null && !nozzles.Contains(nozzle)) nozzles.Add(nozzle);
            }
            var nozzleType = type.Assembly.GetType("JetNozzle", false);
            if (nozzleType != null && nozzles.Count != 0 && Fld(type, "nozzles") != null)
            {
                var array = Array.CreateInstance(nozzleType, nozzles.Count);
                for (int i = 0; i < nozzles.Count; i++) array.SetValue(nozzles[i], i);
                Set(aircraft, "nozzles", array);
            }
            foreach (var nozzle in nozzles)
            {
                if (Get<float>(nozzle, "thrustAudioVolume") == 0f) Set(nozzle, "thrustAudioVolume", Get<float>(donorNozzle, "thrustAudioVolume"));
                var burners = Get<Array>(nozzle, "afterburners");
                if (burners == null || donorBurner == null) continue;
                var nozzleTransform = nozzle is Component nc && nc ? nc.transform : aircraft.transform;
                foreach (var burner in burners)
                {
                    if (burner == null) continue;
                    foreach (var name in new[] { "source", "distantSource" })
                    {
                        var own = Get<AudioSource>(burner, name);
                        if (!own)
                        {
                            var source = CloneSource(Get<AudioSource>(donorBurner, name), nozzleTransform, "Audio afterburner " + name, aircraft);
                            if (source) { Set(burner, name, source); built++; }
                        }
                        else if (!own.clip)
                        {
                            // 0.35 has no stock clip "afterburner" (Blueprinter: "Patch afterburner ... unresolved"): the donor's clip
                            var donorSource = Get<AudioSource>(donorBurner, name);
                            if (donorSource && donorSource.clip) { own.clip = donorSource.clip; if (own.loop && own.isActiveAndEnabled) own.Play(); built++; }
                        }
                    }
                    foreach (var name in new[] { "interiorSound", "exteriorSound" })
                        if (!Get<AudioClip>(burner, name)) Set(burner, name, Get<AudioClip>(donorBurner, name));
                    if (Get<float>(burner, "afterburnerVolume") == 0f) Set(burner, "afterburnerVolume", Get<float>(donorBurner, "afterburnerVolume"));
                    Set(burner, "useCockpitSounds", Get<bool>(donorBurner, "useCockpitSounds"));
                }
            }
            PruneDoppler(aircraft);
            Debug.Log("A-55B 0.35 audio: built " + built + " sound sources for " + jets.Length + " engines from " + donor.name + ".");
            return built;
        }

        // ---- a mod camera's URP setup (0.35) ----
        // A camera without UniversalAdditionalCameraData renders with URP's default renderer, the game's full forward renderer:
        // volumetric clouds, SSAO, decals, bloom. In 0.35 (Unity 6) the cloud feature keeps one texture sized from the cameras it
        // draws for: our 2048 x 2048 screen camera left it at 640 x 512 (the screen's width / 4 by 2048 / 4), and from then on every
        // main-camera frame failed in its native render pass ("RenderPass: ... (640 x 512) vs (640 x 400)") and drew black, even in
        // third person with our camera off (2026-12-17, A55BRenderProbe). So a UI-only camera of ours takes the renderer the game's
        // own UI camera uses (the tac screen's screenCam: renderer 3, TargetScreenRenderer), with no post processing, no depth or
        // opaque texture and no shadows.
        public static bool UseUiRenderer(Camera cam, Camera template)
        {
            if (!cam) return false;
            var dataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime", false);
            if (dataType == null) return false;
            int index = 3;
            var tmpl = template ? template.GetComponent(dataType) : null;
            if (tmpl && Fld(dataType, "m_RendererIndex")?.GetValue(tmpl) is int i && i >= 0) index = i;
            var data = cam.GetComponent(dataType) ?? cam.gameObject.AddComponent(dataType);
            dataType.GetMethod("SetRenderer", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(int) }, null)?.Invoke(data, new object[] { index });
            void Prop(string name, object value) { try { var p = dataType.GetProperty(name, BindingFlags.Instance | BindingFlags.Public); if (p != null && p.CanWrite) p.SetValue(data, value is int n && p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, n) : value, null); } catch (Exception) { } }
            Prop("renderPostProcessing", false);
            Prop("requiresDepthOption", 0);    // CameraOverrideOption.Off
            Prop("requiresColorOption", 0);
            Prop("renderShadows", false);
            Prop("antialiasing", 0);           // AntialiasingMode.None
            return true;
        }

        // ---- stock aircraft (the encyclopedia's, mods left out), the AB-4 first ----
        // 2026-12-18 (code review, 0.35 IL): Encyclopedia.i is ResourcesAsyncLoader<Encyclopedia>.Get(), which LogErrors "Encyclopedia
        // was not preloaded by menu" while its instance is still null (the plugin's poll starts before the menu). The loader's
        // `instance` field is read instead: null until the menu has loaded it, no error. The property is used only if the game
        // ever drops the loader.
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool encyclopediaLooked; static FieldInfo fLoader, fLoaderInstance; static PropertyInfo pEncyclopedia;
        static object EncyclopediaInstance()
        {
            if (!encyclopediaLooked)
            {
                encyclopediaLooked = true;
                var t = Type.GetType("Encyclopedia, Assembly-CSharp", false);
                fLoader = t?.GetField("loader", AnyStatic);
                fLoaderInstance = fLoader?.FieldType.GetField("instance", Any);
                if (fLoaderInstance == null) pEncyclopedia = t?.GetProperty("i", AnyStatic);
            }
            try
            {
                object instance = null;
                if (fLoaderInstance != null) { var loader = fLoader.GetValue(null); if (loader != null) instance = fLoaderInstance.GetValue(loader); }
                else if (pEncyclopedia != null) instance = pEncyclopedia.GetValue(null, null);
                return instance is UnityEngine.Object o && !o ? null : instance;
            }
            catch (Exception) { return null; }
        }

        /// <summary>An aircraft definition by one of its text fields; null while the encyclopedia is not loaded or has none.</summary>
        internal static UnityEngine.Object AircraftBy(string field, string value)
        {
            var list = Get<IEnumerable>(EncyclopediaInstance(), "aircraft"); if (list == null) return null;
            foreach (var d in list) if (d is UnityEngine.Object o && o && Get<string>(d, field) == value) return o;
            return null;
        }

        static List<GameObject> stockPrefabs;
        static List<GameObject> StockPrefabs()
        {
            var instance = EncyclopediaInstance();
            CacheFor(instance);
            if (stockPrefabs != null) return stockPrefabs;
            var res = new List<GameObject>();
            var list = Get<IEnumerable>(instance, "aircraft");
            if (list == null) return res;   // not cached: the encyclopedia is not there yet
            foreach (var definition in list)
            {
                var prefab = Get<GameObject>(definition, "unitPrefab");
                var key = Get<string>(definition, "jsonKey") ?? "";
                if (!prefab || key.IndexOf("A55B", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("Buccaneer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (Get<string>(definition, "code") == "AB-4") res.Insert(0, prefab); else res.Add(prefab);
            }
            return stockPrefabs = res;
        }

        // ---- the plugin's poll (2026-12-18 code review) ----
        // Once the default loadout and the HUD extras are done, the plugin only asks whether anything they depend on has changed:
        // the encyclopedia instance, the length of its aircraft list, or the A-55B definition's AircraftParameters (a reloaded
        // definition). Only then are the two jobs run again.
        static object watchedEncyclopedia, watchedDefinition; static int watchedCount = -1; static UnityEngine.Object watchedParameters;
        static FieldInfo fAircraftList, fDefinitionParameters;
        public static bool EncyclopediaUnchanged()
        {
            var instance = EncyclopediaInstance();
            if (instance == null || !ReferenceEquals(instance, watchedEncyclopedia) || watchedDefinition == null) return false;
            if (!(fAircraftList?.GetValue(instance) is IList list) || list.Count != watchedCount) return false;
            return fDefinitionParameters?.GetValue(watchedDefinition) as UnityEngine.Object == watchedParameters;
        }
        /// <summary>Remembers what the completed jobs saw (see EncyclopediaUnchanged).</summary>
        public static void RememberEncyclopedia()
        {
            watchedEncyclopedia = null; watchedDefinition = null; watchedParameters = null; watchedCount = -1;
            var instance = EncyclopediaInstance();
            if (instance == null) return;
            fAircraftList = Fld(instance.GetType(), "aircraft");
            if (!(fAircraftList?.GetValue(instance) is IList list)) return;
            foreach (var definition in list)
                if (Get<string>(definition, "jsonKey") == JsonKey)
                {
                    fDefinitionParameters = Fld(definition.GetType(), "aircraftParameters");
                    watchedDefinition = definition;
                    watchedParameters = fDefinitionParameters?.GetValue(definition) as UnityEngine.Object;
                    break;
                }
            if (watchedDefinition == null) return;
            watchedEncyclopedia = instance; watchedCount = list.Count;
        }

        // ---- physical HUD extras (0.35) ----
        // Pilot, 2026-12-17: "can you also ensure the HUD is part of the startup sequence like it is for stock planes?". 0.35 IL:
        // BootHandler.Start hides the physical HUD (PhysicalHMDCenter, PhysicalHUDCenter) only when HUDModeManager.IsPhysical3D and
        // PhysicalHUDRoot.LoadingScreen is set, and TryStartHUD (the {hud_start} line) shows it again and plays the loading screen's
        // startup animation. The loading screen comes with the aircraft's physical HUD extras: Aircraft.SetupLocalPlayerAndUI
        // instantiates AircraftParameters.physicalHUDExtras (new in 0.35), or Resources "<aircraftName>_PhysicalHUDExtras" when it
        // is empty. Our parameters were authored on 0.34.6 (empty field, aircraftName "HeavyAttacker1", no such resource), so the
        // A-55B had no physical HUD apps and no loading screen and its boot never touched the HUD. Its parameters get the AB-4's
        // extras (as its legacy HUDExtras is the AB-4's), set before the spawn reads them; one log line.
        static UnityEngine.Object hudExtrasDoneFor;
        /// <summary>Gives the A-55B's parameters the AB-4's physical HUD extras when it has none; true when there is nothing left to do.</summary>
        public static bool FillPhysicalHudExtras()
        {
            var list = Get<IEnumerable>(EncyclopediaInstance(), "aircraft");
            if (list == null) return false;
            UnityEngine.Object ours = null, donor = null;
            foreach (var definition in list)
            {
                var parameters = Get<UnityEngine.Object>(definition, "aircraftParameters");
                if (Get<string>(definition, "jsonKey") == JsonKey) ours = parameters;
                else if (Get<string>(definition, "code") == "AB-4") donor = parameters;
            }
            if (!ours) return false;
            if (ours == hudExtrasDoneFor) return true;
            var field = Fld(ours.GetType(), "physicalHUDExtras");
            if (field == null) { hudExtrasDoneFor = ours; return true; }                        // 0.34.6: no physical HUD
            var own = field.GetValue(ours) as GameObject;
            if (own) { hudExtrasDoneFor = ours; return true; }                                  // the bundle carries its own
            if (!donor) return false;
            var extras = field.GetValue(donor) as GameObject; string source = "the AB-4's";
            if (!extras)
            {
                var name = Get<string>(donor, "aircraftName") ?? "FastBomber1";
                extras = Resources.Load<GameObject>(name + "_PhysicalHUDExtras");
                if (!extras) extras = Resources.Load<GameObject>("PhysicalHUDExtras/" + name + "_PhysicalHUDExtras");
                source = "Resources " + name;
            }
            hudExtrasDoneFor = ours;
            if (!extras) { Debug.Log("A-55B 0.35 physical HUD: no stock extras found, the boot cannot start the physical HUD"); return true; }
            field.SetValue(ours, extras);
            Debug.Log($"A-55B 0.35 physical HUD: {source} extras ({extras.name}); the boot hides the HUD and starts it at the HUD line");
            return true;
        }

        // ---- cockpit warning lights (0.35) ----
        // 0.35 CockpitWarningLights.Update lights a terrain-warning lamp (terrainWarningRenderer, new) and plays terrainWarningClip;
        // with no lamp it throws every frame (8,924 times in the first A-55B flight) before it reaches the missile-warning lights.
        // The A-55B cockpit has no such lamp: it gets an empty, switched-off renderer and the stock clip (as the SB-3, 2026-12-17).
        public static int RepairWarningLights(Component aircraft)
        {
            var type = aircraft ? aircraft.GetType().Assembly.GetType("CockpitWarningLights", false) : null;
            if (type == null || Fld(type, "terrainWarningRenderer") == null) return 0;
            int n = 0;
            foreach (var lights in aircraft.GetComponentsInChildren(type, true))
            {
                if (!Get<Renderer>(lights, "terrainWarningRenderer"))
                {
                    var go = new GameObject("Terrain warning lamp (none)");
                    go.transform.SetParent(lights.transform, false);
                    var lamp = go.AddComponent<MeshRenderer>();
                    lamp.enabled = false;
                    Set(lights, "terrainWarningRenderer", lamp); n++;
                }
                if (Fld(type, "terrainWarningClip") != null && !Get<AudioClip>(lights, "terrainWarningClip"))
                {
                    var prefabs = StockPrefabs();   // also brings the cache up to date
                    if (!terrainClipSearched && prefabs.Count > 0)
                    {
                        terrainClipSearched = true;   // once per session (2026-12-18 review)
                        foreach (var prefab in prefabs)
                        {
                            var stock = prefab.GetComponentInChildren(type, true);
                            var clip = stock ? Get<AudioClip>(stock, "terrainWarningClip") : null;
                            if (clip) { terrainClip = clip; break; }
                        }
                    }
                    if (terrainClip) Set(lights, "terrainWarningClip", terrainClip);
                }
            }
            return n;
        }
        static bool terrainClipSearched; static AudioClip terrainClip;

        // ---- stock assets renamed in 0.35 ----
        // Blueprinter patches stock assets by name; 0.35 has no "bulletImpact1", "waterImpactSmall" or "groundHit_20mm" ("Patch ...
        // unresolved" in LogOutput.log), and guns have a new concrete effect. Left empty: no sound when a part is hit, no splash under the
        // crew capsule, no dirt or concrete puffs under the 25mm guns. Only empty fields are filled, on the prefabs, before a spawn: the
        // sound most of the AB-4's parts have, the splash of a stock capsule, the effects of the stock mount (one line per gun mount).
        static readonly (string ours, string stock)[] GunMounts = { ("A55B_bare_gun_25mm_trainer_pod", "gun_25mm_trainer_pod"), ("A55B_gun_25mm_bay", "gun_25mm_trainer_pod") };
        static readonly string[] ImpactEffects = { "impactEffectGround", "impactEffectConcrete", "impactEffectArmor", "impactEffectWater" };
        /// <summary>True when nothing is left to do; false while the encyclopedia is not complete yet.</summary>
        public static bool FillRenamedAssets()
        {
            var ours = Get<GameObject>(AircraftBy("jsonKey", JsonKey), "unitPrefab"); var stock = StockPrefabs();
            var mounts = Get<IEnumerable>(EncyclopediaInstance(), "weaponMounts"); if (!ours || stock.Count == 0 || mounts == null) return false;
            var game = Type.GetType("Encyclopedia, Assembly-CSharp", true).Assembly; Type part = game.GetType("UnitPart", true), gun = game.GetType("Gun", true), capsule = game.GetType("EscapeCapsule", true); var missing = new List<string>();     // named together at the end: one missing asset does not keep the others away

            var silent = ours.GetComponentsInChildren(part, true).Where(p => !Get<AudioClip>(p, "hitSound")).ToArray();
            if (silent.Length > 0)
            {
                var hit = stock[0].GetComponentsInChildren(part, true).Select(p => Get<AudioClip>(p, "hitSound")).Where(c => c).GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
                if (!hit) missing.Add("stock hit sound"); else foreach (var p in silent) Set(p, "hitSound", hit);
            }
            var dry = ours.GetComponentsInChildren(capsule, true).Where(c => !Get<GameObject>(c, "splashPrefab")).ToArray();
            if (dry.Length > 0)
            {
                var splash = stock.SelectMany(p => p.GetComponentsInChildren(capsule, true)).Select(c => Get<GameObject>(c, "splashPrefab")).FirstOrDefault(g => g);
                if (!splash) missing.Add("stock capsule splash"); else foreach (var c in dry) Set(c, "splashPrefab", splash);
            }
            foreach (var (mine, theirs) in GunMounts)
            {
                GameObject to = null, from = null;
                foreach (var m in mounts)
                    if (m is UnityEngine.Object mount && mount) { if (mount.name == mine) to = Get<GameObject>(m, "prefab"); else if (mount.name == theirs) from = Get<GameObject>(m, "prefab"); }
                if (!to) return false; var source = from ? from.GetComponentInChildren(gun, true) : null; if (!source) { missing.Add("stock gun " + theirs); continue; }
                foreach (var g in to.GetComponentsInChildren(gun, true)) foreach (var effect in ImpactEffects) if (!Get<GameObject>(g, effect)) Set(g, effect, Get<GameObject>(source, effect));
            }
            if (missing.Count > 0) throw new Exception("not found: " + string.Join(", ", missing));
            return true;
        }
        // ---- the game's shaders on materials only our scripts point at ----
        // 2026-12-22 (pilot: "When i load in the mission I have the default cockpit and the telemetry doesnt work"). A bundle brings the editor's own copy of
        // a stock shader (Universal Render Pipeline/Lit of Unity 2022). Blueprinter gives a bundle's materials the game's shader of that name
        // (ResourcesAssetResolver.NormalizeMaterialShader), but it finds them through the prefab's renderers alone. The sharp pages' two materials and the
        // running fan's lie on no renderer, only in our components' fields: they kept the old copy, which drew by day and drew nothing in Depot Strike's
        // dawn (found with a55b-screen-probe: on the glass's material the same pages showed at once). Every Material our own components hold gets
        // the same treatment here, on the prefab, once Blueprinter has loaded it.
        /// <summary>True when nothing is left to do.</summary>
        public static bool UseGameShaders()
        {
            var ours = Get<GameObject>(AircraftBy("jsonKey", JsonKey), "unitPrefab"); if (!ours) return false;
            foreach (var c in ours.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!c || c.GetType().Assembly != typeof(A55BCompat).Assembly) continue;
                foreach (var f in c.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType == typeof(Material)) GameShader(f.GetValue(c) as Material);
                    else if (f.FieldType == typeof(Material[]) && f.GetValue(c) is Material[] all) foreach (var m in all) GameShader(m);
            }
            return true;
        }
        static void GameShader(Material m)
        {
            if (!m || !m.shader) return;
            var game = Shader.Find(m.shader.name); if (!game || game == m.shader) return;
            var keywords = m.shaderKeywords; int queue = m.rawRenderQueue; var glow = m.globalIlluminationFlags; bool instancing = m.enableInstancing, both = m.doubleSidedGI;
            m.shader = game; m.shaderKeywords = keywords; m.renderQueue = queue; m.globalIlluminationFlags = glow; m.enableInstancing = instancing; m.doubleSidedGI = both;
        }
        // ---- the empty first option ----
        // Every stock hardpoint set's weaponOptions begins with an empty entry, and the game counts on it: a saved mission's loadout is looked
        // up from the second entry on (SavedWeaponMount.GetWeaponMount: "Could not find ... in HardpointSet" for our first ones, found
        // by another way after that), and the mission editor takes the second as a set's default. Ours began with a weapon (last code
        // check, 2026-12-21). On the prefab, once Blueprinter has filled its lists.
        /// <summary>True when nothing is left to do.</summary>
        public static bool AddEmptyOptions()
        {
            var ours = Get<GameObject>(AircraftBy("jsonKey", JsonKey), "unitPrefab"); if (!ours) return false;
            var type = Type.GetType("WeaponManager, Assembly-CSharp", true); var manager = ours.GetComponentInChildren(type, true);
            if (!manager || !(Fld(type, "hardpointSets")?.GetValue(manager) is IEnumerable sets)) throw new Exception("no hardpoint sets");
            foreach (var set in sets) if (Get<IList>(set, "weaponOptions") is IList options && options.Count > 0 && options[0] is UnityEngine.Object first && first) options.Insert(0, null);
            return true;
        }
        // ---- canopy glass textures (0.35) ----
        // Blueprinter patches stock textures by name; 0.35 has no "canopyGrime" or "scratches_detail" ("Patch ... unresolved"), so
        // our copies of the AB-4's glass (A55B Canopy Glass Gold / Inner) load with those slots empty and draw milky white.
        // Empty texture slots on materials with a shader listed here are filled from the same slot of the first stock aircraft
        // material on that shader (the AB-4's first); slots we fill ourselves (the flat glass-colour layout texture) are left alone.
        static readonly string[] FillFromStockShaders = { "canopy_int", "Shader Graphs/glass" };
        static readonly HashSet<Material> filledMaterials = new HashSet<Material>();
        static readonly HashSet<string> KeepOwn = new HashSet<string> { "_Cracks_Tiling", "_Cracked_Amount", "_QueueOffset", "_QueueControl" };

        // 2026-12-18 (code review, pilot approved): only the A-55B's own materials are written. The prefab also draws stock materials
        // directly (FastBomber1_glass on the canopy, door glass and nose-gear lamps, FastBomber1_glass_int on the inner canopy and
        // door glass; Blueprinter patches the game's own instances in), and writing into those changed the AB-4 for the session.
        // Ownership: a material any stock aircraft prefab uses is the game's and is left alone (decided once per session, with the
        // glass donors, in one pass over the stock prefabs' renderers).
        static HashSet<Material> stockMaterials;
        static readonly Dictionary<string, Material> glassDonors = new Dictionary<string, Material>();
        static void ScanStockMaterials()
        {
            var prefabs = StockPrefabs();   // also brings the cache up to date
            if (stockMaterials != null || prefabs.Count == 0) return;
            stockMaterials = new HashSet<Material>();
            foreach (var prefab in prefabs)
                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in renderer.sharedMaterials)
                    {
                        if (!m || !stockMaterials.Add(m) || !m.shader) continue;
                        foreach (var shaderName in FillFromStockShaders)
                            if (!glassDonors.ContainsKey(shaderName) && ShaderIs(m.shader, shaderName)) glassDonors[shaderName] = m;   // the AB-4's first
                    }
        }

        public static int FillGlassTextures(Component aircraft)
        {
            if (!aircraft) return 0;
            int slots = 0;
            ScanStockMaterials();
            if (stockMaterials == null) return 0;
            foreach (var shaderName in FillFromStockShaders)
            {
                if (!glassDonors.TryGetValue(shaderName, out var donor) || !donor) continue;
                foreach (var renderer in aircraft.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in renderer.sharedMaterials)
                    {
                        if (!m || !m.shader || !ShaderIs(m.shader, shaderName) || filledMaterials.Contains(m) || stockMaterials.Contains(m)) continue;
                        filledMaterials.Add(m);   // the materials are the bundle's, shared by every A-55B: once per session
                        foreach (var property in donor.GetTexturePropertyNames())
                        {
                            if (!m.HasProperty(property) || m.GetTexture(property) || !donor.GetTexture(property)) continue;
                            m.SetTexture(property, donor.GetTexture(property));
                            m.SetTextureScale(property, donor.GetTextureScale(property));
                            m.SetTextureOffset(property, donor.GetTextureOffset(property));
                            slots++;
                        }
                        // 0.35 reworked canopy_int (transmission maps, _Strength_Mult, _PowerMin/Max, _Ambient_Contribution, flecks, tint)
                        // and glass; our 0.34.6 copies carry none of the new values, so they drew at the shader defaults (pilot:
                        // "A55B canopy still has a gray mask"). Every float, colour and vector of the donor comes across, as the SB-3
                        // does, except ours: the crack tiling and amount, and the render queue controls.
                        var s = donor.shader;
                        for (int p = 0; p < s.GetPropertyCount(); p++)
                        {
                            string n = s.GetPropertyName(p);
                            if (KeepOwn.Contains(n) || !m.HasProperty(n)) continue;
                            switch (s.GetPropertyType(p))
                            {
                                case UnityEngine.Rendering.ShaderPropertyType.Float:
                                case UnityEngine.Rendering.ShaderPropertyType.Range: m.SetFloat(n, donor.GetFloat(n)); slots++; break;
                                case UnityEngine.Rendering.ShaderPropertyType.Color: m.SetColor(n, donor.GetColor(n)); slots++; break;
                                case UnityEngine.Rendering.ShaderPropertyType.Vector: m.SetVector(n, donor.GetVector(n)); slots++; break;
                            }
                        }
                    }
            }
            return slots;
        }

        // "canopy_int" matches by name anywhere; a full shader path ("Shader Graphs/glass") must match exactly (not "glass_int")
        static bool ShaderIs(Shader shader, string name) =>
            name.IndexOf('/') >= 0 ? string.Equals(shader.name, name, StringComparison.OrdinalIgnoreCase)
                                   : shader.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;

        // ---- default loadout (0.35) ----
        // 0.34.6 AircraftParameters.loadouts[1] (Loadout.weapons, one WeaponMount per hardpoint set) was the default; 0.35 has one
        // AircraftParameters.DefaultPlayerLoadout (Loadout._mounts, InspectorMount { WeaponMount, CargoLoad }, read through
        // Loadout.mounts). The 0.34.6-built parameters arrive with it empty ("Could not set loadouts[1].weapons[...]"), so once the
        // encyclopedia holds the A-55B it is rebuilt from this table. One line per hardpoint set by its store's menu name
        // (WeaponMount.mountName); a set not listed starts empty. Keep in step with A55BBuilder.DefaultLoadoutStores.
        internal const string JsonKey = "A55BEvictor_Local";
        static readonly (string set, string store)[] DefaultLoadoutStores =
        {
            ("Forward Weapon Bay", "76mm Bay Cannon (120 rounds)"), ("Rear Weapon Bay", "PAB-125 x16"),
            ("Glove Pylons", "GPO-500 x3"), ("Inner Wing Pylons", "GPO-500 x3"), ("Middle Wing Pylons", "Tusko-B (HE)"),
            ("Outer Left Wing Pylon", "AAM-29 Scythe"), ("Outer Right Wing Pylon", "AAM-29 Scythe"),
            ("Heater Bays", "IRM-S1 x2"),
        };
        static UnityEngine.Object loadoutDoneFor;

        /// <summary>Fills the A-55B's DefaultPlayerLoadout once its definition is in the encyclopedia; true when there is nothing left to do.</summary>
        // ---- mount names (pilot, 2026-12-18: the 2 x 25mm bay guns read "2 x 25mm Bay Rotary Cannon (3000 rounds) (1500 rounds)";
        // "it should just say (3000 rounds)") ----
        // 0.35 IL: Encyclopedia.AfterLoad -> WeaponMount.Initialize sets a gun mount's mountName to "{weaponName} ({ammo} rounds)", ammo
        // being the FIRST Gun's GetFullAmmo (one gun's 1500 of the pair). A mount of ours whose weapon name already states its rounds
        // shows that name alone. Once per encyclopedia (AfterLoad runs once per load).
        static object mountsNamedFor;
        static void FixMountNames(object instance)
        {
            if (instance == null || ReferenceEquals(instance, mountsNamedFor)) return;
            var list = Get<IEnumerable>(instance, "weaponMounts"); if (list == null) return;
            FieldInfo fName = null; int fixedCount = 0, ours = 0;
            foreach (var mount in list)
            {
                if (mount == null || !(Get<string>(mount, "jsonKey") ?? "").StartsWith("A55B_", StringComparison.Ordinal)) continue;
                ours++;
                var wn = Get<string>(Get<object>(mount, "info"), "weaponName");
                if (wn == null || !wn.EndsWith(" rounds)", StringComparison.Ordinal)) continue;
                fName = fName ?? Fld(mount.GetType(), "mountName");
                if (fName != null && (string)fName.GetValue(mount) != wn) { fName.SetValue(mount, wn); fixedCount++; }
            }
            if (ours > 0) mountsNamedFor = instance;   // not before Blueprinter has added our mounts
            if (fixedCount > 0) Debug.Log("A-55B mount names: " + fixedCount + " named by their weapon name alone.");
        }

        public static bool ApplyDefaultLoadout()
        {
            FixMountNames(EncyclopediaInstance());
            var list = Get<IEnumerable>(EncyclopediaInstance(), "aircraft");
            if (list == null) return false;
            foreach (var definition in list)
            {
                if (Get<string>(definition, "jsonKey") != JsonKey) continue;
                var parameters = Get<UnityEngine.Object>(definition, "aircraftParameters");
                var prefab = Get<GameObject>(definition, "unitPrefab");
                if (!parameters || !prefab) return false;
                if (parameters == loadoutDoneFor) return true;
                var fDefault = Fld(parameters.GetType(), "DefaultPlayerLoadout");
                if (fDefault == null) { loadoutDoneFor = parameters; return true; }   // 0.34.6: loadouts[1] still works
                var loadout = fDefault.GetValue(parameters);
                if (loadout == null) { loadout = Activator.CreateInstance(fDefault.FieldType); fDefault.SetValue(parameters, loadout); }
                var fInspector = Fld(loadout.GetType(), "_mounts"); var fRuntime = Fld(loadout.GetType(), "runtimeMounts");
                var inspector = fInspector?.GetValue(loadout) as IList;
                if (inspector == null || fRuntime == null) { loadoutDoneFor = parameters; return true; }
                // Since the 0.35 editor port the bundle carries DefaultPlayerLoadout itself, but Blueprinter (its 0.34.6-era editor)
                // records no patch for a stock WeaponMount inside _mounts[i].WeaponMount, so those slots arrive empty (the Tusko-B and
                // both AAM-29s). Each slot the table wants filled and that arrives empty is filled here; slots that arrive filled stay.
                var arrived = new List<UnityEngine.Object>();
                foreach (var entry in inspector) { var m = Get<UnityEngine.Object>(entry, "WeaponMount"); arrived.Add(m ? m : null); }

                var managerType = parameters.GetType().Assembly.GetType("WeaponManager", false);
                var manager = managerType == null ? null : prefab.GetComponentInChildren(managerType, true);
                var sets = Get<Array>(manager, "hardpointSets");
                if (sets == null) return false;
                var inspectorType = inspector.GetType().GetGenericArguments()[0];
                var runtime = (IList)Activator.CreateInstance(fRuntime.FieldType);
                var mountType = runtime.GetType().GetGenericArguments()[0];
                var weaponMountType = parameters.GetType().Assembly.GetType("WeaponMount", false);
                var mountCtor = weaponMountType == null ? null : mountType.GetConstructor(new[] { weaponMountType });
                var empty = mountType.GetField("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) ?? Activator.CreateInstance(mountType);
                var fInspectorMount = inspectorType.GetField("WeaponMount", Any);
                if (mountCtor == null || fInspectorMount == null) { loadoutDoneFor = parameters; return true; }
                inspector.Clear();
                int filled = 0, kept = 0; var missing = new List<string>();
                int index = 0;
                foreach (var set in sets)
                {
                    string setName = Get<string>(set, "name"), want = null;
                    foreach (var d in DefaultLoadoutStores) if (d.set == setName) { want = d.store; break; }
                    UnityEngine.Object pick = index < arrived.Count ? arrived[index] : null;
                    index++;
                    bool shipped = pick;
                    if (shipped) kept++;
                    else if (want != null && Get<IEnumerable>(set, "weaponOptions") is IEnumerable options)
                        foreach (var o in options)
                            if (o is UnityEngine.Object uo && uo && Get<string>(o, "mountName") == want) { pick = uo; break; }
                    if (want != null && !pick) missing.Add(setName + ": " + want);
                    var entry = Activator.CreateInstance(inspectorType);
                    fInspectorMount.SetValue(entry, pick);
                    inspector.Add(entry);
                    runtime.Add(pick ? mountCtor.Invoke(new object[] { pick }) : empty);
                    if (pick && !shipped) filled++;
                }
                fRuntime.SetValue(loadout, runtime);
                loadoutDoneFor = parameters;
                Debug.Log("A-55B 0.35 default loadout: " + kept + " stores as shipped, " + filled + " filled of " + sets.Length + " hardpoint sets" +
                          (missing.Count > 0 ? "; not offered: " + string.Join("; ", missing.ToArray()) : "") + ".");
                return true;
            }
            return false;
        }

        /// <summary>The game's Awake registers the (null) 0.35 sources too; drop them so its doppler and mute loops never meet a null.</summary>
        public static void PruneDoppler(Component unit)
        {
            var doppler = Get<IList>(unit, "dopplerSounds");
            if (doppler != null) for (int i = doppler.Count - 1; i >= 0; i--) if (!(doppler[i] as AudioSource)) doppler.RemoveAt(i);
        }
    }
}

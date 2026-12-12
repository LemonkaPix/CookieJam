using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Seiko.Magazyn2K.Editor
{
    public static class MagazynPhotorealBuilder
    {
        private const string RootDir = "Assets/Magazyn_AAA_2K";
        private const string TexDir = RootDir + "/Textures";
        private const string MatDir = RootDir + "/Materials";
        private const string PrefabDir = RootDir + "/Prefabs";
        private const string ProfileDir = RootDir + "/Profiles";
        private const string ProbesDir = RootDir + "/Lighting";
        private const string ModelPath = RootDir + "/Models/Magazyn_AAA_2K.fbx";
        private const string ManifestPath = RootDir + "/Data/magazyn_scene_manifest.json";
        private const string ScenePath = "Assets/_Scenes/Magazyn_2K_Photoreal.unity";
        private const string PrefabPath = PrefabDir + "/Magazyn_AAA_2K_Complete.prefab";
        private const string PortablePackagePath = @"C:\Users\krzys\Desktop\blender\Magazyn_AAA_2K_Unity6_URP.unitypackage";
        private const string ScratchRenderDir = @"C:\Users\krzys\.gemini\antigravity-cli\brain\0bbb6277-6b9d-49cd-aeea-9c0bbad4aec5\scratch";

        [MenuItem("Seiko/Magazyn 2K Photoreal/1. Build Complete Scene & Prefab")]
        public static void BuildAllMenu()
        {
            BuildAll();
        }

        [MenuItem("Seiko/Magazyn 2K Photoreal/2. Render Verification Views (1080p)")]
        public static void RenderVerificationMenu()
        {
            RenderVerificationViews();
        }

        [MenuItem("Seiko/Magazyn 2K Photoreal/3. Export Portable UnityPackage")]
        public static void ExportPackageMenu()
        {
            ExportPortablePackage();
        }

        // Batchmode entrypoint: full build + verification render + portable package!
        public static void BatchBuildAndRender()
        {
            try
            {
                BuildAll();
                RenderVerificationViews();
                ExportPortablePackage();
                Debug.Log("[MagazynPhotorealBuilder] BATCH_SUCCESS");
            }
            catch (Exception ex)
            {
                Debug.LogError("[MagazynPhotorealBuilder] BATCH_ERROR: " + ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAll()
        {
            EnsureFolders();
            ForceReimportTexturesIfNeeded();
            EnsureSSRFeatureOnRenderer("Assets/Settings/PC_Renderer.asset");

            if (!File.Exists(ManifestPath))
                throw new FileNotFoundException("Manifest not found: " + ManifestPath);

            var manifest = JObject.Parse(File.ReadAllText(ManifestPath));

            // 1. Build all 37 photoreal 2K materials + skybox
            var materials = BuildAllMaterials(manifest);
            var skyboxMat = BuildSkyboxMaterial(manifest);
            var volumeProfile = BuildPostProcessProfile();

            // 2. Create clean photoreal scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Root prefab container
            var root = new GameObject("Magazyn_AAA_2K_Complete");

            var fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (fbxPrefab == null)
                throw new Exception("FBX model not found at " + ModelPath);

            var modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            modelInst.name = "Magazyn_Geometry";
            modelInst.transform.SetParent(root.transform, false);

            // Unpack so we can cleanly replace marker empties & remap every material permanently
            PrefabUtility.UnpackPrefabInstance(modelInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            // Collect exact Unity world transforms from Blender markers before removing them
            var markerTransforms = new Dictionary<string, (Vector3 pos, Quaternion rot, Vector3 fwd, Vector3 up)>();
            var markersToDelete = new List<GameObject>();
            foreach (Transform t in modelInst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("__U_LIGHT__") || t.name.StartsWith("__U_CAM__"))
                {
                    // In Blender, lights and cameras look along local -Z (with local +Y up).
                    // In FBX converted to Unity, compute exact world forward/up from local axes!
                    Vector3 fwd = (-t.forward).normalized;
                    Vector3 up = t.up.normalized;
                    markerTransforms[t.name] = (t.position, Quaternion.LookRotation(fwd, up), fwd, up);
                    markersToDelete.Add(t.gameObject);
                }
            }

            // Remap all MeshRenderer materials & locate key floor bounds
            Bounds roomFloorBounds = new Bounds(new Vector3(-31.6f, 0.87f, -1.64f), new Vector3(14.3f, 0.2f, 25.1f));
            bool foundRoomFloor = false;
            Bounds extCourtyardBounds = new Bounds(new Vector3(3.8f, 0f, -10f), new Vector3(45f, 0.3f, 45f));
            bool foundCourtyard = false;

            int remappedCount = 0;
            foreach (var mr in modelInst.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Mark static environment meshes for reflection probes / GI / batching
                GameObjectUtility.SetStaticEditorFlags(mr.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.BatchingStatic);

                string gname = mr.gameObject.name;
                var shared = mr.sharedMaterials;
                bool changed = false;

                if (gname.StartsWith("Beczka_AAA") && materials.TryGetValue("MAT_Beczka_Rdza_AAA_2K", out var barrelMat))
                {
                    mr.sharedMaterials = new[] { barrelMat };
                    remappedCount++;
                    continue;
                }
                if (gname.StartsWith("Gruz_AAA") && materials.TryGetValue("MAT_Gruz_Betonowy_AAA_2K", out var rubbleMat))
                {
                    mr.sharedMaterials = new[] { rubbleMat };
                    remappedCount++;
                    continue;
                }

                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string mname = SanitizeMatName(shared[i].name);
                    if (materials.TryGetValue(mname, out var customMat))
                    {
                        shared[i] = customMat;
                        changed = true;
                        remappedCount++;
                    }
                }
                if (changed)
                    mr.sharedMaterials = shared;

                if (gname == "Posadzka_Glowna")
                {
                    roomFloorBounds = mr.bounds;
                    foundRoomFloor = true;
                }
                else if (gname == "EXT_Courtyard_WetAsphalt_AAA")
                {
                    extCourtyardBounds = mr.bounds;
                    foundCourtyard = true;
                }
            }

            foreach (var mgo in markersToDelete)
                UnityEngine.Object.DestroyImmediate(mgo);

            Debug.Log($"[MagazynPhotorealBuilder] Remapped {remappedCount} material slots. RoomFloor={foundRoomFloor} {roomFloorBounds}, Courtyard={foundCourtyard} {extCourtyardBounds}");

            // 3. Configure World Lighting, Stormy 2K HDR Skybox & Atmospheric Fog
            RenderSettings.skybox = skyboxMat;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 0.72f;
            RenderSettings.reflectionIntensity = 1.0f;
            RenderSettings.reflectionBounces = 2;
            RenderSettings.defaultReflectionResolution = 256;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.105f, 0.135f, 0.165f, 1f);
            RenderSettings.fogDensity = 0.0165f;

            // 4. Spawn all 28 calibrated URP Forward+ Lights
            var lightsParent = new GameObject("Lighting_AAA_2K");
            lightsParent.transform.SetParent(root.transform, false);
            Light sunLight = SpawnCalibratedLights(manifest, markerTransforms, lightsParent.transform);
            if (sunLight != null)
                RenderSettings.sun = sunLight;

            // 5. Spawn Volumetric Light Shafts & Atmospheric Dust Motes
            var fxParent = new GameObject("Atmosphere_Volumetrics_FX");
            fxParent.transform.SetParent(root.transform, false);
            SpawnVolumetricLightShafts(manifest, markerTransforms, roomFloorBounds, fxParent.transform);
            SpawnRoomDustMotes(roomFloorBounds, fxParent.transform);

            // 6. Spawn Real-Time Planar Reflection Controllers (Interior Puddles + Exterior Courtyard Puddles)
            var reflParent = new GameObject("Reflections_Planar_And_Probes");
            reflParent.transform.SetParent(root.transform, false);

            var intPlanarGO = new GameObject("PlanarRefl_InteriorRoom");
            intPlanarGO.transform.SetParent(reflParent.transform, false);
            intPlanarGO.transform.position = new Vector3(roomFloorBounds.center.x, roomFloorBounds.max.y, roomFloorBounds.center.z);
            var intPlanar = intPlanarGO.AddComponent<MagazynPlanarReflection>();
            intPlanar.reflectionSlot = MagazynPlanarReflection.Slot.InteriorRoom;
            intPlanar.planeY = roomFloorBounds.max.y;
            intPlanar.resolutionScale = 0.7f;
            intPlanar.clipPlaneOffset = 0.018f;
            intPlanar.maxCameraDistance = 55f;

            var extPlanarGO = new GameObject("PlanarRefl_ExteriorCourtyard");
            extPlanarGO.transform.SetParent(reflParent.transform, false);
            extPlanarGO.transform.position = new Vector3(extCourtyardBounds.center.x, extCourtyardBounds.max.y, extCourtyardBounds.center.z);
            var extPlanar = extPlanarGO.AddComponent<MagazynPlanarReflection>();
            extPlanar.reflectionSlot = MagazynPlanarReflection.Slot.ExteriorCourtyard;
            extPlanar.planeY = extCourtyardBounds.max.y;
            extPlanar.resolutionScale = 0.65f;
            extPlanar.clipPlaneOffset = 0.02f;
            extPlanar.maxCameraDistance = 85f;

            // 7. Spawn Global Post-Processing Volume (AgX + High-Quality SSR + HDR Bloom + Vignette)
            var volGO = new GameObject("GlobalVolume_AgX_SSR_Bloom");
            volGO.transform.SetParent(root.transform, false);
            var vol = volGO.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = volumeProfile;

            // 8. Spawn the 3 exact Blender Cameras + Main Camera
            var camsParent = new GameObject("Cameras_BlenderPresets");
            camsParent.transform.SetParent(root.transform, false);
            var presetCams = SpawnCameras(manifest, markerTransforms, camsParent.transform);

            // 9. Spawn & Bake 4 Box-Projected HDR Reflection Probes (Room, Corridor 1, Corridor 2, Exterior)
            var probes = SpawnReflectionProbes(roomFloorBounds, extCourtyardBounds, reflParent.transform);

            // Save scene first (required before Lightmapping.BakeReflectionProbe writes cubemaps cleanly)
            EnsureDirectoryForAsset(ScenePath);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Bake each Reflection Probe into Assets/Magazyn_AAA_2K/Lighting/
            for (int i = 0; i < probes.Count; i++)
            {
                string probePath = $"{ProbesDir}/Probe_{probes[i].name}.exr";
                Lightmapping.BakeReflectionProbe(probes[i], probePath);
            }
            AssetDatabase.Refresh();
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 10. Save drop-in Prefab (everything in one drag-and-drop Prefab!)
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[MagazynPhotorealBuilder] Built Scene={ScenePath} and Prefab={PrefabPath} successfully!");
        }

        private static void EnsureFolders()
        {
            foreach (var dir in new[] { RootDir, TexDir, MatDir, PrefabDir, ProfileDir, ProbesDir, "Assets/_Scenes" })
            {
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
            }
            AssetDatabase.Refresh();
        }

        private static void EnsureDirectoryForAsset(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        private static void ForceReimportTexturesIfNeeded()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { TexDir });
            foreach (string g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp != null && (imp.maxTextureSize < 2048 || imp.anisoLevel < 16))
                {
                    imp.SaveAndReimport();
                }
            }
        }

        private static void EnsureSSRFeatureOnRenderer(string rendererAssetPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
            if (rendererData == null)
            {
                Debug.LogWarning("[MagazynPhotorealBuilder] Renderer asset not found: " + rendererAssetPath);
                return;
            }

            bool hasSSR = false;
            foreach (var f in rendererData.rendererFeatures)
            {
                if (f != null && f.GetType().Name == "ScreenSpaceReflectionRendererFeature")
                {
                    f.SetActive(true);
                    hasSSR = true;
                }
            }

            if (!hasSSR)
            {
                var ssrFeature = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
                ssrFeature.name = "ScreenSpaceReflectionRendererFeature";
                ssrFeature.SetActive(true);
                AssetDatabase.AddObjectToAsset(ssrFeature, rendererData);

                var so = new SerializedObject(rendererData);
                var featuresProp = so.FindProperty("m_RendererFeatures");
                var mapProp = so.FindProperty("m_RendererFeatureMap");
                int idx = featuresProp.arraySize;
                featuresProp.InsertArrayElementAtIndex(idx);
                featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue = ssrFeature;
                if (mapProp != null && mapProp.isArray)
                {
                    mapProp.InsertArrayElementAtIndex(idx);
                    mapProp.GetArrayElementAtIndex(idx).longValue = ssrFeature.GetInstanceID();
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rendererData);
                AssetDatabase.SaveAssets();
                Debug.Log("[MagazynPhotorealBuilder] Added ScreenSpaceReflectionRendererFeature to " + rendererAssetPath);
            }
        }

        private static Texture2D LoadTex(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return null;
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{filename}");
        }

        private static Material CreateOrLoadMat(string matName, Shader shader)
        {
            string path = $"{MatDir}/{matName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static Dictionary<string, Material> BuildAllMaterials(JObject manifest)
        {
            var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            var litShader = Shader.Find("Universal Render Pipeline/Lit");
            var wetFloorShader = Shader.Find("Seiko/URP/WarehouseWetPuddleFloor");
            var extTriShader = Shader.Find("Seiko/URP/WarehouseExteriorTriplanar2K");
            var triPbrShader = Shader.Find("Seiko/URP/WarehouseTriplanarPBR2K");
            var glassShader = Shader.Find("Seiko/URP/WarehouseIndustrialGlass");

            if (wetFloorShader == null || extTriShader == null || triPbrShader == null || glassShader == null)
                throw new Exception($"Custom Seiko shaders failed to compile! wet={wetFloorShader}, ext={extTriShader}, tri={triPbrShader}, glass={glassShader}");

            var matsJson = (JObject)manifest["materials"];

            foreach (var kv in matsJson)
            {
                string mname = kv.Key;
                var info = (JObject)kv.Value;
                var imgs = (JObject)info["images"];

                string colFn = (string)imgs?["albedo"];
                string ormFn = (string)imgs?["orm"];
                string nrmFn = (string)imgs?["normal"];
                string msFn = (string)imgs?["unity_ms"];
                string aoFn = (string)imgs?["unity_ao"];

                var colArr = info["base_color"]?.ToObject<float[]>() ?? new[] { 0.5f, 0.5f, 0.5f, 1f };
                Color baseCol = new Color(colArr[0], colArr[1], colArr[2], colArr.Length > 3 ? colArr[3] : 1f);
                var emArr = info["emission_color"]?.ToObject<float[]>() ?? new[] { 0f, 0f, 0f, 1f };
                Color emCol = new Color(emArr[0], emArr[1], emArr[2], 1f);
                float emStr = info["emission_strength"]?.Value<float>() ?? 0f;
                float met = info["metallic"]?.Value<float>() ?? 0f;
                float rough = info["roughness"]?.Value<float>() ?? 0.5f;
                float nrmStr = info["normal_strength"]?.Value<float>() ?? 1.0f;

                Material mat;

                // 1. Interior Room Mirror-Wet Puddle Floor
                if (mname == "Beton_Posadzka_Kaluze")
                {
                    mat = CreateOrLoadMat(mname, wetFloorShader);
                    mat.SetTexture("_BaseMap", LoadTex(colFn));
                    mat.SetTexture("_ORMMap", LoadTex(ormFn));
                    mat.SetTexture("_BumpMap", LoadTex(nrmFn));
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetFloat("_BumpScale", 1.25f);
                    mat.SetFloat("_AOStrength", 0.65f);
                    mat.SetFloat("_MacroNoiseScale", 0.45f);
                    mat.SetFloat("_MacroGrungeStrength", 0.80f);
                    mat.SetFloat("_PuddleScale", 0.34f);
                    mat.SetFloat("_DampHaloMin", 0.36f);
                    mat.SetFloat("_DampHaloMax", 0.50f);
                    mat.SetFloat("_PuddleThresholdMin", 0.44f);
                    mat.SetFloat("_PuddleThresholdMax", 0.54f);
                    mat.SetFloat("_PuddleStrength", 1.0f);
                    mat.SetColor("_WetDarkColor", new Color(0.32f, 0.35f, 0.40f, 1f));
                    mat.SetFloat("_PuddleRoughness", 0.012f);
                    mat.SetFloat("_DampRoughness", 0.22f);
                    mat.SetFloat("_PuddleNormalStrength", 0.012f);
                    mat.SetFloat("_PlanarReflSlot", 0f);
                    mat.SetFloat("_PlanarReflStrength", 1.20f);
                    mat.SetFloat("_PlanarDistortion", 0.004f);
                }
                // 2. Exterior 80m Photogrammetry Facade + Wet Courtyard Puddles (Triplanar 2K)
                else if (mname == "MAT_Magazyn_AAA_Photoreal_2K")
                {
                    mat = CreateOrLoadMat(mname, extTriShader);
                    mat.SetTexture("_BrickCol", LoadTex("ext_brick_plinth_2k_col.png"));
                    mat.SetTexture("_BrickORM", LoadTex("ext_brick_plinth_2k_orm.png"));
                    mat.SetTexture("_BrickNrm", LoadTex("ext_brick_plinth_2k_nrm.png"));
                    mat.SetTexture("_ConcreteCol", LoadTex("ext_concrete_facade_2k_col.png"));
                    mat.SetTexture("_ConcreteORM", LoadTex("ext_concrete_facade_2k_orm.png"));
                    mat.SetTexture("_ConcreteNrm", LoadTex("ext_concrete_facade_2k_nrm.png"));
                    mat.SetTexture("_AsphaltCol", LoadTex("ext_asphalt_wet_2k_col.png"));
                    mat.SetTexture("_AsphaltORM", LoadTex("ext_asphalt_wet_2k_orm.png"));
                    mat.SetTexture("_AsphaltNrm", LoadTex("ext_asphalt_wet_2k_nrm.png"));
                    mat.SetFloat("_BrickScale", 0.44f);
                    mat.SetFloat("_ConcreteScale", 0.23f);
                    mat.SetFloat("_AsphaltScale", 0.24f);
                    mat.SetFloat("_PlinthHeightMin", 2.85f);
                    mat.SetFloat("_PlinthHeightMax", 3.15f);
                    mat.SetFloat("_GroundMaxY", 1.15f);
                    mat.SetFloat("_WallNormalStrength", 1.30f);
                    mat.SetFloat("_AsphaltNormalStrength", 1.15f);
                    mat.SetFloat("_PuddleScale", 0.16f);
                    mat.SetFloat("_DampMin", 0.36f);
                    mat.SetFloat("_DampMax", 0.49f);
                    mat.SetFloat("_PuddleMin", 0.45f);
                    mat.SetFloat("_PuddleMax", 0.54f);
                    mat.SetFloat("_PlanarReflStrength", 1.15f);
                    mat.SetFloat("_PlanarDistortion", 0.004f);
                }
                // 3. Exterior World-Space Triplanar Architectural Materials
                else if (mname == "MAT_EXT_Brick_AAA_2K" || mname == "MAT_EXT_Concrete_AAA_2K" ||
                         mname == "MAT_EXT_RustSteel_AAA_2K" || mname == "MAT_Stal_Przemyslowa_2K")
                {
                    mat = CreateOrLoadMat(mname, triPbrShader);
                    mat.SetTexture("_BaseMap", LoadTex(colFn));
                    mat.SetTexture("_ORMMap", LoadTex(ormFn));
                    mat.SetTexture("_BumpMap", LoadTex(nrmFn));
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetFloat("_UseTriplanar", 1f);
                    float sc = mname == "MAT_EXT_Brick_AAA_2K" ? 0.45f
                             : mname == "MAT_EXT_Concrete_AAA_2K" ? 0.24f : 0.55f;
                    mat.SetFloat("_WorldScale", sc);
                    mat.SetFloat("_BumpScale", nrmStr > 0.1f ? nrmStr : 1.25f);
                    mat.SetFloat("_AOStrength", 0.65f);
                    mat.SetFloat("_MacroScale", 0.16f);
                    mat.SetFloat("_MacroStrength", 0.72f);
                    mat.SetFloat("_MacroDark", 0.68f);
                    mat.SetFloat("_MacroLight", 1.18f);
                    mat.SetFloat("_EnableHeightGrime", 0f);
                    mat.SetFloat("_CoatWeight", mname.Contains("Steel") || mname.Contains("Stal") ? 0.18f : 0.14f);
                    mat.SetFloat("_CoatSmoothness", 0.78f);
                }
                // 4. Interior Room Walls & Structure (UV + World-Space Bottom Moisture & Ceiling Soot Grime!)
                else if (mname == "Mur_Fabryczny_Fotoreal" || mname == "Lamperia_Olejna_PRL" ||
                         mname == "Stal_Rdzawa_Konstrukcja" || mname == "Stare_Drewno_Palety" || mname == "Sufit_Beton_2K")
                {
                    mat = CreateOrLoadMat(mname, triPbrShader);
                    mat.SetTexture("_BaseMap", LoadTex(colFn));
                    mat.SetTexture("_ORMMap", LoadTex(ormFn));
                    mat.SetTexture("_BumpMap", LoadTex(nrmFn));
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetFloat("_UseTriplanar", 0f);
                    mat.SetFloat("_BumpScale", nrmStr > 0.1f ? nrmStr : 1.35f);
                    mat.SetFloat("_AOStrength", 0.68f);
                    mat.SetFloat("_MacroScale", 0.45f);
                    mat.SetFloat("_MacroStrength", 0.78f);
                    mat.SetFloat("_MacroDark", 0.46f);
                    mat.SetFloat("_MacroLight", 1.14f);
                    bool heightGrime = (mname == "Mur_Fabryczny_Fotoreal" || mname == "Lamperia_Olejna_PRL");
                    mat.SetFloat("_EnableHeightGrime", heightGrime ? 1f : 0f);
                    mat.SetFloat("_FloorBaseY", 0.963f);
                    mat.SetFloat("_BottomGrimeHeight", 0.80f);
                    mat.SetFloat("_CeilingSootStart", 3.8f);
                    mat.SetFloat("_CeilingSootEnd", 5.6f);
                    mat.SetFloat("_CoatWeight", mname == "Lamperia_Olejna_PRL" ? 0.22f : 0.04f);
                    mat.SetFloat("_CoatSmoothness", 0.72f);
                }
                // 5. Industrial Grimy Reflective Windows + Interior Skylight/Windows (Szklo_Brudne!)
                else if (mname == "MAT_EXT_Glass_Dark_AAA" || mname == "MAT_EXT_Glass_Warm_AAA" ||
                         mname == "MAT_EXT_Glass_Cool_AAA" || mname == "MAT_Szyba_GorneOkna_AAA_2K" ||
                         mname == "Szklo_Brudne")
                {
                    mat = CreateOrLoadMat(mname, glassShader);
                    if (mname == "Szklo_Brudne")
                    {
                        // Interior room skylight & tall side factory windows: glowing overcast misty daylight
                        // so their silhouette mirrors vividly in the floor puddles just like Blender!
                        mat.SetColor("_BaseColor", new Color(0.14f, 0.21f, 0.28f, 1f));
                        mat.SetColor("_EmissionColor", new Color(0.56f, 0.74f, 0.92f, 1f));
                        mat.SetFloat("_EmissionMin", 0.85f);
                        mat.SetFloat("_EmissionMax", 2.15f);
                        mat.SetFloat("_RoughMin", 0.06f);
                        mat.SetFloat("_RoughMax", 0.36f);
                        mat.SetFloat("_CoatWeight", 0.88f);
                        mat.SetFloat("_CoatSmoothness", 0.94f);
                    }
                    else if (mname == "MAT_EXT_Glass_Warm_AAA")
                    {
                        mat.SetColor("_BaseColor", new Color(0.055f, 0.038f, 0.020f, 1f));
                        mat.SetColor("_EmissionColor", new Color(1.0f, 0.62f, 0.24f, 1f));
                        mat.SetFloat("_EmissionMin", 0.14f);
                        mat.SetFloat("_EmissionMax", 0.75f);
                        mat.SetFloat("_CoatWeight", 0.92f);
                        mat.SetFloat("_CoatSmoothness", 0.955f);
                    }
                    else if (mname == "MAT_EXT_Glass_Cool_AAA" || mname == "MAT_Szyba_GorneOkna_AAA_2K")
                    {
                        mat.SetColor("_BaseColor", new Color(0.025f, 0.038f, 0.055f, 1f));
                        mat.SetColor("_EmissionColor", new Color(0.40f, 0.56f, 0.74f, 1f));
                        mat.SetFloat("_EmissionMin", 0.08f);
                        mat.SetFloat("_EmissionMax", 0.34f);
                        mat.SetFloat("_CoatWeight", 0.92f);
                        mat.SetFloat("_CoatSmoothness", 0.955f);
                    }
                    else // Dark reflective factory glass
                    {
                        mat.SetColor("_BaseColor", new Color(0.018f, 0.025f, 0.035f, 1f));
                        mat.SetColor("_EmissionColor", new Color(0.18f, 0.28f, 0.38f, 1f));
                        mat.SetFloat("_EmissionMin", 0.01f);
                        mat.SetFloat("_EmissionMax", 0.08f);
                        mat.SetFloat("_CoatWeight", 0.94f);
                        mat.SetFloat("_CoatSmoothness", 0.96f);
                    }
                }
                // 6. Standard URP Lit 2K Materials (Corridor, Emissive Lamps, Canopy Roof, Bollards, Props)
                else
                {
                    mat = CreateOrLoadMat(mname, litShader);
                    var baseTex = LoadTex(colFn);
                    var msTex = LoadTex(msFn);
                    var nrmTex = LoadTex(nrmFn);
                    var aoTex = LoadTex(aoFn);

                    mat.SetColor("_BaseColor", baseTex != null ? Color.white : baseCol);
                    if (baseTex != null) mat.SetTexture("_BaseMap", baseTex);

                    if (msTex != null)
                    {
                        mat.SetTexture("_MetallicGlossMap", msTex);
                        mat.SetFloat("_Metallic", 1f);
                        mat.SetFloat("_Smoothness", 1f);
                        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    else
                    {
                        mat.SetFloat("_Metallic", met);
                        mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - rough));
                    }

                    if (nrmTex != null)
                    {
                        mat.SetTexture("_BumpMap", nrmTex);
                        mat.SetFloat("_BumpScale", nrmStr > 0.05f ? nrmStr : 1.15f);
                        mat.EnableKeyword("_NORMALMAP");
                    }

                    if (aoTex != null)
                    {
                        mat.SetTexture("_OcclusionMap", aoTex);
                        mat.SetFloat("_OcclusionStrength", 0.72f);
                        mat.EnableKeyword("_OCCLUSIONMAP");
                    }

                    // Damp sheen on corridor floor
                    if (mname == "MAT_Korytarz_Podloga_Spekana_2K")
                    {
                        mat.SetFloat("_Smoothness", 0.76f);
                        mat.SetFloat("_ClearCoatMask", 0.45f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.90f);
                        mat.EnableKeyword("_CLEARCOAT");
                    }
                    else if (mname == "MAT_EXT_Corrugated_AAA_2K" || mname == "MAT_EXT_Bollard_AAA_2K")
                    {
                        mat.SetFloat("_ClearCoatMask", 0.22f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.80f);
                        mat.EnableKeyword("_CLEARCOAT");
                    }
                    else if (mname == "MAT_EXT_Glass_Broken_AAA")
                    {
                        mat.SetColor("_BaseColor", new Color(0.01f, 0.012f, 0.016f, 1f));
                        mat.SetFloat("_Smoothness", 0.1f);
                    }

                    // HDR Emission for lamps & LED strips (drives real Bloom + puddle reflections!)
                    if (mname == "Lampa_Zarowka_Emisja")
                    {
                        SetEmission(mat, new Color(1.0f, 0.84f, 0.50f), 11.0f);
                    }
                    else if (mname == "Lampa_Klosz_Emalia_2K")
                    {
                        SetEmission(mat, new Color(1.0f, 0.78f, 0.44f), 1.65f);
                    }
                    else if (mname == "MAT_Korytarz_Swietlowka_LED_2K")
                    {
                        SetEmission(mat, new Color(0.98f, 0.96f, 0.90f), 9.5f);
                    }
                    else if (mname == "MAT_Zarowka_Zewnetrzna_AAA" || mname == "MAT_EXT_Bulb_Warm_AAA")
                    {
                        SetEmission(mat, new Color(1.0f, 0.74f, 0.36f), 12.0f);
                    }
                    else if (emStr > 0.01f)
                    {
                        SetEmission(mat, emCol, Mathf.Min(emStr, 12f));
                    }
                }

                EditorUtility.SetDirty(mat);
                dict[mname] = mat;
            }

            AssetDatabase.SaveAssets();
            return dict;
        }

        private static void SetEmission(Material mat, Color linearCol, float intensity)
        {
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            mat.SetColor("_EmissionColor", linearCol * intensity);
        }

        private static Material BuildSkyboxMaterial(JObject manifest)
        {
            string exrName = (string)manifest["skybox_exr"] ?? "Warehouse_StormyDusk_Skybox_2K.exr";
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>($"{TexDir}/{exrName}");
            var skyShader = Shader.Find("Skybox/Cubemap");
            var mat = CreateOrLoadMat("MAT_Warehouse_StormyDusk_Skybox", skyShader);
            if (cube != null)
                mat.SetTexture("_Tex", cube);
            mat.SetColor("_Tint", new Color(0.55f, 0.62f, 0.70f, 1f));
            mat.SetFloat("_Exposure", 0.92f);
            mat.SetFloat("_Rotation", 0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static VolumeProfile BuildPostProcessProfile()
        {
            string path = $"{ProfileDir}/Magazyn_AAA_PostFX_Profile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            profile.components.Clear();

            // 1. Exact Blender AgX Medium High Contrast Tonemapping!
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.AgX);
            tone.agxContrast.Override(1.22f);
            tone.agxMidGrey.Override(0.18f);

            // 2. Native URP 17.7 Screen Space Reflections (High Quality Hierarchical + Gaussian Rough Reflections!)
            var ssr = profile.Add<ScreenSpaceReflectionVolumeSettings>(true);
            ssr.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly);
            ssr.reflectionStrength.Override(1.0f);
            ssr.resolution.Override(ScreenSpaceReflectionVolumeSettings.Resolution.Half);
            ssr.upscalingMethod.Override(ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral);
            ssr.marchingMethod.Override(ScreenSpaceReflectionVolumeSettings.MarchingMethod.Hierarchical);
            ssr.roughnessFilter.Override(ScreenSpaceReflectionVolumeSettings.RoughReflectionsQuality.GaussianBlur);
            ssr.minimumSmoothness.Override(0.28f);
            ssr.smoothnessFadeStart.Override(0.50f);
            ssr.maxRayLength.Override(35f);
            ssr.maxRaySteps.Override(64);
            ssr.objectThickness.Override(0.04f);
            ssr.screenEdgeFadeDistance.Override(0.14f);

            // 3. Cinema HDR Bloom (for hanging lamp, corridor LED strips, skylight & exterior lamps!)
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.42f);
            bloom.scatter.Override(0.74f);
            bloom.highQualityFiltering.Override(true);

            // 4. Subtle Color Adjustments matching Blender Exposure +0.15
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.18f);
            ca.contrast.Override(8f);
            ca.saturation.Override(3f);

            // 5. Moody atmospheric vignette
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static Light SpawnCalibratedLights(
            JObject manifest,
            Dictionary<string, (Vector3 pos, Quaternion rot, Vector3 fwd, Vector3 up)> markers,
            Transform parent)
        {
            Light sunLight = null;
            var lights = (JArray)manifest["lights"];
            int corridorIdx = 0;

            foreach (JObject l in lights)
            {
                string lname = (string)l["name"];
                string marker = (string)l["marker"];
                string ltype = (string)l["type"];
                float energy = l["energy"].Value<float>();
                var cArr = l["color"].ToObject<float[]>();
                Color col = new Color(cArr[0], cArr[1], cArr[2], 1f);

                Vector3 pos;
                Quaternion rot;
                if (markers.TryGetValue(marker, out var m))
                {
                    pos = m.pos;
                    rot = m.rot;
                }
                else
                {
                    var p = l["pos_unity"].ToObject<float[]>();
                    var f = l["fwd_unity"].ToObject<float[]>();
                    pos = new Vector3(p[0], p[1], p[2]);
                    rot = Quaternion.LookRotation(new Vector3(f[0], f[1], f[2]), Vector3.up);
                }

                var go = new GameObject(lname);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);

                var lt = go.AddComponent<Light>();
                lt.color = col;
                lt.lightmapBakeType = LightmapBakeType.Mixed;

                if (ltype == "SUN")
                {
                    lt.type = LightType.Directional;
                    lt.intensity = 1.35f;
                    lt.shadows = LightShadows.Soft;
                    lt.shadowStrength = 0.88f;
                    lt.shadowBias = 0.04f;
                    lt.shadowNormalBias = 0.35f;
                    sunLight = lt;
                }
                else if (ltype == "SPOT")
                {
                    lt.type = LightType.Spot;
                    float spotDeg = l["spot_deg"]?.Value<float>() ?? 110f;
                    float spotBlend = l["spot_blend"]?.Value<float>() ?? 0.55f;
                    lt.spotAngle = Mathf.Clamp(spotDeg, 25f, 155f);
                    lt.innerSpotAngle = lt.spotAngle * Mathf.Clamp(1f - spotBlend, 0.25f, 0.85f);

                    // Calibrated Blender Cycles Watt -> Unity URP Forward+ physical intensity
                    if (lname == "Hero_Lampa_Spot")
                    {
                        lt.intensity = 46f;
                        lt.range = 24f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.92f;
                    }
                    else if (lname == "Swiatlo_Wejscie_AAA")
                    {
                        lt.intensity = 52f;
                        lt.range = 24f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.88f;
                    }
                    else if (lname == "EXT_StreetLamp_Spot")
                    {
                        lt.intensity = 95f;
                        lt.range = 34f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.85f;
                    }
                    else if (lname.StartsWith("EXT_WallSconce"))
                    {
                        lt.intensity = 28f;
                        lt.range = 18f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.82f;
                    }
                    else
                    {
                        lt.intensity = Mathf.Clamp(energy * 0.036f, 8f, 60f);
                        lt.range = 20f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.75f;
                    }
                }
                else if (ltype == "POINT")
                {
                    lt.type = LightType.Point;
                    if (lname == "Hero_Lampa_Halo")
                    {
                        lt.intensity = 9.5f;
                        lt.range = 14f;
                        lt.shadows = LightShadows.None;
                    }
                    else
                    {
                        lt.intensity = Mathf.Clamp(energy * 0.055f, 3f, 14f);
                        lt.range = 16f;
                        lt.shadows = LightShadows.None;
                    }
                }
                else if (ltype == "AREA")
                {
                    // Convert Cycles Area lights into realtime URP wide soft Spotlights so windows, skylight & corridor LEDs
                    // cast real-time pools of light immediately without needing lightmap bakes!
                    lt.type = LightType.Spot;
                    if (lname.StartsWith("Swiatlo_Korytarz") || lname == "Swiatlo_Naroznik")
                    {
                        lt.spotAngle = 140f;
                        lt.innerSpotAngle = 60f;
                        lt.intensity = 10.5f;
                        lt.range = 11.5f;
                        lt.shadows = (corridorIdx % 2 == 0) ? LightShadows.Soft : LightShadows.None;
                        lt.shadowStrength = 0.72f;
                        corridorIdx++;
                    }
                    else if (lname == "Area.003") // Overhead Skylight pool
                    {
                        lt.spotAngle = 128f;
                        lt.innerSpotAngle = 55f;
                        lt.intensity = 16f;
                        lt.range = 20f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.78f;
                    }
                    else // Tall side industrial windows (Area, Area.001, Area.002)
                    {
                        lt.spotAngle = 125f;
                        lt.innerSpotAngle = 48f;
                        lt.intensity = Mathf.Clamp(energy * 0.075f, 8f, 24f);
                        lt.range = 22f;
                        lt.shadows = LightShadows.Soft;
                        lt.shadowStrength = 0.80f;
                    }
                }

                lt.shadowBias = 0.03f;
                lt.shadowNormalBias = 0.28f;
            }

            return sunLight;
        }

        private static List<Camera> SpawnCameras(
            JObject manifest,
            Dictionary<string, (Vector3 pos, Quaternion rot, Vector3 fwd, Vector3 up)> markers,
            Transform parent)
        {
            var camsJson = (JArray)manifest["cameras"];
            var created = new List<Camera>();
            Camera mainCam = null;

            foreach (JObject c in camsJson)
            {
                string cname = (string)c["name"];
                string marker = (string)c["marker"];
                float vfov = c["vfov"]?.Value<float>() ?? 42f;
                bool active = c["active"]?.Value<bool>() ?? false;

                Vector3 pos;
                Quaternion rot;
                if (markers.TryGetValue(marker, out var m))
                {
                    pos = m.pos;
                    rot = m.rot;
                }
                else
                {
                    var p = c["pos_unity"].ToObject<float[]>();
                    var f = c["fwd_unity"].ToObject<float[]>();
                    pos = new Vector3(p[0], p[1], p[2]);
                    rot = Quaternion.LookRotation(new Vector3(f[0], f[1], f[2]), Vector3.up);
                }

                var go = new GameObject(cname);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rot);

                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = vfov;
                cam.nearClipPlane = 0.08f;
                cam.farClipPlane = 250f;
                cam.allowHDR = true;
                cam.enabled = active;
                if (active)
                {
                    go.tag = "MainCamera";
                    go.AddComponent<AudioListener>();
                    mainCam = cam;
                }

                var ucd = go.AddComponent<UniversalAdditionalCameraData>();
                ucd.renderPostProcessing = true;
                ucd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                ucd.antialiasingQuality = AntialiasingQuality.High;
                ucd.requiresDepthOption = CameraOverrideOption.On;
                ucd.requiresColorOption = CameraOverrideOption.On;

                created.Add(cam);
            }

            if (mainCam != null)
            {
                var explorer = mainCam.gameObject.AddComponent<MagazynCameraExplorer>();
                explorer.presetCameras = new Transform[created.Count];
                for (int i = 0; i < created.Count; i++)
                    explorer.presetCameras[i] = created[i].transform;
            }

            return created;
        }

        private static List<ReflectionProbe> SpawnReflectionProbes(Bounds roomFloor, Bounds extCourtyard, Transform parent)
        {
            var probes = new List<ReflectionProbe>();

            // 1. Interior Main Factory Room (exact box projection!)
            probes.Add(CreateProbe("Room_Main", parent,
                new Vector3(roomFloor.center.x, roomFloor.max.y + 3.2f, roomFloor.center.z),
                new Vector3(roomFloor.size.x + 1.0f, 8.2f, roomFloor.size.z + 1.0f), 10));

            // 2. Corridor 01 (Entrance hallway)
            probes.Add(CreateProbe("Corridor_01", parent,
                new Vector3(-15.0f, 2.6f, -26.4f),
                new Vector3(31.0f, 5.4f, 6.2f), 8));

            // 3. Corridor 02 (Turn into room)
            probes.Add(CreateProbe("Corridor_02", parent,
                new Vector3(-31.6f, 2.6f, -19.5f),
                new Vector3(7.0f, 5.4f, 15.0f), 9));

            // 4. Exterior Courtyard & Facade
            probes.Add(CreateProbe("Exterior_Courtyard", parent,
                new Vector3(11.0f, 5.0f, -25.0f),
                new Vector3(55.0f, 24.0f, 60.0f), 2));

            return probes;
        }

        private static ReflectionProbe CreateProbe(string name, Transform parent, Vector3 pos, Vector3 boxSize, int importance)
        {
            var go = new GameObject("ReflectionProbe_" + name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.resolution = 256;
            rp.hdr = true;
            rp.boxProjection = true;
            rp.size = boxSize;
            rp.importance = importance;
            rp.blendDistance = 1.5f;
            rp.nearClipPlane = 0.2f;
            rp.farClipPlane = 120f;
            rp.shadowDistance = 35f;
            rp.intensity = 1.0f;
            return rp;
        }

        private static void SpawnVolumetricLightShafts(
            JObject manifest,
            Dictionary<string, (Vector3 pos, Quaternion rot, Vector3 fwd, Vector3 up)> markers,
            Bounds roomFloor,
            Transform parent)
        {
            var shaftShader = Shader.Find("Seiko/URP/WarehouseVolumetricLightShaft");
            if (shaftShader == null) return;

            Mesh coneMesh = BuildTruncatedConeMesh(28);
            string meshAssetPath = $"{ProfileDir}/VolumetricShaftCone.asset";
            var existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
            if (existingMesh == null)
            {
                AssetDatabase.CreateAsset(coneMesh, meshAssetPath);
                existingMesh = coneMesh;
            }

            var coolShaftMat = CreateOrLoadMat("MAT_VolumetricShaft_CoolSkylight", shaftShader);
            coolShaftMat.SetColor("_BeamColor", new Color(0.56f, 0.76f, 0.96f, 1f));
            coolShaftMat.SetFloat("_Intensity", 0.11f);
            coolShaftMat.SetFloat("_FresnelPower", 2.3f);
            coolShaftMat.SetFloat("_DepthFadeDist", 2.6f);
            coolShaftMat.SetFloat("_CameraFadeDist", 2.0f);
            coolShaftMat.SetFloat("_NoiseScale", 0.30f);
            coolShaftMat.SetFloat("_NoiseStrength", 0.45f);

            var warmShaftMat = CreateOrLoadMat("MAT_VolumetricShaft_WarmLamp", shaftShader);
            warmShaftMat.SetColor("_BeamColor", new Color(1.0f, 0.74f, 0.38f, 1f));
            warmShaftMat.SetFloat("_Intensity", 0.14f);
            warmShaftMat.SetFloat("_FresnelPower", 2.4f);
            warmShaftMat.SetFloat("_DepthFadeDist", 2.2f);
            warmShaftMat.SetFloat("_CameraFadeDist", 1.8f);
            warmShaftMat.SetFloat("_NoiseScale", 0.40f);
            warmShaftMat.SetFloat("_NoiseStrength", 0.42f);

            EditorUtility.SetDirty(coolShaftMat);
            EditorUtility.SetDirty(warmShaftMat);

            // Hero Hanging Lamp Volumetric Glow Cone
            if (markers.TryGetValue("__U_LIGHT__Hero_Lampa_Spot", out var heroM))
                AddShaft("VolShaft_HeroLamp", parent, existingMesh, warmShaftMat, heroM.pos + Vector3.down * 0.12f, Vector3.down, 0.55f, 3.6f, 3.6f);

            // Overhead Skylight Cool Volumetric Haze Beam
            if (markers.TryGetValue("__U_LIGHT__Area.003", out var skyM))
                AddShaft("VolShaft_Skylight", parent, existingMesh, coolShaftMat, skyM.pos, new Vector3(0.08f, -1f, 0.04f).normalized, 2.2f, 5.2f, 7.3f);

            // Tall Side Window Light Shafts (Area & Area.001)
            if (markers.TryGetValue("__U_LIGHT__Area", out var w1))
                AddShaft("VolShaft_SideWindow_1", parent, existingMesh, coolShaftMat, w1.pos, (w1.fwd + Vector3.down * 0.25f).normalized, 1.5f, 3.8f, 8.5f);
            if (markers.TryGetValue("__U_LIGHT__Area.001", out var w2))
                AddShaft("VolShaft_SideWindow_2", parent, existingMesh, coolShaftMat, w2.pos, (w2.fwd + Vector3.down * 0.25f).normalized, 1.5f, 3.8f, 8.5f);

            // Exterior Entrance Canopy & Streetlamp Rain-Mist Cones
            if (markers.TryGetValue("__U_LIGHT__Swiatlo_Wejscie_AAA", out var entM))
                AddShaft("VolShaft_ExteriorEntrance", parent, existingMesh, warmShaftMat, entM.pos, entM.fwd, 0.45f, 3.2f, 3.8f);
            if (markers.TryGetValue("__U_LIGHT__EXT_StreetLamp_Spot", out var strM))
                AddShaft("VolShaft_ExteriorStreetLamp", parent, existingMesh, warmShaftMat, strM.pos, strM.fwd, 0.55f, 5.2f, 8.8f);
        }

        private static void AddShaft(string name, Transform parent, Mesh mesh, Material mat, Vector3 topPos, Vector3 dir, float topRadius, float bottomRadius, float length)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = topPos;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.down, dir.normalized);
            // Scale cone: top=0.25 -> scale XZ by bottomRadius, Y by length
            go.transform.localScale = new Vector3(bottomRadius, length, bottomRadius);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // Open truncated cone along -Y (y=0 top radius 0.22, y=-1 bottom radius 1.0, uv.y=1 at top, 0 at bottom)
        private static Mesh BuildTruncatedConeMesh(int segs)
        {
            var mesh = new Mesh { name = "VolumetricShaftCone" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float rTop = 0.22f, rBot = 1.0f;
            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float a = u * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                Vector3 n = new Vector3(ca, 0.25f, sa).normalized;
                verts.Add(new Vector3(ca * rTop, 0f, sa * rTop));
                norms.Add(n);
                uvs.Add(new Vector2(u, 1f));
                verts.Add(new Vector3(ca * rBot, -1f, sa * rBot));
                norms.Add(n);
                uvs.Add(new Vector2(u, 0f));
            }
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2;
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0 + 3);
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void SpawnRoomDustMotes(Bounds roomFloor, Transform parent)
        {
            var go = new GameObject("FX_RoomDustMotes");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(roomFloor.center.x, roomFloor.max.y + 3.2f, roomFloor.center.z);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
            main.startColor = new Color(0.82f, 0.88f, 0.96f, 0.28f);
            main.maxParticles = 350;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = 28f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(roomFloor.size.x * 0.85f, 5.5f, roomFloor.size.z * 0.85f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = grad;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            var pMat = CreateOrLoadMat("MAT_FX_DustMotes", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            pMat.SetFloat("_Surface", 1f);
            pMat.SetFloat("_Blend", 1f); // Additive
            pMat.SetColor("_BaseColor", new Color(0.85f, 0.90f, 1.0f, 0.25f));
            pMat.renderQueue = 3050;
            pr.sharedMaterial = pMat;
        }

        private static string SanitizeMatName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            return raw.Replace(" (Instance)", "").Trim();
        }

        public static void RenderVerificationViews()
        {
            Directory.CreateDirectory(ScratchRenderDir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Force Planar Reflections OnEnable hooks to be active
            foreach (var pr in UnityEngine.Object.FindObjectsByType<MagazynPlanarReflection>(FindObjectsSortMode.None))
            {
                pr.enabled = false;
                pr.enabled = true;
            }

            var camNames = new (string camObj, string outPng)[]
            {
                ("KAMERA_Wnetrze_PrzejscieDoPokoju_AAA", "unity_verify_interior.png"),
                ("KAMERA_Wejscie_AAA", "unity_verify_exterior.png"),
                ("KAMERA_Wnetrze_Korytarz01_AAA", "unity_verify_corridor.png"),
            };

            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            foreach (var (camObj, outPng) in camNames)
            {
                var go = GameObject.Find(camObj);
                if (go == null)
                {
                    Debug.LogWarning("[MagazynPhotorealBuilder] Camera not found: " + camObj);
                    continue;
                }
                var cam = go.GetComponent<Camera>();
                bool prevEnabled = cam.enabled;
                var prevTarget = cam.targetTexture;
                cam.enabled = true;
                cam.targetTexture = rt;

                // Render 2 frames so temporal buffers / planar reflections are 100% populated
                cam.Render();
                cam.Render();

                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;

                string outPath = Path.Combine(ScratchRenderDir, outPng);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Debug.Log("[MagazynPhotorealBuilder] Rendered verification PNG: " + outPath);

                cam.targetTexture = prevTarget;
                cam.enabled = prevEnabled;
            }

            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        public static void ExportPortablePackage()
        {
            var paths = new[]
            {
                RootDir,
                ScenePath,
            };
            AssetDatabase.ExportPackage(paths, PortablePackagePath, ExportPackageOptions.Recurse);
            Debug.Log("[MagazynPhotorealBuilder] Exported portable UnityPackage: " + PortablePackagePath);
        }
    }
}

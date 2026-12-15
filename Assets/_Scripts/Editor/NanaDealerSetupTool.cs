#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DutchGame.Editor
{
    /// <summary>
    /// Configures NANA_Dealer.fbx textures, URP Lit materials, all 24 animation clip splits,
    /// AnimatorController, and Resources/Dealer3D/NANA_Dealer.prefab.
    /// Can be invoked from menu (DutchGame/Rebuild NANA 3D Dealer) or Unity batchmode
    /// (-executeMethod DutchGame.Editor.NanaDealerSetupTool.BuildAll).
    /// </summary>
    public static class NanaDealerSetupTool
    {
        private const string ModelRoot = "Assets/Models/NANA_Dealer";
        private const string FbxPath = ModelRoot + "/NANA_Dealer.fbx";
        private const string ManifestPath = ModelRoot + "/NANA_Dealer_Clips.json";
        private const string TexturesFolder = ModelRoot + "/Textures";
        private const string MaterialsFolder = ModelRoot + "/Materials";
        private const string ResourcesOutputFolder = "Assets/Resources/Dealer3D";
        private const string ControllerPath = ResourcesOutputFolder + "/NANA_DealerController.controller";
        private const string PrefabPath = ResourcesOutputFolder + "/NANA_Dealer.prefab";

        [Serializable]
        private class ClipManifest
        {
            public int fps = 30;
            public ClipEntry[] clips;
        }

        [Serializable]
        private class ClipEntry
        {
            public string name;
            public int firstFrame;
            public int lastFrame;
            public bool loopTime;
            public float duration;
        }

        [MenuItem("DutchGame/Rebuild NANA 3D Dealer")]
        public static void BuildAll()
        {
            Debug.Log("[NanaDealerSetupTool] Starting NANA 3D Dealer setup...");

            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/Resources");
            EnsureFolder(ResourcesOutputFolder);

            ConfigureTextures();
            Dictionary<string, Material> materials = BuildMaterials();
            ConfigureFbxImporter(materials);
            RuntimeAnimatorController controller = BuildAnimatorController();
            BuildPrefab(materials, controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            VerifyEverything();

            Debug.Log("[NanaDealerSetupTool] Completed NANA 3D Dealer setup successfully!");
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
                return;

            string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string name = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent))
                AssetDatabase.CreateFolder(parent, name);
        }

        private static void ConfigureTextures()
        {
            if (!AssetDatabase.IsValidFolder(TexturesFolder))
            {
                Debug.LogWarning($"[NanaDealerSetupTool] Textures folder not found: {TexturesFolder}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                string file = Path.GetFileName(path);
                bool changed = false;

                if (file.Contains("_Normal"))
                {
                    if (importer.textureType != TextureImporterType.NormalMap)
                    {
                        importer.textureType = TextureImporterType.NormalMap;
                        changed = true;
                    }
                    if (importer.maxTextureSize < 2048)
                    {
                        importer.maxTextureSize = file.Contains("Body") ? 4096 : 2048;
                        changed = true;
                    }
                }
                else if (file.Contains("_MetallicSmoothness") || file.Contains("_AO"))
                {
                    if (importer.textureType != TextureImporterType.Default)
                    {
                        importer.textureType = TextureImporterType.Default;
                        changed = true;
                    }
                    if (importer.sRGBTexture)
                    {
                        importer.sRGBTexture = false;
                        changed = true;
                    }
                    if (importer.alphaIsTransparency)
                    {
                        importer.alphaIsTransparency = false;
                        changed = true;
                    }
                    if (importer.maxTextureSize < 2048)
                    {
                        importer.maxTextureSize = file.Contains("Body") ? 4096 : 2048;
                        changed = true;
                    }
                }
                else
                {
                    if (importer.textureType != TextureImporterType.Default)
                    {
                        importer.textureType = TextureImporterType.Default;
                        changed = true;
                    }
                    if (!importer.sRGBTexture)
                    {
                        importer.sRGBTexture = true;
                        changed = true;
                    }
                    bool wantAlphaTransp = file.Contains("Hair_Albedo");
                    if (importer.alphaIsTransparency != wantAlphaTransp)
                    {
                        importer.alphaIsTransparency = wantAlphaTransp;
                        changed = true;
                    }
                    int targetSize = file.Contains("Body") ? 4096 : 2048;
                    if (importer.maxTextureSize != targetSize)
                    {
                        importer.maxTextureSize = targetSize;
                        changed = true;
                    }
                }

                if (changed)
                    importer.SaveAndReimport();
            }
        }

        private static Dictionary<string, Material> BuildMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                urpLit = Shader.Find("Standard");

            var map = new Dictionary<string, Material>();

            // 1. Body / Skin / Leather Outfit (4K PBR)
            Material bodyMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_Body.mat", urpLit);
            bodyMat.SetTexture("_BaseMap", LoadTex("NANA_Body_Albedo.png"));
            bodyMat.SetColor("_BaseColor", Color.white);
            SetNormal(bodyMat, LoadTex("NANA_Body_Normal.png"), 1.0f);
            SetMetallicSmoothness(bodyMat, LoadTex("NANA_Body_MetallicSmoothness.png"), 1.0f, 0.86f);
            SetOcclusion(bodyMat, LoadTex("NANA_Body_AO.png"), 0.85f);
            bodyMat.SetFloat("_Cull", 2f); // Back-face culling
            bodyMat.SetFloat("_EnvironmentReflections", 1f);
            EditorUtility.SetDirty(bodyMat);

            // 2. Crimson Eyes with Emissive Iris Mask (for darkness intro & cheat glow!)
            Material eyeMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_Eye.mat", urpLit);
            eyeMat.SetTexture("_BaseMap", LoadTex("NANA_Eye_Albedo.png"));
            eyeMat.SetColor("_BaseColor", Color.white);
            SetNormal(eyeMat, LoadTex("NANA_Eye_Normal.png"), 0.55f);
            SetMetallicSmoothness(eyeMat, LoadTex("NANA_Eye_MetallicSmoothness.png"), 0.0f, 0.94f);
            SetOcclusion(eyeMat, LoadTex("NANA_Eye_AO.png"), 0.5f);
            Texture2D eyeEm = LoadTex("NANA_Eye_Emission.png");
            if (eyeEm != null)
            {
                eyeMat.SetTexture("_EmissionMap", eyeEm);
                eyeMat.SetColor("_EmissionColor", new Color(0.28f, 0.025f, 0.025f, 1f));
                eyeMat.EnableKeyword("_EMISSION");
                eyeMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(eyeMat);

            // 3. Hair Strands (Alpha Cutout, Double-Sided for crisp dark + red hair)
            Material hairMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_Hair.mat", urpLit);
            hairMat.SetTexture("_BaseMap", LoadTex("NANA_Hair_Albedo.png"));
            hairMat.SetColor("_BaseColor", Color.white);
            SetNormal(hairMat, LoadTex("NANA_Hair_Normal.png"), 0.85f);
            SetMetallicSmoothness(hairMat, LoadTex("NANA_Hair_MetallicSmoothness.png"), 0.05f, 0.62f);
            SetOcclusion(hairMat, LoadTex("NANA_Hair_AO.png"), 0.7f);
            hairMat.SetFloat("_Surface", 0f); // Opaque + AlphaClip
            hairMat.SetFloat("_AlphaClip", 1f);
            hairMat.SetFloat("_Cutoff", 0.34f);
            hairMat.SetFloat("_Cull", 0f); // Double-sided hair cards!
            hairMat.EnableKeyword("_ALPHATEST_ON");
            hairMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(hairMat);

            // 4. Eyelashes
            Material lashMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_Eyelashes.mat", urpLit);
            lashMat.SetColor("_BaseColor", new Color(0.02f, 0.018f, 0.02f, 1f));
            lashMat.SetFloat("_Metallic", 0f);
            lashMat.SetFloat("_Smoothness", 0.38f);
            lashMat.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(lashMat);

            // 5. Silver Piercings
            Material pierceMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_Piercing.mat", urpLit);
            pierceMat.SetColor("_BaseColor", new Color(0.90f, 0.92f, 0.96f, 1f));
            pierceMat.SetFloat("_Metallic", 1.0f);
            pierceMat.SetFloat("_Smoothness", 0.92f);
            EditorUtility.SetDirty(pierceMat);

            // 6. Dark fallback for any remaining empty slots
            Material darkMat = CreateOrLoadMaterial(MaterialsFolder + "/Mat_NANA_DarkInterior.mat", urpLit);
            darkMat.SetColor("_BaseColor", new Color(0.04f, 0.015f, 0.018f, 1f));
            darkMat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(darkMat);

            map["tripo_material_b494c262-3157-4cf1-b7ac-461f6e36fd26"] = bodyMat;
            map["Photoreal_Eye_4K"] = eyeMat;
            map["Hair_Strands_4K"] = hairMat;
            map["Eyelashes_4K"] = lashMat;
            map["Piercing_Silver_4K"] = pierceMat;
            map["Inner_Lip_4K"] = darkMat;
            map["Mouth_Interior_4K"] = darkMat;
            map["Teeth_Natural_4K"] = darkMat;
            map["Tongue_4K"] = darkMat;

            AssetDatabase.SaveAssets();
            return map;
        }

        private static Texture2D LoadTex(string filename)
        {
            string p = TexturesFolder + "/" + filename;
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (tex == null)
                Debug.LogWarning($"[NanaDealerSetupTool] Missing texture: {p}");
            return tex;
        }

        private static Material CreateOrLoadMaterial(string path, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void SetNormal(Material mat, Texture2D tex, float scale)
        {
            if (tex == null) return;
            mat.SetTexture("_BumpMap", tex);
            mat.SetFloat("_BumpScale", scale);
            mat.EnableKeyword("_NORMALMAP");
        }

        private static void SetMetallicSmoothness(Material mat, Texture2D tex, float metallic, float smoothness)
        {
            if (tex == null) return;
            mat.SetTexture("_MetallicGlossMap", tex);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        private static void SetOcclusion(Material mat, Texture2D tex, float strength)
        {
            if (tex == null) return;
            mat.SetTexture("_OcclusionMap", tex);
            mat.SetFloat("_OcclusionStrength", strength);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        private static void ConfigureFbxImporter(Dictionary<string, Material> materials)
        {
            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
            ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[NanaDealerSetupTool] Could not find ModelImporter at {FbxPath}");
                return;
            }

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importBlendShapes = true;
            importer.importBlendShapeNormals = ModelImporterNormals.Calculate;
            importer.importVisibility = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            importer.animationRotationError = 0.25f;
            importer.animationPositionError = 0.25f;
            importer.animationScaleError = 0.5f;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;

            // Remap FBX material names -> our URP Lit material assets
            foreach (var kv in materials)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                importer.AddRemap(id, kv.Value);
            }

            // Read clip split manifest JSON and assign all 24 animation clips
            string fullManifest = Path.GetFullPath(ManifestPath);
            if (!File.Exists(fullManifest))
            {
                Debug.LogError($"[NanaDealerSetupTool] Clip manifest not found at {fullManifest}");
                importer.SaveAndReimport();
                return;
            }

            ClipManifest manifest = JsonUtility.FromJson<ClipManifest>(File.ReadAllText(fullManifest));
            if (manifest == null || manifest.clips == null || manifest.clips.Length == 0)
            {
                Debug.LogError("[NanaDealerSetupTool] Clip manifest has no clips!");
                importer.SaveAndReimport();
                return;
            }

            // Determine source take name from defaultClipAnimations
            string takeName = "Niunia_Rig|Niunia_RigAction";
            if (importer.defaultClipAnimations != null && importer.defaultClipAnimations.Length > 0)
                takeName = importer.defaultClipAnimations[0].takeName;

            Debug.Log($"[NanaDealerSetupTool] Splitting {manifest.clips.Length} clips from take '{takeName}'...");

            ModelImporterClipAnimation[] clips = new ModelImporterClipAnimation[manifest.clips.Length];
            for (int i = 0; i < manifest.clips.Length; i++)
            {
                ClipEntry e = manifest.clips[i];
                clips[i] = new ModelImporterClipAnimation
                {
                    name = e.name,
                    takeName = takeName,
                    firstFrame = e.firstFrame,
                    lastFrame = e.lastFrame,
                    loopTime = e.loopTime,
                    loopPose = e.loopTime,
                    lockRootRotation = true,
                    lockRootHeightY = true,
                    lockRootPositionXZ = true,
                    keepOriginalOrientation = true,
                    keepOriginalPositionY = true,
                    keepOriginalPositionXZ = true,
                };
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static RuntimeAnimatorController BuildAnimatorController()
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
                AssetDatabase.DeleteAsset(ControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
            var clipList = new List<AnimationClip>();
            foreach (UnityEngine.Object obj in subAssets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    clipList.Add(clip);
            }

            clipList.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            Debug.Log($"[NanaDealerSetupTool] Adding {clipList.Count} clips to AnimatorController...");

            AnimatorState defaultState = null;
            int col = 0, row = 0;
            foreach (AnimationClip clip in clipList)
            {
                AnimatorState st = sm.AddState(clip.name, new Vector3(260 + col * 240, row * 65, 0));
                st.motion = clip;
                st.writeDefaultValues = true;
                if (clip.name == "S0_Idle_Neutral")
                    defaultState = st;

                row++;
                if (row >= 8)
                {
                    row = 0;
                    col++;
                }
            }

            if (defaultState != null)
                sm.defaultState = defaultState;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private static void BuildPrefab(Dictionary<string, Material> materials, RuntimeAnimatorController controller)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (fbxAsset == null)
            {
                Debug.LogError($"[NanaDealerSetupTool] Failed to load FBX GameObject at {FbxPath}");
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            instance.name = "NANA_Dealer";

            Animator animator = instance.GetComponent<Animator>();
            if (animator == null)
                animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.updateMode = AnimatorUpdateMode.Normal;

            SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (SkinnedMeshRenderer smr in renderers)
            {
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                smr.receiveShadows = true;

                // Ensure every material slot maps cleanly to our URP Lit assets
                Material[] shared = smr.sharedMaterials;
                bool modified = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] != null && materials.TryGetValue(shared[i].name, out Material mapped))
                    {
                        shared[i] = mapped;
                        modified = true;
                    }
                }
                if (modified)
                    smr.sharedMaterials = shared;
            }

            PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            UnityEngine.Object.DestroyImmediate(instance);
            Debug.Log($"[NanaDealerSetupTool] Saved prefab: {PrefabPath}");
        }

        public static void VerifyEverything()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[NanaDealerSetupTool] VERIFY FAIL: Prefab missing!");
                return;
            }

            SkinnedMeshRenderer smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            int bsCount = smr != null && smr.sharedMesh != null ? smr.sharedMesh.blendShapeCount : 0;
            Debug.Log($"[NanaDealerSetupTool] VERIFY Prefab SMR: mesh={smr?.sharedMesh?.name}, verts={smr?.sharedMesh?.vertexCount}, blendShapes={bsCount}, mats={smr?.sharedMaterials?.Length}");

            // Check facing direction & exact animation alignment in Unity world coordinates (rot Y = 180 faces -Z toward player!)
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            tmp.transform.position = new Vector3(0f, -0.09f, 0.88f);
            tmp.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Transform head = FindChildRecursive(tmp.transform, "Head");
            Transform eyeL = FindChildRecursive(tmp.transform, "Eye_L");
            Transform eyeR = FindChildRecursive(tmp.transform, "Eye_R");
            Transform handL = FindChildRecursive(tmp.transform, "Hand_L");
            Transform handR = FindChildRecursive(tmp.transform, "Hand_R");
            Debug.Log($"[NanaDealerSetupTool] VERIFY IDLE @ (0,-0.09,0.88) rotY=180: " +
                      $"Head={head?.position} Eye_L={eyeL?.position} Eye_R={eyeR?.position} (facingPlayer={eyeL != null && head != null && eyeL.position.z < head.position.z})");

            // Sample Dealer_Penalty_SnortTable at start/mid/end of sweep & Dealer_PlaceCard at impact to verify table contact!
            AnimationClip snortClip = null;
            AnimationClip placeClip = null;
            foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
            {
                if (obj is AnimationClip ac)
                {
                    if (ac.name == "Dealer_Penalty_SnortTable") snortClip = ac;
                    else if (ac.name == "Dealer_PlaceCard") placeClip = ac;
                }
            }
            if (snortClip != null)
            {
                foreach (float frac in new[] { 0.22f, 0.46f, 0.72f })
                {
                    snortClip.SampleAnimation(tmp, snortClip.length * frac);
                    Debug.Log($"[NanaDealerSetupTool] VERIFY SNORT t={frac:F2}: Head={head?.position} Eye_L={eyeL?.position} Hand_L={handL?.position} Hand_R={handR?.position}");
                }
            }
            if (placeClip != null)
            {
                placeClip.SampleAnimation(tmp, placeClip.length * 0.48f);
                Debug.Log($"[NanaDealerSetupTool] VERIFY PLACE_CARD t=0.48: Hand_R={handR?.position} Hand_L={handL?.position}");
            }

            // Verify palm normal detection on S0_Ominous_LeanIn (where BOTH palms are flat DOWN on the table!)
            AnimationClip leanClip = null;
            foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
                if (obj is AnimationClip ac && ac.name == "S0_Ominous_LeanIn") leanClip = ac;
            if (leanClip != null)
            {
                leanClip.SampleAnimation(tmp, leanClip.length * 0.5f);
                Transform idxL = FindChildRecursive(tmp.transform, "Index1_L");
                Transform pnkL = FindChildRecursive(tmp.transform, "Pinky1_L");
                Transform idxR = FindChildRecursive(tmp.transform, "Index1_R");
                Transform pnkR = FindChildRecursive(tmp.transform, "Pinky1_R");
                if (handL && idxL && pnkL && handR && idxR && pnkR)
                {
                    Vector3 palmL = Vector3.Cross((idxL.position - handL.position).normalized, (pnkL.position - handL.position).normalized).normalized;
                    Vector3 palmR = Vector3.Cross((pnkR.position - handR.position).normalized, (idxR.position - handR.position).normalized).normalized;
                    Debug.Log($"[NanaDealerSetupTool] VERIFY PALM_DOWN on LeanIn: palmL={palmL} (y<0?) palmR={palmR} (y<0?)");
                }
            }
            UnityEngine.Object.DestroyImmediate(tmp);

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
            int clipCount = 0;
            int withBlendShapes = 0;
            foreach (UnityEngine.Object obj in subAssets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    clipCount++;
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    int bsCurves = 0;
                    foreach (var b in bindings)
                    {
                        if (b.propertyName.StartsWith("blendShape."))
                            bsCurves++;
                    }
                    if (bsCurves > 0) withBlendShapes++;
                    Debug.Log($"  CLIP {clip.name,-28} len={clip.length:F2}s loop={clip.isLooping,-5} totalCurves={bindings.Length,4} blendShapeCurves={bsCurves,2}");
                }
            }
            Debug.Log($"[NanaDealerSetupTool] VERIFY SUMMARY: {clipCount} clips imported, {withBlendShapes} clips have facial blendshape curves.");
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform f = FindChildRecursive(root.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
#endif

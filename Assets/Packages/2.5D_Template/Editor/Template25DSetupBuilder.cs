using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Template25D.Character;
using Template25D.Environment;
using Template25D.Rendering;
using Template25D.Voxel;

namespace Template25D.Editor
{
    /// <summary>
    /// End-to-end automated builder for the 2.5D HD-2D Voxel Template package.
    /// Slices Eris Esra's character sprite sheets (48x48, 16 PPU, Bottom-Center pivot),
    /// generates 35 directional AnimationClips + AnimatorController BlendTrees,
    /// generates crisp pixel-art environment assets, materials, URP Diorama VolumeProfile,
    /// reusable Prefabs, and the multi-level HD2D_VoxelShowcase scene.
    /// </summary>
    public static class Template25DSetupBuilder
    {
        public const string PackageRoot = "Assets/Packages/2.5D_Template";
        public const string CharacterPack16x32 = PackageRoot + "/Eris Esra's Character Template 4.2/16x32";
        public const string CharacterPack16x16 = PackageRoot + "/Eris Esra's Character Template 4.2/16x16";
        public const string ArtDir = PackageRoot + "/Art";
        public const string AnimDir = PackageRoot + "/Animations";
        public const string MatDir = PackageRoot + "/Materials";
        public const string SettingsDir = PackageRoot + "/Settings";
        public const string PrefabDir = PackageRoot + "/Prefabs";
        public const string SceneDir = PackageRoot + "/Scenes";
        public const string ShowcaseScenePath = SceneDir + "/HD2D_VoxelShowcase.unity";

        public const int CharacterCellSize = 48;
        public const float WorldPixelsPerUnit = 16f;

        private static readonly string[] RowDirectionNames = { "Down", "DownRight", "Right", "UpRight", "Up" };

        private struct CharacterSheetSpec
        {
            public string stateName;
            public string fileSuffix;
            public float fps;
            public bool loop;
        }

        private static readonly CharacterSheetSpec[] SheetSpecs =
        {
            new CharacterSheetSpec { stateName = "Idle",     fileSuffix = "16x32 Idle-Sheet.png",     fps = 6f,  loop = true  },
            new CharacterSheetSpec { stateName = "Walk",     fileSuffix = "16x32 Walk-Sheet.png",     fps = 8f,  loop = true  },
            new CharacterSheetSpec { stateName = "Run",      fileSuffix = "16x32 Run-Sheet.png",      fps = 12f, loop = true  },
            new CharacterSheetSpec { stateName = "Jump",     fileSuffix = "16x32 Jump-Sheet.png",     fps = 10f, loop = false },
            new CharacterSheetSpec { stateName = "Punch",    fileSuffix = "16x32 Punch-Sheet.png",    fps = 15f, loop = false },
            new CharacterSheetSpec { stateName = "Interact", fileSuffix = "16x32 Interact-Sheet.png", fps = 8f,  loop = false },
            new CharacterSheetSpec { stateName = "Hit",      fileSuffix = "16x32 Hit-Sheet.png",      fps = 12f, loop = false }
        };

        [MenuItem("Tools/2.5D Template/Build Complete Package & Showcase Scene")]
        public static void BuildEverything()
        {
            SliceAllCharacterTemplates();
            AnimatorController controller = BuildCharacterAnimationsAndController();
            GeneratePixelArtTextures();
            var mats = BuildMaterials();
            VolumeProfile volumeProfile = BuildDioramaVolumeProfile();
            var prefabs = BuildPrefabs(controller, mats);
            BuildShowcaseScene(prefabs, mats, volumeProfile);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[2.5D Template] Complete HD-2D Voxel package and showcase scene built successfully!");
        }

        [MenuItem("Tools/2.5D Template/1. Slice Character Sprite Sheets (48x48 @ 16 PPU)")]
        public static void SliceAllCharacterTemplates()
        {
            SliceFolderSheets(CharacterPack16x32);
            SliceFolderSheets(CharacterPack16x16);
        }

        private static void SliceFolderSheets(string folderAssetPath)
        {
            if (!AssetDatabase.IsValidFolder(folderAssetPath))
                return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderAssetPath });
            var factory = new SpriteDataProviderFactories();
            factory.Init();

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".png"))
                    continue;

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                    continue;

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Multiple;
                importer.spritePixelsPerUnit = WorldPixelsPerUnit;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;

                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteExtrude = 0;
                importer.SetTextureSettings(settings);

                // Read image size from disk to guarantee unscaled pixel dimensions
                byte[] bytes = File.ReadAllBytes(path);
                var tmp = new Texture2D(2, 2);
                tmp.LoadImage(bytes);
                int texW = tmp.width;
                int texH = tmp.height;
                Object.DestroyImmediate(tmp);

                int cols = texW / CharacterCellSize;
                int rows = texH / CharacterCellSize;
                if (cols <= 0 || rows <= 0)
                    continue;

                var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
                dataProvider.InitSpriteEditorDataProvider();

                var existingRects = dataProvider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
                var newRects = new List<SpriteRect>(cols * rows);
                var nameIdPairs = new List<SpriteNameFileIdPair>(cols * rows);

                string baseName = Path.GetFileNameWithoutExtension(path).Replace(" ", "_");

                // Row 0 = TOP row of image (Down), Row 4 = BOTTOM row of image (Up)
                for (int rowFromTop = 0; rowFromTop < rows; rowFromTop++)
                {
                    int pixelY = texH - (rowFromTop + 1) * CharacterCellSize;
                    for (int col = 0; col < cols; col++)
                    {
                        int pixelX = col * CharacterCellSize;
                        string spriteName = $"{baseName}_r{rowFromTop}_c{col}";
                        GUID spriteGuid = existingRects.TryGetValue(spriteName, out GUID existingId)
                            ? existingId
                            : GUID.Generate();

                        var sr = new SpriteRect
                        {
                            name = spriteName,
                            spriteID = spriteGuid,
                            rect = new Rect(pixelX, pixelY, CharacterCellSize, CharacterCellSize),
                            alignment = SpriteAlignment.Custom,
                            pivot = new Vector2(0.5f, 0.0f) // Feet sit cleanly on ground at Y = 0!
                        };
                        newRects.Add(sr);
                        nameIdPairs.Add(new SpriteNameFileIdPair(spriteName, spriteGuid));
                    }
                }

                dataProvider.SetSpriteRects(newRects.ToArray());
                var nameProvider = dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>();
                if (nameProvider != null)
                {
                    nameProvider.SetNameFileIdPairs(nameIdPairs);
                }

                dataProvider.Apply();
                importer.SaveAndReimport();
            }
        }

        public static AnimatorController BuildCharacterAnimationsAndController()
        {
            string controllerPath = $"{AnimDir}/Character25D_Animator.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("DirRow", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveTier", AnimatorControllerParameterType.Int);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);

            var rootStateMachine = controller.layers[0].stateMachine;
            AnimatorState idleState = null;

            EditorCurveBinding spriteBinding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = "",
                propertyName = "m_Sprite"
            };

            for (int s = 0; s < SheetSpecs.Length; s++)
            {
                CharacterSheetSpec spec = SheetSpecs[s];
                string sheetPath = $"{CharacterPack16x32}/{spec.fileSuffix}";
                Sprite[] allSprites = AssetDatabase.LoadAllAssetsAtPath(sheetPath)
                    .OfType<Sprite>()
                    .ToArray();

                var state = controller.CreateBlendTreeInController(spec.stateName, out BlendTree tree, 0);
                state.writeDefaultValues = false;
                rootStateMachine.states[s].position = new Vector3(280f, s * 65f, 0f);

                tree.name = $"{spec.stateName}_DirBlendTree";
                tree.blendType = BlendTreeType.Simple1D;
                tree.blendParameter = "DirRow";
                tree.useAutomaticThresholds = false;

                for (int row = 0; row < 5; row++)
                {
                    string rowTag = $"_r{row}_c";
                    Sprite[] rowFrames = allSprites
                        .Where(sp => sp.name.Contains(rowTag))
                        .OrderBy(sp =>
                        {
                            int idx = sp.name.LastIndexOf("_c");
                            return int.TryParse(sp.name.Substring(idx + 2), out int c) ? c : 0;
                        })
                        .ToArray();

                    string clipPath = $"{AnimDir}/Char16x32_{spec.stateName}_{RowDirectionNames[row]}.anim";
                    AnimationClip clip = CreateOrUpdateSpriteClip(clipPath, spriteBinding, rowFrames, spec.fps, spec.loop);
                    tree.AddChild(clip, row);
                }

                if (spec.stateName == "Idle")
                    idleState = state;
            }

            if (idleState != null)
                rootStateMachine.defaultState = idleState;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip CreateOrUpdateSpriteClip(
            string clipPath,
            EditorCurveBinding binding,
            Sprite[] frames,
            float fps,
            bool loop)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.frameRate = fps;
            var keyframes = new ObjectReferenceKeyframe[frames.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe
                {
                    time = i / fps,
                    value = frames[i]
                };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            EditorUtility.SetDirty(clip);
            return clip;
        }

        public static void GeneratePixelArtTextures()
        {
            SaveTextureAsset(VoxelAtlasUtility.CreateProceduralAtlasTexture(), $"{ArtDir}/VoxelPixelAtlas.png", isSprite: false, Vector2.zero);
            SaveTextureAsset(Template25DPixelArtGenerator.CreatePineTreeTexture(), $"{ArtDir}/PineTree_HD2D.png", isSprite: true, new Vector2(0.5f, 0.0f));
            SaveTextureAsset(Template25DPixelArtGenerator.CreateOakTreeTexture(), $"{ArtDir}/OakTree_HD2D.png", isSprite: true, new Vector2(0.5f, 0.0f));
            SaveTextureAsset(Template25DPixelArtGenerator.CreateBerryBushTexture(), $"{ArtDir}/BerryBush_HD2D.png", isSprite: true, new Vector2(0.5f, 0.0f));
            SaveTextureAsset(Template25DPixelArtGenerator.CreateGrassTuftTexture(), $"{ArtDir}/GrassTuft_HD2D.png", isSprite: true, new Vector2(0.5f, 0.0f));
            SaveTextureAsset(Template25DPixelArtGenerator.CreateStoneTorchTexture(), $"{ArtDir}/StoneTorch_HD2D.png", isSprite: true, new Vector2(0.5f, 0.0f));
            SaveTextureAsset(Template25DPixelArtGenerator.CreatePixelParticleTexture(), $"{ArtDir}/PixelSquare4x4.png", isSprite: false, new Vector2(0.5f, 0.5f));
        }

        private static void SaveTextureAsset(Texture2D tex, string assetPath, bool isSprite, Vector2 pivot)
        {
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            File.WriteAllBytes(assetPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = isSprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (isSprite)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = WorldPixelsPerUnit;
            }
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (isSprite)
            {
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivot;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteExtrude = 0;
            }
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        public struct PackageMaterials
        {
            public Material voxelTerrain;
            public Material characterSprite;
            public Material characterSilhouette;
            public Material treeSway;
            public Material bushFoliage;
            public Material grassFoliage;
            public Material torchProp;
            public Material pixelParticleGlow;
            public Material pixelParticleDust;
        }

        public static PackageMaterials BuildMaterials()
        {
            Shader voxelShader = Shader.Find("Template25D/HD2DVoxelLit");
            Shader spriteShader = Shader.Find("Template25D/HD2DSpriteLit");
            Shader silhouetteShader = Shader.Find("Template25D/HD2DSpriteSilhouette");
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null) particleShader = Shader.Find("Particles/Standard Unlit");

            var mats = new PackageMaterials();

            mats.voxelTerrain = CreateOrUpdateMaterial($"{MatDir}/Mat_VoxelTerrain.mat", voxelShader);
            mats.voxelTerrain.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/VoxelPixelAtlas.png"));
            mats.voxelTerrain.SetColor("_BaseColor", Color.white);
            mats.voxelTerrain.SetFloat("_VertexAOStrength", 0.58f);
            mats.voxelTerrain.SetFloat("_CanopyShadowReceive", 0.72f);
            mats.voxelTerrain.SetFloat("_WrapLighting", 0.16f);
            EditorUtility.SetDirty(mats.voxelTerrain);

            mats.characterSprite = CreateOrUpdateMaterial($"{MatDir}/Mat_CharacterSprite.mat", spriteShader);
            mats.characterSprite.SetFloat("_UpNormalBias", 0.45f);
            mats.characterSprite.SetFloat("_WrapLighting", 0.40f);
            mats.characterSprite.SetFloat("_Translucency", 0.35f);
            mats.characterSprite.SetFloat("_CanopyShadowReceive", 0.35f);
            mats.characterSprite.SetFloat("_WindStrength", 0f);
            mats.characterSprite.SetFloat("_PlayerBendStrength", 0f);
            mats.characterSprite.SetFloat("_StencilRef", 1f);
            EditorUtility.SetDirty(mats.characterSprite);

            mats.characterSilhouette = CreateOrUpdateMaterial($"{MatDir}/Mat_CharacterSilhouette.mat", silhouetteShader);
            mats.characterSilhouette.SetColor("_OutlineColor", new Color(0.82f, 0.94f, 1.0f, 0.95f));
            mats.characterSilhouette.SetColor("_FillColor", new Color(0.30f, 0.52f, 0.85f, 0.24f));
            mats.characterSilhouette.SetFloat("_Cutoff", 0.45f);
            mats.characterSilhouette.SetFloat("_OutlineThickness", 1.0f);
            EditorUtility.SetDirty(mats.characterSilhouette);

            mats.treeSway = CreateOrUpdateMaterial($"{MatDir}/Mat_TreeSway.mat", spriteShader);
            mats.treeSway.SetFloat("_UpNormalBias", 0.50f);
            mats.treeSway.SetFloat("_WrapLighting", 0.35f);
            mats.treeSway.SetFloat("_Translucency", 0.45f);
            mats.treeSway.SetFloat("_CanopyShadowReceive", 0.55f);
            mats.treeSway.SetFloat("_WindStrength", 0.065f);
            mats.treeSway.SetFloat("_WindFrequency", 1.55f);
            mats.treeSway.SetFloat("_PlayerBendStrength", 0f);
            mats.treeSway.SetFloat("_SwayHeightRef", 4.2f);
            EditorUtility.SetDirty(mats.treeSway);

            mats.bushFoliage = CreateOrUpdateMaterial($"{MatDir}/Mat_BushFoliage.mat", spriteShader);
            mats.bushFoliage.SetFloat("_UpNormalBias", 0.62f);
            mats.bushFoliage.SetFloat("_WrapLighting", 0.42f);
            mats.bushFoliage.SetFloat("_Translucency", 0.60f);
            mats.bushFoliage.SetFloat("_CanopyShadowReceive", 0.65f);
            mats.bushFoliage.SetFloat("_WindStrength", 0.045f);
            mats.bushFoliage.SetFloat("_WindFrequency", 2.2f);
            mats.bushFoliage.SetFloat("_PlayerBendStrength", 0.30f);
            mats.bushFoliage.SetFloat("_PlayerBendRadius", 1.25f);
            mats.bushFoliage.SetFloat("_SwayHeightRef", 1.35f);
            EditorUtility.SetDirty(mats.bushFoliage);

            mats.grassFoliage = CreateOrUpdateMaterial($"{MatDir}/Mat_GrassFoliage.mat", spriteShader);
            mats.grassFoliage.SetFloat("_UpNormalBias", 0.78f);
            mats.grassFoliage.SetFloat("_WrapLighting", 0.48f);
            mats.grassFoliage.SetFloat("_Translucency", 0.85f);
            mats.grassFoliage.SetFloat("_CanopyShadowReceive", 0.72f);
            mats.grassFoliage.SetFloat("_WindStrength", 0.085f);
            mats.grassFoliage.SetFloat("_WindFrequency", 2.7f);
            mats.grassFoliage.SetFloat("_PlayerBendStrength", 0.46f);
            mats.grassFoliage.SetFloat("_PlayerBendRadius", 1.15f);
            mats.grassFoliage.SetFloat("_SwayHeightRef", 0.85f);
            EditorUtility.SetDirty(mats.grassFoliage);

            mats.torchProp = CreateOrUpdateMaterial($"{MatDir}/Mat_TorchProp.mat", spriteShader);
            mats.torchProp.SetFloat("_UpNormalBias", 0.55f);
            mats.torchProp.SetFloat("_WrapLighting", 0.45f);
            mats.torchProp.SetFloat("_Translucency", 0.5f);
            mats.torchProp.SetColor("_EmissionColor", new Color(0.55f, 0.26f, 0.06f, 1f));
            EditorUtility.SetDirty(mats.torchProp);

            Texture2D pxTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/PixelSquare4x4.png");
            mats.pixelParticleGlow = CreateOrUpdateMaterial($"{MatDir}/Mat_PixelParticleGlow.mat", particleShader);
            mats.pixelParticleGlow.SetTexture("_BaseMap", pxTex);
            mats.pixelParticleGlow.SetColor("_BaseColor", new Color(2.4f, 1.5f, 0.55f, 1f));
            EditorUtility.SetDirty(mats.pixelParticleGlow);

            mats.pixelParticleDust = CreateOrUpdateMaterial($"{MatDir}/Mat_PixelParticleDust.mat", particleShader);
            mats.pixelParticleDust.SetTexture("_BaseMap", pxTex);
            mats.pixelParticleDust.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mats.pixelParticleDust);

            return mats;
        }

        private static Material CreateOrUpdateMaterial(string path, Shader shader)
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

        public static VolumeProfile BuildDioramaVolumeProfile()
        {
            string profilePath = $"{SettingsDir}/HD2D_DioramaVolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile != null)
                AssetDatabase.DeleteAsset(profilePath);

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            // 1. Tilt-Shift Miniature Bokeh Depth of Field
            var dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focusDistance.Override(18.5f);
            dof.focalLength.Override(64f);
            dof.aperture.Override(3.8f);
            dof.bladeCount.Override(6);

            // 2. Warm Glow Bloom for Torches & Sparks
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.88f);
            bloom.intensity.Override(1.15f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1.0f, 0.88f, 0.72f));

            // 3. Cinema Diorama Vignette
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.45f);

            // 4. Tonemapping & Color Grading (deep cool shadows + rich warm torchlit midtones/highlights)
            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.Override(TonemappingMode.ACES);

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.22f);
            colorAdj.contrast.Override(14f);
            colorAdj.saturation.Override(12f);

            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.86f, 0.90f, 1.06f, -0.02f));
            smh.highlights.Override(new Vector4(1.05f, 1.00f, 0.92f, 0.04f));

            EditorUtility.SetDirty(profile);
            return profile;
        }

        public struct PackagePrefabs
        {
            public GameObject voxelTerrain;
            public GameObject player;
            public GameObject cameraRig;
            public GameObject pineTree;
            public GameObject oakTree;
            public GameObject berryBush;
            public GameObject grassTuft;
            public GameObject stoneTorch;
        }

        public static PackagePrefabs BuildPrefabs(AnimatorController controller, PackageMaterials mats)
        {
            var p = new PackagePrefabs();

            // 1. VoxelTerrain Prefab
            {
                var go = new GameObject("VoxelTerrain_25D");
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats.voxelTerrain;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                go.AddComponent<MeshCollider>();
                var vt = go.AddComponent<VoxelTerrain>();
                vt.GenerateShowcaseValley(42);
                p.voxelTerrain = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/VoxelTerrain_25D.prefab");
                Object.DestroyImmediate(go);
            }

            // 2. Player_25D Prefab
            {
                var root = new GameObject("Player_25D");
                root.tag = "Player";

                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.35f;
                cc.radius = 0.28f;
                cc.center = new Vector3(0f, 0.68f, 0f);
                cc.stepOffset = 0.56f; // Climbs 0.5u voxel stone stairs effortlessly!
                cc.slopeLimit = 50f;
                cc.skinWidth = 0.03f;

                var pc = root.AddComponent<PlayerController25D>();
                pc.inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");

                // Visual Sprite Child (upright CylindricalYOnly so head NEVER leans backward into northern walls!)
                var visual = new GameObject("SpriteVisual");
                visual.transform.SetParent(root.transform, false);
                visual.transform.localScale = new Vector3(1f, 1.12f, 1f);
                var sr = visual.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = mats.characterSprite;
                sr.shadowCastingMode = ShadowCastingMode.TwoSided;
                sr.receiveShadows = true;

                // Assign default Down Idle frame so Player is visible immediately in Edit Mode!
                Sprite defaultFrame = AssetDatabase.LoadAllAssetsAtPath($"{CharacterPack16x32}/16x32 Idle-Sheet.png")
                    .OfType<Sprite>()
                    .FirstOrDefault(sp => sp.name.EndsWith("_r0_c0"));
                sr.sprite = defaultFrame;

                var anim = visual.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;

                var charAnim = visual.AddComponent<CharacterSpriteAnimator25D>();
                charAnim.spriteRenderer = sr;
                charAnim.animator = anim;

                var bb = visual.AddComponent<Billboard25D>();
                bb.mode = BillboardMode25D.CylindricalYOnly;
                bb.pitchInfluence = 0f;

                // Occluded Silhouette Child (renders crisp outline when player is behind trees/cliffs/walls)
                var silGo = new GameObject("SilhouetteVisual");
                silGo.transform.SetParent(visual.transform, false);
                silGo.transform.localPosition = new Vector3(0f, 0f, 0.01f);
                var silSr = silGo.AddComponent<SpriteRenderer>();
                silSr.sprite = defaultFrame;
                silSr.sharedMaterial = mats.characterSilhouette;
                silSr.shadowCastingMode = ShadowCastingMode.Off;
                silSr.receiveShadows = false;
                var silSync = silGo.AddComponent<SpriteSilhouetteSync25D>();
                silSync.sourceRenderer = sr;

                // Footstep pixel dust particles
                var dustGo = CreatePixelParticleChild(root.transform, "FootstepDust", mats.pixelParticleDust,
                    new Color(0.78f, 0.72f, 0.62f, 0.75f), size: 0.11f, speed: 1.1f, gravityMod: -0.15f, worldCollision: false, loopEmitRate: 0f);
                dustGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);

                // Attack hit sparks (3D world-bouncing pixel sparks!)
                var sparkGo = CreatePixelParticleChild(root.transform, "AttackSparks", mats.pixelParticleGlow,
                    new Color(0.45f, 0.78f, 1.0f, 1f), size: 0.09f, speed: 4.2f, gravityMod: 1.25f, worldCollision: true, loopEmitRate: 0f);
                sparkGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);

                pc.spriteAnimator = charAnim;
                pc.footstepDustParticles = dustGo.GetComponent<ParticleSystem>();
                pc.punchSparkParticles = sparkGo.GetComponent<ParticleSystem>();

                p.player = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Player_25D.prefab");
                Object.DestroyImmediate(root);
            }

            // 3. CameraRig_25D Prefab
            {
                var camGo = new GameObject("Main Camera (HD-2D)");
                camGo.tag = "MainCamera";
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 28f;
                cam.backgroundColor = new Color(0.05f, 0.06f, 0.11f, 1f);
                cam.clearFlags = CameraClearFlags.SolidColor;
                camGo.AddComponent<AudioListener>();
                var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
                uacd.renderPostProcessing = true;
                uacd.renderShadows = true;
                var ctrl = camGo.AddComponent<Camera25DController>();
                ctrl.pitchDegrees = 36f;
                ctrl.distance = 15.0f;
                ctrl.fieldOfView = 28f;
                p.cameraRig = PrefabUtility.SaveAsPrefabAsset(camGo, $"{PrefabDir}/CameraRig_25D.prefab");
                Object.DestroyImmediate(camGo);
            }

            // 4. Pine Tree Prefab
            p.pineTree = BuildTreePrefab("Prop_PineTree_25D", $"{ArtDir}/PineTree_HD2D.png", mats.treeSway, 0.28f, 1.8f);

            // 5. Oak Tree Prefab
            p.oakTree = BuildTreePrefab("Prop_OakTree_25D", $"{ArtDir}/OakTree_HD2D.png", mats.treeSway, 0.36f, 2.0f);

            // 6. Interactive Berry Bush Prefab
            {
                var go = new GameObject("Prop_BerryBush_25D");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/BerryBush_HD2D.png");
                sr.sharedMaterial = mats.bushFoliage;
                sr.shadowCastingMode = ShadowCastingMode.TwoSided;
                sr.receiveShadows = true;

                var bb = go.AddComponent<Billboard25D>();
                bb.mode = BillboardMode25D.CameraAlignedPitch;
                bb.pitchInfluence = 0.65f;

                var sc = go.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                sc.radius = 0.65f;
                sc.center = new Vector3(0f, 0.55f, 0f);

                var leaves = CreatePixelParticleChild(go.transform, "LeafBurst", mats.pixelParticleDust,
                    new Color(0.45f, 0.78f, 0.36f, 1f), size: 0.10f, speed: 2.3f, gravityMod: 0.65f, worldCollision: true, loopEmitRate: 0f);
                leaves.transform.localPosition = new Vector3(0f, 0.65f, 0f);

                var inter = go.AddComponent<InteractiveFoliage25D>();
                inter.leafBurstParticles = leaves.GetComponent<ParticleSystem>();

                p.berryBush = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Prop_BerryBush_25D.prefab");
                Object.DestroyImmediate(go);
            }

            // 7. Swaying Grass Tuft Prefab
            {
                var go = new GameObject("Prop_GrassTuft_25D");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/GrassTuft_HD2D.png");
                sr.sharedMaterial = mats.grassFoliage;
                sr.shadowCastingMode = ShadowCastingMode.TwoSided;
                sr.receiveShadows = true;

                var bb = go.AddComponent<Billboard25D>();
                bb.mode = BillboardMode25D.CameraAlignedPitch;
                bb.pitchInfluence = 0.70f;

                p.grassTuft = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Prop_GrassTuft_25D.prefab");
                Object.DestroyImmediate(go);
            }

            // 8. Interactive Stone Torch Brazier Prefab (with 3D Point Light Shadows + Bouncing Sparks!)
            {
                var go = new GameObject("Prop_StoneTorch_25D");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/StoneTorch_HD2D.png");
                sr.sharedMaterial = mats.torchProp;
                sr.shadowCastingMode = ShadowCastingMode.TwoSided;
                sr.receiveShadows = true;

                var bb = go.AddComponent<Billboard25D>();
                bb.mode = BillboardMode25D.CameraAlignedPitch;
                bb.pitchInfluence = 0.45f;

                var col = go.AddComponent<CapsuleCollider>();
                col.radius = 0.28f;
                col.height = 1.4f;
                col.center = new Vector3(0f, 0.7f, 0f);

                // Warm 3D Point Light with Realtime Shadows
                var lightGo = new GameObject("TorchPointLight");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.65f, -0.15f);
                var ptLight = lightGo.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = new Color(1.0f, 0.66f, 0.25f);
                ptLight.intensity = 5.2f;
                ptLight.range = 8.5f;
                ptLight.shadows = LightShadows.Soft;
                ptLight.shadowBias = 0.04f;
                ptLight.shadowNormalBias = 0.35f;

                var flicker = lightGo.AddComponent<FlickeringLight25D>();
                flicker.baseIntensity = 5.2f;
                flicker.intensityJitter = 0.9f;
                flicker.baseRange = 8.5f;

                // Continuous gentle rising embers
                var embersGo = CreatePixelParticleChild(go.transform, "RisingEmbers", mats.pixelParticleGlow,
                    new Color(1.0f, 0.72f, 0.25f, 1f), size: 0.07f, speed: 0.85f, gravityMod: -0.25f, worldCollision: false, loopEmitRate: 5.5f);
                embersGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);

                // Hit Burst 3D Bouncing Sparks (collides & bounces on voxel stairs!)
                var sparksGo = CreatePixelParticleChild(go.transform, "HitBouncingSparks", mats.pixelParticleGlow,
                    new Color(1.0f, 0.80f, 0.32f, 1f), size: 0.085f, speed: 4.8f, gravityMod: 1.35f, worldCollision: true, loopEmitRate: 0f);
                sparksGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);

                var brazier = go.AddComponent<TorchBrazier25D>();
                brazier.flickeringLight = flicker;
                brazier.ambientEmbers = embersGo.GetComponent<ParticleSystem>();
                brazier.hitSparkBurst = sparksGo.GetComponent<ParticleSystem>();

                p.stoneTorch = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Prop_StoneTorch_25D.prefab");
                Object.DestroyImmediate(go);
            }

            return p;
        }

        private static GameObject BuildTreePrefab(string name, string spritePath, Material mat, float trunkRadius, float trunkHeight)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            sr.sharedMaterial = mat;
            sr.shadowCastingMode = ShadowCastingMode.TwoSided;
            sr.receiveShadows = true;

            var bb = go.AddComponent<Billboard25D>();
            bb.mode = BillboardMode25D.CameraAlignedPitch;
            bb.pitchInfluence = 0.30f; // Stand tall for genuine 3D height parallax!

            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = trunkRadius;
            cap.height = trunkHeight;
            cap.center = new Vector3(0f, trunkHeight * 0.5f, 0f);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreatePixelParticleChild(
            Transform parent,
            string name,
            Material mat,
            Color startColor,
            float size,
            float speed,
            float gravityMod,
            bool worldCollision,
            float loopEmitRate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = loopEmitRate > 0.001f;
            main.playOnAwake = loopEmitRate > 0.001f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size * 1.2f);
            main.startColor = startColor;
            main.gravityModifier = gravityMod;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = loopEmitRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.16f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            if (worldCollision)
            {
                var col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.mode = ParticleSystemCollisionMode.Collision3D;
                col.dampen = 0.25f;
                col.bounce = 0.48f;
                col.lifetimeLoss = 0.08f;
            }

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.shadowCastingMode = ShadowCastingMode.Off;

            return go;
        }

        public static void BuildShowcaseScene(PackagePrefabs prefabs, PackageMaterials mats, VolumeProfile volumeProfile)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Environment & HD-2D Twilight-Forest Lighting
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.30f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.18f, 0.20f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.10f, 0.18f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.08f, 0.11f, 0.20f);
            RenderSettings.fogStartDistance = 22f;
            RenderSettings.fogEndDistance = 54f;

            var lightingRoot = new GameObject("--- LIGHTING & HD-2D POST ---");

            // Cool Dusk/Moonlit Directional Sun casting long 3D voxel & tree shadows
            var dirLightGo = new GameObject("Directional Light (Dusk Sun)");
            dirLightGo.transform.SetParent(lightingRoot.transform, false);
            dirLightGo.transform.rotation = Quaternion.Euler(42f, -34f, 0f);
            var dirLight = dirLightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = new Color(0.68f, 0.76f, 0.98f);
            dirLight.intensity = 1.05f;
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 0.88f;

            RenderSettings.sun = dirLight;

            // Global Post-Processing Volume (Tilt-Shift Bokeh DoF + Bloom + Vignette + Color Grading)
            var volGo = new GameObject("Global Volume (HD-2D Diorama)");
            volGo.transform.SetParent(lightingRoot.transform, false);
            var volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = volumeProfile;

            // Global Shader Controller (Wind + Player Bend + Drifting Canopy Gobo)
            var shaderCtrlGo = new GameObject("HD2D_ShaderGlobalController");
            shaderCtrlGo.transform.SetParent(lightingRoot.transform, false);
            var shaderCtrl = shaderCtrlGo.AddComponent<ShaderGlobalController>();
            shaderCtrl.windSpeed = 1.0f;
            shaderCtrl.windStrengthMultiplier = 1.0f;
            shaderCtrl.canopyShadowScale = 0.26f;
            shaderCtrl.canopyShadowIntensity = 0.42f;

            // 2. Multi-Level Voxel Terrain (34 x 8 x 34)
            var worldRoot = new GameObject("--- VOXEL WORLD ---");
            var terrainInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.voxelTerrain, scene);
            terrainInstance.transform.SetParent(worldRoot.transform, false);
            terrainInstance.transform.position = Vector3.zero;
            var terrain = terrainInstance.GetComponent<VoxelTerrain>();
            terrain.GenerateShowcaseValley(42);

            // 3. Player & Diorama Camera Rig
            int stairCenterX = terrain.sizeX / 2; // 17
            Vector3 playerSpawn = terrain.GetCellCenterWorld(stairCenterX, 14, 0.02f);

            var playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.player, scene);
            playerInstance.transform.position = playerSpawn;
            shaderCtrl.playerTransform = playerInstance.transform;

            var camInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.cameraRig, scene);
            var camCtrl = camInstance.GetComponent<Camera25DController>();
            camCtrl.target = playerInstance.transform;
            camCtrl.postProcessVolume = volume;
            camCtrl.pitchDegrees = 35f;
            camCtrl.distance = 18.5f;
            camCtrl.fieldOfView = 28f;
            camCtrl.SnapToTarget();

            // 4. Stone Torch Braziers (flanking the central stone staircase + upper shrine + pond bridge!)
            var propsRoot = new GameObject("--- PROPS & FOLIAGE ---");
            var torchesRoot = new GameObject("Torches");
            torchesRoot.transform.SetParent(propsRoot.transform, false);

            Vector2Int[] torchCells =
            {
                new Vector2Int(stairCenterX - 3, 16), // Left of staircase approach (Y=2)
                new Vector2Int(stairCenterX + 3, 16), // Right of staircase approach (Y=2)
                new Vector2Int(stairCenterX - 2, 20), // Upper shrine left landing (Y=3)
                new Vector2Int(stairCenterX + 2, 20), // Upper shrine right landing (Y=3)
                new Vector2Int(11, 13),               // Near western stepped climb
                new Vector2Int(stairCenterX + 4, 12)  // Near wooden pond footbridge
            };

            for (int tIdx = 0; tIdx < torchCells.Length; tIdx++)
            {
                var c = torchCells[tIdx];
                GameObject torchInst = PlacePropOnVoxel(prefabs.stoneTorch, terrain, c.x, c.y, torchesRoot.transform, Vector2.zero, 1f);
                // Keep 3 hero torches with 6-face point-light shadow cubemaps (18 maps <= URP 2048 atlas budget)
                // and outer accent torches with unshadowed warm point fill so URP never drops or downscales shadows!
                if (tIdx >= 3)
                {
                    var pt = torchInst.GetComponentInChildren<Light>();
                    if (pt != null) pt.shadows = LightShadows.None;
                }
            }

            // 5. Layered Pine & Oak Forest (Upper cliffs, plateau wings, and foreground tilt-shift frame!)
            var treesRoot = new GameObject("Trees");
            treesRoot.transform.SetParent(propsRoot.transform, false);

            var rng = new System.Random(1337);
            var occupied = new HashSet<Vector2Int>(torchCells);
            occupied.Add(new Vector2Int(stairCenterX, 14));

            for (int z = 2; z < terrain.sizeZ - 2; z++)
            {
                for (int x = 2; x < terrain.sizeX - 2; x++)
                {
                    var cell = new Vector2Int(x, z);
                    if (occupied.Contains(cell)) continue;

                    terrain.GetSurfaceWorldY(x, z, out VoxelBlockType block);
                    if (block != VoxelBlockType.Grass && block != VoxelBlockType.MossyCliff)
                        continue;

                    // Keep central sightline corridor (x in [14..20], z in [9..21]) open so player & stairs shine,
                    // while allowing trees on the stepped side cliffs & foreground tilt-shift corners!
                    bool inCentralSightline = (x >= stairCenterX - 3 && x <= stairCenterX + 3 && z >= 4 && z <= 21);
                    if (inCentralSightline) continue;

                    // Keep western stairs clear
                    if (x >= 5 && x <= 11 && z >= 13 && z <= 15) continue;

                    bool isBorderForest = (z >= 21 || x <= 8 || x >= terrain.sizeX - 9 || z <= 8);
                    double treeChance = isBorderForest ? 0.24 : 0.10;

                    if (rng.NextDouble() < treeChance)
                    {
                        GameObject treePrefab = (rng.NextDouble() < 0.62) ? prefabs.pineTree : prefabs.oakTree;
                        Vector2 jitter = new Vector2((float)(rng.NextDouble() - 0.5) * 0.35f, (float)(rng.NextDouble() - 0.5) * 0.35f);
                        float scale = Mathf.Lerp(0.90f, 1.15f, (float)rng.NextDouble());
                        PlacePropOnVoxel(treePrefab, terrain, x, z, treesRoot.transform, jitter, scale);
                        occupied.Add(cell);
                    }
                }
            }

            // 6. Interactive Berry Bushes & Dense Swaying Grass Tufts (especially around torches, paths, and hillocks!)
            var bushesRoot = new GameObject("Bushes");
            bushesRoot.transform.SetParent(propsRoot.transform, false);
            var grassRoot = new GameObject("GrassTufts");
            grassRoot.transform.SetParent(propsRoot.transform, false);

            for (int z = 4; z < terrain.sizeZ - 3; z++)
            {
                for (int x = 3; x < terrain.sizeX - 3; x++)
                {
                    var cell = new Vector2Int(x, z);
                    if (occupied.Contains(cell)) continue;

                    terrain.GetSurfaceWorldY(x, z, out VoxelBlockType block);
                    if (block != VoxelBlockType.Grass && block != VoxelBlockType.MossyCliff)
                        continue;

                    // Check proximity to any torch — cluster lush grass & bushes near torches so warm light glows!
                    float minTorchDist = 99f;
                    foreach (var tc in torchCells)
                        minTorchDist = Mathf.Min(minTorchDist, Vector2Int.Distance(cell, tc));

                    bool nearTorch = minTorchDist <= 3.6f;

                    // Keep immediate staircase approach free of blocking bushes
                    bool onStairApproach = (Mathf.Abs(x - stairCenterX) <= 1 && z >= 13 && z <= 19);

                    if (!onStairApproach && rng.NextDouble() < (nearTorch ? 0.18 : 0.07))
                    {
                        Vector2 jitter = new Vector2((float)(rng.NextDouble() - 0.5) * 0.3f, (float)(rng.NextDouble() - 0.5) * 0.3f);
                        float scale = Mathf.Lerp(0.88f, 1.12f, (float)rng.NextDouble());
                        PlacePropOnVoxel(prefabs.berryBush, terrain, x, z, bushesRoot.transform, jitter, scale);
                        occupied.Add(cell);
                        continue;
                    }

                    int grassCount = nearTorch ? 3 : (rng.NextDouble() < 0.45 ? 2 : 0);
                    for (int g = 0; g < grassCount; g++)
                    {
                        Vector2 jitter = new Vector2((float)(rng.NextDouble() - 0.5) * 0.72f, (float)(rng.NextDouble() - 0.5) * 0.72f);
                        float scale = Mathf.Lerp(0.85f, 1.20f, (float)rng.NextDouble());
                        PlacePropOnVoxel(prefabs.grassTuft, terrain, x, z, grassRoot.transform, jitter, scale);
                    }
                }
            }

            // Align SceneView camera to frame our HD-2D showcase cleanly
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(playerSpawn + new Vector3(0f, 1.2f, 2.5f), Quaternion.Euler(35f, 0f, 0f), 16f);
            }

            EditorSceneManager.SaveScene(scene, ShowcaseScenePath);
        }

        private static GameObject PlacePropOnVoxel(
            GameObject prefab,
            VoxelTerrain terrain,
            int x,
            int z,
            Transform parent,
            Vector2 xzJitter,
            float uniformScale)
        {
            Vector3 pos = terrain.GetCellCenterWorld(x, z, 0f);
            pos.x += xzJitter.x;
            pos.z += xzJitter.y;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, terrain.gameObject.scene);
            inst.transform.SetParent(parent, false);
            inst.transform.position = pos;
            inst.transform.localScale = Vector3.one * uniformScale;

            var bb = inst.GetComponent<Billboard25D>();
            if (bb != null)
                bb.UpdateOrientation();

            return inst;
        }
    }
}

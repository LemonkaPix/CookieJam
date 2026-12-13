using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using System.IO;

/// <summary>Authors the hangar look into the scene. No runtime setup or external assets required.</summary>
public static class FactorySceneLook
{
    private const string Art = "Assets/Art/Atmosphere";

    [MenuItem("Dutch/Apply Factory Look")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying || SceneManager.GetActiveScene().path != "Assets/_Scenes/DutchGame.unity")
        {
            Debug.LogWarning("Open DutchGame in Edit mode before applying its look.");
            return;
        }
        var previous = GameObject.Find("FactoryAtmosphere");
        if (previous != null) Undo.DestroyObjectImmediate(previous);
        var root = new GameObject("FactoryAtmosphere");
        Undo.RegisterCreatedObjectUndo(root, "Apply factory look");
        Directory.CreateDirectory(Art);
        AssetDatabase.Refresh();

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.115f, .17f, .23f);
        RenderSettings.ambientEquatorColor = new Color(.055f, .078f, .10f);
        RenderSettings.ambientGroundColor = new Color(.025f, .026f, .027f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(.025f, .044f, .06f);
        RenderSettings.fogDensity = .025f;
        RenderSettings.reflectionIntensity = .65f;

        var camera = Camera.main;
        Undo.RecordObject(camera, "Frame card table");
        Undo.RecordObject(camera.transform, "Frame card table");
        camera.fieldOfView = 64f;
        camera.backgroundColor = new Color(.022f, .037f, .052f);
        camera.allowHDR = true;
        camera.transform.SetPositionAndRotation(new Vector3(0, 1.42f, -1.10f), Quaternion.Euler(18f, 0, 0));
        var framing = camera.GetComponent<DutchGame.FirstPersonTableCamera>();
        Undo.RecordObject(framing, "Frame card table");
        var so = new SerializedObject(framing);
        so.FindProperty("_basePosition").vector3Value = camera.transform.position;
        so.FindProperty("_baseEuler").vector3Value = new Vector3(18, 0, 0);
        so.FindProperty("_maxPitchUpOffset").floatValue = 3f;
        so.FindProperty("_maxPitchDownOffset").floatValue = 4f;
        so.ApplyModifiedProperties();
        var cameraData = camera.GetUniversalAdditionalCameraData();
        Undo.RecordObject(cameraData, "Enable cinematic post processing");
        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cameraData.antialiasingQuality = AntialiasingQuality.High;

        SetLight("TableSpotLight", new Color(1f, .76f, .48f), 2.3f, 6f);
        SetLight("PlayerCardFillLight", new Color(.65f, .77f, 1f), .32f, 3.2f);
        SetLight("DealerSideAmbientLight", new Color(.40f, .62f, .86f), 1.1f, 4f);
        var table = GameObject.Find("TableSpotLight").GetComponent<Light>();
        table.shadows = LightShadows.Soft;
        table.shadowBias = .025f;
        table.shadowNormalBias = .10f;
        table.shadowStrength = .72f;

        var moon = MakeLight(root.transform, "Moonlight", LightType.Directional,
            new Vector3(0, 5, 0), new Vector3(2, 0, 2), new Color(.42f, .62f, .87f), .38f, 30f);
        moon.transform.rotation = Quaternion.Euler(38, 118, 0);
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = .8f;
        moon.shadowBias = .025f;
        moon.shadowNormalBias = .2f;
        MakeLight(root.transform, "WindowKey", LightType.Spot, new Vector3(-4.65f, 3.8f, 1.8f),
            new Vector3(.3f, 0, .1f), new Color(.35f, .63f, 1f), 18f, 13f, 68f).shadows = LightShadows.Soft;
        MakeLight(root.transform, "WindowFar", LightType.Spot, new Vector3(-4.65f, 3.4f, 6f),
            new Vector3(1f, .2f, 3.4f), new Color(.3f, .53f, .8f), 12f, 12f, 72f);
        MakeLight(root.transform, "BackWallBounce", LightType.Point, new Vector3(1.7f, 2.6f, 6.3f),
            Vector3.zero, new Color(.38f, .46f, .54f), 55f, 10f);
        MakeLight(root.transform, "DealerCardFill", LightType.Spot, new Vector3(0, 1.65f, -1.05f),
            new Vector3(0, 1.02f, .8f), new Color(.65f, .76f, .9f), 1.8f, 3.5f, 34f);
        MakeLight(root.transform, "WarmPractical", LightType.Point, new Vector3(.35f, 2.9f, 2.55f),
            Vector3.zero, new Color(1f, .55f, .22f), 9f, 4.5f);

        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Art + "/FactoryGrade.asset");
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, Art + "/FactoryGrade.asset"); }
        var tone = Override<Tonemapping>(profile); tone.mode.Override(TonemappingMode.ACES);
        var color = Override<ColorAdjustments>(profile);
        color.postExposure.Override(.35f); color.contrast.Override(13f); color.saturation.Override(-12f);
        var balance = Override<WhiteBalance>(profile); balance.temperature.Override(-5f); balance.tint.Override(2f);
        var bloom = Override<Bloom>(profile); bloom.threshold.Override(1.15f); bloom.intensity.Override(.16f); bloom.scatter.Override(.55f);
        var vignette = Override<Vignette>(profile); vignette.intensity.Override(.20f); vignette.smoothness.Override(.55f);
        var grain = Override<FilmGrain>(profile); grain.intensity.Override(.055f); grain.response.Override(.8f);
        var volume = root.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 10; volume.sharedProfile = profile;
        EditorUtility.SetDirty(profile);

        var shaft = MaterialAt("WindowShaft", "Dutch/Factory Light Shaft");
        shaft.SetColor("_BaseColor", new Color(.3f, .53f, .8f, .08f));
        CreateShaft(root.transform, "WindowShaftNear", new Vector3(-4.65f, 3.9f, 1.3f), new Vector3(-.7f, .08f, .3f), .30f, .85f, shaft);
        CreateShaft(root.transform, "WindowShaftFar", new Vector3(-4.65f, 3.8f, 4.3f), new Vector3(-.5f, .08f, 3.3f), .26f, .8f, shaft);
        AddDust(root.transform);
        TuneDeskMaterials();
        RefineRoomMaterials();
        var cookie = CreateWindowCookie();
        GameObject.Find("WindowKey").GetComponent<Light>().cookie = cookie;
        GameObject.Find("WindowFar").GetComponent<Light>().cookie = cookie;
        var probeObject = new GameObject("HangarReflections");
        probeObject.transform.SetParent(root.transform, false);
        probeObject.transform.position = new Vector3(0, 1.6f, 1.5f);
        var probe = probeObject.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Baked;
        probe.size = new Vector3(10, 7, 18);
        probe.center = new Vector3(0, 1.4f, -1.5f);
        probe.boxProjection = true; probe.resolution = 128;
        probe.hdr = true; probe.blendDistance = 1f; probe.intensity = .55f;
        probe.backgroundColor = new Color(.025f, .04f, .055f);
        probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
        const string reflectionPath = Art + "/HangarReflection.exr";
        if (Lightmapping.BakeReflectionProbe(probe, reflectionPath))
        {
            AssetDatabase.ImportAsset(reflectionPath);
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(reflectionPath);
        }
        else Debug.LogWarning("Reflection capture failed; use Dutch/Apply Factory Look to retry.");

        var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        Undo.RecordObject(rp, "Refine desktop rendering");
        rp.shadowDistance = 24f;
        rp.maxAdditionalLightsCount = 8;
        EditorUtility.SetDirty(rp);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("Factory look saved: lighting, grading, dust, shafts and gameplay framing.");
    }

    private static T Override<T>(VolumeProfile p) where T : VolumeComponent
    {
        if (p.TryGet<T>(out var value)) return value;
        var component = p.Add<T>(true);
        AssetDatabase.AddObjectToAsset(component, p);
        return component;
    }

    private static void SetLight(string name, Color color, float intensity, float range)
    {
        var light = GameObject.Find(name)?.GetComponent<Light>();
        if (light == null) return;
        Undo.RecordObject(light, "Tune table lighting");
        light.color = color; light.intensity = intensity; light.range = range;
    }

    private static Light MakeLight(Transform root, string name, LightType type, Vector3 pos, Vector3 target, Color color, float intensity, float range, float angle = 60f)
    {
        var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.position = pos;
        if (type != LightType.Point) go.transform.LookAt(target);
        var light = go.AddComponent<Light>(); light.type = type; light.color = color; light.intensity = intensity;
        light.range = range; light.spotAngle = angle; light.innerSpotAngle = angle * .55f;
        return light;
    }

    private static Material MaterialAt(string name, string shader)
    {
        string path = Art + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(mat, path); }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void CreateShaft(Transform root, string name, Vector3 start, Vector3 end, float topWidth, float bottomWidth, Material material)
    {
        var go = new GameObject(name); go.transform.SetParent(root, false);
        var side = Vector3.Cross((end - start).normalized, Vector3.forward).normalized;
        var mesh = new Mesh { name = name };
        mesh.vertices = new[] { start - side * topWidth, start + side * topWidth, end - side * bottomWidth, end + side * bottomWidth };
        mesh.uv = new[] { new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1) };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 }; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        string path = Art + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); mesh = old; }
        else AssetDatabase.CreateAsset(mesh, path);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
    }

    private static void AddDust(Transform root)
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float r = new Vector2((x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1).magnitude;
            texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - r), 2)));
        }
        texture.Apply();
        File.WriteAllBytes(Art + "/DustMote.png", texture.EncodeToPNG()); Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(Art + "/DustMote.png");
        var mat = MaterialAt("DustMotes", "Universal Render Pipeline/Particles/Unlit");
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/DustMote.png"));
        mat.SetColor("_BaseColor", new Color(.9f, .77f, .53f, .35f));
        mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_ZWrite", 0);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
        var go = new GameObject("SuspendedDust"); go.transform.SetParent(root, false); go.transform.position = new Vector3(0, 1.65f, 1.3f);
        var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.duration = 20; main.loop = true; main.prewarm = true; main.startLifetime = new ParticleSystem.MinMaxCurve(12, 20);
        main.startSize = new ParticleSystem.MinMaxCurve(.006f, .018f); main.startSpeed = new ParticleSystem.MinMaxCurve(.008f, .025f);
        main.startColor = new Color(1, .9f, .75f, .4f); main.maxParticles = 160; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission; emission.rateOverTime = 6;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(4, 2, 4);
        var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World; velocity.x = .015f; velocity.y = -.008f;
        var colors = ps.colorOverLifetime; colors.enabled = true;
        var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.65f, .2f), new GradientAlphaKey(.4f, .7f), new GradientAlphaKey(0, 1) }); colors.color = gradient;
        var renderer = go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = mat; renderer.shadowCastingMode = ShadowCastingMode.Off;
        ps.useAutoRandomSeed = false; ps.randomSeed = 2917;
        ps.Play();
    }

    private static void RefineRoomMaterials()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Models/pokoj/Materials" }))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            Undo.RecordObject(mat, "Refine factory surfaces");
            mat.SetFloat("_BumpScale", .35f);
            if (mat.name.Contains("Mur") || mat.name.Contains("Lamperia"))
            {
                mat.SetFloat("_BumpScale", .22f);
                mat.SetFloat("_Smoothness", .3f);
                mat.SetFloat("_SpecularHighlights", 0f);
                mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                mat.SetColor("_BaseColor", mat.name.Contains("Lamperia")
                    ? new Color(.45f, .50f, .54f, 1) : new Color(.70f, .74f, .78f, 1));
            }
            EditorUtility.SetDirty(mat);
        }
        var back = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_CardBack.mat");
        Undo.RecordObject(back, "Keep card backs rich and readable");
        back.SetColor("_BaseColor", new Color(.62f, .68f, .72f, 1));
        back.SetFloat("_Smoothness", .18f);
        EditorUtility.SetDirty(back);
        var rules = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_RulesSheet.mat");
        Undo.RecordObject(rules, "Warm aged rules paper");
        rules.SetColor("_BaseColor", new Color(.78f, .74f, .65f, 1));
        EditorUtility.SetDirty(rules);
    }

    private static Texture2D CreateWindowCookie()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size, v = (y + .5f) / size;
            float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 20);
            float a = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 3));
            float b = Mathf.Abs(Mathf.Sin(v * Mathf.PI * 4));
            float pane = Mathf.SmoothStep(0, 1, Mathf.Clamp01((a - .09f) * 7)) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((b - .09f) * 7));
            float value = pane * edge;
            texture.SetPixel(x, y, new Color(value, value, value, value));
        }
        texture.Apply();
        const string path = Art + "/WindowCookie.png";
        File.WriteAllBytes(path, texture.EncodeToPNG()); Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = false; importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void TuneDeskMaterials()
    {
        var desk = GameObject.Find("Desk");
        if (desk == null) return;
        foreach (var renderer in desk.GetComponentsInChildren<Renderer>()) foreach (var material in renderer.sharedMaterials)
        {
            if (material == null || !material.HasProperty("_Smoothness")) continue;
            Undo.RecordObject(material, "Refine desk finish");
            material.SetFloat("_Smoothness", .22f);
            EditorUtility.SetDirty(material);
        }
    }
}

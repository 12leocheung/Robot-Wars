#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Pipeline, physics timestep and post-processing settings used by the arena.</summary>
public static class RenderSetup
{
    const string ProfilePath = "Assets/Settings/ArenaProfile.asset";

    public static void Apply()
    {
        UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        if (rp != null)
        {
            // One steep key light over a 26 m arena: a single shadow map covers it with 2 cm detail.
            SerializedObject so = new SerializedObject(rp);
            Set(so, "m_ShadowDistance", 38f);
            Set(so, "m_ShadowCascadeCount", 1);
            Set(so, "m_Cascade2Split", 0.42f);
            Set(so, "m_SoftShadowQuality", 2);
            Set(so, "m_RequireOpaqueTexture", false);
            Set(so, "m_ShadowDepthBias", 0.6f);
            Set(so, "m_ShadowNormalBias", 0.5f);
            Set(so, "m_AdditionalLightShadowsSupported", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);
        }
        foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
        {
            if (o == null || o.name != "ScreenSpaceAmbientOcclusion") continue;
            SerializedObject so = new SerializedObject(o);
            Set(so, "m_Settings.Downsample", true);
            Set(so, "m_Settings.Intensity", 1.5f);
            Set(so, "m_Settings.DirectLightingStrength", 0.35f);
            Set(so, "m_Settings.Radius", 0.22f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(o);
        }

        AddRayTracing();
        // The ray tracer needs the depth of the whole picture first anyway, so nothing hidden has to be shaded.
        UniversalRendererData rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        if (rd != null) { rd.depthPrimingMode = DepthPrimingMode.Forced; EditorUtility.SetDirty(rd); }

        PlayerSettings.enableFrameTimingStats = true; // ResolutionCap reads the graphics chip's time

        // Fast weapons and stiff tyres need a finer physics step.
        SerializedObject time = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset")[0]);
        SerializedProperty fixedStep = time.FindProperty("Fixed Timestep");
        if (fixedStep != null && fixedStep.propertyType == SerializedPropertyType.Float) { fixedStep.floatValue = 0.01f; time.ApplyModifiedPropertiesWithoutUndo(); }
        else Time.fixedDeltaTime = 0.01f;
        Time.maximumDeltaTime = 0.1f;
        Physics.defaultSolverIterations = 10;
        Physics.defaultSolverVelocityIterations = 3;
        Physics.bounceThreshold = 1f;
        QualitySettings.realtimeReflectionProbes = true;
    }

    /// <summary>Adds the ray tracing step to the PC renderer once.</summary>
    static void AddRayTracing()
    {
        const string path = "Assets/Settings/PC_Renderer.asset";
        Shader sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/RayTrace.shader");
        RayTracingFeature have = null;
        foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is RayTracingFeature) have = (RayTracingFeature)o;
        if (have != null) { have.shader = sh; EditorUtility.SetDirty(have); return; }
        UniversalRendererData data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
        if (data == null || sh == null) { Debug.LogWarning("RenderSetup: ray tracing not added"); return; }
        have = ScriptableObject.CreateInstance<RayTracingFeature>();
        have.name = "RayTracing";
        have.shader = sh;
        AssetDatabase.AddObjectToAsset(have, data);
        string guid; long id;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(have, out guid, out id);
        SerializedObject so = new SerializedObject(data);
        SerializedProperty list = so.FindProperty("m_RendererFeatures"), map = so.FindProperty("m_RendererFeatureMap");
        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = have;
        map.arraySize++;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
    }

    static void Set(SerializedObject so, string path, object value)
    {
        SerializedProperty p = so.FindProperty(path);
        if (p == null) { Debug.LogWarning("RenderSetup: no property " + path); return; }
        if (p.propertyType == SerializedPropertyType.Float) p.floatValue = Convert.ToSingle(value);
        else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = Convert.ToBoolean(value);
        else p.intValue = Convert.ToInt32(value);
    }

    public static VolumeProfile ArenaProfile()
    {
        AssetDatabase.DeleteAsset(ProfilePath);
        VolumeProfile v = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(v, ProfilePath);
        T Add<T>() where T : VolumeComponent
        {
            T c = v.Add<T>(false);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, v);
            return c;
        }
        Tonemapping tm = Add<Tonemapping>();
        tm.mode.Override(TonemappingMode.ACES);
        Bloom bloom = Add<Bloom>();
        bloom.threshold.Override(1.15f); bloom.intensity.Override(0.45f); bloom.scatter.Override(0.62f);
        bloom.downscale.Override(BloomDownscaleMode.Quarter); bloom.maxIterations.Override(4);
        ColorAdjustments ca = Add<ColorAdjustments>();
        ca.postExposure.Override(0.55f); ca.contrast.Override(8f); ca.saturation.Override(-6f);
        Vignette vg = Add<Vignette>();
        vg.intensity.Override(0.26f); vg.smoothness.Override(0.5f);
        // No film grain or motion blur: both make an upscaled picture look rough.
        EditorUtility.SetDirty(v);
        AssetDatabase.SaveAssets();
        return v;
    }
}
#endif

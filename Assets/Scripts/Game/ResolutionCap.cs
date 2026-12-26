using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Holds the game at 60 pictures a second. The 3D view is drawn with fewer lines than the screen has. Smoothing
/// cleans up the edges and FSR sharpens the result. A sharp picture comes first: when the computer cannot keep up (laptops slow
/// down when they get hot) the ray tracing goes first, and the lines never drop so far that the picture turns blurry. The HUD always has full resolution.
/// </summary>
public class ResolutionCap : MonoBehaviour
{
    public const int TargetRate = 60;
    const int MinLines = 760, FairLines = 864, MaxLines = 1440, FirstLines = 864;

    private UniversalRenderPipelineAsset rp;
    private ScriptableRendererFeature ssao;
    private int lastHeight, frames, gpuCount;
    private float elapsed, raiseAt, raisedAt = -99f;
    private double gpuSum;
    private readonly FrameTiming[] timing = new FrameTiming[1];

    // Kept between fights, because the scene is loaded again.
    private static float lines, wait;

    public static int Lines { get { return Mathf.RoundToInt(lines); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { lines = 0f; wait = 6f; RayTracingFeature.Coarse = 1; }

    void OnEnable()
    {
        // On a 60 Hz screen wait for the screen itself; otherwise keep time ourselves.
        double hz = Screen.currentResolution.refreshRateRatio.value;
        QualitySettings.vSyncCount = !Application.isEditor && hz > 58.0 && hz < 61.5 ? 1 : 0;
        Application.targetFrameRate = TargetRate;

        rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (rp == null) return;
        if (lines <= 0f) lines = Mathf.Clamp(PlayerPrefs.GetFloat("RW_Lines", FirstLines), MinLines, MaxLines);
        raiseAt = Time.unscaledTime + wait;
        foreach (ScriptableRendererData d in rp.rendererDataList)
            if (d != null) foreach (ScriptableRendererFeature f in d.rendererFeatures) if (f != null && f.name == "ScreenSpaceAmbientOcclusion") ssao = f;
    }

    void Start()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        // Smoothing over several pictures (TAA) smears whatever moves, so each picture is smoothed on its own.
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.Medium;
    }

    void Update()
    {
        if (rp == null) return;
        // Ray tracing brings its own contact shadows.
        bool wantSsao = !(MatchSettings.RayTracing && RayTracingFeature.Supported);
        if (ssao != null && ssao.isActive != wantSsao) ssao.SetActive(wantSsao);
        bool changed = Adapt();
        if (!changed && Screen.height == lastHeight) return;
        lastHeight = Screen.height;
        rp.upscalingFilter = UpscalingFilterSelection.FSR;
        rp.renderScale = Mathf.Clamp(lines / Mathf.Max(1, lastHeight), 0.2f, 1f);
    }

    bool Adapt()
    {
        // Menus are lighter than a fight, and loading hitches say nothing about how fast the picture is drawn.
        ArenaGame game = ArenaGame.Instance;
        float dt = Time.unscaledDeltaTime;
        if (game == null || !game.Fighting || Time.timeScale == 0f || dt > 0.2f || Time.timeSinceLevelLoad < 2f) { elapsed = 0f; frames = gpuCount = 0; gpuSum = 0; return false; }
        elapsed += dt;
        frames++;
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0.5 && timing[0].gpuFrameTime < 200.0) { gpuSum += timing[0].gpuFrameTime; gpuCount++; }
        if (elapsed < 0.8f) return false;
        // Milliseconds the graphics chip needs for one picture. Not every driver reports it.
        float frame = elapsed / frames, gpu = gpuCount * 3 > frames ? (float)(gpuSum / gpuCount) : 0f;
        elapsed = 0f; frames = gpuCount = 0; gpuSum = 0;

        float now = Time.unscaledTime;
        // Drawing fewer lines only helps when the graphics chip is what is slow.
        if (gpu > 0f ? gpu > 15.2f : frame > 0.0182f)
        {
            // Too slow. If this size was only just tried, leave it alone for longer.
            wait = now - raisedAt < 8f ? Mathf.Min(wait * 2f, 90f) : 6f;
            raiseAt = now + wait;
            // Order: extra lines, ray tracing, then the last lines.
            float least = RayTracingFeature.Coarse < 2 && MatchSettings.RayTracing ? FairLines : MinLines;
            if (lines <= least)
            {
                if (RayTracingFeature.Coarse >= 2 || !MatchSettings.RayTracing) return false;
                RayTracingFeature.Coarse++;
                return true;
            }
            lines = Mathf.Max(least, lines * Mathf.Clamp(gpu > 0f ? 13f / gpu : 0.0165f / frame, 0.8f, 0.94f));
            return true;
        }
        if (now < raiseAt || gpu > 12.4f || frame > 0.0176f) return false;
        raisedAt = now;
        raiseAt = now + (gpu > 0f ? 3f : 8f);
        if (RayTracingFeature.Coarse > 0 && lines >= FairLines && MatchSettings.RayTracing) { RayTracingFeature.Coarse--; return true; }
        float top = Mathf.Min(MaxLines, Screen.height);
        if (lines >= top) return false;
        lines = Mathf.Min(top, lines * 1.08f);
        return true;
    }

    // The pipeline asset is shared with the editor, so put its normal settings back. (Reading them at the start
    // does not work: when a scene reloads, the new one starts before the old one has cleaned up.)
    void OnDisable()
    {
        if (rp == null) return;
        rp.renderScale = 1f;
        rp.upscalingFilter = UpscalingFilterSelection.Auto;
        if (ssao != null && !ssao.isActive) ssao.SetActive(true);
        PlayerPrefs.SetFloat("RW_Lines", lines);
        lastHeight = 0;
    }
}

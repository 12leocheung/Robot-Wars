using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Renders the 3D view at no more than about 900 lines and upscales it, so 4K screens stay smooth. The HUD keeps full resolution.</summary>
public class ResolutionCap : MonoBehaviour
{
    public int maxLines = 900;

    private UniversalRenderPipelineAsset rp;
    private float oldScale;
    private UpscalingFilterSelection oldFilter;
    private int lastHeight;

    void OnEnable()
    {
        rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (rp == null) return;
        oldScale = rp.renderScale;
        oldFilter = rp.upscalingFilter;
    }

    void Update()
    {
        if (rp == null || Screen.height == lastHeight) return;
        lastHeight = Screen.height;
        rp.upscalingFilter = UpscalingFilterSelection.FSR;
        rp.renderScale = Mathf.Clamp((float)maxLines / Mathf.Max(1, lastHeight), 0.4f, 1f);
    }

    // The pipeline asset is shared with the editor, so put its settings back.
    void OnDisable()
    {
        if (rp == null) return;
        rp.renderScale = oldScale;
        rp.upscalingFilter = oldFilter;
        lastHeight = 0;
    }
}

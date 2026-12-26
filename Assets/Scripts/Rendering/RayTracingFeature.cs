using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Ray-traced reflections and ray-traced contact shadows for the main camera. It runs in ordinary shader code,
/// so it works on graphics chips without ray-tracing hardware. Off = the pre-rendered reflection probe.
/// </summary>
public class RayTracingFeature : ScriptableRendererFeature
{
    public Shader shader;

    /// <summary>0 = normal, 1 = coarser, 2 = off for now. Set by ResolutionCap when the computer cannot keep up.</summary>
    public static int Coarse;

    private Material mat;
    private TracePass trace;
    private HistoryPass history;

    public static bool Supported { get { return SystemInfo.graphicsShaderLevel >= 45 && SystemInfo.supportsComputeShaders && SystemInfo.supportedRenderTargetCount >= 2; } }

    public override void Create()
    {
        if (shader == null) shader = Shader.Find("Hidden/RobotWars/RayTrace");
        if (shader != null && mat == null) mat = CoreUtils.CreateEngineMaterial(shader);
        trace = new TracePass { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses };
        history = new HistoryPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(mat);
        mat = null;
        if (history != null) history.Release();
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
    {
        Camera cam = data.cameraData.camera;
        bool on = mat != null && Application.isPlaying && MatchSettings.RayTracing && Coarse < 2 && Supported && data.cameraData.cameraType == CameraType.Game && cam == Camera.main && RayScene.Refresh();
        trace.on = on;
        trace.mat = mat;
        trace.history = history;
        if (on) trace.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        else trace.ConfigureInput(ScriptableRenderPassInput.None);
        renderer.EnqueuePass(trace);
        if (!on) { history.valid = false; return; }
        history.mat = mat;
        history.ConfigureInput(ScriptableRenderPassInput.Depth);
        renderer.EnqueuePass(history);
    }

    static readonly int OnId = Shader.PropertyToID("_RWRay");
    static readonly int ReflId = Shader.PropertyToID("_RWReflection"), AoId = Shader.PropertyToID("_RWOcclusion");

    class TracePass : ScriptableRenderPass
    {
        public bool on;
        public Material mat;
        public HistoryPass history;
        private static MaterialPropertyBlock block;

        class Data { public Material mat; public int pass; public TextureHandle a, b, hist; public Vector4 flag; }

        static void Draw(Data d, RasterGraphContext ctx)
        {
            if (block == null) block = new MaterialPropertyBlock();
            block.Clear();
            if (d.a.IsValid()) block.SetTexture("_RayA", d.a);
            if (d.b.IsValid()) block.SetTexture("_RayB", d.b);
            if (d.hist.IsValid()) block.SetTexture("_RayHistory", d.hist);
            ctx.cmd.SetGlobalVector(OnId, d.flag);
            ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, d.pass, MeshTopology.Triangles, 3, 1, block);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            if (!on)
            {
                using (var b = graph.AddUnsafePass<Data>("Ray tracing off", out var d))
                {
                    b.AllowPassCulling(false);
                    b.AllowGlobalStateModification(true);
                    b.SetRenderFunc(static (Data q, UnsafeGraphContext ctx) => ctx.cmd.SetGlobalVector(OnId, Vector4.zero));
                }
                return;
            }
            UniversalResourceData res = frame.Get<UniversalResourceData>();
            UniversalCameraData cam = frame.Get<UniversalCameraData>();
            int div = Coarse > 0 ? 3 : 2;
            int w = Mathf.Max(1, cam.cameraTargetDescriptor.width / div), h = Mathf.Max(1, cam.cameraTargetDescriptor.height / div);
            // With a temporal upscaler the sampling pattern changes every picture and the grain averages out.
            UniversalAdditionalCameraData extra = cam.camera.GetUniversalAdditionalCameraData();
            mat.SetFloat("_RayTurn", extra.antialiasing == AntialiasingMode.TemporalAntiAliasing ? Time.frameCount % 32 * 5.588238f : 0f);

            Light sun = RenderSettings.sun;
            mat.SetVector("_RaySunDir", sun != null ? -sun.transform.forward : Vector3.up);
            mat.SetVector("_RaySun", sun != null ? (Vector4)(sun.color.linear * sun.intensity) : Vector4.zero);
            mat.SetVector("_RaySky", RenderSettings.ambientSkyColor.linear);
            mat.SetVector("_RayGround", RenderSettings.ambientGroundColor.linear);
            mat.SetMatrix("_RayPrevVP", history.prevVP);
            mat.SetVector("_RayParams", new Vector4(w, h, 0.5f * h / Mathf.Tan(cam.camera.fieldOfView * 0.5f * Mathf.Deg2Rad), history.valid ? 1f : 0f));

            TextureDesc cd = new TextureDesc(w, h) { colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "_RayColor" };
            TextureDesc ad = cd;
            ad.colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm; ad.name = "_RayAo";
            TextureHandle colA = graph.CreateTexture(cd), aoA = graph.CreateTexture(ad), colB = graph.CreateTexture(cd), aoB = graph.CreateTexture(ad), colC = graph.CreateTexture(cd), aoC = graph.CreateTexture(ad);
            TextureHandle hist = history.Import(graph, w, h);

            Pass(graph, res, "Ray trace", 0, TextureHandle.nullHandle, TextureHandle.nullHandle, hist, colA, aoA, false);
            Pass(graph, res, "Ray trace: roughness blur", 1, colA, aoA, TextureHandle.nullHandle, colB, aoB, false);
            Pass(graph, res, "Ray trace: clean up", 2, colB, aoB, TextureHandle.nullHandle, colC, aoC, true);
        }

        void Pass(RenderGraph graph, UniversalResourceData res, string name, int pass, TextureHandle a, TextureHandle b, TextureHandle hist, TextureHandle c0, TextureHandle c1, bool last)
        {
            using (var bld = graph.AddRasterRenderPass<Data>(name, out var d))
            {
                d.mat = mat; d.pass = pass; d.a = a; d.b = b; d.hist = hist; d.flag = new Vector4(1f, 0f, 0f, 0f);
                if (a.IsValid()) bld.UseTexture(a);
                if (b.IsValid()) bld.UseTexture(b);
                if (hist.IsValid()) bld.UseTexture(hist);
                bld.UseTexture(res.cameraDepthTexture);
                bld.UseTexture(res.cameraNormalsTexture);
                bld.SetRenderAttachment(c0, 0);
                bld.SetRenderAttachment(c1, 1);
                bld.AllowPassCulling(false);
                bld.AllowGlobalStateModification(true);
                if (last) { bld.SetGlobalTextureAfterPass(c0, ReflId); bld.SetGlobalTextureAfterPass(c1, AoId); }
                bld.SetRenderFunc(static (Data q, RasterGraphContext ctx) => Draw(q, ctx));
            }
        }
    }

    /// <summary>Keeps last frame's picture with its depth. A ray that lands on something visible takes its exact colour from there.</summary>
    class HistoryPass : ScriptableRenderPass
    {
        public Material mat;
        public bool valid;
        public Matrix4x4 prevVP;
        private RTHandle rt;
        private static MaterialPropertyBlock block;

        class Data { public Material mat; public TextureHandle src; }

        public void Release() { if (rt != null) rt.Release(); rt = null; valid = false; }

        public TextureHandle Import(RenderGraph graph, int w, int h)
        {
            RenderTextureDescriptor d = new RenderTextureDescriptor(w, h, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, 0);
            if (RenderingUtils.ReAllocateHandleIfNeeded(ref rt, d, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_RayHistory")) valid = false;
            return graph.ImportTexture(rt);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            if (rt == null) return;
            UniversalResourceData res = frame.Get<UniversalResourceData>();
            Camera cam = frame.Get<UniversalCameraData>().camera;
            using (var b = graph.AddRasterRenderPass<Data>("Ray trace: keep picture", out var d))
            {
                d.mat = mat; d.src = res.activeColorTexture;
                b.UseTexture(d.src);
                b.UseTexture(res.cameraDepthTexture);
                b.SetRenderAttachment(graph.ImportTexture(rt), 0);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data q, RasterGraphContext ctx) =>
                {
                    if (block == null) block = new MaterialPropertyBlock();
                    block.Clear();
                    block.SetTexture("_RayA", q.src);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, q.mat, 3, MeshTopology.Triangles, 3, 1, block);
                });
            }
            prevVP = cam.projectionMatrix * cam.worldToCameraMatrix;
            valid = true;
        }
    }
}

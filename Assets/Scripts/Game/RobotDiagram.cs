using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// A see-through live view of a robot for the condition panel: its real meshes and paint, the electronics showing through
/// the shell, dents, the turning weapon, and a red ghost where a part has been torn off. The nose points up.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class RobotDiagram : MonoBehaviour
{
    class Part { public string name; public Transform t; public MeshFilter mf; public Mesh first; public Material[] mats; public Matrix4x4 rest; public bool inside, weapon; public MaterialPropertyBlock look = new MaterialPropertyBlock(); }

    const float Fov = 20f, Tilt = 56f, Sway = 9f;
    const int Solid = 0, Prime = 1, Shell = 2;
    static readonly int DamageId = Shader.PropertyToID("_Damage"), GoneId = Shader.PropertyToID("_Gone");
    static readonly string[] Inside = { "Battery", "Engine", "Motherboard", "Radio", "PowerSwitch", "RemovableLink", "DriveTrain", "WeaponPower" };

    private readonly List<Part> parts = new List<Part>();
    private readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    private readonly Dictionary<string, Color> damage = new Dictionary<string, Color>();
    private Transform robot;
    private Shader shader;
    private Material show;
    private RenderTexture rt;
    private RawImage image;
    private Vector3 centre;
    private float distance, aspect;
    private Matrix4x4 flatVP;   // for finding places on the picture

    public void Init(Transform target)
    {
        robot = target;
        image = GetComponent<RawImage>();
        shader = Resources.Load<Shader>("FX/RobotDiagram");
        if (shader == null) { image.enabled = false; enabled = false; return; }
        Vector2 size = ((RectTransform)transform).sizeDelta;
        aspect = size.x / size.y;
        // One texel per screen pixel.
        Canvas ui = GetComponentInParent<Canvas>();
        float k = Mathf.Clamp(transform.lossyScale.x * (ui != null && ui.renderMode == RenderMode.ScreenSpaceOverlay ? 1f : 1.2f), 0.7f, 1.7f);
        int w = Mathf.RoundToInt(size.x * k), h = Mathf.RoundToInt(size.y * k);
        canvas = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "RobotDiagramCanvas", antiAliasing = 2 };
        rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "RobotDiagram" };
        image.texture = rt;
        show = new Material(Resources.Load<Shader>("FX/RobotDiagramUI"));
        image.material = show;

        Transform weapon = robot.Find("Weapon");
        foreach (MeshRenderer r in robot.GetComponentsInChildren<MeshRenderer>())
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Part p = new Part { t = r.transform, mf = mf, first = mf.sharedMesh, name = TopName(r.transform), weapon = weapon != null && r.transform.IsChildOf(weapon) };
            p.rest = robot.worldToLocalMatrix * r.transform.localToWorldMatrix;
            p.inside = System.Array.IndexOf(Inside, p.name) >= 0;
            p.mats = System.Array.ConvertAll(r.sharedMaterials, Copy);
            parts.Add(p);
        }
        Frame(weapon);
        Draw();
    }

    /// <summary>Tints a part. Clear = undamaged.</summary>
    public void SetDamage(string part, Color tint) { damage[part] = tint; }

    /// <summary>Where a part is on the picture, 0..1 from the bottom left.</summary>
    public Vector2 Place(string part)
    {
        Part p = parts.Find(q => q.name == part);
        if (p == null) return new Vector2(0.5f, 0.5f);
        Vector4 c = flatVP * Point(p.rest.MultiplyPoint3x4(p.first.bounds.center));
        return new Vector2(c.x / c.w * 0.5f + 0.5f, c.y / c.w * 0.5f + 0.5f);
    }

    static Vector4 Point(Vector3 p) { return new Vector4(p.x, p.y, p.z, 1f); }

    /// <summary>Name of the part of the robot that this mesh belongs to.</summary>
    string TopName(Transform t)
    {
        while (t.parent != null && t.parent != robot) t = t.parent;
        return t.name;
    }

    Material Copy(Material m)
    {
        if (m == null) return null;
        Material c;
        if (copies.TryGetValue(m, out c)) return c;
        c = new Material(shader);
        bool worn = m.shader.name == "RobotWars/WornMetal";
        c.SetColor("_BaseColor", m.GetColor("_BaseColor"));
        c.SetFloat("_Metal", m.GetFloat("_Metallic"));
        c.SetFloat("_Gloss", m.GetFloat("_Smoothness"));
        if (worn)
        {
            c.SetFloat("_StripeWidth", m.GetFloat("_StripeWidth"));
            c.SetColor("_StripeColor", m.GetColor("_StripeColor"));
            c.SetColor("_Glow", m.GetColor("_EmissionColor"));
        }
        else
        {
            if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) { c.SetTexture("_BaseMap", m.GetTexture("_BaseMap")); c.SetFloat("_Cut", 0.5f); }
            if (m.GetColor("_BaseColor").a < 0.5f) c.SetFloat("_Clear", 1f);
        }
        copies[m] = c;
        return c;
    }

    // ------------------------------------------------------------------ camera

    Matrix4x4 View(float yaw, float dist, out Vector3 eye)
    {
        Quaternion q = Quaternion.Euler(Tilt, yaw, 0f);
        eye = centre + q * Vector3.back * dist;
        return Matrix4x4.TRS(eye, q, new Vector3(1f, 1f, -1f)).inverse;
    }

    Matrix4x4 Lens(float dist) { return Matrix4x4.Perspective(Fov, aspect, Mathf.Max(0.1f, dist - 3f), dist + 3f); }

    /// <summary>Moves the camera so that the whole robot fits, wherever its weapon is.</summary>
    void Frame(Transform weapon)
    {
        HingeJoint hinge = weapon != null ? weapon.GetComponent<HingeJoint>() : null;
        List<Vector3> pts = new List<Vector3>();
        foreach (Part p in parts)
        {
            Bounds b = p.first.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = p.rest.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)));
                if (!p.weapon || hinge == null) { pts.Add(c); continue; }
                Matrix4x4 w = robot.worldToLocalMatrix * weapon.localToWorldMatrix;
                Vector3 pivot = w.MultiplyPoint3x4(hinge.anchor), axis = w.MultiplyVector(hinge.axis);
                // An arm is allowed to leave the picture at the top of its swing; a spinner turns all the way round.
                if (hinge.useLimits) pts.Add(c);
                else for (int k = 0; k < 12; k++) pts.Add(pivot + Quaternion.AngleAxis(k * 30f, axis) * (c - pivot));
            }
        }
        Bounds all = new Bounds(pts[0], Vector3.zero);
        foreach (Vector3 q in pts) all.Encapsulate(q);
        centre = all.center;
        float lo = 1f, hi = 30f;
        for (int step = 0; step < 42; step++)
        {
            if (step % 14 == 0) { lo = 1f; hi = 30f; }
            distance = (lo + hi) * 0.5f;
            Vector2 mn = Vector2.one * 9f, mx = -mn;
            for (int k = -1; k <= 1; k++)
            {
                Vector3 eye;
                Matrix4x4 vp = Matrix4x4.Perspective(Fov, aspect, 0.1f, 100f) * View(k * Sway, distance, out eye);
                foreach (Vector3 q in pts) { Vector4 c = vp * Point(q); Vector2 s = c.w > 0.1f ? new Vector2(c.x, c.y) / c.w : Vector2.one * 9f; mn = Vector2.Min(mn, s); mx = Vector2.Max(mx, s); }
            }
            bool fits = mn.x > -0.97f && mn.y > -0.97f && mx.x < 0.97f && mx.y < 0.97f;
            if (fits) hi = distance; else lo = distance;
            // Between the rounds, slide the robot to the middle of the picture so that it can be shown larger.
            if (step == 13 || step == 27) centre += Quaternion.Euler(Tilt, 0f, 0f) * Vector3.up * ((mn.y + mx.y) * 0.5f * distance * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad));
        }
        distance = hi;
    }

    // ------------------------------------------------------------------ drawing

    // Drawing the whole robot at once takes several milliseconds, which would make one frame in every few late. So the picture is
    // planned in one go and drawn in equal slices, one per frame, on a hidden canvas; then the finished picture is shown.
    const int Slices = 5;
    private readonly CommandBuffer[] slices = new CommandBuffer[Slices];
    private int slice = Slices;
    private RenderTexture canvas;
    private Matrix4x4 nextVP;

    void LateUpdate()
    {
        if (robot == null || canvas == null) return;
        if (slice >= Slices) { Plan(); slice = 0; }
        Graphics.ExecuteCommandBuffer(slices[slice++]);
        if (slice >= Slices) Reveal();
    }

    void Draw()
    {
        Plan();
        foreach (CommandBuffer c in slices) Graphics.ExecuteCommandBuffer(c);
        Reveal();
        slice = Slices;
    }

    void Reveal()
    {
        Graphics.Blit(canvas, rt);
        flatVP = nextVP;
    }

    struct Job { public Mesh mesh; public Matrix4x4 at; public Material mat; public int sub, pass, size; public MaterialPropertyBlock look; }
    private readonly List<Job> jobs = new List<Job>();

    void Plan()
    {
        Vector3 eye;
        // A slow sway gives the picture depth.
        Matrix4x4 view = View(Mathf.Sin(Time.unscaledTime * 0.7f) * Sway, distance, out eye), lens = Lens(distance);
        nextVP = lens * view;
        jobs.Clear();
        Matrix4x4 toRobot = robot.worldToLocalMatrix;
        List(toRobot, true, false, Solid);
        // The depth stays, so only the shell in front of the electronics covers them, not the floor plate below.
        List(toRobot, false, true, Shell);
        List(toRobot, false, false, Prime);
        List(toRobot, false, false, Shell);
        long all = 0;
        foreach (Job j in jobs) all += j.size;

        int at = 0;
        long done = 0;
        for (int i = 0; i < Slices; i++)
        {
            CommandBuffer c = slices[i];
            if (c == null) c = slices[i] = new CommandBuffer { name = "Robot diagram" };
            c.Clear();
            c.SetRenderTarget(canvas);
            if (i == 0) c.ClearRenderTarget(true, true, Color.clear);
            c.SetGlobalMatrix("_DiagramVP", GL.GetGPUProjectionMatrix(lens, true) * view);
            c.SetGlobalVector("_DiagramEye", eye);
            c.SetGlobalVector("_DiagramKey", new Vector3(-0.45f, 0.8f, -0.4f).normalized);
            for (; at < jobs.Count && (i == Slices - 1 || done < all * (i + 1) / Slices); at++)
            {
                Job j = jobs[at];
                c.DrawMesh(j.mesh, j.at, j.mat, j.sub, j.pass, j.look);
                done += j.size;
            }
        }
    }

    void List(Matrix4x4 toRobot, bool inside, bool gone, int pass)
    {
        foreach (Part p in parts)
        {
            bool torn = p.t == null || !p.t.IsChildOf(robot);
            // Ghosts of torn-off parts are drawn in their old place, whether they sat inside or outside.
            if (torn != gone || (!gone && p.inside != inside)) continue;
            Mesh m = torn || p.mf.sharedMesh == null ? p.first : p.mf.sharedMesh;
            if (m == null) continue;
            Color tint;
            damage.TryGetValue(p.name, out tint);
            p.look.SetVector(DamageId, (Vector4)tint.linear);
            p.look.SetFloat(GoneId, torn ? 1f : 0f);
            Matrix4x4 at = torn ? p.rest : toRobot * p.t.localToWorldMatrix;
            for (int s = 0; s < m.subMeshCount && s < p.mats.Length; s++)
                if (p.mats[s] != null && !(pass == Prime && p.mats[s].GetFloat("_Clear") > 0.5f))
                    jobs.Add(new Job { mesh = m, at = at, mat = p.mats[s], sub = s, pass = pass, look = p.look, size = (int)m.GetIndexCount(s) + 1500 });
        }
    }

    void OnDestroy()
    {
        foreach (Material m in copies.Values) Destroy(m);
        if (show != null) Destroy(show);
        foreach (CommandBuffer c in slices) if (c != null) c.Release();
        if (canvas != null) { canvas.Release(); Destroy(canvas); }
        if (rt != null) { rt.Release(); Destroy(rt); }
    }
}

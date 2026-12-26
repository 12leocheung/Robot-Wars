using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The scene as the ray tracer sees it: real triangles of the robots and the arena in bounding-box trees.
/// Trees are built once per mesh on worker threads; every frame only the list of moving parts is rewritten.
/// Trees are stored in walking order with a "skip" index, so the shader needs no stack.
/// </summary>
public static class RayScene
{
    [StructLayout(LayoutKind.Sequential)] struct Node { public Vector3 min; public int skip; public Vector3 max; public int leaf; }
    [StructLayout(LayoutKind.Sequential)] struct Tri { public Vector3 v0; public int mat; public Vector3 e1; public Vector3 e2; }
    [StructLayout(LayoutKind.Sequential)] struct Inst { public Vector4 r0, r1, r2; public int start, end, pad0, pad1; }

    class Tree { public Node[] nodes; public Tri[] tris; public Task job; public int start = -1, end; public Bounds box; }
    class Part { public Transform t; public Renderer r; public Tree tree; public Matrix4x4 w2l; public Bounds box; }
    class Group { public GameObject root; public bool still; public List<Part> parts = new List<Part>(); }

    static readonly Dictionary<Mesh, Tree> trees = new Dictionary<Mesh, Tree>();
    static readonly Dictionary<Material, int> matIds = new Dictionary<Material, int>();
    static readonly List<Vector4> mats = new List<Vector4>();
    static readonly List<Group> groups = new List<Group>();
    static readonly List<Node> allNodes = new List<Node>();
    static readonly List<Tri> allTris = new List<Tri>();
    static readonly List<Node> top = new List<Node>();
    static readonly List<Inst> insts = new List<Inst>();
    static GraphicsBuffer nodeBuf, triBuf, matBuf, topBuf, instBuf;
    static float nextScan;
    static int frame = -1;

    public static int Triangles { get { return allTris.Count; } }
    public static int Parts { get { return insts.Count; } }
    public static bool Ready { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        foreach (GraphicsBuffer b in new[] { nodeBuf, triBuf, matBuf, topBuf, instBuf }) if (b != null) b.Dispose();
        nodeBuf = triBuf = matBuf = topBuf = instBuf = null;
        trees.Clear(); matIds.Clear(); mats.Clear(); groups.Clear(); allNodes.Clear(); allTris.Clear();
        Ready = false; nextScan = 0f; frame = -1;
        Application.quitting -= Clear;
        Application.quitting += Clear;
    }

    /// <summary>Call once per frame before tracing. Returns false until there is something to trace.</summary>
    public static bool Refresh()
    {
        if (frame == Time.frameCount) return Ready;
        frame = Time.frameCount;
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.4f; Scan(); }
        TakeFinishedTrees();
        WriteTop();
        return Ready;
    }

    // ------------------------------------------------------------------ what is in the scene

    static void Scan()
    {
        groups.RemoveAll(g => g.root == null || !g.root.activeInHierarchy);
        foreach (RobotController r in Object.FindObjectsByType<RobotController>()) Add(r.gameObject, false);
        foreach (HouseRobot h in Object.FindObjectsByType<HouseRobot>()) Add(h.gameObject, false);
        GameObject arena = GameObject.Find("Arena");
        if (arena == null) return;
        foreach (Transform t in arena.transform)
        {
            string n = t.name;
            if (n.StartsWith("Wall_") || n.StartsWith("Tower") || n == "LightingRig" || n == "FloorFlipper" || n == "ArenaSpikes" || n == "ArenaTyre") Add(t.gameObject, n.StartsWith("Wall_") || n.StartsWith("Tower") || n == "LightingRig");
        }
    }

    static void Add(GameObject root, bool still)
    {
        if (!root.activeInHierarchy || groups.Exists(g => g.root == root)) return;
        Group g2 = new Group { root = root, still = still };
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            Mesh m = mf != null ? mf.sharedMesh : null;
            if (System.Array.IndexOf(RobotDetail.Deep, r.name) >= 0) continue; // hidden inside the hull
            if (m == null || !m.isReadable || r.sharedMaterial == null || r.sharedMaterial.renderQueue > 2400) continue;
            g2.parts.Add(new Part { t = r.transform, r = r, tree = TreeFor(m, r.sharedMaterials) });
        }
        groups.Add(g2);
    }

    static int MatId(Material m)
    {
        int id;
        if (m == null) return 0;
        if (matIds.TryGetValue(m, out id)) return id;
        id = mats.Count / 2;
        matIds[m] = id;
        Color c = (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.gray).linear;
        Color e = m.shader.name == "RobotWars/WornMetal" ? m.GetColor("_EmissionColor") : Color.black;
        mats.Add(new Vector4(c.r, c.g, c.b, 0f));
        mats.Add(new Vector4(e.r, e.g, e.b, 0f));
        if (matBuf != null) { matBuf.Dispose(); matBuf = null; }
        return id;
    }

    // ------------------------------------------------------------------ trees

    static Tree TreeFor(Mesh m, Material[] ms)
    {
        Tree t;
        if (trees.TryGetValue(m, out t)) return t;
        t = new Tree();
        trees[m] = t;
        Vector3[] v = m.vertices;
        int[][] idx = new int[m.subMeshCount][];
        int[] id = new int[m.subMeshCount];
        for (int s = 0; s < idx.Length; s++) { idx[s] = m.GetTriangles(s); id[s] = MatId(ms[Mathf.Min(s, ms.Length - 1)]); }
        t.job = Task.Run(() => Build(t, v, idx, id));
        return t;
    }

    static void Build(Tree t, Vector3[] v, int[][] idx, int[] id)
    {
        List<Tri> src = new List<Tri>();
        for (int s = 0; s < idx.Length; s++)
        {
            int[] q = idx[s];
            for (int i = 0; i < q.Length; i += 3)
            {
                Vector3 a = v[q[i]], e1 = v[q[i + 1]] - a, e2 = v[q[i + 2]] - a;
                // Bolt heads and thin wire are smaller than a pixel in a reflection: leave them out.
                float len = Mathf.Max(e1.sqrMagnitude, Mathf.Max(e2.sqrMagnitude, (e2 - e1).sqrMagnitude));
                if (len < 0.022f * 0.022f || Vector3.Cross(e1, e2).sqrMagnitude < 1e-12f) continue;
                src.Add(new Tri { v0 = a, e1 = e1, e2 = e2, mat = id[s] });
            }
        }
        int n = src.Count;
        Vector3[] lo = new Vector3[n], hi = new Vector3[n], mid = new Vector3[n];
        int[] order = new int[n];
        for (int i = 0; i < n; i++)
        {
            Tri q = src[i];
            Vector3 b = q.v0 + q.e1, c = q.v0 + q.e2;
            lo[i] = Vector3.Min(q.v0, Vector3.Min(b, c)); hi[i] = Vector3.Max(q.v0, Vector3.Max(b, c));
            mid[i] = (lo[i] + hi[i]) * 0.5f; order[i] = i;
        }
        List<Node> nodes = new List<Node>();
        List<Tri> tris = new List<Tri>(n);
        if (n > 0) Split(nodes, tris, src, lo, hi, mid, order, 0, n, 0);
        t.nodes = nodes.ToArray(); t.tris = tris.ToArray();
        if (n > 0) t.box.SetMinMax(nodes[0].min, nodes[0].max);
    }

    const int Bins = 12;

    static void Split(List<Node> nodes, List<Tri> tris, List<Tri> src, Vector3[] lo, Vector3[] hi, Vector3[] mid, int[] order, int a, int b, int depth)
    {
        Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity, cmn = mn, cmx = mx;
        for (int i = a; i < b; i++) { int o = order[i]; mn = Vector3.Min(mn, lo[o]); mx = Vector3.Max(mx, hi[o]); cmn = Vector3.Min(cmn, mid[o]); cmx = Vector3.Max(cmx, mid[o]); }
        int me = nodes.Count;
        nodes.Add(new Node { min = mn, max = mx });
        int axis = -1, cut = 0;
        float best = Area(mn, mx) * (b - a);
        if (b - a > 2 && depth < 48)
        {
            for (int ax = 0; ax < 3; ax++)
            {
                float span = cmx[ax] - cmn[ax];
                if (span < 1e-6f) continue;
                int[] cnt = new int[Bins]; Vector3[] bl = new Vector3[Bins], bh = new Vector3[Bins];
                for (int k = 0; k < Bins; k++) { bl[k] = Vector3.positiveInfinity; bh[k] = Vector3.negativeInfinity; }
                for (int i = a; i < b; i++)
                {
                    int o = order[i], k = Mathf.Min(Bins - 1, (int)((mid[o][ax] - cmn[ax]) / span * Bins));
                    cnt[k]++; bl[k] = Vector3.Min(bl[k], lo[o]); bh[k] = Vector3.Max(bh[k], hi[o]);
                }
                float[] right = new float[Bins];
                Vector3 l = Vector3.positiveInfinity, h = Vector3.negativeInfinity; int c = 0;
                for (int k = Bins - 1; k > 0; k--) { l = Vector3.Min(l, bl[k]); h = Vector3.Max(h, bh[k]); c += cnt[k]; right[k] = c > 0 ? Area(l, h) * c : float.PositiveInfinity; }
                l = Vector3.positiveInfinity; h = Vector3.negativeInfinity; c = 0;
                for (int k = 0; k < Bins - 1; k++)
                {
                    l = Vector3.Min(l, bl[k]); h = Vector3.Max(h, bh[k]); c += cnt[k];
                    if (c == 0 || c == b - a) continue;
                    float cost = Area(l, h) * c + right[k + 1] + Area(mn, mx) * 0.8f;
                    if (cost < best || (b - a > 6 && axis < 0)) { best = cost; axis = ax; cut = k; }
                }
            }
        }
        if (axis < 0)
        {
            if (b - a <= 7)
            {
                Node leaf = nodes[me];
                leaf.leaf = tris.Count * 8 + (b - a);
                leaf.skip = me + 1;
                for (int i = a; i < b; i++) tris.Add(src[order[i]]);
                nodes[me] = leaf;
                return;
            }
            // Everything in one spot: cut the list in half.
            int half = (a + b) / 2;
            Split(nodes, tris, src, lo, hi, mid, order, a, half, depth + 1);
            Split(nodes, tris, src, lo, hi, mid, order, half, b, depth + 1);
        }
        else
        {
            float s0 = cmn[axis], sp = cmx[axis] - s0;
            int m = a;
            for (int i = a; i < b; i++)
            {
                int o = order[i];
                if (Mathf.Min(Bins - 1, (int)((mid[o][axis] - s0) / sp * Bins)) > cut) continue;
                order[i] = order[m]; order[m] = o; m++;
            }
            Split(nodes, tris, src, lo, hi, mid, order, a, m, depth + 1);
            Split(nodes, tris, src, lo, hi, mid, order, m, b, depth + 1);
        }
        Node nd = nodes[me];
        nd.skip = nodes.Count;
        nodes[me] = nd;
    }

    static float Area(Vector3 a, Vector3 b) { Vector3 d = b - a; return d.x * d.y + d.y * d.z + d.z * d.x; }

    static void TakeFinishedTrees()
    {
        bool grew = false;
        foreach (Tree t in trees.Values)
        {
            if (t.start >= 0 || !t.job.IsCompleted) continue;
            t.start = 0;
            if (t.job.IsFaulted) { Debug.LogException(t.job.Exception); t.nodes = new Node[0]; }
            if (t.nodes.Length == 0) continue;
            int n0 = allNodes.Count, t0 = allTris.Count;
            foreach (Node q in t.nodes)
            {
                Node n = q;
                n.skip += n0;
                if (n.leaf > 0) n.leaf += t0 * 8;
                allNodes.Add(n);
            }
            allTris.AddRange(t.tris);
            t.start = n0; t.end = allNodes.Count;
            t.nodes = null; t.tris = null;
            grew = true;
        }
        if (grew)
        {
            Upload(ref nodeBuf, allNodes, 32);
            Upload(ref triBuf, allTris, 40);
        }
        if (matBuf == null && mats.Count > 0) Upload(ref matBuf, mats, 16);
    }

    static void Upload<T>(ref GraphicsBuffer b, List<T> data, int stride) where T : struct
    {
        if (b == null || b.count < data.Count)
        {
            if (b != null) b.Dispose();
            b = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(16, data.Count + data.Count / 4), stride);
        }
        b.SetData(data);
    }

    // ------------------------------------------------------------------ moving parts

    static void WriteTop()
    {
        top.Clear(); insts.Clear();
        foreach (Group g in groups)
        {
            if (g.root == null || !g.root.activeInHierarchy) continue;
            int at = top.Count;
            top.Add(new Node());
            Bounds all = new Bounds();
            bool any = false;
            foreach (Part p in g.parts)
            {
                if (p.t == null || p.r == null || p.tree.end == 0 || !p.r.enabled || !p.t.gameObject.activeInHierarchy) continue;
                if (!g.still || p.box.size == Vector3.zero) { p.w2l = p.t.worldToLocalMatrix; p.box = World(p.t.localToWorldMatrix, p.tree.box); }
                insts.Add(new Inst { r0 = p.w2l.GetRow(0), r1 = p.w2l.GetRow(1), r2 = p.w2l.GetRow(2), start = p.tree.start, end = p.tree.end });
                top.Add(new Node { min = p.box.min, max = p.box.max, skip = top.Count + 1, leaf = insts.Count });
                if (any) all.Encapsulate(p.box); else { all = p.box; any = true; }
            }
            if (!any) { top.RemoveAt(at); continue; }
            top[at] = new Node { min = all.min, max = all.max, skip = top.Count };
        }
        Ready = insts.Count > 0 && nodeBuf != null && matBuf != null;
        if (!Ready) return;
        Upload(ref topBuf, top, 32);
        Upload(ref instBuf, insts, 64);
        Shader.SetGlobalBuffer("_RayNodes", nodeBuf);
        Shader.SetGlobalBuffer("_RayTris", triBuf);
        Shader.SetGlobalBuffer("_RayMats", matBuf);
        Shader.SetGlobalBuffer("_RayTop", topBuf);
        Shader.SetGlobalBuffer("_RayInst", instBuf);
        Shader.SetGlobalInt("_RayTopCount", top.Count);
    }

    static Bounds World(Matrix4x4 m, Bounds b)
    {
        Vector3 c = m.MultiplyPoint3x4(b.center), e = b.extents, r = Vector3.zero;
        for (int i = 0; i < 3; i++) r[i] = Mathf.Abs(m[i, 0]) * e.x + Mathf.Abs(m[i, 1]) * e.y + Mathf.Abs(m[i, 2]) * e.z;
        return new Bounds(c, r * 2f + Vector3.one * 0.002f);
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>Damage visuals: bends body meshes into dents and tears armor panels, body parts, wheels and the battery off as physical debris that stays in the arena.</summary>
public class RobotDamageVisual : MonoBehaviour
{
    public Transform[] panels;
    public Transform[] parts;

    private readonly List<Transform> attachedPanels = new List<Transform>();
    private readonly List<Transform> attachedParts = new List<Transform>();
    private readonly Dictionary<MeshRenderer, Mesh> dentedMeshes = new Dictionary<MeshRenderer, Mesh>();
    private MeshRenderer[] renderers;
    private Transform weaponRoot;
    private RobotHealth health;

    private static PhysicsMaterial debrisMat;

    void Awake()
    {
        health = GetComponent<RobotHealth>();
        if (panels != null)
        {
            foreach (Transform p in panels)
            {
                if (p != null) attachedPanels.Add(p);
            }
        }
        if (parts != null)
        {
            foreach (Transform p in parts)
            {
                if (p != null) attachedParts.Add(p);
            }
        }
        renderers = GetComponentsInChildren<MeshRenderer>(true);
        weaponRoot = transform.Find("Weapon");
    }

    /// <summary>Returns the named body part if it is still attached to the robot.</summary>
    public Transform FindAttached(string name)
    {
        for (int i = 0; i < attachedParts.Count; i++)
        {
            Transform t = attachedParts[i];
            if (t != null && t.name == name) return t;
        }
        return null;
    }

    /// <summary>True if the named armor panel is still on the robot.</summary>
    public bool HasPanel(string name)
    {
        for (int i = 0; i < attachedPanels.Count; i++)
        {
            Transform p = attachedPanels[i];
            if (p != null && p.name == name) return true;
        }
        return false;
    }

    /// <summary>True if the named wheel is still on the robot.</summary>
    public bool HasWheel(string name)
    {
        return transform.Find(name) != null;
    }

    public int PanelsAttached { get { return attachedPanels.Count; } }
    public int PanelsTotal { get { return panels != null ? panels.Length : 0; } }

    /// <summary>True if an armour panel still covers this spot.</summary>
    public bool ArmourAt(Vector3 worldPoint)
    {
        for (int i = 0; i < attachedPanels.Count; i++)
            if (attachedPanels[i] != null && (attachedPanels[i].position - worldPoint).sqrMagnitude < 0.55f * 0.55f) return true;
        return false;
    }

    /// <summary>Body part closest to a world point, ignoring the weapon, the clear lid and torn-off pieces.</summary>
    MeshRenderer NearestPart(Vector3 worldHit)
    {
        MeshRenderer target = null;
        float best = 0.6f;
        if (renderers == null) return null;
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer r = renderers[i];
            if (r == null || r.name == "Lid" || r.name == "Puncture" || r.name.StartsWith("Track_") || !r.transform.IsChildOf(transform)) continue;
            if (weaponRoot != null && r.transform.IsChildOf(weaponRoot)) continue;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            float d = (r.bounds.ClosestPoint(worldHit) - worldHit).sqrMagnitude;
            if (d < best) { best = d; target = r; }
        }
        return target;
    }

    // ---------- paint and holes ----------
    const int MarkSlots = 8;

    /// <summary>The scraped paint and the holes of one part. They live in its own copies of the materials (see WornMetal.shader).</summary>
    class Marks
    {
        public Material[] mats;
        public readonly Vector4[] holes = new Vector4[MarkSlots], scuffs = new Vector4[MarkSlots], dirs = new Vector4[MarkSlots];
        public int holeCount, scuffCount;
    }
    private readonly Dictionary<MeshRenderer, Marks> marks = new Dictionary<MeshRenderer, Marks>();
    private readonly List<GameObject> punctures = new List<GameObject>();
    private static int[] holeId, scuffId, dirId;

    /// <summary>Test switch, see FpsLog.</summary>
    public static bool MarksOn = true;

    static bool Painted(MeshRenderer r)
    {
        if (!MarksOn) return false;
        Material m = r.sharedMaterial;
        return m != null && (m.shader.name == "RobotWars/WornMetal" || r.name == "NameDecal");
    }

    /// <summary>Thin outer plates: a hole goes right through them and shows what is inside.</summary>
    static bool Plate(string n)
    {
        return n.StartsWith("Panel_") || n.StartsWith("Guard_") || n.StartsWith("Deflector") || n.StartsWith("Bumper") || n == "Shell" || n == "Chassis" || n == "NameDecal";
    }

    Marks MarksOf(MeshRenderer r)
    {
        Marks k;
        if (marks.TryGetValue(r, out k)) return k;
        k = new Marks { mats = r.sharedMaterials };
        for (int i = 0; i < k.mats.Length; i++)
        {
            Material from = k.mats[i];
            if (from == null) continue;
            if (from.shader.name == "RobotWars/WornMetal") k.mats[i] = new Material(from);
            else
            {
                // The name plate is an ordinary picture: draw it with the same shader so that it can be damaged too.
                MeshRenderer host = r.transform.parent != null ? r.transform.parent.GetComponent<MeshRenderer>() : null;
                if (host == null || host.sharedMaterial.shader.name != "RobotWars/WornMetal") { k.mats[i] = new Material(from); continue; }
                Material m = new Material(host.sharedMaterial.shader);
                m.SetTexture("_SurfaceMap", host.sharedMaterial.GetTexture("_SurfaceMap"));
                m.SetTexture("_BumpMap", host.sharedMaterial.GetTexture("_BumpMap"));
                m.SetTexture("_DecalMap", from.GetTexture("_BaseMap"));
                m.SetFloat("_DecalOn", 1f);
                m.SetFloat("_Scratches", 0.1f);
                m.SetFloat("_Grime", 0.15f);
                k.mats[i] = m;
            }
            k.mats[i].EnableKeyword("_MARKED");
        }
        r.sharedMaterials = k.mats;
        marks[r] = k;
        return k;
    }

    static void Apply(Marks k)
    {
        if (holeId == null)
        {
            holeId = new int[MarkSlots]; scuffId = new int[MarkSlots]; dirId = new int[MarkSlots];
            for (int i = 0; i < MarkSlots; i++)
            {
                holeId[i] = Shader.PropertyToID("_Hole" + i); scuffId[i] = Shader.PropertyToID("_Scuff" + i); dirId[i] = Shader.PropertyToID("_ScuffDir" + i);
            }
        }
        foreach (Material m in k.mats)
        {
            if (m == null) continue;
            // Only a part with a hole pays for cutting it out; scraped paint is much cheaper.
            if (k.holeCount > 0) { m.DisableKeyword("_MARKED"); m.EnableKeyword("_HOLED"); }
            m.SetFloat("_HoleCount", k.holeCount);
            m.SetFloat("_ScuffCount", k.scuffCount);
            for (int i = 0; i < k.holeCount; i++) m.SetVector(holeId[i], k.holes[i]);
            for (int i = 0; i < k.scuffCount; i++) { m.SetVector(scuffId[i], k.scuffs[i]); m.SetVector(dirId[i], k.dirs[i]); }
        }
    }

    /// <summary>The outside plate that was really struck, found on the mesh itself. Null if the blow met no plate.</summary>
    MeshRenderer Struck(Vector3 worldHit, Vector3 dir)
    {
        if (renderers == null) return null;
        // One blow asks twice: for the dent and for the hole.
        if (lastStruck != null && struckFrame == Time.frameCount && (struckAt - worldHit).sqrMagnitude < 1e-6f && lastStruck.transform.IsChildOf(transform)) return lastStruck;
        MeshRenderer target = null;
        float best = 0.3f * 0.3f;
        foreach (MeshRenderer r in renderers)
        {
            if (r == null || !r.enabled || !r.transform.IsChildOf(transform)) continue;
            if (panels != null && panels.Length > 0 && (r.name == "NameDecal" || !Plate(r.name))) continue;
            if (r.name == "Lid" || (weaponRoot != null && r.transform.IsChildOf(weaponRoot))) continue;
            if ((r.bounds.ClosestPoint(worldHit) - worldHit).sqrMagnitude >= best) continue;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Vector3 hit = r.transform.InverseTransformPoint(worldHit), blow = r.transform.InverseTransformDirection(dir.normalized);
            Mesh mesh = mf.sharedMesh;
            mesh.GetVertices(skinV);
            for (int m = 0; m < mesh.subMeshCount; m++)
            {
                mesh.GetTriangles(skinT, m);
                for (int i = 0; i < skinT.Count; i += 3)
                {
                    Vector3 a = skinV[skinT[i]];
                    // Far corners cannot belong to the struck spot unless the triangle is a big flat plate.
                    Vector3 b = skinV[skinT[i + 1]], c = skinV[skinT[i + 2]];
                    float reach = Mathf.Max((b - a).sqrMagnitude, (c - a).sqrMagnitude), away = (a - hit).sqrMagnitude;
                    if (away > 2f * (reach + best)) continue;
                    float d = (ClosestOnTriangle(hit, a, b, c) - hit).sqrMagnitude;
                    if (d >= best) continue;
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), blow) > 0f) d = d * 2f + 0.0004f; // inside of a plate
                    if (d < best) { best = d; target = r; }
                }
            }
        }
        lastStruck = target; struckAt = worldHit; struckFrame = Time.frameCount;
        return target;
    }
    private MeshRenderer lastStruck;
    private Vector3 struckAt;
    private int struckFrame = -1;
    private static readonly List<int> skinT = new List<int>();

    /// <summary>Scrapes the paint round a spot, along the direction of the blow. Later blows make the mark bigger and deeper.</summary>
    public void Scuff(Vector3 worldHit, Vector3 dir, float radius, float strength)
    {
        if (renderers == null) return;
        if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
        foreach (MeshRenderer r in renderers)
        {
            if (r == null || r.name == "Lid" || !r.transform.IsChildOf(transform) || r.name.StartsWith("Wheel") || r.name.StartsWith("Track_")) continue;
            if (weaponRoot != null && r.transform.IsChildOf(weaponRoot)) continue;
            if (panels != null && panels.Length > 0 && !Plate(r.name)) continue;
            if ((r.bounds.ClosestPoint(worldHit) - worldHit).sqrMagnitude > radius * radius * 0.5f || !Painted(r)) continue;
            Vector3 at = r.transform.InverseTransformPoint(worldHit), along = r.transform.InverseTransformDirection(dir.normalized);
            Marks k = MarksOf(r);
            int near = -1;
            float best = float.MaxValue;
            for (int i = 0; i < k.scuffCount; i++)
            {
                float d = ((Vector3)k.scuffs[i] - at).magnitude;
                if (d < best) { best = d; near = i; }
            }
            if (near >= 0 && (best < k.scuffs[near].w * 0.45f || k.scuffCount == MarkSlots))
            {
                k.scuffs[near].w = Mathf.Min(0.42f, Mathf.Max(k.scuffs[near].w, Mathf.Min(best, 0.2f) + radius * 0.7f));
                k.dirs[near].w = Mathf.Min(1.25f, k.dirs[near].w + strength * 0.3f);
            }
            else
            {
                k.scuffs[k.scuffCount] = new Vector4(at.x, at.y, at.z, radius);
                k.dirs[k.scuffCount++] = new Vector4(along.x, along.y, along.z, strength);
            }
            Apply(k);
        }
    }

    bool CutHole(MeshRenderer r, Vector3 local, float radius)
    {
        if (!Painted(r)) return false;
        Marks k = MarksOf(r);
        if (k.holeCount == MarkSlots) return false;
        k.holes[k.holeCount++] = new Vector4(local.x, local.y, local.z, radius);
        Apply(k);
        return true;
    }

    /// <summary>Tears a hole through the plate, with short metal petals bent back round it. Every corner of the hole is laid on
    /// the real skin of the part, so it follows the plate. Where the plate is too narrow for a hole there is only a dent.</summary>
    public void Puncture(Vector3 worldHit, Vector3 dir, float radius)
    {
        MeshRenderer target = Struck(worldHit, dir);
        if (target == null || !Painted(target)) return;
        Marks old;
        if (marks.TryGetValue(target, out old) && old.holeCount == MarkSlots) return;
        Transform tr = target.transform;
        Material plain = target.sharedMaterial;
        Mesh skin = target.GetComponent<MeshFilter>().sharedMesh;
        skin.GetVertices(skinV);
        int[] st = skin.triangles;
        Vector3 hit = tr.InverseTransformPoint(worldHit), blow = tr.InverseTransformDirection(dir.sqrMagnitude > 0.001f ? dir.normalized : -transform.up);
        // Only the triangles round the wound matter.
        skinNear.Clear();
        Vector3 at = Vector3.zero, normal = Vector3.zero;
        float best = 0.3f * 0.3f;
        for (int i = 0; i < st.Length; i += 3)
        {
            Vector3 a = skinV[st[i]], b = skinV[st[i + 1]], c = skinV[st[i + 2]];
            Vector3 nr = Vector3.Cross(b - a, c - a);
            if (nr.sqrMagnitude < 1e-12f) continue;
            Vector3 q = ClosestOnTriangle(hit, a, b, c);
            float d = (q - hit).sqrMagnitude;
            if (d > 0.32f * 0.32f) continue;
            skinNear.Add(a); skinNear.Add(b); skinNear.Add(c);
            nr.Normalize();
            if (Vector3.Dot(nr, blow) > 0.1f) continue; // the weapon came from the other side
            if (d < best) { best = d; at = q; normal = nr; }
        }
        if (normal == Vector3.zero) return;
        // No hole inside another hole.
        if (old != null)
            for (int i = 0; i < old.holeCount; i++)
                if (((Vector3)old.holes[i] - at).magnitude < (old.holes[i].w + radius) * 1.15f) return;

        const int n = 9;
        Vector3 u = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(normal, u);
        Vector3[] rim = new Vector3[n];
        bool fits = false;
        for (int tries = 0; tries < 3 && !fits; tries++, radius *= 0.68f)
        {
            fits = true;
            for (int i = 0; i < n && fits; i++)
            {
                float a = i * Mathf.PI * 2f / n, r = radius * (1f + 0.16f * Mathf.PerlinNoise(at.x * 40f + i * 1.7f, at.z * 40f + tries));
                fits = OnSkin(at + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r, normal, out rim[i]);
            }
            if (fits) break;
        }
        if (!fits) return;

        // Robots have real insides, so the hole is open. Solid parts get a dark pocket behind it.
        bool plate = panels != null && panels.Length > 0 && Plate(target.name);
        bool open = plate && radius >= 0.045f && !target.name.StartsWith("Guard_");
        if (!CutHole(target, at, radius)) return;
        if (plate)
        {
            // The hull wall right behind an armour plate is torn as well.
            Vector3 world = tr.TransformPoint(at - normal * 0.02f);
            foreach (MeshRenderer m in renderers)
                if (m != null && m != target && Plate(m.name) && m.transform.IsChildOf(transform) && (m.bounds.ClosestPoint(world) - world).sqrMagnitude < radius * radius)
                    CutHole(m, m.transform.InverseTransformPoint(world), radius);
        }

        Vector3[] v = new Vector3[n * 7];
        Color[] col = new Color[v.Length];
        Vector3[] nrm = new Vector3[v.Length];
        int[] t = new int[n * 18];
        int k = 0;
        Vector3 lift = normal * 0.0025f;
        for (int i = 0; i < n; i++)
        {
            Vector3 p0 = rim[i] + lift, p1 = rim[(i + 1) % n] + lift, mid = (p0 + p1) * 0.5f;
            // The torn plate is folded over and lies almost flat on the skin.
            Vector3 tip = mid + (mid - at - lift).normalized * radius * Random.Range(0.25f, 0.5f) + normal * radius * Random.Range(0.12f, 0.3f);
            int b = i * 7;
            // Burnt inner edge that narrows inwards; on a solid part it closes to a dark pocket.
            Vector3 deep = at - normal * radius * (open ? 0.7f : 1.6f);
            v[b] = open ? deep + (p0 - at) * 0.8f : deep; v[b + 1] = p0; v[b + 2] = p1; v[b + 3] = open ? deep + (p1 - at) * 0.8f : deep;
            v[b + 4] = p0; v[b + 5] = tip; v[b + 6] = p1;
            for (int q = 0; q < 7; q++)
            {
                v[b + q] -= at;
                nrm[b + q] = normal;
                // Green low = bare torn metal, blue low = burnt black (see WornMetal.shader).
                col[b + q] = q < 4 ? new Color(1f, 0f, 0f, 1f) : new Color(0f, 0f, 0.75f, 1f);
            }
            int[] tri = { b, b + 1, b + 2, b, b + 2, b + 1, b, b + 2, b + 3, b, b + 3, b + 2, b + 4, b + 5, b + 6, b + 4, b + 6, b + 5 };
            for (int q = 0; q < 18; q++) t[k++] = tri[q];
        }
        Mesh mesh = new Mesh { name = "Puncture", vertices = v, normals = nrm, colors = col, uv = new Vector2[v.Length], triangles = t };
        GameObject go = new GameObject("Puncture");
        go.transform.SetParent(tr, false);
        go.transform.localPosition = at;
        go.layer = target.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = PlainOf(plain, mr);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dentedMeshes[mr] = mesh; // freed with the robot
        punctures.Add(go);
    }

    /// <summary>The petals must not be cut by the hole they stand round.</summary>
    Material PlainOf(Material m, MeshRenderer owner)
    {
        if (!m.IsKeywordEnabled("_MARKED") && !m.IsKeywordEnabled("_HOLED")) return m;
        Material p = new Material(m);
        p.DisableKeyword("_MARKED");
        p.DisableKeyword("_HOLED");
        marks[owner] = new Marks { mats = new[] { p } };
        return p;
    }

    private static readonly List<Vector3> skinV = new List<Vector3>(), skinNear = new List<Vector3>();

    /// <summary>Drops a point onto the plate along its normal. False if there is no metal there.</summary>
    static bool OnSkin(Vector3 p, Vector3 normal, out Vector3 on)
    {
        on = p;
        Vector3 from = p + normal * 0.05f;
        float best = 0.09f;
        bool found = false;
        for (int i = 0; i < skinNear.Count; i += 3)
        {
            Vector3 a = skinNear[i], e1 = skinNear[i + 1] - a, e2 = skinNear[i + 2] - a, h = Vector3.Cross(-normal, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-9f) continue;
            Vector3 s = from - a, q = Vector3.Cross(s, e1);
            float x = Vector3.Dot(s, h) / det, y = Vector3.Dot(-normal, q) / det, d = Vector3.Dot(e2, q) / det;
            if (x < -0.001f || y < -0.001f || x + y > 1.001f || d < 0f || d > best) continue;
            best = d; found = true;
        }
        on = from - normal * best;
        return found;
    }

    static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
        float den = 1f / (va + vb + vc);
        return a + ab * (vb * den) + ac * (vc * den);
    }

    /// <summary>Bends the nearest body part inward at the hit point, making a permanent dent in its mesh.</summary>
    public void Dent(Vector3 worldHit, Vector3 dir, float strength)
    {
        MeshRenderer target = Struck(worldHit, dir) ?? NearestPart(worldHit);
        if (target == null) return;

        Mesh mesh = EditableMesh(target);
        Transform tr = target.transform;
        Vector3[] verts = mesh.vertices;
        Vector3[] norms = mesh.normals;
        Color[] cols = mesh.colors;
        if (cols.Length != verts.Length)
        {
            cols = new Color[verts.Length];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
        }
        // Meshes are built at real size, so local distances are metres.
        Vector3 hit = tr.InverseTransformPoint(worldHit);
        int near = 0;
        float nearest = float.MaxValue;
        for (int i = 0; i < verts.Length; i++)
        {
            float d = (verts[i] - hit).sqrMagnitude;
            if (d < nearest) { nearest = d; near = i; }
        }
        hit = verts[near];
        Vector3 blow = dir.sqrMagnitude > 0.001f ? tr.InverseTransformDirection(dir.normalized) : -norms[near];
        Vector3 inward = (-norms[near] + (Vector3.Dot(blow, norms[near]) < 0f ? blow * 0.6f : Vector3.zero)).normalized;

        float depth = Mathf.Clamp(0.008f + strength * 0.0028f, 0.01f, 0.07f);
        float radius = Mathf.Clamp(0.10f + strength * 0.008f, 0.12f, 0.32f);
        bool changed = false;
        for (int i = 0; i < verts.Length; i++)
        {
            float d = Vector3.Distance(verts[i], hit);
            if (d >= radius) continue;
            float f = 1f - d / radius;
            f = f * f * (3f - 2f * f);
            // Crumple a little so the dent is not a perfect bowl. Hashing the position keeps shared edges closed.
            float crumple = Mathf.PerlinNoise(verts[i].x * 23f + verts[i].y * 11f + 50f, verts[i].z * 23f - verts[i].y * 17f + 50f);
            Vector3 outDir = d > 0.001f ? (verts[i] - hit) / d : Vector3.zero;
            verts[i] += inward * (depth * f * (0.6f + 0.8f * crumple));
            norms[i] = (norms[i] + outDir * (-1.6f * depth / radius * Mathf.Sin(Mathf.PI * d / radius) * 2f) + (Vector3)Random.insideUnitSphere * 0.02f).normalized;
            cols[i].g = Mathf.Min(cols[i].g, 1f - Mathf.Clamp01(f * (0.35f + strength * 0.03f)));
            changed = true;
        }
        if (!changed) return;
        // Holes in the plate move with it.
        foreach (GameObject p in punctures)
        {
            if (p == null || p.transform.parent != tr) continue;
            float d = Vector3.Distance(p.transform.localPosition, hit);
            if (d >= radius) continue;
            float f = 1f - d / radius;
            p.transform.localPosition += inward * (depth * f * f * (3f - 2f * f));
        }
        Marks mk;
        if (marks.TryGetValue(target, out mk))
        {
            for (int i = 0; i < mk.holeCount; i++)
            {
                float f = 1f - Vector3.Distance(mk.holes[i], hit) / radius;
                if (f > 0f) mk.holes[i] += (Vector4)(inward * (depth * f * f * (3f - 2f * f)));
            }
            Apply(mk);
        }
        // Paint does not survive the blow. The scrape runs along the plate, not into it.
        Vector3 slide = Vector3.ProjectOnPlane(tr.InverseTransformDirection(dir), inward);
        if (slide.sqrMagnitude < 0.02f) slide = Vector3.Cross(inward, Random.onUnitSphere);
        Scuff(tr.TransformPoint(hit), tr.TransformDirection(slide), Mathf.Clamp(0.07f + strength * 0.012f, 0.08f, 0.26f), Mathf.Clamp(0.35f + strength * 0.05f, 0.4f, 1.1f));
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.colors = cols;
        mesh.RecalculateBounds();
    }

    /// <summary>Returns a private copy of the renderer's mesh that can be bent without touching the prefab.</summary>
    Mesh EditableMesh(MeshRenderer target)
    {
        Mesh mesh;
        if (dentedMeshes.TryGetValue(target, out mesh) && mesh != null) return mesh;
        MeshFilter mf = target.GetComponent<MeshFilter>();
        mesh = Instantiate(mf.sharedMesh);
        mesh.name = mf.sharedMesh.name + "_Dent";
        mf.sharedMesh = mesh;
        dentedMeshes[target] = mesh;
        return mesh;
    }

    void OnDestroy()
    {
        foreach (Mesh m in dentedMeshes.Values) if (m != null) Destroy(m);
        foreach (Marks k in marks.Values) foreach (Material m in k.mats) if (m != null) Destroy(m);
    }

    /// <summary>Blackens the whole robot after a fire or explosion.</summary>
    public void Scorch(float amount)
    {
        if (renderers == null) return;
        foreach (MeshRenderer r in renderers)
        {
            if (r == null || r.name == "Lid" || !r.transform.IsChildOf(transform)) continue;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Mesh mesh = EditableMesh(r);
            Vector3[] verts = mesh.vertices;
            Color[] cols = mesh.colors;
            if (cols.Length != verts.Length) continue;
            for (int i = 0; i < cols.Length; i++)
            {
                float nz = Mathf.PerlinNoise(verts[i].x * 5f + 20f, verts[i].z * 5f + verts[i].y * 3f + 20f);
                cols[i].b = Mathf.Min(cols[i].b, 1f - Mathf.Clamp01(amount * (0.35f + nz)));
            }
            mesh.colors = cols;
        }
    }

    /// <summary>Tears off the armor panel nearest to the hit point.</summary>
    public void RipPanel(Vector3 hitPoint, Vector3 dir, ArenaFX fx)
    {
        Transform t = Nearest(attachedPanels, hitPoint);
        if (t == null) return;
        attachedPanels.Remove(t);
        Detach(t, hitPoint, dir, fx);
    }

    /// <summary>Tears off the body part (bumper, rail, exhaust...) nearest to the hit point.</summary>
    public void RipPart(Vector3 hitPoint, Vector3 dir, ArenaFX fx)
    {
        // Outer parts shear off first. The internals only come loose once the hull is badly beaten up.
        RobotHealth hp = GetComponent<RobotHealth>();
        List<Transform> loose = attachedParts;
        if (hp != null && !hp.IsDead && hp.HealthFraction > 0.3f)
            loose = attachedParts.FindAll(p => p != null && p.name != "Battery" && p.name != "Engine" && p.name != "Motherboard");
        Transform t = Nearest(loose, hitPoint);
        if (t == null) return;
        attachedParts.Remove(t);
        Detach(t, hitPoint, dir, fx);
    }

    /// <summary>Tears off the battery pack if it is still attached.</summary>
    public bool RipBattery(Vector3 hitPoint, Vector3 dir, ArenaFX fx)
    {
        Transform t = FindAttached("Battery");
        if (t == null) return false;
        attachedParts.Remove(t);
        Detach(t, hitPoint, dir, fx);
        return true;
    }

    /// <summary>The hub gives way: the wheel drops off its axle, still turning, and rolls away with the robot's own speed.
    /// Only the blow that broke it adds a push.</summary>
    public void LoseWheel(Transform wheel, Vector3 dir, float force, ArenaFX fx)
    {
        RobotController rc = GetComponent<RobotController>();
        Rigidbody mine = GetComponent<Rigidbody>();
        float omega = rc != null ? rc.WheelOmega(wheel) : 0f;
        float side = wheel.localPosition.x < 0f ? -1f : 1f;
        Vector3 outward = transform.right * side, axle = wheel.right;
        Vector3 at = wheel.position, carried = mine != null ? mine.GetPointVelocity(at) : Vector3.zero;
        LeaveStub(wheel, side);
        Detach(wheel, at, dir, fx);
        Rigidbody rb = wheel.GetComponent<Rigidbody>();
        Vector3 push = Vector3.ProjectOnPlane(dir, Vector3.up);
        push = push.sqrMagnitude > 0.01f ? push.normalized : Vector3.zero;
        rb.linearVelocity = carried + outward * Random.Range(0.8f, 1.5f) + push * force * Random.Range(1.2f, 2.6f) + Vector3.up * Mathf.Clamp01(dir.y) * force * 2f;
        rb.maxAngularVelocity = 45f;
        rb.angularVelocity = axle * omega + transform.forward * -side * Random.Range(0.7f, 1.2f) * Mathf.Lerp(3.2f, 0.5f, carried.magnitude / 4f) + Random.insideUnitSphere * force;
        RobotConfig cfg = GetComponent<RobotConfig>();
        if (cfg != null) { rb.mass = cfg.wheelMass; wheel.GetComponent<Debris>().metal = cfg.metalWheels; }
        rb.angularDamping = 0.12f;
        rb.linearDamping = 0.05f;
        GameAudio.Play("wheel_off", at, 0.95f);
    }

    /// <summary>What still protects this wheel: its own guard, or the one along that side of the robot.</summary>
    public Transform GuardFor(string wheel)
    {
        string own = wheel.Replace("Wheel_", "Guard_"), side = "Guard_" + wheel.Substring(wheel.Length - 1);
        for (int i = 0; i < attachedParts.Count; i++)
        {
            Transform t = attachedParts[i];
            if (t != null && (t.name == own || t.name == side)) return t;
        }
        return null;
    }

    public void RipNamed(Transform t, Vector3 hitPoint, Vector3 dir, ArenaFX fx)
    {
        if (!attachedParts.Remove(t)) return;
        Detach(t, hitPoint, dir, fx);
    }

    /// <summary>A track is thrown: the belt comes off and the road wheels on that side turn without driving anything.</summary>
    public void LoseTrack(string side, Vector3 dir, ArenaFX fx)
    {
        Transform belt = transform.Find("Track_" + side);
        if (belt == null) return;
        TrackBelt tb = belt.GetComponent<TrackBelt>();
        if (tb != null) Destroy(tb);
        Detach(belt, belt.position, dir, fx);
        belt.GetComponent<Rigidbody>().mass = 16f;
        GameAudio.Play("wheel_off", belt.position, 1f, 0.8f);
    }

    /// <summary>How near a blow is to the weapon, 0 to 1.</summary>
    public float WeaponCloseness(Vector3 point)
    {
        if (weaponRoot == null || weaponRoot.parent != transform) return 0f;
        float best = float.MaxValue;
        foreach (Collider c in weaponRoot.GetComponentsInChildren<Collider>())
            if (c.enabled) best = Mathf.Min(best, Vector3.Distance(c.bounds.ClosestPoint(point), point));
        return Mathf.InverseLerp(0.5f, 0.12f, best);
    }

    /// <summary>The weapon's mounts give way. A hard blow tears the whole thing off; otherwise it hangs dead on its shaft.</summary>
    public void LoseWeapon(Vector3 point, Vector3 dir, float amount, ArenaFX fx)
    {
        if (weaponRoot == null) return;
        RobotController rc = GetComponent<RobotController>();
        Vector3 at = weaponRoot.position;
        if (fx != null) { fx.Sparks(at, Vector3.up, 1.6f); fx.SmokePuff(at); fx.Arcs(at, dir, 14); }
        GameAudio.Play("wheel_off", at, 1f, 0.75f);
        ArenaCamera.Shake(0.15f);
        bool off = amount > 9f || Random.value < 0.35f;
        Rigidbody wb = weaponRoot.GetComponent<Rigidbody>();
        if (rc != null) rc.WeaponGone(off);
        if (!off || wb == null) return;
        Transform w = weaponRoot;
        weaponRoot = null;
        w.SetParent(null, true);
        wb.mass = Mathf.Min(wb.mass, 22f);
        wb.maxAngularVelocity = 30f;
        wb.angularDamping = 0.6f;
        wb.linearDamping = 0.1f;
        wb.ResetInertiaTensor();
        wb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        // The round sweep shape is only for a spinning weapon; loose on the floor it is a plain bar again.
        foreach (MeshCollider mc in w.GetComponentsInChildren<MeshCollider>()) Destroy(mc);
        foreach (BoxCollider bc in w.GetComponentsInChildren<BoxCollider>()) { bc.enabled = true; bc.excludeLayers = 0; }
        Vector3 push = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
        wb.linearVelocity += push * Random.Range(1f, 2.5f) + Vector3.up * Random.Range(1.5f, 3f);
        foreach (Transform t in w.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = RobotController.DebrisLayer;
        w.gameObject.AddComponent<Debris>().metal = true;
    }

    /// <summary>What is left behind: a bent axle end.</summary>
    void LeaveStub(Transform wheel, float side)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "AxleStub";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = wheel.localPosition - Vector3.right * side * 0.04f;
        go.transform.localRotation = Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(-10f, 10f), 90f);
        go.transform.localScale = new Vector3(0.05f, 0.075f, 0.05f);
        MeshRenderer from = wheel.GetComponent<MeshRenderer>();
        if (from != null && from.sharedMaterials.Length > 1) go.GetComponent<MeshRenderer>().sharedMaterial = from.sharedMaterials[1];
    }

    /// <summary>Tears off one random wheel that nothing protects any more.</summary>
    public bool RipRandomWheel(Vector3 dir, ArenaFX fx)
    {
        List<Transform> wheels = new List<Transform>();
        foreach (Transform w in transform)
        {
            if (w != null && w.name.StartsWith("Wheel_") && GuardFor(w.name) == null) wheels.Add(w);
        }
        if (wheels.Count == 0) return false;
        Transform pick = wheels[Random.Range(0, wheels.Count)];
        LoseWheel(pick, dir, 0.7f, fx);
        return true;
    }

    Transform Nearest(List<Transform> list, Vector3 hitPoint)
    {
        Transform best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            Transform p = list[i];
            if (p == null) continue;
            float d = (p.position - hitPoint).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = p;
            }
        }
        return best;
    }

    void Detach(Transform piece, Vector3 hitPoint, Vector3 dir, ArenaFX fx)
    {
        bool isWheel = piece.name.StartsWith("Wheel_");
        piece.SetParent(null, true);
        Vector3 center = piece.position;

        // Solid collider so the piece bounces, rolls and rests on the arena floor.
        Renderer[] pieceRenderers = piece.GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(center, Vector3.one * 0.2f);
        if (pieceRenderers.Length > 0)
        {
            b = pieceRenderers[0].bounds;
            for (int i = 1; i < pieceRenderers.Length; i++) b.Encapsulate(pieceRenderers[i].bounds);
        }
        if (debrisMat == null)
        {
            debrisMat = new PhysicsMaterial("RobotDebris");
            debrisMat.dynamicFriction = 0.7f;
            debrisMat.staticFriction = 0.8f;
            debrisMat.bounciness = 0.2f;
            debrisMat.frictionCombine = PhysicsMaterialCombine.Average;
            debrisMat.bounceCombine = PhysicsMaterialCombine.Average;
        }
        Collider col = piece.GetComponent<Collider>();
        if (col == null)
        {
            BoxCollider bc = piece.gameObject.AddComponent<BoxCollider>();
            MeshFilter pmf = piece.GetComponent<MeshFilter>();
            if (pmf != null && pmf.sharedMesh != null)
            {
                bc.center = pmf.sharedMesh.bounds.center;
                bc.size = Vector3.Max(pmf.sharedMesh.bounds.size, Vector3.one * 0.025f);
            }
            col = bc;
        }
        col.sharedMaterial = debrisMat;

        float mass = isWheel ? 7f : Mathf.Clamp(b.size.x * b.size.y * b.size.z * 260f, 1f, 14f);

        Rigidbody rb = piece.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.maxDepenetrationVelocity = 2.5f; // eased out from between two robots, not shot out
        rb.linearDamping = 0.1f;
        rb.angularDamping = 0.4f;
        rb.maxAngularVelocity = 20f;
        rb.sleepThreshold = 0.05f;

        Vector3 push = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up;
        float kick = Mathf.Lerp(5.5f, 2.5f, Mathf.InverseLerp(1.5f, 14f, mass));
        // Pieces leave with the speed of the robot plus the kick of the blow.
        Rigidbody parentBody = GetComponent<Rigidbody>();
        Vector3 carried = parentBody != null ? parentBody.GetPointVelocity(center) : Vector3.zero;
        rb.linearVelocity = carried + push * Random.Range(kick * 0.6f, kick * 1.2f) + Vector3.up * Random.Range(2.2f, 4.2f) + Vector3.Cross(Vector3.up, push) * Random.Range(-1.5f, 1.5f);
        rb.angularVelocity = Random.insideUnitSphere * 10f;

        foreach (Transform t in piece.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = RobotController.DebrisLayer;
        piece.gameObject.AddComponent<Debris>();
        if (!isWheel) GameAudio.Play("clank", center, 0.7f, 0.85f);

        if (fx != null)
        {
            fx.Sparks(center, Vector3.up, 0.6f);
            // A torn-off battery pack keeps burning as it slides across the floor.
            if (piece.name == "Battery") fx.AttachLoop(piece, center, true, 0.9f);
        }

        // Losing the battery cuts the power (RobotHealth handles fire and shutdown).
        if (health != null && piece.name == "Battery") health.OnBatteryDestroyed(center, dir);
        // Losing the motherboard makes the drive and weapon cut in and out.
        if (health != null && piece.name == "Motherboard") health.OnMotherboardRipped(center, dir);
        if (health != null && piece.name == "Engine") health.OnEngineRipped(center, dir);
    }
}

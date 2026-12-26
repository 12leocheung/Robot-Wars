#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Editor mesh builder for hard-surface parts: bevelled boxes, extrusions, lathed parts and tubes.
/// All sizes are metres, UVs are metres, and edges store wear in the vertex colour for the WornMetal shader.</summary>
public class Geo
{
    // ---------- mesh asset storage ----------
    static string bankPath;
    static bool bankCreated;

    /// <summary>All meshes emitted after this call are stored in one asset file.</summary>
    public static void BeginBank(string path)
    {
        AssetDatabase.DeleteAsset(path);
        bankPath = path;
        bankCreated = false;
    }

    public static void Store(Mesh m)
    {
        if (!bankCreated) { AssetDatabase.CreateAsset(m, bankPath); bankCreated = true; }
        else AssetDatabase.AddObjectToAsset(m, bankPath);
    }

    // ---------- buffers ----------
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Vector3> n = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<Color> col = new List<Color>();
    readonly List<Material> mats = new List<Material>();
    readonly List<List<int>> subs = new List<List<int>>();
    List<int> tris;
    Matrix4x4 mx = Matrix4x4.identity;
    Vector2 uvOff;
    static int seed;

    public Geo Mat(Material m)
    {
        int i = mats.IndexOf(m);
        if (i < 0) { mats.Add(m); subs.Add(new List<int>()); i = mats.Count - 1; }
        tris = subs[i];
        return this;
    }

    /// <summary>Places the following shapes.</summary>
    public Geo At(float x, float y, float z, float ex = 0f, float ey = 0f, float ez = 0f)
    {
        mx = Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(ex, ey, ez), Vector3.one);
        return this;
    }
    public Geo At(Vector3 p, Quaternion r) { mx = Matrix4x4.TRS(p, r, Vector3.one); return this; }

    void NewShape() { seed++; uvOff = new Vector2((seed * 0.6180339f) % 1f * 3f, (seed * 0.7548776f) % 1f * 3f); }

    int V(Vector3 p, Vector3 nr, float wear, Vector3 mapN)
    {
        Vector3 a = new Vector3(Mathf.Abs(mapN.x), Mathf.Abs(mapN.y), Mathf.Abs(mapN.z));
        Vector2 t = a.y >= a.x && a.y >= a.z ? new Vector2(p.x, p.z) : (a.x >= a.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
        return V(p, nr, wear, t);
    }

    int V(Vector3 p, Vector3 nr, float wear, Vector2 t)
    {
        v.Add(mx.MultiplyPoint3x4(p));
        n.Add(mx.MultiplyVector(nr).normalized);
        uv.Add(t + uvOff);
        col.Add(new Color(1f - wear, 1f, 1f, 1f));
        return v.Count - 1;
    }

    // Winding is fixed from the vertex normals.
    void Tri(int a, int b, int c)
    {
        Vector3 g = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (g.sqrMagnitude < 1e-14f) return;
        if (Vector3.Dot(g, n[a] + n[b] + n[c]) < 0f) { int t = b; b = c; c = t; }
        tris.Add(a); tris.Add(b); tris.Add(c);
    }
    void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

    // ---------- bevelled box ----------
    static List<float> Lines(float half, float b, bool fine)
    {
        float e = half - b;
        List<float> l = new List<float> { -e };
        float inset = Mathf.Min(0.03f, e * 0.45f);
        if (fine)
        {
            l.Add(-e + inset);
            float span = 2f * (e - inset);
            int k = Mathf.Clamp(Mathf.RoundToInt(span / 0.13f), 1, 14);
            for (int i = 1; i < k; i++) l.Add(-e + inset + span * i / k);
            l.Add(e - inset);
        }
        l.Add(e);
        return l;
    }

    public Geo Box(float sx, float sy, float sz, float bevel = 0.012f, bool fine = true)
    {
        NewShape();
        Vector3 h = new Vector3(sx, sy, sz) * 0.5f;
        float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
        List<float>[] ln = { Lines(h.x, b, fine), Lines(h.y, b, fine), Lines(h.z, b, fine) };
        for (int ax = 0; ax < 3; ax++)
        {
            int ua = (ax + 1) % 3, va = (ax + 2) % 3;
            List<float> lu = ln[ua], lv = ln[va];
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 nr = Vector3.zero; nr[ax] = s;
                int start = v.Count;
                for (int j = 0; j < lv.Count; j++)
                    for (int i = 0; i < lu.Count; i++)
                    {
                        Vector3 p = Vector3.zero; p[ax] = s * h[ax]; p[ua] = lu[i]; p[va] = lv[j];
                        bool rim = i == 0 || j == 0 || i == lu.Count - 1 || j == lv.Count - 1;
                        V(p, nr, rim && fine ? 1f : 0f, nr);
                    }
                for (int j = 0; j + 1 < lv.Count; j++)
                    for (int i = 0; i + 1 < lu.Count; i++)
                    {
                        int a = start + j * lu.Count + i;
                        Quad(a, a + 1, a + 1 + lu.Count, a + lu.Count);
                    }
            }
            // Four bevel strips running along this axis.
            for (int s1 = -1; s1 <= 1; s1 += 2)
                for (int s2 = -1; s2 <= 1; s2 += 2)
                {
                    Vector3 n1 = Vector3.zero, n2 = Vector3.zero; n1[ua] = s1; n2[va] = s2;
                    int prevA = -1, prevB = -1;
                    foreach (float q in ln[ax])
                    {
                        Vector3 p1 = Vector3.zero, p2 = Vector3.zero;
                        p1[ax] = q; p1[ua] = s1 * h[ua]; p1[va] = s2 * (h[va] - b);
                        p2[ax] = q; p2[ua] = s1 * (h[ua] - b); p2[va] = s2 * h[va];
                        int A = V(p1, n1, 1f, n1), B = V(p2, n2, 1f, n1);
                        if (prevA >= 0) Quad(prevA, A, B, prevB);
                        prevA = A; prevB = B;
                    }
                }
        }
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    int a = V(new Vector3(x * h.x, y * (h.y - b), z * (h.z - b)), new Vector3(x, 0, 0), 1f, Vector3.up);
                    int c = V(new Vector3(x * (h.x - b), y * h.y, z * (h.z - b)), new Vector3(0, y, 0), 1f, Vector3.up);
                    int d = V(new Vector3(x * (h.x - b), y * (h.y - b), z * h.z), new Vector3(0, 0, z), 1f, Vector3.up);
                    Tri(a, c, d);
                }
        return this;
    }

    // ---------- extrusion of a (z, y) outline along X ----------
    public static Vector2 P(float z, float y) { return new Vector2(z, y); }

    static float Area(List<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Count; i++) { Vector2 q = p[(i + 1) % p.Count]; a += p[i].x * q.y - q.x * p[i].y; }
        return a * 0.5f;
    }

    static List<Vector2> Inset(List<Vector2> p, float d)
    {
        // p is counter-clockwise; the inward normal of an edge is its left side.
        List<Vector2> r = new List<Vector2>();
        int c = p.Count;
        for (int i = 0; i < c; i++)
        {
            Vector2 e1 = (p[i] - p[(i + c - 1) % c]).normalized, e2 = (p[(i + 1) % c] - p[i]).normalized;
            Vector2 n1 = new Vector2(-e1.y, e1.x), n2 = new Vector2(-e2.y, e2.x);
            Vector2 m = n1 + n2;
            float k = m.sqrMagnitude > 1e-4f ? 2f / m.sqrMagnitude : 1f;
            r.Add(p[i] + m * (d * Mathf.Min(k, 2.5f)));
        }
        // A short edge can turn inside out when inset; collapse it to a point instead.
        for (int i = 0; i < c; i++)
        {
            int j = (i + 1) % c;
            if (Vector2.Dot(r[j] - r[i], p[j] - p[i]) < 0f) { Vector2 q = (r[i] + r[j]) * 0.5f; r[i] = q; r[j] = q; }
        }
        return r;
    }

    public Geo Prism(float width, float bevel, params Vector2[] outline)
    {
        NewShape();
        List<Vector2> o = new List<Vector2>(outline);
        if (Area(o) < 0f) o.Reverse();

        // Chamfer the outline corners.
        List<Vector2> pts = new List<Vector2>();
        int c = o.Count;
        for (int i = 0; i < c; i++)
        {
            Vector2 prev = o[(i + c - 1) % c], cur = o[i], next = o[(i + 1) % c];
            float cut = Mathf.Min(bevel, Mathf.Min((prev - cur).magnitude, (next - cur).magnitude) * 0.3f);
            if (Vector2.Angle(cur - prev, next - cur) < 14f) cut *= 0.05f;
            pts.Add(cur + (prev - cur).normalized * cut);
            pts.Add(cur + (next - cur).normalized * cut);
        }

        float hw = width * 0.5f, bx = Mathf.Min(bevel, hw * 0.6f);
        c = pts.Count;
        // Thin shapes cannot take the full inset, so shrink it until the cap fills completely.
        List<Vector2> capRim = null, capIn = null;
        List<int> ears = null;
        bool star = false;
        Vector2 mid = Vector2.zero;
        foreach (float k in new[] { 1f, 0.5f, 0.25f, 0.1f, 0.02f })
        {
            capRim = Inset(pts, bx * k);
            capIn = Inset(capRim, Mathf.Min(0.02f, bevel * 1.5f) * k);
            mid = Vector2.zero;
            foreach (Vector2 q in capIn) mid += q / c;
            star = true;
            for (int i = 0; i < c && star; i++)
            {
                Vector2 e1 = capIn[i] - mid, e2 = capIn[(i + 1) % c] - mid;
                if (e1.x * e2.y - e1.y * e2.x < -1e-7f) star = false;
            }
            ears = star ? new List<int>() : Triangulate(capIn);
            if (star || ears != null) break;
        }
        if (ears == null) { Debug.LogWarning("Geo: cap not filled"); ears = new List<int>(); }
        List<float> xs = Lines(hw, bx, true);
        // Edge k runs pts[k] -> pts[k+1]. Even k = chamfer, odd k = flat side.
        Vector2 Out(int k) { Vector2 e = (pts[(k + 1) % c] - pts[k]).normalized; return new Vector2(e.y, -e.x); }
        for (int k = 0; k < c; k++)
        {
            Vector2 a = pts[k], b = pts[(k + 1) % c];
            float len = (b - a).magnitude;
            if (len < 1e-5f) continue;
            bool flat = k % 2 == 1;
            Vector2 na = flat ? Out(k) : Out((k + c - 1) % c), nb = flat ? Out(k) : Out((k + 1) % c);
            List<float> ts = new List<float> { 0f };
            if (flat)
            {
                float ins = Mathf.Min(0.03f / len, 0.3f);
                ts.Add(ins);
                int m = Mathf.Clamp(Mathf.RoundToInt(len / 0.14f), 1, 12);
                for (int i = 1; i < m; i++) ts.Add(Mathf.Lerp(ins, 1f - ins, (float)i / m));
                ts.Add(1f - ins);
            }
            ts.Add(1f);
            int start = v.Count;
            foreach (float t in ts)
                for (int i = 0; i < xs.Count; i++)
                {
                    Vector2 q = Vector2.Lerp(a, b, t), nq = Vector2.Lerp(na, nb, t).normalized;
                    bool rim = !flat || t <= 0f || t >= 1f || i == 0 || i == xs.Count - 1;
                    V(new Vector3(xs[i], q.y, q.x), new Vector3(0f, nq.y, nq.x), rim ? 1f : 0f, new Vector2(xs[i], k * 0.13f + t * len));
                }
            for (int j = 0; j + 1 < ts.Count; j++)
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    int s = start + j * xs.Count + i;
                    Quad(s, s + 1, s + 1 + xs.Count, s + xs.Count);
                }
            // Bevel between side and cap.
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 ca = capRim[k], cb = capRim[(k + 1) % c];
                Vector3 cn = new Vector3(s, 0f, 0f);
                int p0 = V(new Vector3(s * (hw - bx), a.y, a.x), new Vector3(0f, na.y, na.x), 1f, cn);
                int p1 = V(new Vector3(s * (hw - bx), b.y, b.x), new Vector3(0f, nb.y, nb.x), 1f, cn);
                int p2 = V(new Vector3(s * hw, cb.y, cb.x), cn, 1f, cn);
                int p3 = V(new Vector3(s * hw, ca.y, ca.x), cn, 1f, cn);
                Quad(p0, p1, p2, p3);
                Vector2 ia = capIn[k], ib = capIn[(k + 1) % c];
                int q0 = V(new Vector3(s * hw, ca.y, ca.x), cn, 1f, cn), q1 = V(new Vector3(s * hw, cb.y, cb.x), cn, 1f, cn);
                int q2 = V(new Vector3(s * hw, ib.y, ib.x), cn, 0f, cn), q3 = V(new Vector3(s * hw, ia.y, ia.x), cn, 0f, cn);
                Quad(q0, q1, q2, q3);
            }
        }
        for (int s = -1; s <= 1; s += 2)
        {
            int start = v.Count;
            Vector3 cn = new Vector3(s, 0f, 0f);
            foreach (Vector2 q in capIn) V(new Vector3(s * hw, q.y, q.x), cn, 0f, cn);
            if (star)
            {
                int ci = V(new Vector3(s * hw, mid.y, mid.x), cn, 0f, cn);
                for (int i = 0; i < c; i++) Tri(ci, start + i, start + (i + 1) % c);
                continue;
            }
            for (int i = 0; i < ears.Count; i += 3) Tri(start + ears[i], start + ears[i + 1], start + ears[i + 2]);
        }
        return this;
    }

    static List<int> Triangulate(List<Vector2> p)
    {
        List<int> r = new List<int>(), idx = new List<int>();
        for (int i = 0; i < p.Count; i++)
            if ((p[i] - p[(i + p.Count - 1) % p.Count]).sqrMagnitude > 1e-7f) idx.Add(i);
        float Cr(Vector2 a, Vector2 b, Vector2 q) { return ((b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x)) * 1000f; }
        int guard = 4000;
        while (idx.Count > 3 && guard-- > 0)
        {
            bool cut = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                float cr = Cr(p[ia], p[ib], p[ic]);
                if (cr < -1e-4f) continue;
                bool ok = true;
                if (cr > 1e-4f)
                    foreach (int q in idx)
                    {
                        if (q == ia || q == ib || q == ic) continue;
                        if (Cr(p[ia], p[ib], p[q]) > 1e-4f && Cr(p[ib], p[ic], p[q]) > 1e-4f && Cr(p[ic], p[ia], p[q]) > 1e-4f) { ok = false; break; }
                    }
                if (!ok) continue;
                r.Add(ia); r.Add(ib); r.Add(ic);
                idx.RemoveAt(i);
                cut = true;
                break;
            }
            if (!cut) break;
        }
        if (idx.Count != 3) return null;
        r.AddRange(idx);
        return r;
    }

    // ---------- lathe about X. Profile points are (x, radius), listed left to right ----------
    public Geo Lathe(int seg, float bevel, params Vector2[] prof)
    {
        NewShape();
        List<Vector2> pts = new List<Vector2> { prof[0] };
        List<bool> soft = new List<bool>(); // soft[k]: segment k is a chamfer
        for (int i = 1; i < prof.Length; i++)
        {
            if (i < prof.Length - 1)
            {
                float cut = Mathf.Min(bevel, Mathf.Min((prof[i] - prof[i - 1]).magnitude, (prof[i + 1] - prof[i]).magnitude) * 0.35f);
                pts.Add(prof[i] + (prof[i - 1] - prof[i]).normalized * cut); soft.Add(false);
                pts.Add(prof[i] + (prof[i + 1] - prof[i]).normalized * cut); soft.Add(true);
            }
            else { pts.Add(prof[i]); soft.Add(false); }
        }
        Vector2 N(int k) { Vector2 e = (pts[k + 1] - pts[k]).normalized; return new Vector2(-e.y, e.x); }
        for (int k = 0; k + 1 < pts.Count; k++)
        {
            if ((pts[k + 1] - pts[k]).sqrMagnitude < 1e-10f) continue;
            Vector2 na = soft[k] ? N(k - 1) : N(k), nb = soft[k] ? N(k + 1) : N(k);
            float len = (pts[k + 1] - pts[k]).magnitude;
            float[] ts = soft[k] || len < 0.05f ? new[] { 0f, 1f } : new[] { 0f, 0.012f / len, 1f - 0.012f / len, 1f };
            int start = v.Count;
            for (int j = 0; j < ts.Length; j++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    Vector2 q = Vector2.Lerp(pts[k], pts[k + 1], ts[j]), nq = Vector2.Lerp(na, nb, ts[j]).normalized;
                    Vector3 rad = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                    Vector3 nr = rad * nq.y + Vector3.right * nq.x;
                    Vector2 t = Mathf.Abs(nq.x) > 0.7f ? new Vector2(rad.z, rad.y) * q.y : new Vector2(q.x, a * Mathf.Max(pts[k].y, 0.05f));
                    bool rim = soft[k] || j == 0 || j == ts.Length - 1;
                    V(rad * q.y + Vector3.right * q.x, nr, rim && len > 0.02f ? 1f : 0.3f, t);
                }
            int w = seg + 1;
            for (int j = 0; j + 1 < ts.Length; j++)
                for (int i = 0; i < seg; i++)
                {
                    int s = start + j * w + i;
                    Quad(s, s + 1, s + 1 + w, s + w);
                }
        }
        return this;
    }

    /// <summary>Solid cylinder along X.</summary>
    public Geo Cyl(float radius, float length, int seg = 24, float bevel = 0.008f)
    {
        float h = length * 0.5f;
        return Lathe(seg, bevel, new Vector2(-h, 0f), new Vector2(-h, radius), new Vector2(h, radius), new Vector2(h, 0f));
    }

    /// <summary>Bolt head pointing along the given direction (ignores At rotation).</summary>
    public Geo Bolt(Vector3 p, Vector3 dir, float r = 0.014f)
    {
        Matrix4x4 keep = mx;
        mx = keep * Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.right, dir), Vector3.one);
        Lathe(6, 0.002f, new Vector2(-0.002f, r * 1.5f), new Vector2(0.002f, r * 1.5f), new Vector2(0.002f, r), new Vector2(r * 0.8f, r), new Vector2(r * 0.8f, 0f));
        mx = keep;
        return this;
    }

    /// <summary>Evenly spaced bolts from a to b.</summary>
    public Geo Bolts(Vector3 a, Vector3 b, int count, Vector3 dir, float r = 0.014f)
    {
        for (int i = 0; i < count; i++) Bolt(Vector3.Lerp(a, b, count > 1 ? (float)i / (count - 1) : 0.5f), dir, r);
        return this;
    }

    // ---------- tube along a smoothed path ----------
    public Geo Tube(float radius, int seg, bool smooth, params Vector3[] path)
    {
        NewShape();
        List<Vector3> p = new List<Vector3>();
        if (!smooth || path.Length < 3) p.AddRange(path);
        else
            for (int i = 0; i + 1 < path.Length; i++)
            {
                Vector3 p0 = path[Mathf.Max(0, i - 1)], p1 = path[i], p2 = path[i + 1], p3 = path[Mathf.Min(path.Length - 1, i + 2)];
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 6f;
                    p.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t));
                }
                if (i + 2 == path.Length) p.Add(p2);
            }
        Vector3 fwd = (p[1] - p[0]).normalized;
        Vector3 side = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        int start = v.Count;
        float dist = 0f;
        for (int i = 0; i < p.Count; i++)
        {
            Vector3 d = i == 0 ? p[1] - p[0] : (i == p.Count - 1 ? p[i] - p[i - 1] : p[i + 1] - p[i - 1]);
            d.Normalize();
            side = Vector3.ProjectOnPlane(side, d).normalized;
            Vector3 up = Vector3.Cross(d, side);
            if (i > 0) dist += (p[i] - p[i - 1]).magnitude;
            for (int k = 0; k <= seg; k++)
            {
                float a = k * Mathf.PI * 2f / seg;
                Vector3 r = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                V(p[i] + r * radius, r, 0.15f, new Vector2(dist, a * radius));
            }
        }
        for (int i = 0; i + 1 < p.Count; i++)
            for (int k = 0; k < seg; k++)
            {
                int s = start + i * (seg + 1) + k;
                Quad(s, s + 1, s + seg + 2, s + seg + 1);
            }
        for (int e = 0; e < 2; e++)
        {
            int ring = e == 0 ? start : start + (p.Count - 1) * (seg + 1);
            Vector3 cn = e == 0 ? (p[0] - p[1]).normalized : (p[p.Count - 1] - p[p.Count - 2]).normalized;
            Vector3 c = e == 0 ? p[0] : p[p.Count - 1];
            int ci = V(c, cn, 0f, Vector2.zero);
            int first = v.Count;
            for (int k = 0; k <= seg; k++)
            {
                float a = k * Mathf.PI * 2f / seg;
                v.Add(v[ring + k]); n.Add(n[ci]); uv.Add(uv[ring + k]); col.Add(Color.white);
            }
            for (int k = 0; k < seg; k++) Tri(ci, first + k, first + k + 1);
        }
        return this;
    }

    // ---------- loft ----------
    /// <summary>Smooth body drawn through cross-sections along Z. Each section is (z, half width, lowest y, highest y);
    /// square = 2 gives an ellipse, higher values a boxier shape with round corners.</summary>
    public Geo Loft(int seg, float square, params Vector4[] sec)
    {
        NewShape();
        List<Vector4> p = new List<Vector4>();
        for (int i = 0; i + 1 < sec.Length; i++)
        {
            Vector4 p0 = sec[Mathf.Max(0, i - 1)], p1 = sec[i], p2 = sec[i + 1], p3 = sec[Mathf.Min(sec.Length - 1, i + 2)];
            for (int k = 0; k < 5; k++)
            {
                float t = k / 5f;
                Vector4 q = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);
                q.y = Mathf.Max(0.001f, q.y);
                if (q.w < q.z + 0.002f) q.w = q.z + 0.002f;
                p.Add(q);
            }
        }
        p.Add(sec[sec.Length - 1]);
        int rows = p.Count, start = v.Count;
        Vector3[,] g = new Vector3[rows, seg + 1];
        for (int i = 0; i < rows; i++)
            for (int k = 0; k <= seg; k++)
            {
                float a = k * Mathf.PI * 2f / seg, c = Mathf.Cos(a), s = Mathf.Sin(a);
                g[i, k] = new Vector3(p[i].y * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / square),
                    (p[i].z + p[i].w) * 0.5f + (p[i].w - p[i].z) * 0.5f * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 2f / square), p[i].x);
            }
        for (int i = 0; i < rows; i++)
            for (int k = 0; k <= seg; k++)
            {
                Vector3 around = g[i, (k + 1) % seg] - g[i, (k + seg - 1) % seg], along = g[Mathf.Min(rows - 1, i + 1), k] - g[Mathf.Max(0, i - 1), k];
                Vector3 nr = Vector3.Cross(around, along).normalized;
                Vector3 mid = new Vector3(0f, (p[i].z + p[i].w) * 0.5f, p[i].x);
                if (Vector3.Dot(nr, g[i, k] - mid) < 0f) nr = -nr;
                V(g[i, k], nr, 0.05f, nr);
            }
        for (int i = 0; i + 1 < rows; i++)
            for (int k = 0; k < seg; k++)
            {
                int s = start + i * (seg + 1) + k;
                Quad(s, s + 1, s + seg + 2, s + seg + 1);
            }
        for (int e = 0; e < 2; e++)
        {
            int row = e == 0 ? 0 : rows - 1, first = v.Count;
            Vector3 cn = new Vector3(0f, 0f, (e == 0 ? -1f : 1f) * Mathf.Sign(p[rows - 1].x - p[0].x));
            V(new Vector3(0f, (p[row].z + p[row].w) * 0.5f, p[row].x), cn, 0f, cn);
            for (int k = 0; k <= seg; k++) V(g[row, k], cn, 0.3f, cn);
            for (int k = 0; k < seg; k++) Tri(first, first + 1 + k, first + 2 + k);
        }
        return this;
    }

    // ---------- output ----------
    public Mesh Build(string name)
    {
        Mesh m = new Mesh { name = name };
        if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(col);
        m.subMeshCount = subs.Count;
        for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
        m.RecalculateBounds();
        Store(m);
        return m;
    }

    public GameObject Emit(Transform parent, string name, Vector3 pos = default(Vector3), Vector3 euler = default(Vector3))
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.AddComponent<MeshFilter>().sharedMesh = Build(name);
        go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
        return go;
    }
}
#endif

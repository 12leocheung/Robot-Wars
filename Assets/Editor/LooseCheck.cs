#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Finds pieces of a model that hang in the air: groups of triangles that touch nothing else of the same model.</summary>
public static class LooseCheck
{
    public static string House()
    {
        StringBuilder sb = new StringBuilder();
        foreach (HouseRobot h in Object.FindObjectsByType<HouseRobot>(FindObjectsInactive.Exclude)) sb.Append(Check(h.transform, 0.006f));
        GameObject tyre = GameObject.Find("ArenaTyre");
        if (tyre != null) sb.Append(Check(tyre.transform, 0.006f));
        return sb.ToString();
    }

    public static string Robots()
    {
        StringBuilder sb = new StringBuilder();
        foreach (RobotFactory.RobotSpec s in RobotFactory.Specs())
            sb.Append(Check(AssetDatabase.LoadAssetAtPath<GameObject>(RobotBuilder.RobotDir + "/" + s.name + ".prefab").transform, 0.012f));
        return sb.ToString();
    }

    static int Root(int[] p, int x) { while (p[x] != x) { p[x] = p[p[x]]; x = p[x]; } return x; }

    public static string Check(Transform root, float gap)
    {
        List<Vector3> v = new List<Vector3>();
        List<int> t = new List<int>();
        List<string> from = new List<string>();
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            int start = v.Count;
            Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (Vector3 p in mf.sharedMesh.vertices) v.Add(m.MultiplyPoint3x4(p));
            Material[] mats = mf.GetComponent<Renderer>().sharedMaterials;
            for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
            {
                int[] tr = mf.sharedMesh.GetTriangles(s);
                foreach (int i in tr) t.Add(start + i);
                for (int q = 0; q < tr.Length / 3; q++) from.Add(mf.name + ":" + (s < mats.Length && mats[s] != null ? mats[s].name : "?"));
            }
        }
        // Corners in the same place belong together.
        Dictionary<Vector3Int, int> map = new Dictionary<Vector3Int, int>();
        int[] id = new int[v.Count];
        for (int i = 0; i < v.Count; i++)
        {
            Vector3Int k = Vector3Int.RoundToInt(v[i] * 5000f);
            if (!map.TryGetValue(k, out id[i])) map[k] = id[i] = map.Count;
        }
        int[] up = new int[map.Count];
        for (int i = 0; i < up.Length; i++) up[i] = i;
        for (int i = 0; i < t.Count; i += 3) { up[Root(up, id[t[i + 1]])] = Root(up, id[t[i]]); up[Root(up, id[t[i + 2]])] = Root(up, id[t[i]]); }
        Dictionary<int, int> index = new Dictionary<int, int>();
        List<List<int>> piece = new List<List<int>>();
        Bounds[] tb = new Bounds[t.Count / 3];
        for (int i = 0; i < t.Count; i += 3)
        {
            int r = Root(up, id[t[i]]), k;
            if (!index.TryGetValue(r, out k)) { index[r] = k = piece.Count; piece.Add(new List<int>()); }
            piece[k].Add(i / 3);
            Bounds b = new Bounds(v[t[i]], Vector3.zero);
            b.Encapsulate(v[t[i + 1]]); b.Encapsulate(v[t[i + 2]]); b.Expand(gap);
            tb[i / 3] = b;
        }
        Bounds[] pb = new Bounds[piece.Count];
        for (int i = 0; i < pb.Length; i++) { pb[i] = tb[piece[i][0]]; foreach (int q in piece[i]) pb[i].Encapsulate(tb[q]); }
        int[] g = new int[piece.Count];
        for (int i = 0; i < g.Length; i++) g[i] = i;
        for (int i = 0; i < g.Length; i++)
            for (int j = i + 1; j < g.Length; j++)
                if (Root(g, i) != Root(g, j) && pb[i].Intersects(pb[j]) && Touch(piece[i], piece[j], tb, pb[j])) g[Root(g, i)] = Root(g, j);
        Dictionary<int, List<int>> groups = new Dictionary<int, List<int>>();
        for (int i = 0; i < g.Length; i++) { int r = Root(g, i); if (!groups.ContainsKey(r)) groups[r] = new List<int>(); groups[r].Add(i); }
        int most = 0, main = -1;
        foreach (KeyValuePair<int, List<int>> kv in groups) if (kv.Value.Count > most) { most = kv.Value.Count; main = kv.Key; }
        StringBuilder sb = new StringBuilder("== " + root.name + ": " + piece.Count + " pieces, " + (groups.Count - 1) + " loose\n");
        foreach (KeyValuePair<int, List<int>> kv in groups)
        {
            if (kv.Key == main) continue;
            Bounds b = pb[kv.Value[0]];
            foreach (int i in kv.Value) b.Encapsulate(pb[i]);
            sb.Append("   " + from[piece[kv.Value[0]][0]] + " at " + b.center.ToString("F3") + " size " + b.size.ToString("F3") + "\n");
        }
        return sb.ToString();
    }

    static bool Touch(List<int> a, List<int> b, Bounds[] tb, Bounds bb)
    {
        foreach (int i in a) if (tb[i].Intersects(bb)) foreach (int j in b) if (tb[i].Intersects(tb[j])) return true;
        return false;
    }
}
#endif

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
            if (r == null || r.name == "Lid" || r.name == "Puncture" || !r.transform.IsChildOf(transform)) continue;
            if (weaponRoot != null && r.transform.IsChildOf(weaponRoot)) continue;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            float d = (r.bounds.ClosestPoint(worldHit) - worldHit).sqrMagnitude;
            if (d < best) { best = d; target = r; }
        }
        return target;
    }

    private const int MaxPunctures = 14;
    private readonly List<GameObject> punctures = new List<GameObject>();

    /// <summary>A stabbing weapon leaves a dark hole with metal petals bent back around it.</summary>
    public void Puncture(Vector3 worldHit, Vector3 dir, float radius)
    {
        MeshRenderer target = NearestPart(worldHit);
        if (target == null) return;
        Vector3 inward = dir.sqrMagnitude > 0.001f ? dir.normalized : -transform.up;
        // Find the skin of the part: the vertex nearest to the hit that faces the blow.
        Mesh skin = target.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] sv = skin.vertices, sn = skin.normals;
        Vector3 hit = target.transform.InverseTransformPoint(worldHit), blow = target.transform.InverseTransformDirection(inward);
        float best = float.MaxValue;
        Vector3 normal = -blow;
        Vector3 at = hit;
        for (int i = 0; i < sv.Length; i++)
        {
            float d = (sv[i] - hit).sqrMagnitude + (Vector3.Dot(sn[i], blow) > -0.2f ? 1f : 0f);
            if (d < best) { best = d; normal = sn[i]; at = sv[i]; }
        }
        at = hit - normal * Vector3.Dot(hit - at, normal); // keep the place that was struck, on the surface

        const int n = 9;
        Vector3[] v = new Vector3[n * 6];
        Color[] c = new Color[v.Length];
        Vector3[] nr = new Vector3[v.Length];
        int[] t = new int[n * 12];
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n, am = (a0 + a1) * 0.5f;
            Vector3 p0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius, p1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;
            Vector3 tip = new Vector3(Mathf.Cos(am), Mathf.Sin(am), 0f) * radius * Random.Range(1.25f, 1.7f) + Vector3.forward * radius * Random.Range(0.25f, 0.6f);
            int b = i * 6;
            v[b] = Vector3.zero; v[b + 1] = p0; v[b + 2] = p1; v[b + 3] = p0; v[b + 4] = tip; v[b + 5] = p1;
            for (int q = 0; q < 6; q++)
            {
                nr[b + q] = Vector3.forward;
                // Red low = bare torn metal, blue low = burnt black (see WornMetal.shader).
                c[b + q] = q < 3 ? new Color(1f, 0f, 0f, 1f) : new Color(0f, 1f, 1f, 1f);
            }
            int[] tri = { b, b + 1, b + 2, b, b + 2, b + 1, b + 3, b + 4, b + 5, b + 3, b + 5, b + 4 };
            for (int q = 0; q < 12; q++) t[k++] = tri[q];
        }
        Mesh mesh = new Mesh { name = "Puncture", vertices = v, normals = nr, colors = c, uv = new Vector2[v.Length], triangles = t };
        GameObject go = new GameObject("Puncture");
        go.transform.SetParent(target.transform, false);
        go.transform.localPosition = at + normal * 0.004f;
        go.transform.localRotation = Quaternion.LookRotation(normal);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = target.sharedMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dentedMeshes[mr] = mesh; // freed with the robot
        punctures.RemoveAll(g => g == null);
        punctures.Add(go);
        if (punctures.Count > MaxPunctures) { Destroy(punctures[0]); punctures.RemoveAt(0); }
    }

    /// <summary>Bends the nearest body part inward at the hit point, making a permanent dent in its mesh.</summary>
    public void Dent(Vector3 worldHit, Vector3 dir, float strength)
    {
        MeshRenderer target = NearestPart(worldHit);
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

    /// <summary>Tears off the wheel nearest to the hit point if it is within reach.</summary>
    public bool RipWheelAt(Vector3 hitPoint, Vector3 dir, ArenaFX fx, float radius)
    {
        Transform best = null;
        float bestDist = radius * radius;
        foreach (Transform w in transform)
        {
            if (w == null || !w.name.StartsWith("Wheel_")) continue;
            float d = (w.position - hitPoint).sqrMagnitude;
            if (d <= bestDist)
            {
                bestDist = d;
                best = w;
            }
        }
        if (best == null) return false;
        Detach(best, hitPoint, dir, fx);
        return true;
    }

    /// <summary>Tears off one random wheel that is still attached.</summary>
    public bool RipRandomWheel(Vector3 dir, ArenaFX fx)
    {
        List<Transform> wheels = new List<Transform>();
        foreach (Transform w in transform)
        {
            if (w != null && w.name.StartsWith("Wheel_")) wheels.Add(w);
        }
        if (wheels.Count == 0) return false;
        Transform pick = wheels[Random.Range(0, wheels.Count)];
        Detach(pick, pick.position, dir, fx);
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

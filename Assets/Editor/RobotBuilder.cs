#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Builds the combat robot prefabs: welded chassis, visible internals, armour, wheels and weapons.</summary>
public static class RobotBuilder
{
    public const string MatDir = "Assets/Materials";
    public const string RobotDir = "Assets/Resources/Robots";
    /// <summary>Height of the floor under a resting robot, relative to the robot root.</summary>
    public const float Ground = -0.30f;

    // Unity does not save changes made to a PhysicsMaterial created with CreateAsset(), so write the asset file directly.
    public static PhysicsMaterial WritePhysicsMaterial(string path, string name, float dyn, float sta, float bounce, int fricCombine, int bounceCombine)
    {
        System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
        string yaml = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!134 &13400000\nPhysicsMaterial:\n"
            + "  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n"
            + "  m_Name: " + name + "\n  serializedVersion: 2\n"
            + "  m_DynamicFriction: " + dyn.ToString("0.###", ci) + "\n  m_StaticFriction: " + sta.ToString("0.###", ci) + "\n"
            + "  m_Bounciness: " + bounce.ToString("0.###", ci) + "\n  m_FrictionCombine: " + fricCombine + "\n  m_BounceCombine: " + bounceCombine + "\n";
        File.WriteAllText(path, yaml);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
    }

    /// <summary>One simple bevelled part. Meshes are built at real size, so the transform keeps a scale of 1.
    /// Sizes follow Unity's primitive conventions (a cylinder is 2 * scale.y tall).</summary>
    public static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default(Vector3), bool keepCollider = false)
    {
        GameObject go;
        if (type == PrimitiveType.Sphere)
        {
            go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }
        Geo g = new Geo().Mat(mat);
        if (type == PrimitiveType.Cube) g.Box(scale.x, scale.y, scale.z, Mathf.Clamp(Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z)) * 0.12f, 0.003f, 0.03f));
        else g.At(0f, 0f, 0f, 0f, 0f, 90f).Cyl(scale.x * 0.5f, scale.y * 2f, 32, 0.012f);
        go = g.Emit(parent, name, pos, euler);
        if (keepCollider)
        {
            if (type == PrimitiveType.Cube) go.AddComponent<BoxCollider>().size = scale;
            else { CapsuleCollider cc = go.AddComponent<CapsuleCollider>(); cc.radius = scale.x * 0.5f; cc.height = scale.y * 2f; }
        }
        return go;
    }

    // Shared state for the robot being built.
    class Ctx
    {
        public RobotFactory.RobotSpec sp;
        public Transform t;
        public GameObject root;
        public Material paint, second, accent, glow, steel, black, bright, alu, rubber, pvcRed, pvcBlack, cell, pcb, copper, hazard, lexan, print, white, xt;
        public List<Transform> parts = new List<Transform>(), panels = new List<Transform>();
        public PhysicsMaterial hull;
        public float W, H, L, top, bot, half, z0, z1; // z0 / z1: rear and front of the main hull
        public float wheelF, wheelR;                   // foremost and rearmost axle
        public float[] axles;                          // every axle, front to rear
        public List<Vector3> skids = new List<Vector3>();
        public bool Track { get { return sp.wheel.tyre == RobotFactory.Tyre.Track; } }
    }

    static readonly Vector3 Up = Vector3.up, Fwd = Vector3.forward, Back = Vector3.back, Rt = Vector3.right, Lf = Vector3.left;
    static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
    static Vector2 P(float z, float y) { return new Vector2(z, y); }

    public static string BuildRobotPrefab(RobotFactory.RobotSpec sp)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshes")) AssetDatabase.CreateFolder("Assets", "Meshes");
        if (!AssetDatabase.IsValidFolder("Assets/Meshes/Robots")) AssetDatabase.CreateFolder("Assets/Meshes", "Robots");
        Geo.BeginBank("Assets/Meshes/Robots/" + sp.name + ".asset");

        Ctx c = new Ctx { sp = sp };
        c.paint = SurfaceLibrary.Paint(sp.name + "_Primary", sp.p);
        c.second = SurfaceLibrary.Paint(sp.name + "_Secondary", sp.s);
        c.accent = SurfaceLibrary.Paint(sp.name + "_Accent", sp.a);
        c.glow = SurfaceLibrary.Glow(sp.name + "_Glow", sp.a, 5f);
        c.steel = SurfaceLibrary.Steel("SteelRaw", 0.40f, 0.52f);
        c.black = SurfaceLibrary.Steel("SteelDark", 0.12f, 0.5f);
        c.bright = SurfaceLibrary.Steel("SteelBright", 0.62f, 0.74f);
        c.alu = SurfaceLibrary.Steel("Aluminium", 0.72f, 0.6f);
        c.rubber = SurfaceLibrary.Rubber();
        c.pvcRed = SurfaceLibrary.Plastic("CableRed", new Color(0.5f, 0.02f, 0.02f));
        c.pvcBlack = SurfaceLibrary.Plastic("CableBlack", new Color(0.02f, 0.02f, 0.02f));
        c.cell = SurfaceLibrary.Plastic("BatteryWrap", new Color(0.03f, 0.13f, 0.42f), 0.7f);
        c.pcb = SurfaceLibrary.Plastic("CircuitBoard", new Color(0.02f, 0.16f, 0.07f), 0.6f);
        c.copper = SurfaceLibrary.Make("Copper", new Color(0.72f, 0.33f, 0.16f), new SurfaceLibrary.Look { metallic = 1f, smooth = 0.6f, edge = 0f, grime = 0.4f });
        c.hazard = SurfaceLibrary.Hazard("HazardStripe", 0.11f);
        c.lexan = SurfaceLibrary.Glass("Polycarbonate", new Color(0.55f, 0.62f, 0.66f, 0.03f), 0.93f);
        c.print = SurfaceLibrary.Printed();
        c.white = SurfaceLibrary.Plastic("NylonWhite", new Color(0.78f, 0.78f, 0.75f), 0.45f);
        c.xt = SurfaceLibrary.Plastic("ConnectorYellow", new Color(0.85f, 0.56f, 0.02f), 0.5f);
        // Bare steel hull that scrapes when a wheel is lost or the robot is on its back.
        c.hull = PhysMat("RobotHull", 0.22f, 0.26f, 0.12f, PhysicsMaterialCombine.Average);

        c.W = sp.bodyW; c.H = sp.bodyH; c.L = sp.bodyL;
        c.top = c.H * 0.5f; c.bot = -0.235f; c.half = c.L * 0.5f;
        c.z0 = -c.half;
        switch (sp.type)
        {
            case WeaponType.HorizontalBar: c.z1 = 0.24f; break;
            case WeaponType.VerticalDisc: c.z1 = c.half - 0.10f; break;
            case WeaponType.Drum: c.z1 = c.half - 0.12f; break;
            case WeaponType.Hammer: c.z1 = c.half - 0.28f; break;
            default: c.z1 = c.half - 0.45f; break;
        }
        c.wheelR = c.z0 + sp.wheelR * 0.85f;
        c.wheelF = sp.type == WeaponType.HorizontalBar ? 0.17f : Mathf.Min(c.z1 - 0.02f, c.half - sp.wheelR * 0.9f);
        if (sp.wheels == 2) c.wheelF = c.wheelR;
        c.axles = sp.wheels == 2 ? new[] { c.wheelR } : (sp.wheels == 6 ? new[] { c.wheelF, (c.wheelF + c.wheelR) * 0.5f, c.wheelR } : new[] { c.wheelF, c.wheelR });

        c.root = new GameObject(sp.name);
        c.t = c.root.transform;
        RobotConfig cfg = AddConfig(c);
        Rigidbody rb = c.root.AddComponent<Rigidbody>();
        rb.mass = sp.mass;
        rb.linearDamping = 0.02f;
        rb.angularDamping = 0.25f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.maxAngularVelocity = 25f;

        BoxCollider box = c.root.AddComponent<BoxCollider>();
        box.center = V(0f, (c.top + c.bot) * 0.5f, (c.z0 + c.z1) * 0.5f);
        box.size = V(c.W, c.top - c.bot, c.z1 - c.z0);
        box.sharedMaterial = c.hull;

        RobotDamageVisual dv = c.root.AddComponent<RobotDamageVisual>();
        c.root.AddComponent<RobotHealth>();
        c.root.AddComponent<RobotController>().inputEnabled = true;

        BuildHull(c);
        BuildInternals(c);
        BuildDriveTrain(c);
        BuildWeaponPower(c);
        BuildArmour(c);
        BuildFront(c, cfg);
        for (int i = 0; i < c.axles.Length; i++)
        {
            string row = i == c.axles.Length - 1 ? "R" : (i == 0 ? "F" : "M");
            AddWheel(c, "Wheel_" + row + "L", -1f, c.axles[i]);
            AddWheel(c, "Wheel_" + row + "R", 1f, c.axles[i]);
        }
        if (c.Track) BuildTracks(c);
        BuildGuards(c);
        BuildShell(c);
        cfg.skids = c.skids.ToArray();
        dv.panels = c.panels.ToArray();
        dv.parts = c.parts.ToArray();

        BuildWeapon(c, cfg, rb);

        string path = RobotDir + "/" + sp.name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(c.root, path);
        Object.DestroyImmediate(c.root);
        return path;
    }

    static PhysicsMaterial PhysMat(string name, float dyn, float sta, float bounce, PhysicsMaterialCombine combine)
    {
        string path = MatDir + "/" + name + ".physicMaterial";
        PhysicsMaterial pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
        if (pm == null || Mathf.Abs(pm.dynamicFriction - dyn) > 0.001f || pm.frictionCombine != combine)
            pm = WritePhysicsMaterial(path, name, dyn, sta, bounce, (int)combine, (int)PhysicsMaterialCombine.Average);
        return pm;
    }

    static RobotConfig AddConfig(Ctx c)
    {
        RobotFactory.RobotSpec sp = c.sp;
        RobotConfig cfg = c.root.AddComponent<RobotConfig>();
        cfg.robotName = sp.name; cfg.weaponName = sp.weaponName; cfg.weaponType = sp.type;
        cfg.maxHealth = sp.health; cfg.driveSpeed = sp.driveSpeed; cfg.driveAccel = sp.driveAccel; cfg.turnSpeed = sp.turnSpeed;
        cfg.mass = sp.mass; cfg.bodyWidth = c.W; cfg.bodyLength = c.L;
        cfg.weaponDamage = sp.damage; cfg.weaponSpinSpeed = sp.spin; cfg.weaponTorque = sp.torque;
        cfg.attackTime = sp.attack; cfg.returnTime = sp.ret;
        cfg.primaryColor = sp.p; cfg.accentColor = sp.a;
        cfg.wheelRadius = sp.wheelR;
        RobotFactory.WheelSpec w = sp.wheel;
        cfg.wheelName = w.name; cfg.wheelNote = w.note; cfg.wheelWidth = WheelW(c);
        cfg.tyreGrip = w.grip; cfg.tyreSlideGrip = w.slide; cfg.tyreStiffness = w.stiff; cfg.tyreSquash = w.squash; cfg.tyreDamping = w.damping;
        cfg.wheelInertia = w.inertia; cfg.wheelMass = w.mass; cfg.cutWear = w.cut; cfg.bluntWear = w.blunt;
        cfg.metalWheels = w.tyre == RobotFactory.Tyre.Spiked;
        // Batteries and motors sit on the floor plate, between the axles.
        cfg.centerOfMass = V(0f, -0.09f, sp.wheels == 2 ? Mathf.Lerp(c.wheelR, c.z1, 0.3f) : (c.wheelF + c.wheelR) * 0.5f);
        cfg.tracked = c.Track;
        cfg.wheelCount = c.Track ? "TRACKS" : sp.wheels + (sp.guard == RobotFactory.Guard.Pod ? " INTERNAL WHEELS" : " WHEELS");
        cfg.build = sp.build;
        return cfg;
    }

    // ------------------------------------------------------------------ hull

    static void BuildHull(Ctx c)
    {
        float W = c.W, top = c.top, bot = c.bot, z0 = c.z0, z1 = c.z1, mid = (z0 + z1) * 0.5f, len = z1 - z0;
        Geo g = new Geo();
        // Floor plate and welded side plates.
        g.Mat(c.steel).At(0f, bot + 0.01f, mid).Box(W - 0.02f, 0.018f, len - 0.02f, 0.004f);
        Vector2[] side = SideProfile(c);
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(c.paint).At(s * (W * 0.5f - 0.02f), 0f, 0f).Prism(0.04f, 0.008f, side);
            // Deck edge strips with a bolt line.
            float x = s * (W * 0.5f - 0.075f);
            g.Mat(c.paint).At(x, top - 0.008f, mid - 0.02f).Box(0.13f, 0.018f, len - 0.22f, 0.005f);
            g.Mat(c.black).At(0f, 0f, 0f).Bolts(V(s * (W * 0.5f - 0.035f), top + 0.001f, z0 + 0.18f), V(s * (W * 0.5f - 0.035f), top + 0.001f, z1 - 0.18f), 7, Up, 0.011f);
            // Axle bearing blocks.
            foreach (float az in c.axles)
            {
                g.Mat(c.alu).At(s * (W * 0.5f + 0.012f), c.sp.wheelR + Ground, az).Box(0.03f, 0.13f, 0.13f, 0.008f, false);
                g.Mat(c.black).At(0f, 0f, 0f);
                for (int k = 0; k < 4; k++) g.Bolt(V(s * (W * 0.5f + 0.027f), c.sp.wheelR + Ground + (k < 2 ? 0.045f : -0.045f), az + (k % 2 == 0 ? 0.045f : -0.045f)), Rt * s, 0.009f);
            }
        }
        // Bulkheads and cross members.
        float bh = top - bot - 0.04f, by = (top + bot) * 0.5f - 0.005f;
        g.Mat(c.paint).At(0f, by, z0 + 0.03f).Box(W - 0.09f, bh, 0.035f, 0.007f);
        g.At(0f, by, z1 - 0.03f).Box(W - 0.09f, bh, 0.035f, 0.007f);
        g.Mat(c.steel).At(0f, bot + 0.05f, mid).Box(W - 0.09f, 0.05f, 0.04f, 0.005f, false);
        // Front and rear deck plates. The bay between them stays open under a clear lid.
        g.Mat(c.second).At(0f, top - 0.004f, z1 - 0.15f).Box(W - 0.14f, 0.02f, 0.27f, 0.005f);
        g.At(0f, top - 0.004f, z0 + 0.10f).Box(W - 0.14f, 0.02f, 0.13f, 0.005f);
        g.Mat(c.steel).At(0f, top - 0.02f, mid - 0.06f).Box(W - 0.16f, 0.022f, 0.035f, 0.004f, false);
        g.Mat(c.black).At(0f, 0f, 0f);
        for (int s = -1; s <= 1; s += 2)
        {
            g.Bolts(V(s * W * 0.40f, top + 0.006f, z1 - 0.26f), V(s * W * 0.40f, top + 0.006f, z1 - 0.05f), 3, Up, 0.012f);
            g.Bolts(V(s * W * 0.36f, by + bh * 0.3f, z0 + 0.012f), V(s * W * 0.36f, by - bh * 0.3f, z0 + 0.012f), 3, Back, 0.012f);
        }
        // Power cables: packs to speed controllers, and speed controllers back to the motors.
        float batZ = BatteryZ(c), engZ = EngineZ(c), pcbZ = BoardZ(c), by0 = c.bot + 0.116f, rail = Mathf.Min(W * 0.5f - 0.1f, 0.42f);
        for (int s = -1; s <= 1; s += 2)
            for (int k = 0; k < 2; k++)
            {
                float lug = s * 0.105f + (k == 0 ? -0.061f : -0.024f), lugM = s * 0.105f + (k == 0 ? 0.024f : 0.061f);
                g.Mat(k == 0 ? c.pvcBlack : c.pvcRed).At(0f, 0f, 0f);
                float edge = s * (0.212f + k * 0.017f);
                g.Tube(0.0072f, 7, true, V(s * (0.094f + k * 0.012f), c.bot + 0.183f, batZ - 0.066f), V(s * (0.12f + k * 0.012f), c.bot + 0.19f, batZ + 0.04f), V(edge, by0 + 0.03f, batZ + 0.16f), V(edge, by0 + 0.005f, pcbZ), V(edge, by0 + 0.01f, pcbZ + 0.1f), V(lug, by0 + 0.012f, pcbZ + 0.14f), V(lug, by0, pcbZ + 0.1f));
                float mx = s * (W * 0.215f - 0.1f), run = s * (rail - k * 0.018f), z = engZ + (k == 0 ? -0.024f : 0.024f);
                g.Tube(0.0078f, 7, true, V(lugM, by0, pcbZ + 0.1f), V(lugM + s * 0.02f, by0 + 0.03f, pcbZ + 0.15f), V(run, by0 + 0.06f, pcbZ + 0.07f), V(run, by0 + 0.06f, batZ + 0.02f), V(run, by0 + 0.05f, engZ + 0.2f), V(s * W * 0.215f, c.bot + 0.24f, engZ + 0.1f), V(mx, c.bot + 0.245f, z + 0.03f), V(mx, c.bot + 0.213f, z));
            }
        // Radio antenna.
        g.Mat(c.pvcBlack).Tube(0.004f, 5, false, V(W * 0.34f, top, z0 + 0.1f), V(W * 0.35f, top + 0.24f, z0 + 0.06f));
        GameObject chassis = g.Emit(c.t, "Chassis");

        // Clear polycarbonate lid over the electronics.
        float lidZ0 = z0 + 0.17f, lidZ1 = z1 - 0.29f;
        Geo lid = new Geo().Mat(c.lexan).At(0f, 0f, 0f).Box(W - 0.27f, 0.008f, lidZ1 - lidZ0, 0.002f);
        GameObject lg = lid.Emit(chassis.transform, "Lid", V(0f, top - 0.002f, (lidZ0 + lidZ1) * 0.5f));
        lg.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static float EngineZ(Ctx c) { return c.z0 + 0.27f; }
    static float BatteryZ(Ctx c) { return Mathf.Lerp(c.z0 + 0.17f, c.z1 - 0.29f, 0.56f); }
    static float BoardZ(Ctx c) { return c.z1 - 0.36f; }

    /// <summary>Side plate outline; gives every robot its own silhouette.</summary>
    static Vector2[] SideProfile(Ctx c)
    {
        float t = c.top, b = c.bot, a = c.z0, f = c.z1;
        switch (c.sp.name)
        {
            case "Ripsaw": return new[] { P(a, b + 0.10f), P(a + 0.09f, b), P(f - 0.04f, b), P(f, b + 0.05f), P(f, 0.07f), P(f - 0.16f, t), P(a + 0.24f, t), P(a, t - 0.13f) };
            case "Tombstone": return new[] { P(a, b), P(f, b), P(f, t - 0.02f), P(f - 0.03f, t), P(a + 0.34f, t), P(a + 0.28f, t + 0.11f), P(a, t + 0.11f) };
            case "Tornado": return new[] { P(a, b), P(f, b), P(f, t), P(a, t) };
            case "Nightmare": return new[] { P(a, b + 0.06f), P(a + 0.06f, b), P(f - 0.12f, b), P(f, b + 0.12f), P(f, t + 0.02f), P(f - 0.12f, t + 0.12f), P(f - 0.38f, t + 0.12f), P(f - 0.5f, t), P(a + 0.1f, t), P(a, t - 0.1f) };
            case "Chaos": return new[] { P(a, b + 0.12f), P(a + 0.12f, b), P(f - 0.05f, b), P(f, b + 0.05f), P(f, t - 0.07f), P(f - 0.18f, t), P(a + 0.14f, t), P(a, t - 0.14f) };
            case "Dreadnought": return new[] { P(a, b + 0.04f), P(a + 0.04f, b), P(f, b), P(f, t - 0.03f), P(f - 0.05f, t), P(a + 0.08f, t), P(a, t - 0.08f) };
            default: return new[] { P(a, b + 0.08f), P(a + 0.08f, b), P(f, b), P(f, t - 0.02f), P(f - 0.04f, t), P(a + 0.14f, t), P(a, t - 0.12f) };
        }
    }

    // ------------------------------------------------------------------ internals

    /// <summary>Flat printed parts cut from the electronics sheet (pixels, y down).</summary>
    internal class Prints
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();

        public Prints Add(Vector3 at, Vector3 normal, Vector3 up, float w, float h, float px, float py, float pw, float ph)
        {
            Vector3 right = Vector3.Cross(up, -normal).normalized * w * 0.5f, u = up.normalized * h * 0.5f;
            int k = v.Count;
            v.Add(at - right - u); v.Add(at - right + u); v.Add(at + right + u); v.Add(at + right - u);
            for (int i = 0; i < 4; i++) n.Add(normal.normalized);
            float x0 = px / 2048f, x1 = (px + pw) / 2048f, y1 = 1f - py / 1024f, y0 = 1f - (py + ph) / 1024f;
            uv.Add(new Vector2(x0, y0)); uv.Add(new Vector2(x0, y1)); uv.Add(new Vector2(x1, y1)); uv.Add(new Vector2(x1, y0));
            t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            return this;
        }

        public void Emit(Transform parent, string name, Material m)
        {
            Mesh me = new Mesh { name = name };
            me.SetVertices(v); me.SetNormals(n); me.SetUVs(0, uv); me.SetTriangles(t, 0);
            me.RecalculateBounds(); me.RecalculateTangents();
            Geo.Store(me);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = me;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    /// <summary>Ring terminal crimped on a cable and bolted down.</summary>
    static void Lug(Ctx c, Geo g, Vector3 p, Material sleeve, Vector3 dir)
    {
        g.Mat(c.copper).At(p, Quaternion.identity).Box(0.022f, 0.004f, 0.022f, 0.001f, false);
        g.Mat(c.bright).At(0f, 0f, 0f).Bolt(p + Up * 0.002f, Up, 0.008f);
        g.Mat(sleeve).Tube(0.0085f, 7, false, p + dir * 0.012f + Up * 0.002f, p + dir * 0.04f + Up * 0.006f);
    }

    /// <summary>A 160 A brushed speed controller. The solid parts line up with the printed board.</summary>
    static void SpeedController(Ctx c, Geo g, Prints pr, float x)
    {
        const float S = 0.18f, k = S / 512f, y = 0.024f;
        Vector3 At(float px, float py, float h) { return V(x + (px - 256f) * k, y + h, (256f - py) * k); }
        g.Mat(c.alu).At(x, -0.034f, 0f).Box(S, 0.014f, S, 0.002f, false);
        for (int i = 0; i < 12; i++) g.At(x + (i - 5.5f) * S / 12f, -0.012f, 0f).Box(0.004f, 0.034f, S, 0.001f, false);
        for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) g.Mat(c.copper).At(x + sx * S * 0.472f, 0.012f, sz * S * 0.472f, 0f, 0f, 90f).Cyl(0.0035f, 0.022f, 6, 0.0005f);
        g.Mat(c.pcb).At(x, y - 0.0025f, 0f).Box(S, 0.004f, S, 0.0006f, false);
        pr.Add(V(x, y + 0.0004f, 0f), Up, Fwd, S, S, 0f, 0f, 512f, 512f);
        // Two rows of MOSFETs, each under a clamp bar.
        for (int row = 0; row < 2; row++)
        {
            float py = row == 0 ? 113f : 389f;
            for (int i = 0; i < 8; i++) g.Mat(c.pvcBlack).At(At(72f + i * 52f, py, 0.004f), Quaternion.identity).Box(40f * k, 0.007f, 34f * k, 0.0008f, false);
            g.Mat(c.alu).At(At(254f, py, 0.009f), Quaternion.identity).Box(S * 0.84f, 0.003f, 0.006f, 0.0006f, false);
        }
        // Processor and gate drivers.
        foreach (Vector4 q in new[] { new Vector4(206f, 212f, 96f, 96f), new Vector4(70f, 226f, 64f, 48f), new Vector4(376f, 226f, 64f, 48f) })
        {
            Vector3 p = At(q.x + q.z * 0.5f, q.y + q.w * 0.5f, 0.002f);
            g.Mat(c.pvcBlack).At(p, Quaternion.identity).Box(q.z * k, 0.004f, q.w * k, 0.0005f, false);
            pr.Add(p + Up * 0.0024f, Up, Fwd, q.z * k * 0.96f, q.w * k * 0.96f, q.x + 2f, q.y + 2f, q.z - 4f, q.w - 4f);
        }
        // Smoothing capacitors: sleeved cans with a bare top.
        foreach (float px in new[] { 62f, 126f, 386f, 450f })
        {
            g.Mat(c.cell).At(At(px, 466f, 0.017f), Quaternion.Euler(0f, 0f, 90f)).Cyl(0.0095f, 0.034f, 16, 0.0015f);
            g.Mat(c.alu).At(At(px, 466f, 0.0345f), Quaternion.Euler(0f, 0f, 90f)).Cyl(0.0075f, 0.002f, 14, 0.0004f);
        }
        // Power terminals with ring lugs.
        for (int i = 0; i < 4; i++) Lug(c, g, At(new[] { 82f, 188f, 324f, 430f }[i], 45f, 0.004f), i % 2 == 0 ? c.pvcBlack : c.pvcRed, Fwd);
        // Signal header and status light.
        g.Mat(c.pvcBlack).At(At(258f, 450f, 0.005f), Quaternion.identity).Box(0.036f, 0.01f, 0.01f, 0.0008f, false);
        g.Mat(c.glow).At(At(160f, 452f, 0.003f), Quaternion.identity).Box(0.006f, 0.005f, 0.004f, 0.0008f, false);
    }

    static void BuildInternals(Ctx c)
    {
        float W = c.W, bot = c.bot, side = Mathf.Min(0.37f, W * 0.5f - 0.17f);

        // ---- Two shrink-wrapped lithium packs in a foam-lined tray, strapped down. ----
        Geo b = new Geo();
        Prints bp = new Prints();
        b.Mat(c.alu).At(0f, -0.072f, 0f).Box(0.48f, 0.01f, 0.27f, 0.002f, false);
        for (int s = -1; s <= 1; s += 2)
        {
            b.Mat(c.alu).At(0f, -0.045f, s * 0.13f).Box(0.48f, 0.05f, 0.005f, 0.001f, false);
            b.Mat(c.alu).At(s * 0.238f, -0.045f, 0f).Box(0.005f, 0.05f, 0.27f, 0.001f, false);
            b.Mat(c.rubber).At(s * 0.115f, -0.062f, 0f).Box(0.216f, 0.012f, 0.24f, 0.003f, false);
            // Six cells show as soft ridges under the wrap.
            for (int k = 0; k < 6; k++) b.Mat(c.cell).At(s * 0.115f, -0.045f + k * 0.019f, 0f).Box(0.2f, 0.0205f, 0.215f, 0.007f, false);
            b.Mat(c.pvcBlack).At(s * 0.115f, 0.0f, -0.055f).Box(0.206f, 0.128f, 0.026f, 0.003f, false);
            b.Mat(c.alu).At(s * 0.115f + 0.04f, 0.0655f, -0.055f).Box(0.034f, 0.004f, 0.03f, 0.001f, false);
            bp.Add(V(s * 0.115f, 0.0610f, 0.034f), Up, Fwd, 0.186f, 0.093f, 1280f, 0f, 512f, 256f);
            bp.Add(V(s * 0.115f, 0.0f, 0.1082f), Fwd, Up, 0.18f, 0.09f, 1280f, 0f, 512f, 256f);
            // Main lead with its yellow connector, and the white balance plug.
            float x = s * 0.17f;
            b.Mat(c.pvcRed).At(0f, 0f, 0f).Tube(0.0065f, 6, true, V(x, 0.03f, -0.107f), V(x, 0.05f, -0.135f), V(x - s * 0.03f, 0.075f, -0.12f), V(x - s * 0.055f, 0.078f, -0.095f));
            b.Mat(c.pvcBlack).Tube(0.0065f, 6, true, V(x + s * 0.016f, 0.03f, -0.107f), V(x + s * 0.016f, 0.056f, -0.14f), V(x - s * 0.02f, 0.083f, -0.125f), V(x - s * 0.055f, 0.086f, -0.095f));
            b.Mat(c.xt).At(s * 0.1f, 0.082f, -0.082f).Box(0.026f, 0.017f, 0.034f, 0.003f, false);
            b.Mat(c.white).At(s * 0.045f, 0.069f, -0.092f).Box(0.024f, 0.009f, 0.013f, 0.001f, false);
            for (int k = 0; k < 7; k++) b.Mat(k == 0 ? c.pvcBlack : (k == 6 ? c.pvcRed : c.xt)).At(0f, 0f, 0f).Tube(0.0013f, 4, true, V(s * 0.045f + (k - 3) * 0.003f, 0.069f, -0.098f), V(s * 0.05f + (k - 3) * 0.004f, 0.06f, -0.122f), V(s * 0.06f + (k - 3) * 0.005f, 0.02f, -0.108f));
        }
        Transform bt = b.Emit(c.t, "Battery", V(0f, bot + 0.10f, BatteryZ(c))).transform;
        bp.Emit(bt, "BatteryLabels", c.print);
        c.parts.Add(bt);

        // ---- Twin permanent-magnet drive motors bolted to gearboxes. ----
        Geo e = new Geo();
        Prints ep = new Prints();
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * W * 0.215f;
            e.Mat(c.black).At(x, 0f, 0f).Cyl(0.084f, 0.17f, 36, 0.004f);
            // End bells, cooling slots at the brush end, tie bolts.
            e.Mat(c.alu).At(x + s * 0.091f, 0f, 0f).Cyl(0.087f, 0.014f, 36, 0.003f);
            e.Mat(c.alu).At(x - s * 0.1f, 0f, 0f).Cyl(0.087f, 0.032f, 36, 0.004f);
            for (int k = 0; k < 8; k++)
            {
                Quaternion q = Quaternion.Euler(k * 45f, 0f, 0f);
                e.Mat(c.pvcBlack).At(q * V(x - s * 0.1f, 0.086f, 0f), q).Box(0.018f, 0.004f, 0.036f, 0.001f, false);
            }
            for (int k = 0; k < 4; k++) { Quaternion q = Quaternion.Euler(45f + k * 90f, 0f, 0f); e.Mat(c.bright).At(q * V(x, 0.0865f, 0f), Quaternion.identity).Cyl(0.0032f, 0.2f, 6, 0.0005f); }
            e.Mat(c.copper).At(x - s * 0.119f, 0f, 0f).Cyl(0.03f, 0.012f, 24, 0.002f);
            // Brush terminals with heavy leads.
            for (int k = -1; k <= 1; k += 2)
            {
                e.Mat(c.copper).At(x - s * 0.1f, 0.098f, k * 0.024f).Box(0.014f, 0.02f, 0.006f, 0.001f, false);
e.Mat(k < 0 ? c.pvcBlack : c.pvcRed).At(x - s * 0.1f, 0.104f, k * 0.024f).Box(0.018f, 0.016f, 0.012f, 0.003f, false);
            }
            // Gearbox: ribbed casting, output shaft and coupling.
            e.Mat(c.alu).At(x + s * 0.128f, 0f, 0f).Box(0.058f, 0.176f, 0.176f, 0.012f, false);
            for (int k = -2; k <= 2; k++) e.At(x + s * 0.128f, 0.089f, k * 0.032f).Box(0.05f, 0.008f, 0.006f, 0.001f, false);
            e.Mat(c.black).At(0f, 0f, 0f);
            for (int k = 0; k < 8; k++) { Quaternion q = Quaternion.Euler(k * 45f + 22.5f, 0f, 0f); e.Bolt(V(x + s * 0.157f, 0f, 0f) + q * V(0f, 0.074f, 0f), Rt * s, 0.006f); }
            e.Mat(c.bright).At(x + s * 0.19f, 0f, 0f).Cyl(0.016f, 0.07f, 16, 0.002f);
            e.Mat(c.steel).At(x + s * 0.176f, 0f, 0f).Cyl(0.032f, 0.026f, 18, 0.003f);
            Quaternion tilt = Quaternion.Euler(38f, 0f, 0f);
            ep.Add(V(x, 0f, 0f) + tilt * V(0f, 0.0848f, 0f), tilt * Up, tilt * Back, 0.13f, 0.065f, 1280f, 256f, 512f, 256f);
        }
        Transform et = e.Emit(c.t, "Engine", V(0f, bot + 0.115f, EngineZ(c))).transform;
        ep.Emit(et, "MotorPlates", c.print);
        c.parts.Add(et);

        // ---- One speed controller for each side of the drive. ----
        Geo m = new Geo();
        Prints mp = new Prints();
        SpeedController(c, m, mp, -0.105f);
        SpeedController(c, m, mp, 0.105f);
        // Ribbon between the controllers.
        for (int k = 0; k < 6; k++) m.Mat(k == 0 ? c.pvcRed : c.white).At(0f, 0f, 0f).Tube(0.0014f, 4, true, V(-0.092f, 0.034f, -0.07f + k * 0.003f), V(-0.04f, 0.055f, -0.075f + k * 0.003f), V(0.04f, 0.055f, -0.075f + k * 0.003f), V(0.118f, 0.034f, -0.07f + k * 0.003f));
        Transform mt = m.Emit(c.t, "Motherboard", V(0f, bot + 0.085f, BoardZ(c))).transform;
        mp.Emit(mt, "Boards", c.print);
        c.parts.Add(mt);

        // ---- Right side: control board with the radio receiver stacked on it. ----
        Geo a = new Geo();
        Prints ap = new Prints();
        const float bw = 0.105f, bl = 0.14f;
        a.Mat(c.rubber).At(0f, -0.008f, 0f).Box(bw + 0.02f, 0.012f, bl + 0.02f, 0.004f, false);
        a.Mat(c.pcb).At(0f, 0.012f, 0f).Box(bw, 0.003f, bl, 0.0005f, false);
        ap.Add(V(0f, 0.0139f, 0f), Up, Rt, bl, bw, 512f, 0f, 512f, 384f);
        for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
        {
            a.Mat(c.copper).At(sx * bw * 0.45f, 0.005f, sz * bl * 0.46f, 0f, 0f, 90f).Cyl(0.003f, 0.013f, 6, 0.0005f);
            if (sz > 0) a.Mat(c.white).At(sx * 0.024f, 0.027f, 0.012f + 0.044f * 0.5f + 0.015f, 0f, 0f, 90f).Cyl(0.0028f, 0.026f, 6, 0.0005f);
        }
        a.Mat(c.pvcBlack).At(0f, 0.042f, 0.036f).Box(0.06f, 0.003f, 0.06f, 0.0005f, false);
        ap.Add(V(0f, 0.0439f, 0.036f), Up, Rt, 0.06f, 0.06f, 1024f, 0f, 256f, 256f);
        a.Mat(c.pvcBlack).At(-0.032f, 0.02f, -0.045f).Box(0.03f, 0.013f, 0.024f, 0.001f, false);
        a.Mat(c.glow).At(0.03f, 0.047f, 0.05f).Box(0.005f, 0.004f, 0.005f, 0.0008f, false);
        // Servo leads and the two receiver aerials.
        for (int k = 0; k < 5; k++) a.Mat(k % 3 == 0 ? c.pvcRed : (k % 3 == 1 ? c.pvcBlack : c.white)).At(0f, 0f, 0f).Tube(0.0016f, 4, true, V(-0.03f, 0.044f, 0.02f + k * 0.007f), V(-0.07f, 0.075f, 0.03f + k * 0.007f), V(-0.12f, 0.06f, 0.07f + k * 0.006f), V(-0.16f, -0.01f, 0.12f + k * 0.004f));
        for (int s = -1; s <= 1; s += 2) a.Mat(c.pvcBlack).At(0f, 0f, 0f).Tube(0.0014f, 4, true, V(0.028f, 0.045f, 0.036f), V(0.05f, 0.09f, 0.036f + s * 0.03f), V(0.055f, 0.16f, 0.036f + s * 0.07f));
        Transform at = a.Emit(c.t, "Radio", V(side, bot + 0.04f, BatteryZ(c))).transform;
        ap.Emit(at, "RadioBoards", c.print);
        c.parts.Add(at);

        // ---- Left side: main contactor, fuse and bus bars. ----
        Geo f = new Geo();
        f.Mat(c.pvcBlack).At(0f, 0.004f, 0f).Box(0.1f, 0.01f, 0.2f, 0.002f, false);
        f.Mat(c.steel).At(0f, 0.04f, 0.05f, 0f, 0f, 90f).Cyl(0.034f, 0.062f, 24, 0.004f);
        f.Mat(c.pvcBlack).At(0f, 0.076f, 0.05f, 0f, 0f, 90f).Cyl(0.034f, 0.012f, 24, 0.003f);
        for (int s = -1; s <= 1; s += 2)
        {
            f.Mat(c.copper).At(s * 0.017f, 0.092f, 0.05f, 0f, 0f, 90f).Cyl(0.0055f, 0.024f, 10, 0.001f);
            f.Mat(c.bright).At(0f, 0f, 0f).Bolt(V(s * 0.017f, 0.089f, 0.05f), Up, 0.0095f);
            f.Mat(c.copper).At(s * 0.026f, 0.02f, -0.045f).Box(0.018f, 0.005f, 0.085f, 0.001f, false);
            for (int k = 0; k < 4; k++) f.Mat(c.bright).At(0f, 0f, 0f).Bolt(V(s * 0.026f, 0.0225f, -0.076f + k * 0.021f), Up, 0.006f);
            f.Mat(s < 0 ? c.pvcRed : c.pvcBlack).At(0f, 0f, 0f).Tube(0.0085f, 7, true, V(s * 0.017f, 0.098f, 0.05f), V(s * 0.02f, 0.115f, 0.02f), V(s * 0.026f, 0.07f, -0.02f), V(s * 0.026f, 0.024f, -0.03f));
        }
        // Blade fuse in a clear holder.
        f.Mat(c.xt).At(0f, 0.03f, -0.045f).Box(0.018f, 0.022f, 0.03f, 0.002f, false);
        f.Mat(c.bright).At(0f, 0.043f, -0.045f).Box(0.012f, 0.004f, 0.034f, 0.0008f, false);
        c.parts.Add(f.Emit(c.t, "PowerSwitch", V(-side, bot + 0.02f, BatteryZ(c) + 0.01f)).transform);

        // ---- Rear deck: the removable link that every combat robot must have, and a warning sign. ----
        Geo k2 = new Geo();
        Prints kp = new Prints();
        k2.Mat(c.pvcBlack).At(0f, 0.012f, 0f).Box(0.062f, 0.026f, 0.05f, 0.003f, false);
        k2.Mat(c.pvcRed).At(0f, 0.033f, 0f).Box(0.05f, 0.018f, 0.03f, 0.003f, false);
        k2.Mat(c.pvcRed).At(0f, 0f, 0f).Tube(0.005f, 7, true, V(-0.02f, 0.04f, 0f), V(-0.018f, 0.068f, 0f), V(0.018f, 0.068f, 0f), V(0.02f, 0.04f, 0f));
        kp.Add(V(0.08f, 0.0022f, 0f), Up, Fwd, 0.078f, 0.078f, 1792f, 256f, 256f, 256f);
        kp.Add(V(-0.08f, 0.0022f, 0f), Up, Fwd, 0.078f, 0.078f, 1792f, 0f, 256f, 256f);
        Transform kt = k2.Emit(c.t, "RemovableLink", V(W * 0.24f, c.top + 0.006f, c.z0 + 0.10f)).transform;
        kp.Emit(kt, "LinkLabels", c.print);
        if (c.sp.type != WeaponType.Flipper && c.sp.type != WeaponType.Hammer) c.parts.Add(kt);

        // ---- Pneumatic robots carry a gas bottle, a regulator with a gauge and a valve block. ----
        if (c.sp.type == WeaponType.Flipper || c.sp.type == WeaponType.Hammer)
        {
            Geo q = new Geo().Mat(c.accent).At(0f, 0f, 0f).Lathe(30, 0.02f, new Vector2(-0.24f, 0f), new Vector2(-0.24f, 0.05f), new Vector2(-0.2f, 0.072f), new Vector2(0.16f, 0.072f), new Vector2(0.21f, 0.03f), new Vector2(0.23f, 0.022f), new Vector2(0.23f, 0f));
            q.Mat(c.copper).At(0.245f, 0f, 0f).Cyl(0.02f, 0.04f, 6, 0.003f);
            q.Mat(c.alu).At(0.285f, 0f, 0f).Cyl(0.026f, 0.05f, 20, 0.004f);
            q.Mat(c.copper).At(0.285f, 0.028f, 0f, 0f, 0f, 90f).Cyl(0.008f, 0.018f, 6, 0.001f);
            q.Mat(c.black).At(0.285f, 0.058f, 0f, 0f, 90f, 0f).Cyl(0.03f, 0.018f, 24, 0.003f);
            q.Mat(c.pvcBlack).At(0.325f, 0f, 0f).Cyl(0.018f, 0.03f, 10, 0.004f);
            for (int s = -1; s <= 1; s += 2)
            {
                q.Mat(c.black).At(s * 0.12f, 0f, 0f).Cyl(0.0755f, 0.022f, 30, 0.002f);
                q.At(s * 0.12f, -0.06f, 0f).Box(0.03f, 0.05f, 0.13f, 0.005f, false);
                q.Mat(c.bright).At(0f, 0f, 0f).Bolt(V(s * 0.12f, 0.0755f, 0f), Up, 0.008f);
            }
            Prints qp = new Prints();
            Quaternion lean = Quaternion.Euler(-35f, 0f, 0f);
            qp.Add(lean * V(-0.01f, 0.0735f, 0f), lean * Up, lean * Fwd, 0.2f, 0.05f, 512f, 384f, 512f, 128f);
            qp.Add(V(0.285f, 0.058f, -0.0094f), Back, Up, 0.054f, 0.054f, 1024f, 256f, 256f, 256f);
            Transform qt = q.Emit(c.t, "GasBottle", V(-0.02f, c.top + 0.085f, c.z0 + 0.13f)).transform;
            qp.Emit(qt, "GasLabels", c.print);
            c.parts.Add(qt);
            kt.localPosition = V(W * 0.24f, c.top + 0.006f, c.z1 - 0.24f);
            c.parts.Add(kt);
        }
    }

    /// <summary>Roller chain from the rear axle to the front axle on both sides, over cut sprockets.</summary>
    static void BuildDriveTrain(Ctx c)
    {
        Geo g = new Geo();
        // On two-wheelers the chain goes to a sprocket on the motor shaft.
        float front = c.axles.Length == 1 ? c.wheelR + 0.26f : c.wheelF;
        float y = c.sp.wheelR + Ground, span = front - c.wheelR;
        const float r = 0.052f, pitch = 0.021f;
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (c.W * 0.5f - 0.068f);
            foreach (float z in c.axles.Length == 3 ? c.axles : new[] { c.wheelR, front })
            {
                g.Mat(c.bright).At(x, y, z).Cyl(r * 0.9f, 0.007f, 24, 0.001f);
                g.Mat(c.steel).At(x - s * 0.012f, y, z).Cyl(0.026f, 0.024f, 18, 0.002f);
                g.Mat(c.bright).At(x, y, z).Cyl(0.013f, 0.09f, 12, 0.001f);
                for (int i = 0; i < 15; i++) { Quaternion q = Quaternion.Euler(i * 24f, 0f, 0f); g.Mat(c.bright).At(V(x, y, z) + q * V(0f, r * 0.96f, 0f), q).Box(0.006f, 0.014f, 0.008f, 0.002f, false); }
            }
            float loop = 2f * span + 2f * Mathf.PI * r;
            int n = Mathf.RoundToInt(loop / pitch / 2f) * 2;
            for (int i = 0; i < n; i++)
            {
                float d = i * loop / n;
                Vector3 p; float a;
                if (d < span) { p = V(x, y + r, c.wheelR + d); a = 0f; }
                else if (d < span + Mathf.PI * r) { a = (d - span) / r; p = V(x, y + Mathf.Cos(a) * r, front + Mathf.Sin(a) * r); }
                else if (d < 2f * span + Mathf.PI * r) { p = V(x, y - r, front - (d - span - Mathf.PI * r)); a = Mathf.PI; }
                else { a = Mathf.PI + (d - 2f * span - Mathf.PI * r) / r; p = V(x, y + Mathf.Cos(a) * r, c.wheelR + Mathf.Sin(a) * r); }
                Quaternion q = Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
                float w = i % 2 == 0 ? 0.0085f : 0.0055f;
                g.Mat(i % 2 == 0 ? c.steel : c.black);
                for (int k = -1; k <= 1; k += 2) g.At(p + Rt * (k * w), q).Box(0.0018f, 0.012f, pitch * 1.25f, 0.0005f, false);
            }
        }
        g.Emit(c.t, "DriveTrain");
    }

    /// <summary>Closed belt around two pulleys (positions as z, y).</summary>
    static void Belt(Geo g, Material m, float x, Vector2 a, float ra, Vector2 b, float rb, float thick)
    {
        float ang = Mathf.Atan2(b.y - a.y, b.x - a.x);
        List<Vector3> p = new List<Vector3>();
        for (int i = 0; i <= 8; i++) { float t = ang + Mathf.PI * 0.5f + Mathf.PI * i / 8f; p.Add(V(x, a.y + Mathf.Sin(t) * ra, a.x + Mathf.Cos(t) * ra)); }
        for (int i = 0; i <= 8; i++) { float t = ang - Mathf.PI * 0.5f + Mathf.PI * i / 8f; p.Add(V(x, b.y + Mathf.Sin(t) * rb, b.x + Mathf.Cos(t) * rb)); }
        p.Add(p[0]);
        g.Mat(m).At(0f, 0f, 0f).Tube(thick, 6, true, p.ToArray());
    }

    /// <summary>What drives the weapon: belt motor, valve block or hydraulic power pack.</summary>
    static void BuildWeaponPower(Ctx c)
    {
        float top = c.top, z1 = c.z1, W = c.W;
        Geo g = new Geo();
        switch (c.sp.type)
        {
            case WeaponType.VerticalDisc:
            case WeaponType.Drum:
            {
                bool drum = c.sp.type == WeaponType.Drum, big = c.sp.name == "Nightmare";
                float R = drum ? 0.215f : (big ? 0.56f : 0.42f);
                Vector2 hub = drum ? P(c.half + 0.13f, Ground + R + 0.03f) : P(c.half + (big ? 0.18f : 0.12f), Ground + R + 0.035f);
                Vector2 mot = P(z1 - 0.22f, top + 0.1f);
                float x = drum ? 0f : 0.168f, mx = x + 0.13f;
                // Brushless weapon motor in a clamp mount.
                g.Mat(c.black).At(mx, mot.y, mot.x).Cyl(0.062f, 0.13f, 30, 0.006f);
                g.Mat(c.alu).At(mx + 0.07f, mot.y, mot.x).Cyl(0.05f, 0.016f, 24, 0.003f);
                for (int k = 0; k < 12; k++) { Quaternion q = Quaternion.Euler(k * 30f, 0f, 0f); g.Mat(k % 2 == 0 ? c.copper : c.alu).At(V(mx - 0.058f, mot.y, mot.x) + q * V(0f, 0.046f, 0f), q).Box(0.018f, 0.02f, 0.014f, 0.002f, false); }
                g.Mat(c.alu).At(mx + 0.02f, top + 0.032f, mot.x).Box(0.05f, 0.04f, 0.13f, 0.004f, false);
                for (int k = -1; k <= 1; k += 2) g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(mx + 0.02f, top + 0.052f, mot.x + k * 0.054f), Up, 0.009f);
                for (int k = 0; k < 3; k++) g.Mat(k == 0 ? c.pvcRed : (k == 1 ? c.pvcBlack : c.xt)).At(0f, 0f, 0f).Tube(0.006f, 6, true, V(mx + 0.06f, mot.y - 0.02f + k * 0.014f, mot.x - 0.03f), V(mx + 0.09f, mot.y - 0.03f + k * 0.012f, mot.x - 0.09f), V(mx + 0.05f - k * 0.02f, top + 0.012f, mot.x - 0.13f));
                // Pulleys and belt.
                g.Mat(c.alu).At(x, mot.y, mot.x).Cyl(0.032f, 0.034f, 24, 0.002f);
                g.Mat(c.bright).At(x + 0.03f, mot.y, mot.x).Cyl(0.01f, 0.08f, 12, 0.001f);
                float rb = drum ? (R - 0.045f) * 0.93f + 0.006f : 0.075f;
                if (!drum) { g.Mat(c.alu).At(x, hub.y, hub.x).Cyl(0.072f, 0.03f, 30, 0.003f); g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(x + 0.015f, hub.y, hub.x), Rt, 0.02f); }
                for (int k = -1; k <= 1; k++) Belt(g, c.rubber, x + k * 0.009f, mot, 0.036f, hub, rb, 0.0055f);
                break;
            }
            case WeaponType.Flipper:
            case WeaponType.Hammer:
            {
                // Valve block with solenoids and push-in fittings, piped to the bottle and the ram.
                float x = -W * 0.5f + 0.17f, y = c.bot + 0.06f, z = z1 - 0.16f;
                g.Mat(c.alu).At(x, y, z).Box(0.09f, 0.05f, 0.14f, 0.004f, false);
                for (int k = 0; k < 3; k++)
                {
                    float zz = z - 0.045f + k * 0.045f;
                    g.Mat(c.pvcBlack).At(x, y + 0.05f, zz).Box(0.034f, 0.05f, 0.034f, 0.003f, false);
                    g.Mat(c.glow).At(x, y + 0.077f, zz).Box(0.01f, 0.005f, 0.01f, 0.001f, false);
                    g.Mat(c.copper).At(x + 0.05f, y, zz).Cyl(0.009f, 0.02f, 6, 0.001f);
                    g.Mat(k == 1 ? c.cell : c.pvcBlack).At(0f, 0f, 0f).Tube(0.007f, 7, true, V(x + 0.06f, y, zz), V(x + 0.11f, y + 0.03f, zz + 0.01f), V(x + 0.2f, y + 0.02f, z + 0.05f), V(k * 0.05f, y + 0.02f, z1 - 0.02f));
                }
                g.Mat(c.pvcBlack).At(0f, 0f, 0f).Tube(0.008f, 7, true, V(x, y + 0.02f, z - 0.07f), V(x - 0.03f, y + 0.12f, z - 0.2f), V(-W * 0.36f, top - 0.03f, c.z0 + 0.4f), V(-W * 0.3f, top + 0.05f, c.z0 + 0.22f), V(-0.27f, top + 0.085f, c.z0 + 0.14f));
                break;
            }
            case WeaponType.Crusher:
            {
                // Hydraulic power pack: motor, pump, oil tank and filler cap.
                float z = c.z0 + 0.3f, y = top + 0.055f;
                g.Mat(c.alu).At(0f, y, z).Box(0.3f, 0.09f, 0.13f, 0.01f, false);
                g.Mat(c.black).At(-0.2f, y, z).Cyl(0.048f, 0.12f, 26, 0.005f);
                g.Mat(c.steel).At(-0.13f, y, z).Box(0.03f, 0.1f, 0.1f, 0.004f, false);
                g.Mat(c.pvcRed).At(0.09f, y + 0.052f, z, 0f, 0f, 90f).Cyl(0.018f, 0.016f, 16, 0.003f);
                for (int k = -3; k <= 3; k++) g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(k * 0.04f, y + 0.045f, z + 0.052f), Up, 0.006f);
                for (int s = -1; s <= 1; s += 2)
                {
                    g.Mat(c.copper).At(s * 0.05f, y, z + 0.072f, 0f, 90f, 0f).Cyl(0.012f, 0.02f, 6, 0.001f);
                    g.Mat(c.pvcBlack).At(0f, 0f, 0f).Tube(0.011f, 8, true, V(s * 0.05f, y, z + 0.08f), V(s * 0.09f, y + 0.02f, z + 0.13f), V(s * 0.1f, top + 0.09f, c.half - 1.32f), V(s * 0.05f, top + 0.1f, c.half - 1.26f));
                }
                break;
            }
            default:
            {
                // Horizontal bars: a three-phase controller beside the fork feeds the motor on the plate.
                g.Mat(c.alu).At(W * 0.27f, top + 0.045f, z1 - 0.15f).Box(0.13f, 0.02f, 0.16f, 0.003f, false);
                for (int k = 0; k < 9; k++) g.At(W * 0.27f - 0.056f + k * 0.014f, top + 0.062f, z1 - 0.15f).Box(0.003f, 0.022f, 0.155f, 0.0008f, false);
                for (int k = 0; k < 3; k++) g.Mat(k == 0 ? c.pvcRed : (k == 1 ? c.pvcBlack : c.xt)).At(0f, 0f, 0f).Tube(0.0065f, 6, true, V(W * 0.24f + k * 0.018f, top + 0.045f, z1 - 0.07f), V(W * 0.2f + k * 0.012f, top + 0.03f, z1 + 0.0f), V(0.12f, 0.17f + k * 0.012f, z1 + 0.08f), V(0.08f, 0.165f + k * 0.01f, z1 + 0.1f));
                break;
            }
        }
        c.parts.Add(g.Emit(c.t, "WeaponPower").transform);
    }

    // ------------------------------------------------------------------ armour

    static void BuildArmour(Ctx c)
    {
        float W = c.W, H = c.H, top = c.top, from = c.wheelR + 0.08f, to = c.wheelF - 0.08f;
        if (c.axles.Length == 1) { from = c.wheelR + c.sp.wheelR * 0.8f; to = c.z1 - 0.05f; }
        float midZ = (from + to) * 0.5f, plateLen = Mathf.Max(0.3f, to - from);
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "L" : "R";
            // Bolt-on side plate.
            Geo p = new Geo().Mat(c.accent).At(0f, 0f, 0f).Prism(0.014f, 0.004f, P(-plateLen * 0.5f, -0.10f), P(plateLen * 0.5f, -0.10f), P(plateLen * 0.5f, 0.06f), P(plateLen * 0.5f - 0.06f, Mathf.Min(0.12f, top - 0.02f)), P(-plateLen * 0.5f + 0.06f, Mathf.Min(0.12f, top - 0.02f)), P(-plateLen * 0.5f, 0.06f));
            p.Mat(c.black).At(0f, 0f, 0f).Bolts(V(s * 0.007f, 0.085f, -plateLen * 0.33f), V(s * 0.007f, 0.085f, plateLen * 0.33f), 3, Rt * s, 0.011f);
            p.Bolts(V(s * 0.007f, -0.075f, -plateLen * 0.40f), V(s * 0.007f, -0.075f, plateLen * 0.40f), 3, Rt * s, 0.011f);
            Transform pt = p.Emit(c.t, "Panel_Side" + side, V(s * (W * 0.5f + 0.008f), 0f, midZ)).transform;
            float nw = Mathf.Min(0.56f, plateLen - 0.02f);
            new Prints().Add(V(s * 0.0085f, 0.008f, 0f), Rt * s, Up, nw, nw * 0.25f, NameCell(c.sp.name) % 4 * 512f, 512f + NameCell(c.sp.name) / 4 * 128f, 512f, 128f).Emit(pt, "NameDecal", c.print);
            c.panels.Add(pt);

            // Deck plates over the front bulkhead.
            float pw = W * 0.5f - 0.16f;
            Geo d = new Geo().Mat(c.accent).At(0f, 0f, 0f).Box(pw, 0.014f, 0.19f, 0.004f);
            d.Mat(c.black).At(0f, 0f, 0f);
            for (int k = 0; k < 4; k++) d.Bolt(V((k < 2 ? 1 : -1) * (pw * 0.5f - 0.03f), 0.007f, (k % 2 == 0 ? 1 : -1) * 0.065f), Up, 0.010f);
            c.panels.Add(d.Emit(c.t, "Panel_Top" + side, V(s * (pw * 0.5f + 0.06f), top + 0.014f, c.z1 - 0.15f)).transform);
        }

        // Rear armour and bumper bar.
        Geo a = new Geo().Mat(c.second).At(0f, 0f, 0f).Box(W * 0.74f, H * 0.62f, 0.016f, 0.004f);
        a.Mat(c.black).At(0f, 0f, 0f).Bolts(V(-W * 0.33f, H * 0.24f, -0.008f), V(W * 0.33f, H * 0.24f, -0.008f), 5, Back, 0.012f);
        a.Bolts(V(-W * 0.33f, -H * 0.24f, -0.008f), V(W * 0.33f, -H * 0.24f, -0.008f), 5, Back, 0.012f);
        Transform rp = a.Emit(c.t, "Panel_Rear", V(0f, 0f, c.z0 - 0.002f)).transform;
        new Prints().Add(V(0f, 0f, -0.0088f), Back, Up, 0.5f, 0.125f, NameCell(c.sp.name) % 4 * 512f, 512f + NameCell(c.sp.name) / 4 * 128f, 512f, 128f).Emit(rp, "NameDecal", c.print);
        c.panels.Add(rp);
        Geo bu = new Geo().Mat(c.hazard).At(0f, 0f, 0f).Prism(W * 0.92f, 0.006f, P(0.03f, -0.045f), P(-0.05f, -0.045f), P(-0.07f, 0f), P(-0.05f, 0.045f), P(0.03f, 0.045f));
        c.parts.Add(bu.Emit(c.t, "BumperR", V(0f, -0.14f, c.z0 - 0.035f)).transform);

        // Power light: tells everyone the robot is live.
        Geo l = new Geo().Mat(c.black).At(0f, 0f, 0f, 0f, 0f, 90f).Cyl(0.024f, 0.02f, 16, 0.003f);
        l.Mat(c.glow).At(0f, 0.018f, 0f, 0f, 0f, 90f).Cyl(0.016f, 0.03f, 12, 0.006f);
        c.parts.Add(l.Emit(c.t, "Eye", V(-W * 0.3f, top + 0.012f, c.z0 + 0.1f)).transform);
    }

    static int NameCell(string n) { return System.Array.IndexOf(new[] { "Ripsaw", "Dreadnought", "Nightmare", "Slammer", "The Ripper", "Firestorm", "Tornado", "Panic", "Chaos", "Tombstone" }, n); }

    static float WheelW(Ctx c) { return c.sp.wheelR * c.sp.wheel.width; }
    static float WheelX(Ctx c) { return c.W * 0.5f + 0.045f + WheelW(c) * 0.5f; }

    static Vector2[] Ring(float x0, float x1, float rin, float rout) { return new[] { new Vector2(x0, rin), new Vector2(x0, rout), new Vector2(x1, rout), new Vector2(x1, rin), new Vector2(x0, rin) }; }

    /// <summary>Rubber casing with rounded shoulders, from one side of the wheel to the other.</summary>
    static void Casing(Geo g, float x0, float x1, float rin, float rout, float round)
    {
        g.At(0f, 0f, 0f).Lathe(40, round * 0.5f, new Vector2(x0, rin), new Vector2(x0, rout - round), new Vector2(x0 + round * 0.9f, rout), new Vector2(x1 - round * 0.9f, rout), new Vector2(x1, rout - round), new Vector2(x1, rin));
    }

    /// <summary>Blocks round the tread: x is the place across the tyre, turn slants them.</summary>
    static void Blocks(Geo g, int n, float shift, float x, float rout, float wide, float high, float len, float turn)
    {
        for (int i = 0; i < n; i++)
        {
            Quaternion q = Quaternion.Euler((i + shift) * 360f / n, 0f, 0f);
            g.At(q * V(x, rout - high * 0.5f, 0f), q * Quaternion.Euler(0f, turn, 0f)).Box(wide, high, len, 0.005f, false);
        }
    }

    static void Rim(Geo g, Material m, float h, float r)
    {
        g.Mat(m).At(0f, 0f, 0f).Lathe(32, 0.005f, new Vector2(-h * 0.9f, r * 0.86f), new Vector2(-h * 0.95f, r), new Vector2(h * 0.95f, r), new Vector2(h * 0.9f, r * 0.86f), new Vector2(h * 0.3f, r * 0.82f), new Vector2(-h * 0.3f, r * 0.82f), new Vector2(-h * 0.9f, r * 0.86f));
    }

    static void Spokes(Geo g, Material m, int n, float x, float from, float to, float thick, float wide)
    {
        g.Mat(m);
        for (int i = 0; i < n; i++) { Quaternion q = Quaternion.Euler(i * 360f / n, 0f, 0f); g.At(q * V(x, (from + to) * 0.5f, 0f), q).Box(thick, to - from, wide, 0.006f, false); }
    }

    static void Nuts(Geo g, Material m, int n, float x, float rad, float s, float size, float shift = 0.5f)
    {
        g.Mat(m).At(0f, 0f, 0f);
        for (int i = 0; i < n; i++) g.Bolt(Quaternion.Euler((i + shift) * 360f / n, 0f, 0f) * V(x, rad, 0f), Rt * s, size);
    }

    /// <summary>Tyre and rim of one wheel. The outside of the robot is at x = s * h, the tread ends at radius r.</summary>
    static void BuildTyre(Geo g, Ctx c, float s, float r, float w, float h)
    {
        g.Mat(c.rubber).At(0f, 0f, 0f);
        switch (c.sp.wheel.tyre)
        {
            case RobotFactory.Tyre.Slick:
                // Bare rubber, a painted ring on the side wall and a wide three-spoke rim.
                Casing(g, -h, h, r * 0.6f, r, 0.03f);
                g.Mat(c.accent).At(0f, 0f, 0f).Lathe(40, 0.001f, Ring(s * (h + 0.001f) - 0.002f, s * (h + 0.001f) + 0.002f, r * 0.74f, r * 0.8f));
                Rim(g, c.alu, h, r * 0.62f);
                Spokes(g, c.alu, 3, s * h * 0.45f, r * 0.12f, r * 0.56f, w * 0.16f, r * 0.3f);
                Nuts(g, c.black, 3, s * h * 0.61f, r * 0.34f, s, 0.012f, 0f);
                break;
            case RobotFactory.Tyre.Truck:
                // Three rows of thick blocks and a pressed steel disc held by eight wheel nuts.
                Casing(g, -h, h, r * 0.56f, r * 0.93f, 0.025f);
                for (int k = -1; k <= 1; k++) Blocks(g, 18, k == 0 ? 0.5f : 0f, k * h * 0.64f, r, h * 0.56f, r * 0.1f, r * 0.24f, 0f);
                Rim(g, c.second, h, r * 0.58f);
                g.Mat(c.second).At(s * h * 0.3f, 0f, 0f).Cyl(r * 0.52f, w * 0.14f, 32, 0.008f);
                Nuts(g, c.bright, 8, s * (h * 0.3f + w * 0.07f), r * 0.38f, s, 0.016f);
                break;
            case RobotFactory.Tyre.Urethane:
            {
                // Cast coloured band on a thin black rim.
                Material band = SurfaceLibrary.Plastic(c.sp.name + "_Urethane", Color.Lerp(c.sp.a, Color.black, 0.35f), 0.72f);
                g.Mat(band);
                Casing(g, -h, -h * 0.12f, r * 0.74f, r, 0.012f);
                Casing(g, h * 0.12f, h, r * 0.74f, r, 0.012f);
                Casing(g, -h * 0.2f, h * 0.2f, r * 0.74f, r * 0.95f, 0.004f);
                Rim(g, c.black, h, r * 0.78f);
                Spokes(g, c.black, 6, s * h * 0.35f, r * 0.12f, r * 0.7f, w * 0.2f, r * 0.11f);
                Nuts(g, c.bright, 6, s * h * 0.75f, r * 0.72f, s, 0.007f);
                break;
            }
            case RobotFactory.Tyre.Tractor:
                // Deep bars that meet in a V.
                Casing(g, -h, h, r * 0.54f, r * 0.86f, 0.03f);
                for (int k = -1; k <= 1; k += 2) Blocks(g, 13, k > 0 ? 0.5f : 0f, k * h * 0.46f, r, h * 1.12f, r * 0.17f, r * 0.12f, k * 38f);
                Rim(g, c.xt, h, r * 0.56f);
                g.Mat(c.xt).At(s * h * 0.1f, 0f, 0f).Cyl(r * 0.5f, w * 0.12f, 32, 0.008f);
                Nuts(g, c.steel, 6, s * (h * 0.1f + w * 0.06f), r * 0.33f, s, 0.013f);
                break;
            case RobotFactory.Tyre.Spiked:
                // Steel hoop with two rows of ground teeth.
                g.Mat(c.steel).At(0f, 0f, 0f).Lathe(40, 0.004f, Ring(-h, h, r * 0.72f, r * 0.86f));
                g.Mat(c.bright);
                for (int k = -1; k <= 1; k += 2)
                    for (int i = 0; i < 14; i++)
                    {
                        Quaternion q = Quaternion.Euler((i + (k > 0 ? 0.5f : 0f)) * 360f / 14f, 0f, 0f);
                        g.At(q * V(k * h * 0.5f, r * 0.85f, 0f), q * Quaternion.Euler(0f, 0f, 90f)).Lathe(6, 0.0005f, new Vector2(0f, r * 0.075f), new Vector2(r * 0.15f, 0.003f), new Vector2(r * 0.151f, 0.0005f));
                    }
                Spokes(g, c.black, 4, s * h * 0.2f, r * 0.12f, r * 0.75f, w * 0.3f, r * 0.24f);
                Nuts(g, c.bright, 4, s * h * 0.5f, r * 0.45f, s, 0.013f, 0f);
                break;
            case RobotFactory.Tyre.Balloon:
            {
                // Fat round tyre with small knobs on a little rim.
                Vector2[] p = new Vector2[13];
                float mid = r * 0.7f, tall = r * 0.27f;
                for (int i = 0; i < 13; i++) { float a = (200f - i * 220f / 12f) * Mathf.Deg2Rad; p[i] = new Vector2(Mathf.Cos(a) * h, mid + Mathf.Sin(a) * tall); }
                g.At(0f, 0f, 0f).Lathe(40, 0.01f, p);
                for (int k = -1; k <= 1; k++) Blocks(g, 22, k == 0 ? 0.5f : 0f, k * h * 0.44f, k == 0 ? r : r * 0.975f, h * 0.3f, r * 0.05f, r * 0.12f, 0f);
                Rim(g, c.white, h * 1.02f, r * 0.64f);
                g.Mat(c.paint).At(s * h * 0.25f, 0f, 0f).Cyl(r * 0.52f, w * 0.1f, 32, 0.01f);
                Nuts(g, c.steel, 5, s * (h * 0.25f + w * 0.05f), r * 0.36f, s, 0.012f);
                break;
            }
            case RobotFactory.Tyre.Twin:
                // Two separate tyres side by side with the painted drum showing between them.
                for (int k = -1; k <= 1; k += 2)
                {
                    float x0 = k < 0 ? -h : h * 0.16f, x1 = k < 0 ? -h * 0.16f : h;
                    g.Mat(c.rubber);
                    Casing(g, x0, x1, r * 0.6f, r * 0.965f, 0.018f);
                    Blocks(g, 20, k > 0 ? 0.5f : 0f, k * h * 0.58f, r, h * 0.74f, r * 0.06f, r * 0.13f, k * 16f);
                }
                Rim(g, c.accent, h, r * 0.62f);
                Spokes(g, c.alu, 8, s * h * 0.4f, r * 0.12f, r * 0.56f, w * 0.12f, r * 0.12f);
                Nuts(g, c.black, 8, s * h * 0.95f, r * 0.57f, s, 0.007f);
                break;
            case RobotFactory.Tyre.Track:
                // Road wheel: a rubber-rimmed steel disc with sprocket teeth that reach between the pads.
                r -= 0.036f;
                Casing(g, -h * 0.8f, h * 0.8f, r * 0.74f, r, 0.012f);
                Rim(g, c.steel, h * 0.8f, r * 0.76f);
                Spokes(g, c.steel, 6, s * h * 0.35f, r * 0.12f, r * 0.7f, w * 0.22f, r * 0.16f);
                g.Mat(c.second).At(s * h * 0.55f, 0f, 0f).Cyl(r * 0.34f, w * 0.16f, 28, 0.006f);
                Nuts(g, c.bright, 6, s * h * 0.72f, r * 0.26f, s, 0.011f);
                break;
            case RobotFactory.Tyre.Nylon:
                // Turned from one block of white nylon, with drilled holes and a hard, almost flat tread.
                g.Mat(c.white).At(0f, 0f, 0f).Lathe(48, 0.004f, new Vector2(-h * 0.5f, 0.02f), new Vector2(-h * 0.5f, r * 0.78f), new Vector2(-h, r * 0.8f), new Vector2(-h, r * 0.97f), new Vector2(-h + 0.008f, r), new Vector2(h - 0.008f, r), new Vector2(h, r * 0.97f), new Vector2(h, r * 0.8f), new Vector2(h * 0.5f, r * 0.78f), new Vector2(h * 0.5f, 0.02f));
                g.Mat(c.rubber);
                for (int i = 0; i < 6; i++) g.At(Quaternion.Euler(i * 60f, 0f, 0f) * V(0f, r * 0.54f, 0f), Quaternion.identity).Cyl(r * 0.13f, h * 1.02f, 18, 0.002f);
                g.Mat(c.accent).At(s * h * 0.5f, 0f, 0f).Cyl(r * 0.3f, w * 0.12f, 28, 0.006f);
                Nuts(g, c.black, 6, s * (h * 0.5f + w * 0.06f), r * 0.24f, s, 0.008f);
                break;
            case RobotFactory.Tyre.DirtBike:
                // Tall narrow tyre with loose knobs on a hoop held by crossed wire spokes.
                Casing(g, -h, h, r * 0.76f, r * 0.92f, 0.022f);
                for (int k = -1; k <= 1; k++) Blocks(g, 24, k == 0 ? 0.5f : 0f, k * h * 0.62f, k == 0 ? r : r * 0.985f, h * 0.5f, r * 0.1f, r * 0.11f, 0f);
                g.Mat(c.accent).At(0f, 0f, 0f).Lathe(40, 0.003f, Ring(-h * 0.7f, h * 0.7f, r * 0.71f, r * 0.78f));
                g.Mat(c.bright).At(0f, 0f, 0f);
                for (int i = 0; i < 24; i++)
                {
                    float side = i % 2 == 0 ? 1f : -1f, cross = i % 4 < 2 ? 26f : -26f;
                    g.Tube(0.0035f, 6, false, Quaternion.Euler(i * 15f + cross, 0f, 0f) * V(side * h * 0.75f, r * 0.2f, 0f), Quaternion.Euler(i * 15f, 0f, 0f) * V(side * h * 0.2f, r * 0.73f, 0f));
                }
                for (int k = -1; k <= 1; k += 2) g.Mat(c.alu).At(k * h * 0.75f, 0f, 0f).Cyl(r * 0.23f, 0.012f, 24, 0.003f);
                g.Mat(c.steel).At(-s * h * 0.95f, 0f, 0f).Cyl(r * 0.4f, 0.005f, 28, 0.001f); // brake disc
                break;
            default:
                // Tread band carried by a web of rubber cells instead of air.
                g.At(0f, 0f, 0f).Lathe(40, 0.005f, Ring(-h, h, r * 0.86f, r * 0.96f));
                for (int k = -1; k <= 1; k += 2) Blocks(g, 16, k > 0 ? 0.5f : 0f, k * h * 0.5f, r, h * 0.86f, r * 0.06f, r * 0.2f, 0f);
                Web(g, 16, r * 0.5f, r * 0.68f, 0f, 0.5f, w * 0.92f);
                Web(g, 16, r * 0.68f, r * 0.88f, 0.5f, 0f, w * 0.92f);
                g.At(0f, 0f, 0f).Lathe(32, 0.003f, Ring(-h * 0.92f, h * 0.92f, r * 0.46f, r * 0.51f));
                Rim(g, c.second, h, r * 0.48f);
                g.Mat(c.second).At(s * h * 0.5f, 0f, 0f).Cyl(r * 0.44f, w * 0.12f, 32, 0.008f);
                Nuts(g, c.bright, 5, s * (h * 0.5f + w * 0.06f), r * 0.31f, s, 0.013f);
                break;
        }
    }

    /// <summary>Zigzag of thin walls between two radii; two of these stacked make diamond cells.</summary>
    static void Web(Geo g, int n, float ra, float rb, float sa, float sb, float wide)
    {
        for (int i = 0; i < n; i++)
            for (int k = 0; k < 2; k++)
            {
                float step = 360f / n, a = (i + sa) * step, b = (i + sa + (k == 0 ? 0.5f : -0.5f)) * step;
                Vector3 p = Quaternion.Euler(a, 0f, 0f) * V(0f, ra, 0f), q = Quaternion.Euler(b, 0f, 0f) * V(0f, rb, 0f), d = q - p;
                g.At((p + q) * 0.5f, Quaternion.LookRotation(d, Rt)).Box(0.007f, wide, d.magnitude + 0.006f, 0.001f, false);
            }
    }

    static void AddWheel(Ctx c, string name, float s, float z)
    {
        float r = c.sp.wheelR, w = WheelW(c), h = w * 0.5f;
        Geo g = new Geo();
        BuildTyre(g, c, s, r, w, h);
        g.Mat(c.steel).At(s * h * 0.2f, 0f, 0f).Cyl(r * 0.22f, w * 0.6f, 20, 0.008f);
        g.Mat(c.bright).At(-s * 0.02f, 0f, 0f).Cyl(0.02f, w + 0.12f, 12, 0.003f);
        g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(s * (h + 0.03f), 0f, 0f), Rt * s, 0.02f);
        GameObject wheel = g.Emit(c.t, name, V(s * WheelX(c), r + Ground, z));

        // The tyre force model carries the robot; this collider handles side contact and lets a lost wheel roll.
        Geo cg = new Geo().Mat(c.rubber).At(0f, 0f, 0f).Cyl(r * 0.94f, w, 18, 0.004f);
        MeshCollider mc = wheel.AddComponent<MeshCollider>();
        mc.sharedMesh = cg.Build(name + "_Collider");
        mc.convex = true;
        mc.sharedMaterial = PhysMat("RobotTyreSide", 0.35f, 0.4f, 0.2f, PhysicsMaterialCombine.Average);
    }

    // ------------------------------------------------------------------ tracks, guards and shells

    /// <summary>A caterpillar belt on each side: steel pads with a rubber sole, joined by pins. Stored in a few positions so that
    /// it can run (see TrackBelt).</summary>
    static void BuildTracks(Ctx c)
    {
        const int phases = 6;
        float r = c.sp.wheelR - 0.018f, w = WheelW(c), y = c.sp.wheelR + Ground, span = c.wheelF - c.wheelR;
        float loop = 2f * span + 2f * Mathf.PI * r;
        int n = Mathf.RoundToInt(loop / 0.078f);
        float pitch = loop / n;
        for (int s = -1; s <= 1; s += 2)
        {
            Mesh[] steps = new Mesh[phases];
            GameObject belt = null;
            for (int p = 0; p < phases; p++)
            {
                Geo g = new Geo();
                for (int i = 0; i < n; i++)
                {
                    // Turning forward, the upper run moves to the front.
                    float d = Mathf.Repeat((i + p / (float)phases) * pitch, loop), z, h, a;
                    if (d < span) { z = c.wheelR + d; h = r; a = 0f; }
                    else if (d < span + Mathf.PI * r) { a = (d - span) / r; z = c.wheelF + Mathf.Sin(a) * r; h = Mathf.Cos(a) * r; }
                    else if (d < 2f * span + Mathf.PI * r) { a = Mathf.PI; z = c.wheelF - (d - span - Mathf.PI * r); h = -r; }
                    else { a = Mathf.PI + (d - 2f * span - Mathf.PI * r) / r; z = c.wheelR + Mathf.Sin(a) * r; h = Mathf.Cos(a) * r; }
                    Quaternion q = Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
                    Vector3 at = V(0f, y + h, z);
                    g.Mat(c.steel).At(at - q * V(0f, 0.007f, 0f), q).Box(w, 0.013f, pitch * 0.86f, 0.003f, false);
                    g.Mat(c.rubber).At(at + q * V(0f, 0.007f, 0f), q).Box(w * 0.94f, 0.02f, pitch * 0.5f, 0.004f, false);
                    for (int k = -1; k <= 1; k += 2) g.Mat(c.black).At(at + q * V(k * w * 0.36f, -0.01f, pitch * 0.5f), q).Cyl(0.007f, w * 0.2f, 6, 0.001f);
                }
                if (p == 0) { belt = g.Emit(c.t, "Track_" + (s < 0 ? "L" : "R"), V(s * WheelX(c), 0f, 0f)); steps[0] = belt.GetComponent<MeshFilter>().sharedMesh; }
                else { steps[p] = g.Build("Track" + (s < 0 ? "L" : "R") + p); }
            }
            TrackBelt tb = belt.AddComponent<TrackBelt>();
            tb.steps = steps; tb.pitch = pitch; tb.radius = c.sp.wheelR; tb.wheel = c.t.Find("Wheel_R" + (s < 0 ? "L" : "R"));
        }
    }

    /// <summary>What stands between a weapon and the wheels. A wheel can only be hurt once its guard has been torn away.</summary>
    static void BuildGuards(Ctx c)
    {
        float W = c.W, r = c.sp.wheelR, w = WheelW(c), gx = WheelX(c) + w * 0.5f + 0.045f - W * 0.5f, axle = r + Ground;
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "L" : "R";
            if (c.sp.guard == RobotFactory.Guard.Fender)
            {
                for (int i = 0; i < c.axles.Length; i++)
                {
                    string row = i == c.axles.Length - 1 ? "R" : (i == 0 ? "F" : "M");
                    Geo f = new Geo();
                    // A rolled mudguard over the top of the wheel, a skid plate outside it and two struts.
                    const int seg = 9;
                    float rr = r + 0.03f, mid = WheelX(c) - W * 0.5f;
                    for (int k = 0; k < seg; k++)
                    {
                        float a = Mathf.Lerp(-78f, 78f, (k + 0.5f) / seg), step = 156f / seg;
                        Quaternion q = Quaternion.Euler(a, 0f, 0f);
                        f.Mat(k == 0 || k == seg - 1 ? c.hazard : c.paint).At(q * V(s * mid, rr, 0f), q).Box(w + 0.05f, 0.012f, 2f * rr * Mathf.Sin(step * 0.5f * Mathf.Deg2Rad) + 0.008f, 0.003f, false);
                    }
                    f.Mat(c.second).At(s * (mid + w * 0.5f + 0.028f), 0f, 0f).Prism(0.012f, 0.003f, P(-r * 0.86f, -0.03f), P(-r * 0.55f, -r * 0.42f), P(r * 0.55f, -r * 0.42f), P(r * 0.86f, -0.03f), P(r * 0.98f, r * 0.3f), P(r * 0.7f, r * 0.8f), P(0f, r * 1.05f), P(-r * 0.7f, r * 0.8f), P(-r * 0.98f, r * 0.3f));
                    f.Mat(c.black).At(0f, 0f, 0f);
                    for (int k = 0; k < 5; k++) { float a = Mathf.Lerp(-70f, 70f, k / 4f) * Mathf.Deg2Rad; f.Bolt(V(s * (mid + w * 0.5f + 0.034f), Mathf.Cos(a) * r * 0.88f, Mathf.Sin(a) * r * 0.88f), Rt * s, 0.01f); }
                    for (int k = -1; k <= 1; k += 2) f.Mat(c.steel).Tube(0.013f, 8, false, V(-s * 0.01f, Mathf.Min(rr * 0.62f, c.top - axle - 0.03f), k * rr * 0.8f), V(s * (mid + w * 0.4f), rr * 0.62f, k * rr * 0.79f));
                    GameObject fo = f.Emit(c.t, "Guard_" + row + side, V(s * W * 0.5f, axle, c.axles[i]));
                    GuardBox(c, fo, V(s * mid, r * 0.72f, 0f), V(w + 0.06f, r * 0.66f, r * 1.3f));
                    c.parts.Add(fo.transform);
                }
                continue;
            }
            float reach = c.sp.guard == RobotFactory.Guard.Pod ? r + 0.04f : Mathf.Min(r * 0.85f, 0.24f);
            float r0 = c.wheelR - reach, r1 = c.wheelF + reach, gl = (r1 - r0) * 0.5f, low, high;
            Geo g = new Geo();
            if (c.sp.guard == RobotFactory.Guard.Pod)
            {
                // A closed box round both wheels: only the tread shows underneath.
                low = -0.235f; high = r * 2f + Ground + 0.03f;
                g.Mat(c.paint).At(s * gx, 0f, 0f).Prism(0.02f, 0.005f, P(-gl, low + 0.05f), P(-gl + 0.04f, low), P(gl - 0.04f, low), P(gl, low + 0.05f), P(gl, high - 0.13f), P(gl - 0.12f, high), P(-gl + 0.12f, high), P(-gl, high - 0.13f));
                g.Mat(c.paint).At(s * gx * 0.5f, high - 0.008f, 0f).Box(gx, 0.016f, gl * 2f - 0.24f, 0.004f, false);
                for (int k = -1; k <= 1; k += 2)
                {
                    g.Mat(c.second).At(s * gx * 0.5f, high - 0.068f, k * (gl - 0.066f), k * 47f, 0f, 0f).Box(gx, 0.014f, 0.18f, 0.003f, false);
                    g.Mat(c.second).At(s * gx * 0.5f, (low + high - 0.13f) * 0.5f + 0.02f, k * (gl - 0.008f)).Box(gx, high - 0.17f - low, 0.014f, 0.003f, false);
                }
                g.Mat(c.hazard).At(s * (gx + 0.011f), low + 0.03f, 0f).Box(0.004f, 0.045f, gl * 1.8f, 0.001f, false);
                g.Mat(c.black).At(0f, 0f, 0f).Bolts(V(s * (gx + 0.01f), high - 0.035f, -gl + 0.18f), V(s * (gx + 0.01f), high - 0.035f, gl - 0.18f), 7, Rt * s, 0.011f);
            }
            else
            {
                bool skirt = c.sp.guard == RobotFactory.Guard.Skirt;
                high = skirt ? 0.16f : 0.05f; low = skirt ? -0.1f : -0.075f;
                g.Mat(skirt ? c.second : c.steel).At(s * gx, 0f, 0f).Prism(0.03f, 0.006f, P(-gl, low + 0.05f), P(-gl + 0.08f, low), P(gl - 0.08f, low), P(gl, low + 0.05f), P(gl, high - 0.05f), P(gl - 0.1f, high), P(-gl + 0.1f, high), P(-gl, high - 0.05f));
                foreach (float z in c.axles.Length == 1 ? new[] { -gl + 0.03f, gl - 0.03f } : new[] { -gl + 0.05f, 0f, gl - 0.05f })
                {
                    // A six-wheeler has a wheel in the middle, so that strut goes beside it.
                    float zz = z == 0f && c.axles.Length == 3 ? c.sp.wheelR + 0.03f : z;
                    g.Mat(c.steel).At(0f, 0f, 0f).Tube(0.018f, 10, false, V(-s * 0.02f, skirt ? 0.02f : 0f, zz), V(s * gx, skirt ? 0.02f : 0f, zz));
                    g.Mat(c.black).Bolt(V(s * (gx + 0.015f), skirt ? 0.02f : 0f, zz), Rt * s, 0.015f);
                }
                if (skirt)
                {
                    g.Mat(c.hazard).At(s * (gx + 0.016f), high - 0.05f, 0f).Box(0.004f, 0.05f, gl * 1.5f, 0.001f, false);
                    for (int k = 0; k < 5; k++) if (k < 2 || k == 4) g.Mat(c.black).At(s * (gx + 0.016f), 0f, Mathf.Lerp(-gl + 0.25f, gl - 0.25f, k / 4f)).Box(0.006f, 0.12f, 0.02f, 0.002f, false);
                }
            }
            GameObject go = g.Emit(c.t, "Guard_" + side, V(s * W * 0.5f, 0f, (r0 + r1) * 0.5f));
            GuardBox(c, go, V(s * gx, (low + high) * 0.5f, 0f), V(0.05f, high - low - 0.02f, gl * 2f - 0.06f));
            if (c.sp.guard != RobotFactory.Guard.Rail)
            {
                float nw = Mathf.Min(0.6f, gl);
                new Prints().Add(V(s * (gx + (c.sp.guard == RobotFactory.Guard.Pod ? 0.0112f : 0.0155f)), c.sp.guard == RobotFactory.Guard.Pod ? -0.03f : 0.02f, c.sp.guard == RobotFactory.Guard.Pod ? 0f : gl * 0.42f), Rt * s, Up, nw, nw * 0.25f, NameCell(c.sp.name) % 4 * 512f, 512f + NameCell(c.sp.name) / 4 * 128f, 512f, 128f).Emit(go.transform, "NameDecal", c.print);
            }
            c.parts.Add(go.transform);
        }
    }

    static void GuardBox(Ctx c, GameObject go, Vector3 center, Vector3 size)
    {
        BoxCollider b = go.AddComponent<BoxCollider>();
        b.center = center; b.size = size; b.sharedMaterial = c.hull;
    }

    /// <summary>What gives each machine its own outline above the deck.</summary>
    static void BuildShell(Ctx c)
    {
        float W = c.W, top = c.top, z0 = c.z0, z1 = c.z1;
        Geo g = new Geo();
        switch (c.sp.name)
        {
            case "Dreadnought":
                // Sloped glacis plates and a commander's hatch at the back, like a small tank.
                for (int s = -1; s <= 1; s += 2) g.Mat(c.second).At(s * (W * 0.5f - 0.09f), 0f, 0f).Prism(0.05f, 0.006f, P(z0 + 0.02f, top), P(z0 + 0.08f, top + 0.09f), P(z0 + 0.5f, top + 0.09f), P(z0 + 0.7f, top));
                g.Mat(c.second).At(0f, top + 0.05f, z0 + 0.05f, -62f, 0f, 0f).Box(W - 0.2f, 0.016f, 0.12f, 0.004f);
                g.Mat(c.paint).At(-W * 0.24f, top + 0.05f, z0 + 0.32f, 0f, 0f, 90f).Cyl(0.12f, 0.08f, 32, 0.01f);
                g.Mat(c.steel).At(-W * 0.24f, top + 0.095f, z0 + 0.32f, 0f, 0f, 90f).Cyl(0.1f, 0.014f, 32, 0.004f);
                g.Mat(c.black).At(-W * 0.24f, top + 0.105f, z0 + 0.32f).Box(0.03f, 0.016f, 0.12f, 0.004f, false);
                g.Mat(c.paint).At(-W * 0.24f, top + 0.005f, z0 + 0.32f).Box(0.3f, 0.014f, 0.3f, 0.004f, false);
                break;
            case "Slammer":
                // Tractor: an upright exhaust with a flap and a roll cage behind the hammer.
                g.Mat(c.steel).At(0f, 0f, 0f).Tube(0.024f, 14, false, V(W * 0.4f, top - 0.01f, z1 - 0.16f), V(W * 0.4f, top + 0.24f, z1 - 0.16f));
                g.Mat(c.black).At(W * 0.4f, top + 0.12f, z1 - 0.16f, 0f, 0f, 90f).Cyl(0.04f, 0.13f, 20, 0.008f);
                g.Mat(c.steel).At(W * 0.4f, top + 0.247f, z1 - 0.175f, -28f, 0f, 0f).Box(0.05f, 0.006f, 0.06f, 0.001f, false);
                g.Mat(c.xt).At(0f, 0f, 0f);
                for (int s = -1; s <= 1; s += 2) g.Tube(0.017f, 12, true, V(s * W * 0.42f, top - 0.01f, z0 + 0.06f), V(s * W * 0.42f, top + 0.2f, z0 + 0.09f), V(s * W * 0.42f, top + 0.2f, z0 + 0.32f), V(s * W * 0.42f, top - 0.01f, z0 + 0.46f));
                g.Tube(0.017f, 12, false, V(-W * 0.42f, top + 0.18f, z0 + 0.12f), V(W * 0.42f, top + 0.18f, z0 + 0.12f));
                g.Tube(0.017f, 12, false, V(-W * 0.42f, top + 0.18f, z0 + 0.3f), V(W * 0.42f, top + 0.18f, z0 + 0.3f));
                break;
            case "The Ripper":
                // A spine of overlapping plates that runs down to the tail.
                for (int k = 0; k < 4; k++)
                    g.Mat(k % 2 == 0 ? c.paint : c.second).At(0f, 0f, 0f).Prism(W * (0.62f - k * 0.09f), 0.006f, P(z0 + 0.16f - k * 0.1f, top - 0.004f - k * 0.05f), P(z0 + 0.13f - k * 0.1f, top + 0.05f - k * 0.045f), P(z0 + 0.02f - k * 0.1f, top + 0.012f - k * 0.05f), P(z0 + 0.02f - k * 0.1f, top - 0.02f - k * 0.05f));
                for (int k = 0; k < 4; k++) g.Mat(c.bright).At(0f, top + 0.045f - k * 0.045f, z0 + 0.12f - k * 0.1f, -42f, 0f, 90f).Lathe(6, 0.001f, new Vector2(-0.02f, 0.02f), new Vector2(0.07f, 0.004f), new Vector2(0.071f, 0.0005f));
                break;
            case "Firestorm":
                // A tall tail fin plate between two low fins.
                for (int s = -1; s <= 1; s += 2) g.Mat(c.second).At(s * (W * 0.5f - 0.06f), 0f, 0f).Prism(0.02f, 0.005f, P(z0 + 0.4f, top - 0.01f), P(z0 + 0.02f, top + 0.15f), P(z0 - 0.05f, top + 0.15f), P(z0 - 0.02f, top - 0.01f));
                g.Mat(c.paint).At(0f, top + 0.135f, z0 + 0.0f, 12f, 0f, 0f).Box(W - 0.1f, 0.014f, 0.11f, 0.004f);
                g.Mat(c.hazard).At(0f, top + 0.12f, z0 - 0.051f, 12f, 0f, 0f).Box(W - 0.12f, 0.03f, 0.005f, 0.001f, false);
                break;
            case "Tornado":
                // The bumper cage that lets it bounce off anything and carry on.
                for (int k = -1; k <= 1; k += 2)
                {
                    g.Mat(c.xt).At(0f, 0f, 0f).Tube(0.017f, 10, true, V(-W * 0.5f + 0.04f, k * 0.09f, z0 + 0.02f), V(-W * 0.5f + 0.02f, k * 0.09f, z0 - 0.11f), V(-W * 0.36f, k * 0.09f, z0 - 0.15f), V(W * 0.36f, k * 0.09f, z0 - 0.15f), V(W * 0.5f - 0.02f, k * 0.09f, z0 - 0.11f), V(W * 0.5f - 0.04f, k * 0.09f, z0 + 0.02f));
                }
                for (int k = -2; k <= 2; k++) g.Mat(c.xt).At(0f, 0f, 0f).Tube(0.012f, 8, false, V(k * W * 0.17f, -0.09f, z0 - 0.148f), V(k * W * 0.17f, 0.09f, z0 - 0.148f));
                break;
            case "Panic":
                // Racing: a wing on two struts and an air scoop.
                for (int s = -1; s <= 1; s += 2) g.Mat(c.black).At(s * W * 0.3f, 0f, 0f).Prism(0.012f, 0.003f, P(z0 + 0.05f, top - 0.01f), P(z0 - 0.06f, top + 0.2f), P(z0 - 0.12f, top + 0.2f), P(z0 - 0.04f, top - 0.01f));
                g.Mat(c.accent).At(0f, top + 0.205f, z0 - 0.08f, 9f, 0f, 0f).Box(W * 0.94f, 0.014f, 0.17f, 0.005f);
                for (int s = -1; s <= 1; s += 2) g.Mat(c.paint).At(s * W * 0.47f, top + 0.2f, z0 - 0.08f).Box(0.012f, 0.09f, 0.2f, 0.004f, false);
                break;
            case "Chaos":
                // High shoulders with cooling slots.
                for (int s = -1; s <= 1; s += 2)
                {
                    g.Mat(c.paint).At(s * (W * 0.5f - 0.05f), 0f, 0f).Prism(0.035f, 0.006f, P(z0 + 0.04f, top - 0.01f), P(z0 + 0.1f, top + 0.13f), P(z0 + 0.34f, top + 0.13f), P(z1 - 0.3f, top - 0.01f));
                    for (int k = 0; k < 4; k++) g.Mat(c.black).At(s * (W * 0.5f - 0.05f), top + 0.06f, z0 + 0.14f + k * 0.055f, 18f, 0f, 0f).Box(0.04f, 0.075f, 0.016f, 0.002f, false);
                }
                break;
            case "Nightmare":
                // Fangs beside the disc.
                for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 3; k++)
                    g.Mat(c.second).At(s * (W * 0.5f - 0.04f - k * 0.1f), 0f, 0f).Prism(0.03f, 0.004f, P(z1 - 0.16f, top + 0.0f), P(z1 - 0.14f, top + 0.1f), P(z1 + 0.1f - k * 0.02f, top + 0.16f), P(z1 - 0.02f, top + 0.03f), P(z1 - 0.03f, top - 0.01f));
                break;
            case "Tombstone":
                // Nothing but a headstone at the back.
                g.Mat(c.second).At(0f, 0f, z0 + 0.17f, 0f, 90f, 0f).Prism(0.03f, 0.008f, P(-0.13f, top - 0.01f), P(0.13f, top - 0.01f), P(0.13f, top + 0.05f), P(0.09f, top + 0.085f), P(0f, top + 0.1f), P(-0.09f, top + 0.085f), P(-0.13f, top + 0.05f));
                break;
            default:
                // Ripsaw: saw teeth along the edge of the deck.
                for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 5; k++)
                    g.Mat(c.bright).At(s * (W * 0.5f - 0.02f), 0f, 0f).Prism(0.012f, 0.002f, P(z0 + 0.26f + k * 0.12f, top - 0.012f), P(z0 + 0.27f + k * 0.12f, top + 0.055f), P(z0 + 0.38f + k * 0.12f, top - 0.012f));
                break;
        }
        c.parts.Add(g.Emit(c.t, "Shell").transform);
    }

    // ------------------------------------------------------------------ front ends

    static BoxCollider ExtraBox(Ctx c, Vector3 center, Vector3 size)
    {
        BoxCollider b = c.root.AddComponent<BoxCollider>();
        b.center = center; b.size = size; b.sharedMaterial = c.hull;
        return b;
    }

    static void BuildFront(Ctx c, RobotConfig cfg)
    {
        float W = c.W, top = c.top, bot = c.bot, z1 = c.z1;
        switch (c.sp.type)
        {
            case WeaponType.HorizontalBar:
            {
                // The bar runs in a fork ahead of the hull so its full sweep clears the wheels.
                float R = c.sp.barLen * 0.5f, pz = z1 + R + 0.05f;
                Geo g = new Geo();
                for (int s = -1; s <= 1; s += 2)
                {
                    // Plan-view tapered plate: extruded along Y. Outline is (z, x).
                    g.Mat(s > 0 ? c.paint : c.steel).At(0f, s * 0.095f, 0f, 0f, 0f, 90f).Prism(0.026f, 0.005f, P(z1 - 0.12f, -W * 0.34f), P(z1 + 0.02f, -W * 0.34f), P(pz - 0.05f, -0.12f), P(pz + 0.10f, -0.07f), P(pz + 0.10f, 0.07f), P(pz - 0.05f, 0.12f), P(z1 + 0.02f, W * 0.34f), P(z1 - 0.12f, W * 0.34f));
                }
                g.Mat(c.black).At(0f, 0f, 0f);
                for (int s = -1; s <= 1; s += 2) g.Bolts(V(s * W * 0.27f, 0.109f, z1 - 0.06f), V(s * W * 0.27f, 0.109f, z1), 2, Up, 0.014f);
                // Weapon motor on the upper fork.
                g.Mat(c.black).At(0f, 0.155f, z1 + 0.10f, 0f, 0f, 90f).Cyl(0.085f, 0.1f, 24, 0.008f);
                g.Mat(c.copper).At(0f, 0.21f, z1 + 0.10f, 0f, 0f, 90f).Cyl(0.05f, 0.012f, 20, 0.003f);
                g.Mat(c.hazard).At(0f, 0.122f, pz - 0.22f).Box(0.17f, 0.03f, R - 0.35f > 0.1f ? R - 0.35f : 0.1f, 0.006f, false);
                // Skid under the nose.
                g.Mat(c.steel).At(0f, 0f, 0f).Prism(0.05f, 0.008f, P(pz - 0.16f, -0.108f), P(pz - 0.10f, Ground + 0.03f), P(pz - 0.04f, Ground + 0.012f), P(pz + 0.02f, Ground + 0.03f), P(pz + 0.05f, -0.108f));
                c.skids.Clear();
                if (c.axles.Length == 1)
                {
                    c.skids.Add(V(0f, Ground + 0.004f, pz - 0.05f));
                    c.skids.Add(V(0f, 0.296f, pz - 0.05f));
                    g.Mat(c.steel).At(0f, 0f, 0f).Prism(0.05f, 0.008f, P(pz - 0.18f, 0.108f), P(pz - 0.1f, 0.275f), P(pz - 0.04f, 0.292f), P(pz + 0.02f, 0.275f), P(pz + 0.05f, 0.108f));
                    ExtraBox(c, V(0f, 0.2f, pz - 0.05f), V(0.06f, 0.17f, 0.1f));
                }
                g.Emit(c.t, "WeaponFork");
                ExtraBox(c, V(0f, 0f, (z1 + pz + 0.1f) * 0.5f), V(0.24f, 0.22f, pz + 0.1f - z1));
                ExtraBox(c, V(0f, (-0.1f + Ground + 0.02f) * 0.5f, pz - 0.05f), V(0.06f, -0.12f - Ground, 0.1f));
                // Angled deflector plates either side of the fork.
                for (int s = -1; s <= 1; s += 2)
                {
                    Geo d = new Geo().Mat(c.accent).At(0f, 0f, 0f).Prism(W * 0.13f, 0.005f, P(0f, -0.21f), P(0.05f, -0.21f), P(0.02f, 0.08f), P(0f, 0.12f));
                    c.parts.Add(d.Emit(c.t, "Deflector" + (s < 0 ? "L" : "R"), V(s * W * 0.42f, 0f, z1)).transform);
                }
                cfg.weaponRadius = R;
                break;
            }
            case WeaponType.VerticalDisc:
            {
                bool big = c.sp.name == "Nightmare";
                float R = big ? 0.56f : 0.42f, y = Ground + R + 0.035f, pz = c.half + (big ? 0.18f : 0.12f);
                Geo g = new Geo();
                for (int s = -1; s <= 1; s += 2)
                {
                    // Upright fork plates carrying the disc shaft.
                    g.Mat(c.steel).At(s * 0.11f, 0f, 0f).Prism(0.028f, 0.006f, P(z1 - 0.30f, top - 0.01f), P(z1 - 0.04f, -0.06f), P(pz + 0.02f, y - 0.09f), P(pz + 0.09f, y - 0.04f), P(pz + 0.09f, y + 0.05f), P(pz + 0.02f, y + 0.1f), P(z1 - 0.18f, Mathf.Max(top + 0.12f, y + 0.02f)));
                    g.Mat(c.black).At(s * 0.137f, y, pz).Cyl(0.055f, 0.03f, 20, 0.006f);
                    // Hardened wedgelets run along the floor.
                    if (c.axles.Length == 1) c.skids.Add(V(s * W * 0.34f, Ground + 0.004f, z1 + 0.2f));
                    g.Mat(c.second).At(s * W * 0.34f, 0f, 0f).Prism(W * 0.26f, 0.006f, P(z1 - 0.02f, 0.05f), P(z1 - 0.02f, -0.22f), P(z1 + 0.26f, Ground + 0.012f), P(z1 + 0.27f, Ground + 0.026f));
                }
                g.Emit(c.t, "WeaponFork");
                ExtraBox(c, V(0f, y * 0.5f, (z1 + pz) * 0.5f), V(0.26f, 0.2f, pz - z1 + 0.1f));
                ExtraBox(c, V(0f, -0.17f, z1 + 0.08f), V(W * 0.92f, 0.13f, 0.18f));
                cfg.weaponRadius = R;
                break;
            }
            case WeaponType.Drum:
            {
                float R = 0.215f, y = Ground + R + 0.03f, pz = c.half + 0.13f;
                Geo g = new Geo();
                for (int s = -1; s <= 1; s += 2)
                {
                    g.Mat(c.paint).At(s * (W * 0.5f - 0.03f), 0f, 0f).Prism(0.05f, 0.008f, P(z1 - 0.1f, bot), P(pz - 0.02f, y - 0.12f), P(pz + 0.08f, y - 0.05f), P(pz + 0.08f, y + 0.06f), P(pz, y + 0.13f), P(z1 - 0.1f, top - 0.02f));
                    g.Mat(c.black).At(s * (W * 0.5f - 0.002f), y, pz).Cyl(0.06f, 0.02f, 20, 0.005f);
                    g.At(0f, 0f, 0f);
                    for (int k = 0; k < 6; k++) { Quaternion q = Quaternion.Euler(k * 60f, 0f, 0f); g.Bolt(V(s * (W * 0.5f - 0.004f), y, pz) + q * V(0f, 0.078f, 0f), Rt * s, 0.009f); }
                }
                // Top guard plate behind the drum.
                g.Mat(c.second).At(0f, top + 0.0f, z1 + 0.0f, 14f, 0f, 0f).Box(W - 0.12f, 0.016f, 0.14f, 0.004f);
                g.Emit(c.t, "WeaponFork");
                ExtraBox(c, V(0f, y, (z1 + pz) * 0.5f), V(W, 0.2f, pz - z1 + 0.1f));
                cfg.weaponRadius = R;
                break;
            }
            case WeaponType.Hammer:
            {
                Geo g = Wedge(c, z1, 0.44f, W * 0.94f);
                c.parts.Add(g.Emit(c.t, "Wedge").transform);
                ExtraBox(c, V(0f, -0.16f, z1 + 0.14f), V(W * 0.92f, 0.16f, 0.28f));
                Geo m = new Geo();
                for (int s = -1; s <= 1; s += 2)
                {
                    // A-frame carrying the hammer axle, and the pneumatic rams that drive it.
                    m.Mat(c.steel).At(s * 0.15f, 0f, 0f).Prism(0.03f, 0.007f, P(-0.26f, top - 0.01f), P(0.22f, top - 0.01f), P(0.06f, top + 0.21f), P(-0.06f, top + 0.21f));
                    m.Mat(c.black).At(s * 0.177f, top + 0.16f, 0f).Cyl(0.045f, 0.03f, 20, 0.005f);
                    m.Mat(c.alu).At(0f, 0f, 0f).Tube(0.032f, 14, false, V(s * 0.23f, top + 0.05f, -0.42f), V(s * 0.23f, top + 0.10f, -0.16f));
                    m.Mat(c.bright).Tube(0.014f, 10, false, V(s * 0.23f, top + 0.10f, -0.17f), V(s * 0.23f, top + 0.15f, 0.0f));
                    m.Mat(c.pvcBlack).Tube(0.009f, 6, true, V(s * 0.23f, top + 0.07f, -0.42f), V(s * 0.2f, top + 0.14f, -0.5f), V(s * 0.1f, top + 0.12f, c.z0 + 0.22f));
                }
                m.Emit(c.t, "WeaponMount");
                break;
            }
            case WeaponType.Flipper:
            {
                // Wedge cheeks close the sides under the flipper plate.
                float pz = c.half - 0.45f, tip = pz + 0.86f;
                Geo g = new Geo();
                for (int s = -1; s <= 1; s += 2)
                    g.Mat(c.paint).At(s * (W * 0.5f - 0.03f), 0f, 0f).Prism(0.035f, 0.006f, P(pz - 0.06f, top - 0.05f), P(pz - 0.06f, bot), P(tip - 0.05f, Ground + 0.012f), P(tip, Ground + 0.016f));
                g.Mat(c.steel).At(0f, bot + 0.02f, pz + 0.22f, 3f, 0f, 0f).Box(W - 0.1f, 0.018f, 0.55f, 0.004f);
                // Main ram, seen when the flipper is up.
                g.Mat(c.alu).At(0f, 0f, 0f).Tube(0.055f, 18, false, V(0f, bot + 0.05f, pz + 0.05f), V(0f, bot + 0.12f, pz + 0.28f));
                g.Mat(c.pvcBlack).Tube(0.012f, 6, true, V(0.06f, bot + 0.07f, pz + 0.05f), V(0.18f, bot + 0.09f, pz + 0.1f), V(0.2f, bot + 0.06f, pz - 0.05f));
                g.Emit(c.t, "FlipperBase");
                ExtraBox(c, V(0f, -0.13f, pz + 0.22f), V(W, 0.2f, 0.5f));
                break;
            }
            default: // Crusher
            {
                Geo g = new Geo();
                for (int s = -1; s <= 1; s += 2)
                {
                    // Lower jaw tines slide under the opponent.
                    g.Mat(c.steel).At(s * 0.2f, 0f, 0f).Prism(0.09f, 0.008f, P(z1 - 0.05f, -0.03f), P(z1 - 0.05f, bot), P(z1 + 0.72f, Ground + 0.012f), P(z1 + 0.80f, Ground + 0.02f), P(z1 + 0.45f, -0.18f));
                    g.Mat(c.second).At(s * (W * 0.5f - 0.13f), 0f, 0f).Prism(0.24f, 0.007f, P(z1 - 0.02f, 0.1f), P(z1 - 0.02f, bot), P(z1 + 0.33f, Ground + 0.014f), P(z1 + 0.34f, Ground + 0.03f));
                    // Pivot towers.
                    g.Mat(c.steel).At(s * 0.15f, 0f, 0f).Prism(0.035f, 0.007f, P(c.half - 0.85f, top - 0.01f), P(c.half - 0.42f, top - 0.01f), P(c.half - 0.48f, top + 0.27f), P(c.half - 0.62f, top + 0.27f));
                    g.Mat(c.black).At(s * 0.18f, top + 0.2f, c.half - 0.55f).Cyl(0.05f, 0.03f, 20, 0.005f);
                }
                // Hydraulic cylinder and hoses.
                g.Mat(c.steel).At(0f, top + 0.045f, c.half - 1.35f).Box(0.16f, 0.07f, 0.1f, 0.008f);
                // The ram itself moves with the arm, see RamLink and BuildWeapon.
                Geo cyl = new Geo();
                cyl.Mat(c.accent).At(0f, 0f, 0f).Tube(0.055f, 18, false, V(0f, 0f, 0f), V(0f, 0f, 0.4f));
                cyl.Mat(c.black).At(0f, 0f, 0f).Cyl(0.035f, 0.15f, 16, 0.004f);
                cyl.Mat(c.steel).At(0f, 0f, 0f).Tube(0.062f, 18, false, V(0f, 0f, 0.37f), V(0f, 0f, 0.405f));
                Transform ram = cyl.Emit(c.t, "ClampRam", V(0f, top + 0.09f, c.half - 1.35f)).transform;
                Geo rodG = new Geo();
                rodG.Mat(c.bright).At(0f, 0f, 0f).Tube(0.026f, 14, false, V(0f, 0f, 0f), V(0f, 0f, 0.44f));
                rodG.Mat(c.steel).At(0f, 0f, 0.44f).Cyl(0.04f, 0.075f, 16, 0.004f);
                Transform rod = rodG.Emit(ram, "ClampRod").transform;
                RamLink link = ram.gameObject.AddComponent<RamLink>();
                link.rod = rod; link.rodLength = 0.44f; link.lug = ClawLug;
                g.Mat(c.pvcBlack).At(0f, 0f, 0f);
                for (int s = -1; s <= 1; s += 2) g.Tube(0.012f, 6, true, V(s * 0.05f, top + 0.09f, c.half - 1.3f), V(s * 0.16f, top + 0.13f, c.half - 1.2f), V(s * 0.2f, top + 0.02f, c.half - 1.02f));
                g.Emit(c.t, "WeaponMount");
                ExtraBox(c, V(0f, -0.17f, z1 + 0.16f), V(W * 0.92f, 0.13f, 0.3f));
                ExtraBox(c, V(0f, -0.235f, z1 + 0.5f), V(0.48f, 0.05f, 0.5f));
                break;
            }
        }
    }

    static Geo Wedge(Ctx c, float z, float len, float width)
    {
        Geo g = new Geo().Mat(c.second).At(0f, 0f, 0f).Prism(width, 0.008f, P(z - 0.02f, 0.14f), P(z - 0.02f, 0.02f), P(z + len * 0.55f, -0.2f), P(z + len, Ground + 0.012f), P(z + len + 0.01f, Ground + 0.028f));
        float ang = Mathf.Atan2(0.14f - Ground - 0.028f, len + 0.03f) * Mathf.Rad2Deg;
        g.Mat(c.hazard).At(0f, Ground + 0.106f, z + len - 0.075f, ang, 0f, 0f).Box(width - 0.02f, 0.008f, 0.09f, 0.002f, false);
        for (int k = -3; k <= 3; k++) g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(k * width * 0.14f, 0.095f, z + 0.045f), Quaternion.Euler(ang, 0f, 0f) * Up, 0.013f);
        return g;
    }

    // ------------------------------------------------------------------ weapons

    static Vector2[] ToothedDisc(float R, int teeth, float depth)
    {
        List<Vector2> o = new List<Vector2>();
        const int step = 9;
        for (int i = 0; i < teeth * step; i++)
        {
            float f = (i % step) / (float)step;
            // Each tooth ramps up and drops off sharply at its cutting face.
            float r = R * (1f - depth + depth * f * f * f * 1.35f);
            float a = -i * Mathf.PI * 2f / (teeth * step);
            o.Add(new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r));
        }
        return o.ToArray();
    }

    static readonly Vector3 ClawLug = new Vector3(0f, 0.13f, -0.1f);

    static void BuildWeapon(Ctx c, RobotConfig cfg, Rigidbody rb)
    {
        RobotFactory.RobotSpec sp = c.sp;
        float W = c.W, top = c.top, half = c.half, wMass = sp.wMass;
        Vector3 pos, axis = Vector3.right;
        bool limits = false;
        Geo g = new Geo();
        GameObject pivot = new GameObject("Weapon");
        pivot.transform.SetParent(c.t, false);
        Transform pt = pivot.transform;
        Vector3 colSize = Vector3.one * 0.1f, colPos = Vector3.zero, colRot = Vector3.zero;
        float R = cfg.weaponRadius;

        switch (sp.type)
        {
            case WeaponType.HorizontalBar:
            {
                pos = V(0f, 0f, c.z1 + R + 0.05f);
                axis = Vector3.up;
                float t = sp.name == "Tombstone" ? 0.075f : 0.06f;
                g.Mat(c.bright).At(0f, 0f, 0f, 0f, 0f, 90f).Prism(t, 0.008f,
                    P(0.12f, -0.16f), P(0.075f, -R + 0.2f), P(0.10f, -R + 0.03f), P(0.07f, -R + 0.005f), P(-0.065f, -R + 0.02f), P(-0.09f, -R + 0.26f), P(-0.12f, -0.16f),
                    P(-0.12f, 0.16f), P(-0.075f, R - 0.2f), P(-0.10f, R - 0.03f), P(-0.07f, R - 0.005f), P(0.065f, R - 0.02f), P(0.09f, R - 0.26f), P(0.12f, 0.16f));
                for (int s = -1; s <= 1; s += 2)
                {
                    // Bolted hard-steel impactors on opposite cutting edges.
                    g.Mat(c.accent).At(s * (R - 0.09f), 0f, s * 0.10f).Box(0.15f, t + 0.03f, 0.07f, 0.01f, false);
                    g.Mat(c.black).At(0f, 0f, 0f).Bolts(V(s * (R - 0.13f), t * 0.5f, s * 0.02f), V(s * (R - 0.05f), t * 0.5f, s * 0.02f), 2, Up, 0.013f);
                }
                g.Mat(c.black).At(0f, 0f, 0f, 0f, 0f, 90f).Cyl(0.095f, 0.15f, 28, 0.008f);
                g.Mat(c.steel).At(0f, 0f, 0f, 0f, 0f, 90f).Cyl(0.035f, 0.29f, 20, 0.006f);
                g.Mat(c.black).At(0f, 0f, 0f).Bolt(V(0f, 0.145f, 0f), Up, 0.03f);
                colSize = V(R * 2f, t, 0.18f);
                cfg.weaponInertia = wMass * 4f * R * R / 12f;
                break;
            }
            case WeaponType.VerticalDisc:
            {
                bool big = sp.name == "Nightmare";
                pos = V(0f, Ground + R + 0.035f, half + (big ? 0.18f : 0.12f));
                axis = Vector3.left; // spins upward at the front
                g.Mat(c.bright).At(0f, 0f, 0f).Prism(0.05f, 0.006f, ToothedDisc(R, big ? 3 : 2, big ? 0.17f : 0.2f));
                // Pocketed web.
                for (int k = 0; k < 6; k++)
                {
                    Quaternion q = Quaternion.Euler(k * 60f + 30f, 0f, 0f);
                    g.Mat(c.black).At(q * V(0f, R * 0.52f, 0f), q).Cyl(R * 0.14f, 0.054f, 24, 0.004f);
                    g.At(0f, 0f, 0f);
                    for (int s = -1; s <= 1; s += 2) g.Bolt(q * V(s * 0.04f, 0.085f, 0f), Rt * s, 0.011f);
                }
                g.Mat(c.accent).At(0f, 0f, 0f).Cyl(0.115f, 0.075f, 28, 0.006f);
                g.Mat(c.steel).At(0f, 0f, 0f).Cyl(0.03f, 0.3f, 18, 0.005f);
                colSize = V(0.05f, R * 1.45f, R * 1.45f);
                cfg.weaponInertia = 0.5f * wMass * R * R;
                break;
            }
            case WeaponType.Drum:
            {
                pos = V(0f, Ground + R + 0.03f, half + 0.13f);
                axis = Vector3.left;
                float h = W * 0.5f - 0.07f, r = R - 0.045f;
                g.Mat(c.steel).At(0f, 0f, 0f).Lathe(36, 0.008f, new Vector2(-h, 0f), new Vector2(-h, r * 0.94f), new Vector2(-h + 0.05f, r), new Vector2(-0.04f, r), new Vector2(-0.03f, r * 0.93f), new Vector2(0.03f, r * 0.93f), new Vector2(0.04f, r), new Vector2(h - 0.05f, r), new Vector2(h, r * 0.94f), new Vector2(h, 0f));
                for (int i = 0; i < 6; i++)
                {
                    // Helical pairs of bolted teeth.
                    float a = i * 60f, x = Mathf.Lerp(-h + 0.09f, h - 0.09f, (i % 3) / 2f) * (i < 3 ? 1f : -1f);
                    Quaternion q = Quaternion.Euler(a, 0f, 0f);
                    g.Mat(c.accent).At(q * V(x, r + 0.012f, 0f), q).Box(0.12f, 0.065f, 0.06f, 0.008f, false);
                    g.Mat(c.black).At(0f, 0f, 0f).Bolt(q * V(x, r + 0.044f, 0f), q * Up, 0.013f);
                }
                g.Mat(c.bright).At(0f, 0f, 0f).Cyl(0.035f, W - 0.02f, 18, 0.005f);
                colSize = V(h * 2f, R * 1.4f, R * 1.4f);
                cfg.weaponInertia = 0.6f * wMass * R * R;
                break;
            }
            case WeaponType.Hammer:
            {
                pos = V(0f, top + 0.16f, 0f);
                limits = true;
                // Box-section arm with a pointed hardened head.
                g.Mat(c.steel).At(0f, 0f, 0f).Prism(0.085f, 0.008f, P(-0.08f, -0.07f), P(0.08f, -0.07f), P(0.07f, 0.12f), P(0.04f, 0.86f), P(-0.04f, 0.86f), P(-0.07f, 0.12f));
                g.Mat(c.accent).At(0f, 0.45f, 0f).Box(0.1f, 0.12f, 0.13f, 0.006f, false);
                g.Mat(c.bright).At(0f, 0f, 0f).Prism(0.17f, 0.012f, P(-0.13f, 0.83f), P(0.10f, 0.83f), P(0.31f, 0.905f), P(0.31f, 0.935f), P(0.10f, 1.01f), P(-0.13f, 1.01f), P(-0.17f, 0.97f), P(-0.17f, 0.87f));
                g.Mat(c.black).At(0f, 0.92f, 0f).Box(0.19f, 0.09f, 0.11f, 0.008f, false);
                g.Mat(c.bright).At(0f, 0f, 0f).Cyl(0.032f, 0.4f, 18, 0.005f);
                colPos = V(0f, 0.92f, 0.05f); colSize = V(0.17f, 0.18f, 0.42f);
                cfg.weaponReach = V(0f, 0.92f, 0.2f); cfg.weaponRadius = 0.42f;
                cfg.weaponInertia = wMass * 0.55f;
                break;
            }
            case WeaponType.Flipper:
            {
                pos = V(0f, top - 0.03f, half - 0.45f);
                limits = true;
                float hw = W * 0.5f - 0.06f, Lp = 0.96f;
                float tilt = Mathf.Asin((pos.y - Ground - 0.02f) / Lp) * Mathf.Rad2Deg;
                Quaternion q = Quaternion.Euler(tilt, 0f, 0f);
                g.Mat(c.second).At(q * V(0f, 0f, Lp * 0.5f), q).Box(hw * 2f, 0.022f, Lp, 0.005f);
                g.Mat(c.steel).At(q * V(0f, 0.002f, Lp - 0.09f), q).Box(hw * 2f + 0.01f, 0.026f, 0.19f, 0.006f);
                g.Mat(c.hazard).At(q * V(0f, 0.0125f, Lp - 0.25f), q).Box(hw * 1.9f, 0.004f, 0.10f, 0.001f, false);
                g.Mat(c.accent);
                for (int s = -1; s <= 1; s += 2) g.At(q * V(s * hw * 0.5f, 0.0125f, Lp * 0.36f), q).Box(hw * 0.28f, 0.004f, 0.42f, 0.001f, false);
                for (int k = -2; k <= 2; k++)
                {
                    g.Mat(c.steel).At(q * V(k * hw * 0.42f, -0.03f, Lp * 0.42f), q).Box(0.02f, 0.045f, Lp * 0.75f, 0.004f, false);
                    g.Mat(c.black).At(k * hw * 0.42f, 0f, 0f).Cyl(0.034f, 0.11f, 16, 0.005f);
                    g.At(0f, 0f, 0f).Bolt(q * V(k * hw * 0.42f, 0.013f, 0.1f), q * Up, 0.012f);
                    g.Bolt(q * V(k * hw * 0.42f, 0.016f, Lp - 0.14f), q * Up, 0.012f);
                }
                colPos = q * V(0f, 0f, Lp * 0.5f); colRot = V(tilt, 0f, 0f); colSize = V(hw * 2f, 0.03f, Lp);
                cfg.weaponReach = q * V(0f, 0f, Lp * 0.72f); cfg.weaponRadius = 0.42f;
                cfg.weaponInertia = wMass * 0.32f;
                break;
            }
            default: // Crusher
            {
                pos = V(0f, top + 0.2f, half - 0.55f);
                limits = true;
                for (int s = -1; s <= 1; s += 2)
                    g.Mat(c.paint).At(s * 0.06f, 0f, 0f).Prism(0.035f, 0.008f, P(-0.14f, -0.03f), P(-0.12f, 0.08f), P(0.05f, 0.13f), P(0.38f, 0.17f), P(0.66f, 0.13f), P(0.84f, 0.01f), P(0.90f, -0.16f), P(0.80f, -0.13f), P(0.66f, 0.0f), P(0.42f, 0.05f), P(0.12f, -0.07f));
                // Hardened beak between the arm plates.
                g.Mat(c.bright).At(0f, 0f, 0f).Prism(0.084f, 0.008f, P(0.56f, 0.12f), P(0.72f, 0.09f), P(0.88f, -0.05f), P(0.93f, -0.34f), P(0.90f, -0.36f), P(0.80f, -0.12f), P(0.62f, 0.03f));
                g.Mat(c.black);
                foreach (Vector2 b in new[] { P(0.02f, 0.05f), P(0.3f, 0.1f), P(0.6f, 0.08f), P(0.76f, 0.02f) }) g.At(0f, b.y, b.x).Cyl(0.026f, 0.18f, 14, 0.004f);
                g.Mat(c.bright).At(0f, 0f, 0f).Cyl(0.04f, 0.36f, 20, 0.005f);
                // Horn that the hydraulic ram pushes.
                for (int s = -1; s <= 1; s += 2) g.Mat(c.steel).At(s * 0.055f, 0f, 0f).Prism(0.02f, 0.004f, P(-0.13f, 0.0f), P(-0.15f, 0.15f), P(-0.07f, 0.17f), P(0.04f, 0.1f));
                g.Mat(c.bright).At(ClawLug, Quaternion.identity).Cyl(0.018f, 0.16f, 14, 0.003f);
                RamLink link = c.t.GetComponentInChildren<RamLink>();
                if (link != null) link.arm = pt;
                colPos = V(0f, -0.02f, 0.62f); colSize = V(0.16f, 0.2f, 0.5f);
                cfg.weaponReach = V(0f, -0.35f, 0.915f); cfg.weaponRadius = 0.36f; // the point of the beak
                cfg.weaponInertia = wMass * 0.35f;
                break;
            }
        }
        g.Emit(pt, "WeaponMesh");
        // Weapons only collide with arena walls (see RobotController.ConfigureWeaponLayers); hits on robots use the energy model.
        GameObject cgo = new GameObject("WeaponCollider");
        cgo.transform.SetParent(pt, false);
        cgo.transform.localPosition = colPos;
        cgo.transform.localRotation = Quaternion.Euler(colRot);
        cgo.AddComponent<BoxCollider>().size = colSize;
        pt.localPosition = pos;
        foreach (RamLink l in c.t.GetComponentsInChildren<RamLink>()) l.Pose();
        foreach (Transform t in pivot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = RobotController.WeaponLayer;

        Rigidbody wrb = pivot.AddComponent<Rigidbody>();
        wrb.mass = wMass;
        wrb.linearDamping = 0f;
        wrb.angularDamping = 0.05f;
        wrb.interpolation = RigidbodyInterpolation.Interpolate;
        wrb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        wrb.maxAngularVelocity = 150f;

        HingeJoint joint = pivot.AddComponent<HingeJoint>();
        joint.connectedBody = rb;
        joint.autoConfigureConnectedAnchor = false;
        joint.anchor = Vector3.zero;
        joint.connectedAnchor = pos;
        joint.axis = axis;
        joint.useMotor = true;
        joint.motor = new JointMotor { targetVelocity = 0f, force = 0f, freeSpin = false };
        joint.useLimits = limits;
        if (limits) joint.limits = new JointLimits { min = sp.limMin, max = sp.limMax, bounciness = 0.05f, bounceMinVelocity = 0.5f, contactDistance = 2f };
    }
}
#endif

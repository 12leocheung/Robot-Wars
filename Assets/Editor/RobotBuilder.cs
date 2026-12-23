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
        public Material paint, second, accent, glow, steel, black, bright, alu, rubber, pvcRed, pvcBlack, cell, pcb, copper, hazard, lexan;
        public List<Transform> parts = new List<Transform>(), panels = new List<Transform>();
        public PhysicsMaterial hull;
        public float W, H, L, top, bot, half, z0, z1; // z0 / z1: rear and front of the main hull
        public float wheelF, wheelR;                   // axle positions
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
        c.lexan = SurfaceLibrary.Glass("Polycarbonate", new Color(0.55f, 0.62f, 0.66f, 0.04f), 0.86f);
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
        BuildArmour(c);
        BuildFront(c, cfg);
        AddWheel(c, "Wheel_FL", -1f, c.wheelF); AddWheel(c, "Wheel_FR", 1f, c.wheelF);
        AddWheel(c, "Wheel_RL", -1f, c.wheelR); AddWheel(c, "Wheel_RR", 1f, c.wheelR);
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
        // Batteries and motors sit on the floor plate, between the axles.
        cfg.centerOfMass = V(0f, -0.09f, (c.wheelF + c.wheelR) * 0.5f);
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
            foreach (float az in new[] { c.wheelF, c.wheelR })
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
        // Main power leads running through the bay.
        float batZ = BatteryZ(c), engZ = EngineZ(c), pcbZ = BoardZ(c);
        for (int s = -1; s <= 1; s += 2)
        {
            Material wire = s < 0 ? c.pvcRed : c.pvcBlack;
            g.Mat(wire).At(0f, 0f, 0f);
            g.Tube(0.011f, 6, true, V(s * 0.05f, -0.03f, batZ + 0.1f), V(s * 0.09f, 0.06f, batZ + 0.15f), V(s * 0.12f, 0.05f, pcbZ - 0.12f), V(s * 0.08f, -0.03f, pcbZ - 0.05f));
            g.Tube(0.011f, 6, true, V(s * 0.17f, -0.04f, pcbZ - 0.03f), V(s * W * 0.33f, 0.07f, pcbZ - 0.12f), V(s * W * 0.36f, 0.05f, batZ), V(s * W * 0.34f, 0.0f, engZ + 0.12f), V(s * W * 0.25f, -0.07f, engZ + 0.03f));
            g.Tube(0.007f, 5, true, V(s * 0.13f, -0.02f, pcbZ), V(s * W * 0.31f, 0.09f, pcbZ - 0.08f), V(s * W * 0.33f, 0.08f, batZ), V(s * W * 0.30f, -0.02f, engZ + 0.1f));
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

    static void BuildInternals(Ctx c)
    {
        float W = c.W, bot = c.bot;
        // Two shrink-wrapped lithium packs strapped to the floor plate.
        Geo b = new Geo();
        for (int s = -1; s <= 1; s += 2)
        {
            b.Mat(c.cell).At(s * 0.115f, 0f, 0f).Box(0.2f, 0.13f, 0.22f, 0.014f, false);
            b.Mat(c.pvcBlack).At(s * 0.115f, 0f, 0f).Box(0.206f, 0.136f, 0.035f, 0.004f, false);
            b.Mat(c.accent).At(s * 0.115f, 0.0665f, 0.065f).Box(0.12f, 0.003f, 0.05f, 0.001f, false);
        }
        b.Mat(c.alu).At(0f, -0.07f, 0f).Box(0.46f, 0.012f, 0.27f, 0.003f, false);
        c.parts.Add(b.Emit(c.t, "Battery", V(0f, bot + 0.10f, BatteryZ(c))).transform);

        // Twin brushed drive motors with gearboxes.
        Geo e = new Geo();
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * W * 0.215f;
            e.Mat(c.black).At(x, 0f, 0f).Cyl(0.082f, 0.24f, 24, 0.01f);
            e.Mat(c.alu).At(x + s * 0.135f, 0f, 0f).Box(0.06f, 0.175f, 0.175f, 0.01f, false);
            e.Mat(c.copper).At(x - s * 0.128f, 0f, 0f).Cyl(0.05f, 0.03f, 16, 0.004f);
            e.Mat(c.alu).At(x - s * 0.147f, 0f, 0f).Cyl(0.03f, 0.02f, 12, 0.003f);
            for (int k = -2; k <= 2; k++) e.Mat(c.black).At(x + k * 0.04f, 0f, 0f).Cyl(0.092f, 0.01f, 24, 0.002f);
            e.Mat(c.black).At(0f, 0f, 0f);
            for (int k = 0; k < 4; k++) e.Bolt(V(x + s * 0.135f, 0.088f, (k - 1.5f) * 0.045f), Up, 0.007f);
        }
        c.parts.Add(e.Emit(c.t, "Engine", V(0f, bot + 0.115f, EngineZ(c))).transform);

        // Speed controllers: finned heat sink with a receiver board on top.
        Geo m = new Geo();
        m.Mat(c.alu).At(0f, -0.03f, 0f).Box(0.36f, 0.04f, 0.17f, 0.004f, false);
        for (int k = 0; k < 13; k++) m.At(-0.165f + k * 0.0275f, 0.005f, 0f).Box(0.006f, 0.04f, 0.165f, 0.0015f, false);
        m.Mat(c.pcb).At(-0.02f, 0.034f, 0f).Box(0.22f, 0.006f, 0.13f, 0.001f, false);
        m.Mat(c.pvcBlack);
        m.At(-0.08f, 0.042f, 0.03f).Box(0.045f, 0.012f, 0.045f, 0.002f, false);
        m.At(0.0f, 0.042f, -0.02f).Box(0.03f, 0.01f, 0.05f, 0.002f, false);
        for (int k = 0; k < 4; k++) m.Mat(c.alu).At(0.055f, 0.05f, -0.045f + k * 0.03f, 0f, 0f, 90f).Cyl(0.01f, 0.03f, 10, 0.002f);
        m.Mat(c.glow).At(-0.1f, 0.04f, -0.045f).Box(0.012f, 0.008f, 0.012f, 0.002f, false);
        c.parts.Add(m.Emit(c.t, "Motherboard", V(0f, bot + 0.085f, BoardZ(c))).transform);

        // Pneumatic robots carry a gas bottle; the crusher carries a hydraulic pump.
        if (c.sp.type == WeaponType.Flipper || c.sp.type == WeaponType.Hammer)
        {
            Geo q = new Geo().Mat(c.accent).At(0f, 0f, 0f).Lathe(24, 0.02f, new Vector2(-0.24f, 0f), new Vector2(-0.24f, 0.05f), new Vector2(-0.2f, 0.072f), new Vector2(0.16f, 0.072f), new Vector2(0.21f, 0.03f), new Vector2(0.23f, 0.022f), new Vector2(0.23f, 0f));
            q.Mat(c.copper).At(0.25f, 0f, 0f).Cyl(0.02f, 0.05f, 6, 0.003f);
            for (int s = -1; s <= 1; s += 2) q.Mat(c.black).At(s * 0.12f, -0.012f, 0f).Box(0.03f, 0.17f, 0.16f, 0.006f, false);
            c.parts.Add(q.Emit(c.t, "GasBottle", V(0f, c.top + 0.075f, c.z0 + 0.13f)).transform);
        }
    }

    // ------------------------------------------------------------------ armour

    static void BuildArmour(Ctx c)
    {
        float W = c.W, H = c.H, top = c.top, midZ = (c.wheelF + c.wheelR) * 0.5f;
        float plateLen = Mathf.Max(0.3f, c.wheelF - c.wheelR - 0.16f);
        for (int s = -1; s <= 1; s += 2)
        {
            string side = s < 0 ? "L" : "R";
            // Bolt-on side plate.
            Geo p = new Geo().Mat(c.accent).At(0f, 0f, 0f).Prism(0.014f, 0.004f, P(-plateLen * 0.5f, -0.10f), P(plateLen * 0.5f, -0.10f), P(plateLen * 0.5f, 0.06f), P(plateLen * 0.5f - 0.06f, 0.12f), P(-plateLen * 0.5f + 0.06f, 0.12f), P(-plateLen * 0.5f, 0.06f));
            p.Mat(c.black).At(0f, 0f, 0f).Bolts(V(s * 0.007f, 0.085f, -plateLen * 0.33f), V(s * 0.007f, 0.085f, plateLen * 0.33f), 3, Rt * s, 0.011f);
            p.Bolts(V(s * 0.007f, -0.075f, -plateLen * 0.40f), V(s * 0.007f, -0.075f, plateLen * 0.40f), 3, Rt * s, 0.011f);
            c.panels.Add(p.Emit(c.t, "Panel_Side" + side, V(s * (W * 0.5f + 0.008f), 0f, midZ)).transform);

            // Deck plates over the front bulkhead.
            float pw = W * 0.5f - 0.16f;
            Geo d = new Geo().Mat(c.accent).At(0f, 0f, 0f).Box(pw, 0.014f, 0.19f, 0.004f);
            d.Mat(c.black).At(0f, 0f, 0f);
            for (int k = 0; k < 4; k++) d.Bolt(V((k < 2 ? 1 : -1) * (pw * 0.5f - 0.03f), 0.007f, (k % 2 == 0 ? 1 : -1) * 0.065f), Up, 0.010f);
            c.panels.Add(d.Emit(c.t, "Panel_Top" + side, V(s * (pw * 0.5f + 0.06f), top + 0.014f, c.z1 - 0.15f)).transform);

            // Outer wheel guards on the armoured machines; the rest run open wheels.
            string n = c.sp.name;
            if (n == "Dreadnought" || n == "Tornado" || n == "Slammer" || n == "The Ripper" || n == "Firestorm")
            {
                float gx = WheelX(c) + WheelW(c) * 0.5f + 0.045f - W * 0.5f;
                float r0 = c.wheelR - 0.24f, r1 = c.wheelF + 0.24f, gl = (r1 - r0) * 0.5f;
                bool skirt = n == "Tornado" || n == "Dreadnought";
                float hi = skirt ? 0.12f : 0.045f, lo = skirt ? -0.2f : -0.065f;
                Geo r = new Geo().Mat(skirt ? c.second : c.steel).At(s * gx, 0f, 0f).Prism(0.03f, 0.006f, P(-gl, lo + 0.05f), P(-gl + 0.08f, lo), P(gl - 0.08f, lo), P(gl, lo + 0.05f), P(gl, hi - 0.05f), P(gl - 0.1f, hi), P(-gl + 0.1f, hi), P(-gl, hi - 0.05f));
                r.Mat(c.steel).At(0f, 0f, 0f);
                foreach (float z in new[] { -gl + 0.05f, 0f, gl - 0.05f })
                {
                    r.Tube(0.018f, 10, false, V(0f, 0f, z), V(s * gx, 0f, z));
                    r.Mat(c.black).Bolt(V(s * (gx + 0.015f), 0f, z), Rt * s, 0.015f).Mat(c.steel);
                }
                if (skirt) r.Mat(c.hazard).At(s * (gx + 0.016f), hi - 0.05f, 0f).Box(0.004f, 0.05f, gl * 1.5f, 0.001f, false);
                c.parts.Add(r.Emit(c.t, "Rail" + side, V(s * W * 0.5f, 0f, (r0 + r1) * 0.5f)).transform);
            }
        }

        // Rear armour and bumper bar.
        Geo a = new Geo().Mat(c.second).At(0f, 0f, 0f).Box(W * 0.74f, H * 0.62f, 0.016f, 0.004f);
        a.Mat(c.black).At(0f, 0f, 0f).Bolts(V(-W * 0.33f, H * 0.24f, -0.008f), V(W * 0.33f, H * 0.24f, -0.008f), 5, Back, 0.012f);
        a.Bolts(V(-W * 0.33f, -H * 0.24f, -0.008f), V(W * 0.33f, -H * 0.24f, -0.008f), 5, Back, 0.012f);
        c.panels.Add(a.Emit(c.t, "Panel_Rear", V(0f, 0f, c.z0 - 0.002f)).transform);
        Geo bu = new Geo().Mat(c.hazard).At(0f, 0f, 0f).Prism(W * 0.92f, 0.006f, P(0.03f, -0.045f), P(-0.05f, -0.045f), P(-0.07f, 0f), P(-0.05f, 0.045f), P(0.03f, 0.045f));
        c.parts.Add(bu.Emit(c.t, "BumperR", V(0f, -0.14f, c.z0 - 0.035f)).transform);

        // Power light: tells everyone the robot is live.
        Geo l = new Geo().Mat(c.black).At(0f, 0f, 0f, 0f, 0f, 90f).Cyl(0.024f, 0.02f, 16, 0.003f);
        l.Mat(c.glow).At(0f, 0.018f, 0f, 0f, 0f, 90f).Cyl(0.016f, 0.03f, 12, 0.006f);
        c.parts.Add(l.Emit(c.t, "Eye", V(-W * 0.3f, top + 0.012f, c.z0 + 0.1f)).transform);
    }

    static float WheelW(Ctx c) { return c.sp.wheelR * 0.62f; }
    static float WheelX(Ctx c) { return c.W * 0.5f + 0.045f + WheelW(c) * 0.5f; }

    static void AddWheel(Ctx c, string name, float s, float z)
    {
        float r = c.sp.wheelR, w = WheelW(c), h = w * 0.5f;
        Geo g = new Geo();
        // Tyre carcass with rounded shoulders and moulded lugs.
        g.Mat(c.rubber).At(0f, 0f, 0f).Lathe(36, 0.022f, new Vector2(-h, r * 0.60f), new Vector2(-h, r * 0.90f), new Vector2(-h + 0.02f, r * 0.965f), new Vector2(h - 0.02f, r * 0.965f), new Vector2(h, r * 0.90f), new Vector2(h, r * 0.60f));
        const int lugs = 20;
        for (int i = 0; i < lugs; i++)
            for (int k = -1; k <= 1; k += 2)
            {
                float a = (i + (k > 0 ? 0.5f : 0f)) * 360f / lugs;
                Quaternion q = Quaternion.Euler(a, 0f, 0f);
                g.At(q * V(k * h * 0.5f, r * 0.965f, 0f), q * Quaternion.Euler(0f, k * 24f, 0f)).Box(h * 0.92f, r * 0.075f, r * 0.15f, 0.006f, false);
            }
        // Machined hub: dished rim, five spokes and a bolted centre.
        g.Mat(c.alu).At(0f, 0f, 0f).Lathe(32, 0.006f, new Vector2(-h * 0.9f, r * 0.52f), new Vector2(-h * 0.95f, r * 0.62f), new Vector2(h * 0.95f, r * 0.62f), new Vector2(h * 0.9f, r * 0.52f), new Vector2(h * 0.3f, r * 0.50f), new Vector2(-h * 0.3f, r * 0.50f), new Vector2(-h * 0.9f, r * 0.52f));
        for (int i = 0; i < 5; i++)
        {
            Quaternion q = Quaternion.Euler(i * 72f, 0f, 0f);
            g.Mat(c.alu).At(q * V(s * h * 0.35f, r * 0.34f, 0f), q).Box(w * 0.22f, r * 0.42f, r * 0.17f, 0.008f, false);
            g.Mat(c.black).At(0f, 0f, 0f).Bolt(q * V(s * (h * 0.8f), r * 0.14f, 0f), Rt * s, 0.009f);
        }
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
                g.Mat(c.accent).At(0f, 0f, 0f).Tube(0.055f, 18, false, V(0f, top + 0.07f, c.half - 1.35f), V(0f, top + 0.16f, c.half - 0.95f));
                g.Mat(c.bright).Tube(0.026f, 14, false, V(0f, top + 0.16f, c.half - 0.96f), V(0f, top + 0.24f, c.half - 0.62f));
                g.Mat(c.pvcBlack);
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
                colPos = V(0f, -0.02f, 0.62f); colSize = V(0.16f, 0.2f, 0.5f);
                cfg.weaponReach = V(0f, -0.2f, 0.86f); cfg.weaponRadius = 0.36f;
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

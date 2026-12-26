#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Runs once after scripts compile: builds textures, materials, 10 robot prefabs and the Arena scene.</summary>
[InitializeOnLoad]
public static class ArenaSceneBuilder
{
    private const string MarkerPath = "Library/ArenaBuilt.v1";
    private const string LogPath = "Library/ArenaBuilder.log";
    private const string ScenePath = "Assets/Scenes/Arena.unity";

    static ArenaSceneBuilder()
    {
        // Library is not in Git, so also check the scene: a fresh clone must not rebuild over committed work.
        if (NeedsFirstBuild())
        {
            EditorApplication.delayCall += () =>
            {
                if (NeedsFirstBuild()) BuildAll();
            };
        }
    }

    static bool NeedsFirstBuild()
    {
        return !File.Exists(MarkerPath) && !File.Exists(ScenePath);
    }

    [MenuItem("Robot Wars/Rebuild Arena")]
    public static void ForceBuild()
    {
        if (File.Exists(MarkerPath)) File.Delete(MarkerPath);
        BuildAll();
    }

    static void Log(string msg)
    {
        File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\n");
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    public static void BuildAll()
    {
        try
        {
            File.WriteAllText(LogPath, "ArenaBuilder start " + DateTime.Now + "\n");
            // Keep Play mode running while the Editor window is not focused.
            if (!PlayerSettings.runInBackground)
            {
                PlayerSettings.runInBackground = true;
                AssetDatabase.SaveAssets();
            }
            EnsureFolder("Assets/Resources");
            EnsureFolder(RobotBuilder.RobotDir);
            EnsureFolder(RobotBuilder.MatDir);
            EnsureFolder("Assets/Scenes");
            AssetDatabase.Refresh();

            EnsureFolder("Assets/Resources/FX");
            EnsureFolder("Assets/Meshes");
            SurfaceLibrary.EnsureTextures();
            SurfaceLibrary.BuildParticles();
            RenderSetup.Apply();

            List<RobotFactory.RobotSpec> specs = RobotFactory.Specs();
            List<string> built = new List<string>();
            foreach (RobotFactory.RobotSpec s in specs)
            {
                built.Add(RobotBuilder.BuildRobotPrefab(s));
            }
            Log("Robots built (" + built.Count + "): " + string.Join(", ", built));
            AssetDatabase.SaveAssets();

            Geo.BeginBank("Assets/Meshes/ArenaMeshes.asset");
            BuildScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            File.WriteAllText(MarkerPath, DateTime.Now.ToString("o"));
            Log("BUILD_OK");
        }
        catch (Exception e)
        {
            Log("BUILD_FAILED " + e);
            Debug.LogException(e);
        }
    }

    class WallKit { public Material red, black, steel, dark, frame, lexan, amber, print; public PhysicsMaterial phys; }

    /// <summary>One run of the inner wall: leaning red and black blocks, a steel rail and polycarbonate on top. Local +Z faces out.</summary>
    static void AddWall(Transform parent, string id, float yaw, float dist, float length, bool gate, WallKit k)
    {
        const float low = 0.95f, high = 2.45f, gateHalf = 2.1f;
        GameObject root = new GameObject("Wall_" + id);
        root.transform.SetParent(parent, false);
        root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        root.layer = RobotController.WallLayer;
        BoxCollider bc = root.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, high * 0.5f - 0.25f, dist + 0.25f);
        bc.size = new Vector3(length + 0.4f, high + 0.5f, 0.5f);
        bc.sharedMaterial = k.phys;

        // Blocks lean outwards and are cut on the slant, like the stripes on the real wall.
        Geo g = new Geo();
        int n = Mathf.Max(2, Mathf.RoundToInt(length / 0.8f));
        float w = length / n, slant = 0.22f;
        Quaternion lean = Quaternion.Euler(9f, 0f, 0f) * Quaternion.Euler(0f, -90f, 0f);
        for (int i = 0; i < n; i++)
        {
            float x = -length * 0.5f + (i + 0.5f) * w;
            if (gate && Mathf.Abs(x) < gateHalf + w * 0.4f) continue;
            float a = w * 0.5f - 0.004f, s0 = i == n - 1 ? 0f : slant * 0.5f, s1 = i == 0 ? 0f : slant * 0.5f;
            g.Mat(i % 2 == 0 ? k.red : k.black).At(new Vector3(x, 0f, dist + 0.035f), lean).Prism(0.07f, 0.008f, P(-a - s0, 0.01f), P(a - s1, 0.01f), P(a + s1, low), P(-a + s0, low));
        }
        g.Mat(k.dark).At(0f, low * 0.5f, dist + 0.3f).Box(length, low, 0.12f, 0.01f, false);
        for (int side = -1; side <= 1; side += 2)
        {
            float from = gate ? gateHalf : 0f, len = length * 0.5f - from, mid = side * (from + len * 0.5f);
            if (!gate && side > 0) break;
            if (!gate) { len = length; mid = 0f; }
            g.Mat(k.steel).At(mid, low + 0.03f, dist + 0.2f).Box(len, 0.06f, 0.3f, 0.012f);
            g.Mat(k.steel).At(mid, 0.02f, dist - 0.02f).Box(len, 0.035f, 0.1f, 0.006f, false);
            g.Mat(k.black).At(0f, 0f, 0f).Bolts(new Vector3(mid - len * 0.47f, low + 0.06f, dist + 0.12f), new Vector3(mid + len * 0.47f, low + 0.06f, dist + 0.12f), Mathf.RoundToInt(len / 0.5f), Vector3.up, 0.018f);
        }
        if (gate)
        {
            // Hydraulic entry gate: two ribbed steel doors in a heavy frame, rams behind, warning lamps on the posts.
            for (int s = -1; s <= 1; s += 2)
            {
                g.Mat(k.steel).At(s * (gateHalf - 0.1f), 0.85f, dist + 0.2f).Box(0.26f, 1.7f, 0.42f, 0.02f);
                g.Mat(k.dark).At(s * (gateHalf * 0.5f - 0.1f), 0.74f, dist + 0.12f).Box(gateHalf - 0.27f, 1.46f, 0.09f, 0.012f);
                for (int i = 0; i < 4; i++) g.Mat(k.steel).At(s * (0.3f + i * 0.45f), 0.74f, dist + 0.06f).Box(0.09f, 1.4f, 0.06f, 0.012f, false);
                for (int i = 0; i < 2; i++) g.Mat(k.steel).At(s * (gateHalf * 0.5f - 0.1f), 0.25f + i * 0.98f, dist + 0.055f).Box(gateHalf - 0.3f, 0.09f, 0.05f, 0.01f, false);
                Ram(g, new Vector3(s * 1.7f, 0.35f, dist + 1.5f), new Vector3(s * 0.9f, 1.0f, dist + 0.22f), 0.07f, k.dark, k.steel);
                g.Mat(k.amber).At(s * (gateHalf - 0.1f), 1.78f, dist + 0.2f, 0f, 0f, 90f).Cyl(0.075f, 0.13f, 18, 0.03f);
            }
            g.Mat(k.red).At(0f, 1.6f, dist + 0.2f).Box(gateHalf * 2f, 0.14f, 0.3f, 0.02f);
        }
        g.Emit(root.transform, "KickWall").isStatic = true;

        Geo f = new Geo().Mat(k.frame);
        Geo glass = new Geo().Mat(k.lexan);
        int runs = gate ? 2 : 1;
        for (int r = 0; r < runs; r++)
        {
            float len = gate ? length * 0.5f - gateHalf : length, mid = gate ? (r * 2 - 1) * (gateHalf + len * 0.5f) : 0f;
            int panes = Mathf.Max(1, Mathf.RoundToInt(len / 2.1f));
            for (int i = 0; i <= panes; i++)
            {
                float x = mid - len * 0.5f + len * i / panes;
                f.At(x, (low + high) * 0.5f, dist + 0.22f).Box(0.08f, high - low, 0.1f, 0.01f, false);
                f.At(x, 1.2f, dist + 0.62f, 20f, 0f, 0f).Box(0.06f, 2.5f, 0.06f, 0.006f, false);
            }
            f.At(mid, high, dist + 0.22f).Box(len, 0.07f, 0.1f, 0.01f, false);
            glass.At(mid, (low + high) * 0.5f, dist + 0.22f).Box(len, high - low, 0.012f, 0.002f, false);
        }
        GameObject screen = f.Emit(root.transform, "Screen_" + id);
        screen.isStatic = true;
        glass.Emit(screen.transform, "Polycarbonate").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>Outer safety enclosure: tall polycarbonate box round the trench.</summary>
    static void BuildEnclosure(Transform et, WallKit k)
    {
        const float r = 17f, high = 10.6f;
        Geo f = new Geo().Mat(k.frame);
        Geo glass = new Geo().Mat(k.lexan);
        for (int side = 0; side < 4; side++)
        {
            Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
            for (int i = 0; i < 8; i++) f.At(q * new Vector3(-r + i * r * 0.25f, high * 0.5f - 0.3f, r), q).Box(0.16f, high, 0.2f, 0.015f, false);
            foreach (float y in new[] { 0f, 3.6f, 7.1f, high - 0.3f }) f.At(q * new Vector3(0f, y, r), q).Box(r * 2f, 0.12f, 0.14f, 0.012f, false);
            glass.At(q * new Vector3(0f, high * 0.5f - 0.3f, r), q).Box(r * 2f, high, 0.014f, 0.002f, false);
            GameObject stop = new GameObject("EnclosureWall");
            stop.transform.SetParent(et, false);
            stop.transform.localRotation = q;
            stop.layer = RobotController.WallLayer;
            BoxCollider bc = stop.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 5f, r + 0.3f); bc.size = new Vector3(r * 2f + 1f, 12f, 0.6f);
        }
        GameObject go = f.Emit(et, "Enclosure");
        go.isStatic = true;
        go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        glass.Emit(go.transform, "Polycarbonate").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>Control tower behind the front wall, where the teams and the judges stand.</summary>
    static void BuildTower(Transform et, string name, float x, WallKit k, Material lamp)
    {
        const float w = 4.4f, d = 2.2f, y = 2.75f, z = 15.45f;
        Geo g = new Geo();
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                g.Mat(k.frame).At(x + sx * (w * 0.5f - 0.1f), 2.7f, z + sz * (d * 0.5f - 0.1f)).Box(0.18f, 5.6f, 0.18f, 0.012f, false);
        g.Mat(k.steel).At(x, y, z).Box(w, 0.14f, d, 0.012f);
        g.Mat(k.dark).At(x, y + 0.5f, z - d * 0.5f).Box(w, 0.95f, 0.08f, 0.012f);
        for (int i = 0; i < 6; i++) g.Mat(i % 2 == 0 ? k.red : k.black).At(x - w * 0.5f + (i + 0.5f) * w / 6f, y - 0.16f, z - d * 0.5f - 0.02f).Box(w / 6f - 0.01f, 0.3f, 0.06f, 0.01f, false);
        g.Mat(k.dark).At(x, 5.5f, z).Box(w + 0.2f, 0.14f, d + 0.2f, 0.02f);
        g.Mat(k.dark).At(x, 4.1f, z + d * 0.5f).Box(w, 2.7f, 0.06f, 0.01f, false);
        g.Mat(lamp).At(x, 5.4f, z - 0.3f).Box(w * 0.8f, 0.04f, 0.12f, 0.006f, false);
        // Control desk with switches and two radio masts.
        g.Mat(k.dark).At(x, y + 0.95f, z - 0.62f, -14f, 0f, 0f).Box(w - 0.6f, 0.08f, 0.55f, 0.012f);
        for (int i = 0; i < 9; i++) g.Mat(i % 3 == 0 ? k.red : k.steel).At(x + (i - 4f) * 0.4f, y + 1.01f, z - 0.62f, 76f, 0f, 0f).Box(0.1f, 0.1f, 0.03f, 0.008f, false);
        for (int s = -1; s <= 1; s += 2) g.Mat(k.steel).At(0f, 0f, 0f).Tube(0.012f, 6, false, new Vector3(x + s * 1.9f, 5.5f, z), new Vector3(x + s * 1.9f, 6.6f, z));
        GameObject go = g.Emit(et, name);
        go.isStatic = true;
        go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        new Geo().Mat(k.lexan).At(x, y + 1.8f, z - d * 0.5f).Box(w - 0.3f, 1.65f, 0.03f, 0.004f, false).Emit(go.transform, "BulletproofGlass").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static void AddSpot(Vector3 pos, Vector3 target, Color color, float intensity, float angle, bool shadows)
    {
        GameObject go = new GameObject("ArenaSpot");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(target - pos);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = color;
        l.intensity = intensity;
        l.range = 34f;
        l.spotAngle = angle;
        l.innerSpotAngle = angle * 0.55f;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        l.shadowStrength = 0.9f;
    }

    /// <summary>Lighting truss, lamp heads, and the dark, empty hall around the arena.</summary>
    static void BuildHall(Transform et, WallKit kit, Material frame, Material dark, Material lamp)
    {
        Geo g = new Geo();
        const float y = 10.5f, r = 11f;
        for (int side = 0; side < 4; side++)
        {
            Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
            Vector3 T(float x, float h, float z) { return q * new Vector3(x, h, z); }
            g.Mat(frame).At(0f, 0f, 0f);
            foreach (Vector2 o in new[] { new Vector2(0f, 0f), new Vector2(0.4f, 0f), new Vector2(0.2f, 0.36f) })
                g.Tube(0.03f, 8, false, T(-r - 0.4f, y + o.y, r + o.x), T(r + 0.4f, y + o.y, r + o.x));
            for (int i = 0; i < 22; i++)
            {
                float x = -r + i, x2 = x + 0.5f;
                g.Tube(0.012f, 5, false, T(x, y, r), T(x2, y + 0.36f, r + 0.2f), T(x + 1f, y, r));
                g.Tube(0.012f, 5, false, T(x, y, r + 0.4f), T(x2, y + 0.36f, r + 0.2f), T(x + 1f, y, r + 0.4f));
            }
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = T(-r + 1.7f + i * 3.7f, y - 0.42f, r + 0.2f);
                Quaternion aim = Quaternion.LookRotation(new Vector3(p.x * 0.35f, 0f, p.z * 0.35f) - p);
                g.Mat(dark).At(p, aim * Quaternion.Euler(0f, 90f, 0f)).Cyl(0.19f, 0.44f, 20, 0.02f);
                g.Mat(lamp).At(p + aim * Vector3.forward * 0.225f, aim * Quaternion.Euler(0f, 90f, 0f)).Cyl(0.165f, 0.02f, 20, 0.004f);
            }
        }
        // Soft boxes over the centre: they give the metal long, clean reflections.
        for (int i = -1; i <= 1; i++)
        {
            g.Mat(dark).At(i * 5f, y + 0.1f, 0f).Box(1.3f, 0.16f, 12f, 0.02f, false);
            g.Mat(lamp).At(i * 5f, y, 0f).Box(1.1f, 0.05f, 11.7f, 0.01f, false);
        }
        GameObject rig = g.Emit(et, "LightingRig");
        rig.isStatic = true;
        rig.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Hall floor outside the arena only: below the arena is the shaft of the pit.
        Geo og = new Geo().Mat(dark);
        for (int side = 0; side < 4; side++) og.At(Quaternion.Euler(0f, side * 90f, 0f) * new Vector3(0f, -0.35f, 26.4f), Quaternion.Euler(0f, side * 90f, 0f)).Box(80f, 0.1f, 27.2f, 0.02f, false);
        GameObject outer = og.Emit(et, "HallFloor");
        outer.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        // Ground only in the trench: under the arena it would close the pit.
        for (int side = 0; side < 4; side++)
        {
            bool ns = side < 2;
            float far = (side % 2 * 2 - 1) * 16.5f;
            BoxCollider ground = outer.AddComponent<BoxCollider>();
            ground.center = new Vector3(ns ? 0f : far, -0.6f, ns ? far : 0f);
            ground.size = ns ? new Vector3(40f, 0.6f, 7f) : new Vector3(7f, 0.6f, 40f);
        }
        BuildTower(et, "Tower_A", -6.6f, kit, lamp);
        BuildTower(et, "Tower_B", 6.6f, kit, lamp);

        // Corrugated hall walls with banners, washed in coloured light.
        Material sheet = SurfaceLibrary.Make("HallSheet", new Color(0.42f, 0.42f, 0.45f), new SurfaceLibrary.Look { smooth = 0.35f, edge = 0.1f, scratch = 0.2f, grime = 0.5f });
        Geo hall = new Geo();
        RobotBuilder.Prints flags = new RobotBuilder.Prints();
        Color[] wash = { new Color(1f, 0.06f, 0.05f), new Color(0.45f, 0.08f, 1f), new Color(0.06f, 0.2f, 1f) };
        for (int side = 0; side < 4; side++)
        {
            Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
            hall.Mat(sheet).At(q * new Vector3(0f, 7f, 28.4f), q).Box(57f, 15f, 0.2f, 0.02f, false);
            for (int i = 0; i < 63; i++) hall.At(q * new Vector3(-27.9f + i * 0.9f, 7f, 28.25f), q).Box(0.42f, 15f, 0.12f, 0.03f, false);
            hall.Mat(frame);
            for (int i = -2; i <= 2; i++) hall.At(q * new Vector3(i * 11f, 7f, 28f), q).Box(0.35f, 15f, 0.4f, 0.02f, false);
            hall.At(q * new Vector3(0f, 9f, 28f), q).Box(57f, 0.3f, 0.3f, 0.02f, false);
            for (int i = -1; i <= 1; i++)
            {
                flags.Add(q * new Vector3(i * 11f - 5.5f, 9.8f, 27.7f), q * Vector3.back, Vector3.up, 7.2f, 1.8f, 1024f, 768f, 512f, 128f);
                GameObject lg = new GameObject("HallLight");
                lg.transform.SetParent(et, false);
                lg.transform.position = q * new Vector3(i * 15f, 5f, 21f);
                lg.transform.rotation = Quaternion.LookRotation(q * new Vector3(0f, 0.35f, 1f));
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Spot; l.color = wash[(i + 1 + side) % 3]; l.intensity = 260f; l.range = 22f; l.spotAngle = 105f; l.innerSpotAngle = 40f;
                l.shadows = LightShadows.None;
            }
        }
        GameObject hw = hall.Emit(et, "HallWalls");
        hw.isStatic = true;
        hw.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        flags.Emit(hw.transform, "Banners", kit.print);
    }

    static void BuildScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Arena surfaces.
        Material floorM = SurfaceLibrary.Make("ArenaFloor", new Color(0.52f, 0.525f, 0.53f), new SurfaceLibrary.Look { metallic = 0.6f, smooth = 0.84f, edge = 0.3f, scratch = 0.8f, grime = 0.3f, bump = 0.22f, tiling = 0.5f, panel = 1.3f, bare = new Color(0.42f, 0.42f, 0.43f) });
        Material redM = SurfaceLibrary.Make("ArenaRed", new Color(0.5f, 0.022f, 0.016f), new SurfaceLibrary.Look { smooth = 0.6f, edge = 0.6f, scratch = 0.7f, grime = 0.4f, tiling = 0.7f });
        Material blockM = SurfaceLibrary.Make("ArenaBlack", new Color(0.022f, 0.022f, 0.025f), new SurfaceLibrary.Look { smooth = 0.6f, edge = 0.6f, scratch = 0.7f, grime = 0.4f, tiling = 0.7f });
        Material redLineM = SurfaceLibrary.Make("ArenaRedLine", new Color(0.55f, 0.03f, 0.022f), new SurfaceLibrary.Look { smooth = 0.55f, edge = 0.3f, scratch = 1f, grime = 0.5f, tiling = 0.7f });
        Material redStripeM = SurfaceLibrary.Make("ArenaRedStripe", new Color(0.55f, 0.03f, 0.022f), new SurfaceLibrary.Look { smooth = 0.5f, edge = 0.3f, scratch = 1f, grime = 0.5f, tiling = 0.7f, stripe = 0.9f });
        Material frameM = SurfaceLibrary.Make("ArenaPillar", new Color(0.03f, 0.03f, 0.033f), new SurfaceLibrary.Look { smooth = 0.45f, edge = 0.7f, grime = 0.4f });
        Material hallM = SurfaceLibrary.Plastic("HallDark", new Color(0.03f, 0.031f, 0.036f), 0.2f);
        Material lampM = SurfaceLibrary.Glow("LampGlow", new Color(1f, 0.95f, 0.87f), 9f);
        Material lexanM = SurfaceLibrary.Glass("ArenaPolycarbonate", new Color(0.35f, 0.42f, 0.46f, 0.05f), 0.92f);

        Material amberM = SurfaceLibrary.Glow("HazardWarning", new Color(1f, 0.32f, 0.03f), 8f);

        // Hazard and house robot materials.
        Material blackM = SurfaceLibrary.Rubber();
        Material bladeM = SurfaceLibrary.Steel("HazardBlade", 0.66f, 0.78f);
        Material pitM = SurfaceLibrary.Plastic("PitDark", new Color(0.006f, 0.006f, 0.007f), 0.1f);
        Material coverM = SurfaceLibrary.Make("PitCover", new Color(0.2f, 0.2f, 0.21f), new SurfaceLibrary.Look { metallic = 0.8f, smooth = 0.5f, edge = 0.8f, scratch = 0.9f, grime = 0.7f });
        string physPath = RobotBuilder.MatDir + "/ArenaPhysics.physicMaterial";
        PhysicsMaterial phys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(physPath);
        if (phys == null || Mathf.Abs(phys.dynamicFriction - 0.55f) > 0.001f || Mathf.Abs(phys.bounciness - 0.08f) > 0.001f || phys.bounceCombine != PhysicsMaterialCombine.Average)
        {
            phys = RobotBuilder.WritePhysicsMaterial(physPath, "ArenaPhysics", 0.55f, 0.65f, 0.08f, (int)PhysicsMaterialCombine.Average, (int)PhysicsMaterialCombine.Average);
        }

        // ---------- arena geometry ----------
        GameObject env = new GameObject("Arena");
        Transform et = env.transform;

        // The floor is built around the pit: a hole 2.6 m square at z 5.9 to 8.5.
        string[] floorNames = { "Floor_N", "Floor_S", "Floor_W", "Floor_E" };
        Vector3[] floorPos =
        {
            new Vector3(0f, -0.25f, 10.75f),
            new Vector3(0f, -0.25f, -3.55f),
            new Vector3(-7.15f, -0.25f, 7.2f),
            new Vector3(7.15f, -0.25f, 7.2f)
        };
        Vector3[] floorSize =
        {
            new Vector3(26f, 0.5f, 4.5f),
            new Vector3(26f, 0.5f, 18.9f),
            new Vector3(11.7f, 0.5f, 2.6f),
            new Vector3(11.7f, 0.5f, 2.6f)
        };
        for (int i = 0; i < floorNames.Length; i++)
        {
            // Square edges, so the joints between the pieces cannot be seen.
            GameObject fp = new Geo().Mat(floorM).Box(floorSize[i].x, floorSize[i].y, floorSize[i].z, 0f, false).Emit(et, floorNames[i], floorPos[i]);
            BoxCollider fc = fp.AddComponent<BoxCollider>();
            fc.size = floorSize[i]; fc.sharedMaterial = phys;
            fp.isStatic = true;
        }

        // Corner Patrol Zones: black outline on the floor, red and black stripes along the walls.
        Geo marks = new Geo();
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                const float z0 = 7.9f;
                marks.Mat(blockM).At(sx * z0, 0.003f, sz * (z0 + 2.5f)).Box(0.16f, 0.005f, 5.1f, 0.001f, false);
                marks.At(sx * (z0 + 2.55f), 0.003f, sz * z0).Box(4.94f, 0.005f, 0.16f, 0.001f, false);
                marks.Mat(redStripeM).At(sx * (z0 + 1.25f), 0.003f, sz * 12.72f).Box(2.3f, 0.005f, 0.42f, 0.001f, false);
                marks.At(sx * 12.72f, 0.003f, sz * (z0 + 1.25f), 0f, 90f, 0f).Box(2.3f, 0.005f, 0.42f, 0.001f, false);
                marks.At(sx * 11.5f, 0.003f, sz * 11.5f, 0f, sx * sz * 45f, 0f).Box(3.5f, 0.005f, 0.42f, 0.001f, false);
            }
        GameObject marksGo = marks.Emit(et, "FloorMarkings");
        marksGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        WallKit kit = new WallKit { red = redM, black = blockM, steel = SurfaceLibrary.Steel("HazardSteel", 0.34f, 0.5f), dark = SurfaceLibrary.Paint("HazardDark", new Color(0.055f, 0.058f, 0.065f)), frame = frameM, lexan = lexanM, amber = amberM, print = SurfaceLibrary.Printed(), phys = phys };
        // Front wall (north) carries the tyre; the other three have an entry gate.
        AddWall(et, "N", 0f, 13f, 20.8f, false, kit);
        AddWall(et, "E", 90f, 13f, 20.8f, true, kit);
        AddWall(et, "S", 180f, 13f, 20.8f, true, kit);
        AddWall(et, "W", 270f, 13f, 20.8f, true, kit);
        string[] corner = { "NE", "SE", "SW", "NW" };
        for (int i = 0; i < 4; i++) AddWall(et, corner[i], 45f + i * 90f, 16.546f, 3.68f, false, kit);
        BuildEnclosure(et, kit);
        BuildHall(et, kit, frameM, hallM, lampM);

        // ---------- hazards ----------
        BuildHazards(et, kit, pitM, coverM, blackM, bladeM, redLineM);

        // ---------- house robots ----------
        BuildHouseRobots(et);

        // ---------- lighting ----------
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.36f, 0.39f, 0.45f);
        RenderSettings.ambientEquatorColor = new Color(0.2f, 0.21f, 0.235f);
        RenderSettings.ambientGroundColor = new Color(0.1f, 0.096f, 0.09f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.02f, 0.024f, 0.032f);
        RenderSettings.fogDensity = 0.011f;

        GameObject sunGo = new GameObject("KeyLight");
        sunGo.transform.rotation = Quaternion.Euler(62f, -28f, 0f);
        Light sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.955f, 0.89f);
        sun.intensity = 3.4f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.92f;
        RenderSettings.sun = sun;

        // Cool back light from the north rig separates the robots from the floor; warm light fills from the south.
        AddSpot(new Vector3(-9f, 10f, 11f), new Vector3(-1.5f, 0f, -1f), new Color(0.72f, 0.84f, 1f), 100f, 66f, false);
        AddSpot(new Vector3(9f, 10f, 11f), new Vector3(1.5f, 0f, -1f), new Color(0.82f, 0.9f, 1f), 100f, 66f, false);
        AddSpot(new Vector3(-11f, 10f, -10f), new Vector3(-1f, 0f, 2f), new Color(1f, 0.42f, 0.3f), 95f, 68f, false);
        AddSpot(new Vector3(11f, 10f, -10f), new Vector3(1f, 0f, 2f), new Color(0.62f, 0.45f, 1f), 95f, 68f, false);

        // Reflections of the rig and arena, captured once when the scene loads.
        GameObject probeGo = new GameObject("ReflectionProbe");
        probeGo.transform.position = new Vector3(0f, 2.2f, 0f);
        ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        probe.resolution = 256;
        probe.hdr = true;
        probe.boxProjection = true;
        probe.center = new Vector3(0f, 3.1f, 0f);
        probe.size = new Vector3(27f, 11.6f, 27f);
        probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor = new Color(0.03f, 0.035f, 0.045f);
        probe.intensity = 1f;

        // ---------- post-processing ----------
        GameObject volGo = new GameObject("PostProcessing");
        Volume vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = RenderSetup.ArenaProfile();

        // ---------- camera ----------
        GameObject camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.008f, 0.01f, 0.014f);
        cam.fieldOfView = 46f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 80f;
        UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camData.antialiasingQuality = AntialiasingQuality.Medium;
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<ArenaCamera>();
        camGo.transform.position = new Vector3(0f, 9f, -15f);
        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0f, 0f) - camGo.transform.position);

        // ---------- game manager ----------
        GameObject gm = new GameObject("GameManager");
        gm.AddComponent<ArenaGame>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    // ------------------------------------------------------------------
    // Hazards
    // ------------------------------------------------------------------

    /// <summary>Red border round a floor hazard.</summary>
    static void Border(Geo g, Material red, float half, float width)
    {
        g.Mat(red);
        for (int s = -1; s <= 1; s += 2)
        {
            g.At(s * (half + width * 0.5f), 0.004f, 0f).Box(width, 0.007f, (half + width) * 2f, 0.001f, false);
            g.At(0f, 0.004f, s * (half + width * 0.5f)).Box(half * 2f, 0.007f, width, 0.001f, false);
        }
    }

    static Transform Spot(Transform et, string name, Vector3 pos, float yaw)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(et, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return go.transform;
    }

    static void BuildHazards(Transform et, WallKit k, Material pitM, Material coverM, Material rubberM, Material bladeM, Material redLine)
    {
        // ---- The Pit: two trapdoors over a deep shaft with scrap at the bottom. ----
        Vector3 c = ArenaHazards.PitCenter;
        const float deep = ArenaHazards.PitDepth, half = 1.3f;
        Material wallM = SurfaceLibrary.Make("PitWall", new Color(0.16f, 0.15f, 0.14f), new SurfaceLibrary.Look { metallic = 0.3f, smooth = 0.35f, edge = 0.6f, scratch = 0.9f, grime = 1f, bump = 0.7f, tiling = 0.6f, panel = 0.65f });
        Material rustM = SurfaceLibrary.Make("PitRust", new Color(0.2f, 0.085f, 0.04f), new SurfaceLibrary.Look { metallic = 0.4f, smooth = 0.25f, edge = 0.5f, scratch = 0.6f, grime = 0.9f, bump = 0.8f });
        Material stripeM = SurfaceLibrary.Hazard("HazardYellow", 0.16f);
        Transform pit = Spot(et, "PitBorder", c, 0f);
        Geo pg = new Geo();
        Border(pg, redLine, half, 0.16f);
        pg.Emit(pit, "Border").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Geo shaft = new Geo();
        GameObject well = new GameObject("PitShaft");
        well.transform.SetParent(pit, false);
        for (int i = 0; i < 4; i++)
        {
            Quaternion q = Quaternion.Euler(0f, i * 90f, 0f);
            shaft.Mat(wallM).At(q * new Vector3(0f, (deep - 0.2f) * 0.5f, half + 0.075f), q).Box(half * 2f + 0.3f, -deep + 0.2f, 0.14f, 0f, false);
            // Lip, ribs, a rail half way down and streaks of rust below it.
            shaft.Mat(stripeM).At(q * new Vector3(0f, -0.1f, half + 0.001f), q).Box(half * 2f, 0.12f, 0.012f, 0.002f, false);
            for (int m = -1; m <= 1; m += 2) shaft.Mat(k.frame).At(q * new Vector3(m * 0.62f, deep * 0.5f - 0.7f, half - 0.02f), q).Box(0.09f, -deep - 1.5f, 0.05f, 0.008f, false);
            shaft.Mat(rustM).At(q * new Vector3(0f, -2.05f, half - 0.02f), q).Box(half * 2f, 0.1f, 0.05f, 0.008f, false);
            shaft.Mat(k.black).At(0f, 0f, 0f).Bolts(q * new Vector3(-1.15f, -2.05f, half - 0.045f), q * new Vector3(1.15f, -2.05f, half - 0.045f), 7, q * Vector3.back, 0.018f);
            BoxCollider wall = well.AddComponent<BoxCollider>();
            wall.center = q * new Vector3(0f, (deep - 0.6f) * 0.5f - 0.2f, half + 0.27f);
            Vector3 size = q * new Vector3(half * 2f + 1f, -deep, 0.5f);
            wall.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            wall.sharedMaterial = k.phys;
        }
        // Ladder in the far wall.
        for (int m = -1; m <= 1; m += 2) shaft.Mat(k.steel).At(0f, 0f, 0f).Tube(0.02f, 8, false, new Vector3(0.85f + m * 0.2f, -1.4f, half - 0.09f), new Vector3(0.85f + m * 0.2f, deep, half - 0.09f));
        for (int i = 0; i < 8; i++) shaft.Tube(0.014f, 6, false, new Vector3(0.65f, -1.55f - i * 0.26f, half - 0.09f), new Vector3(1.05f, -1.55f - i * 0.26f, half - 0.09f));
        shaft.Mat(wallM).At(0f, deep - 0.06f, 0f).Box(half * 2f + 0.2f, 0.12f, half * 2f + 0.2f, 0f, false);
        BoxCollider bed = well.AddComponent<BoxCollider>();
        bed.center = new Vector3(0f, deep - 0.5f, 0f); bed.size = new Vector3(4f, 1f, 4f); bed.sharedMaterial = k.phys;
        // What earlier fights left behind: tyres, girders, bent plate, a chain, half a saw blade.
        Vector4[] tyres = { new Vector4(-0.72f, 0.12f, -0.7f, 4f), new Vector4(0.55f, 0.13f, -0.82f, -5f), new Vector4(-0.75f, 0.12f, 0.6f, 3f), new Vector4(-0.62f, 0.36f, -0.05f, 13f), new Vector4(0.8f, 0.13f, 0.35f, 2f), new Vector4(0.25f, 0.35f, -0.6f, -11f) };
        for (int i = 0; i < tyres.Length; i++)
        {
            Vector3 tp = new Vector3(tyres[i].x, deep + tyres[i].y, tyres[i].z);
            Quaternion q = Quaternion.Euler(tyres[i].w, i * 47f, 90f + tyres[i].w * 0.6f);
            float R = 0.38f + 0.04f * (i % 3);
            shaft.Mat(rubberM).At(tp, q).Lathe(28, 0.01f, new Vector2(-0.09f, R * 0.56f), new Vector2(-0.12f, R * 0.7f), new Vector2(-0.11f, R * 0.92f), new Vector2(-0.07f, R), new Vector2(0.07f, R), new Vector2(0.11f, R * 0.92f), new Vector2(0.12f, R * 0.7f), new Vector2(0.09f, R * 0.56f));
            if (i % 3 == 1) shaft.Mat(rustM).At(tp, q).Lathe(24, 0.005f, new Vector2(-0.02f, 0.04f), new Vector2(-0.03f, R * 0.42f), new Vector2(-0.09f, R * 0.57f), new Vector2(0.09f, R * 0.57f), new Vector2(0.03f, R * 0.42f), new Vector2(0.02f, 0.04f));
            GameObject tc = new GameObject("PitTyre");
            tc.transform.SetParent(pit, false); tc.transform.localPosition = tp; tc.transform.localRotation = q;
            BoxCollider b = tc.AddComponent<BoxCollider>(); b.size = new Vector3(0.22f, R * 1.45f, R * 1.45f); b.sharedMaterial = k.phys;
        }
        shaft.Mat(rustM).At(0.1f, deep + 0.09f, 0.55f, 0f, 28f, 0f).Box(1.7f, 0.02f, 0.14f, 0.003f, false).At(0.1f, deep + 0.17f, 0.55f, 0f, 28f, 0f).Box(1.7f, 0.14f, 0.02f, 0.003f, false).At(0.1f, deep + 0.25f, 0.55f, 0f, 28f, 0f).Box(1.7f, 0.02f, 0.14f, 0.003f, false);
        shaft.Mat(k.red).At(-0.2f, deep + 0.05f, 1.02f, 12f, -20f, 6f).Box(0.7f, 0.012f, 0.4f, 0.003f, false);
        shaft.Mat(k.steel).At(0.95f, deep + 0.3f, -0.25f, 24f, 60f, 70f).Prism(0.012f, 0.002f, Saw(0.34f, 18));
        shaft.At(1.0f, deep + 0.05f, -0.95f, 8f, 33f, -4f).Box(0.5f, 0.012f, 0.35f, 0.003f, false);
        Vector3[] chain = new Vector3[9];
        for (int i = 0; i < 9; i++) chain[i] = new Vector3(-1.05f + i * 0.2f, deep + 0.05f + 0.03f * (i % 2), 0.15f + 0.22f * Mathf.Sin(i * 1.1f));
        for (int i = 0; i + 1 < 9; i++) for (int m = 0; m < 3; m++) shaft.At(Vector3.Lerp(chain[i], chain[i + 1], m / 3f), Quaternion.LookRotation(chain[i + 1] - chain[i]) * Quaternion.Euler(0f, 0f, m % 2 * 90f)).Box(0.035f, 0.012f, 0.085f, 0.005f, false);
        shaft.Emit(pit, "PitInside").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        GameObject hzGo = new GameObject("ArenaHazards");
        hzGo.transform.SetParent(et, false);
        ArenaHazards hz = hzGo.AddComponent<ArenaHazards>();
        hz.doors = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            Geo d = new Geo();
            d.Mat(coverM).At(s * 0.6445f, -0.02f, 0f).Box(1.283f, 0.04f, 2.57f, 0.003f, false);
            for (int m = -1; m <= 1; m++) d.Mat(k.steel).At(s * 0.64f, -0.06f, m * 0.95f).Box(1.2f, 0.05f, 0.08f, 0.005f, false);
            for (int m = -2; m <= 2; m++) d.Mat(k.steel).At(s * 0.03f, -0.045f, m * 0.5f, 0f, 90f, 0f).Cyl(0.022f, 0.22f, 12, 0.003f);
            d.Mat(k.black).At(0f, 0f, 0f).Bolts(new Vector3(s * 0.12f, 0f, -1.2f), new Vector3(s * 0.12f, 0f, 1.2f), 9, Vector3.up, 0.012f);
            GameObject leaf = d.Emit(et, "PitDoor", new Vector3(c.x - s * half, 0f, c.z));
            BoxCollider b = leaf.AddComponent<BoxCollider>();
            b.center = new Vector3(s * 0.6445f, -0.05f, 0f); b.size = new Vector3(1.283f, 0.1f, 2.57f); b.sharedMaterial = k.phys;
            Rigidbody rb = leaf.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false; rb.mass = 200f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            hz.doors[i] = leaf.transform;
        }
        GameObject lamp = new GameObject("PitLight");
        lamp.transform.SetParent(pit, false);
        lamp.transform.localPosition = new Vector3(0f, -1.5f, 0f);
        Light pl = lamp.AddComponent<Light>();
        pl.type = LightType.Point; pl.color = new Color(1f, 0.55f, 0.3f); pl.intensity = 5f; pl.range = 4.5f; pl.shadows = LightShadows.None;
        hz.glow = pl;

        BuildTyre(et, hz, k, rubberM);

        // ---- Flame Pit: directly opposite the pit. ----
        Transform fp = Spot(et, "FlamePit", new Vector3(0f, 0f, -7.2f), 0f);
        Geo fg = new Geo();
        Border(fg, redLine, 1.3f, 0.16f);
        fg.Mat(pitM).At(0f, 0.002f, 0f).Box(2.6f, 0.004f, 2.6f, 0.001f, false);
        for (int i = 0; i < 17; i++) fg.Mat(k.steel).At(-1.24f + i * 0.155f, 0.009f, 0f).Box(0.045f, 0.012f, 2.6f, 0.002f, false);
        for (int i = -1; i <= 1; i++) fg.At(0f, 0.012f, i * 0.86f).Box(2.6f, 0.014f, 0.07f, 0.002f, false);
        fg.Emit(fp, "Grille").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        fp.gameObject.AddComponent<FlamePit>();

        // ---- Arena Spikes: five in a red square, with spark holes between them. ----
        Transform sp = Spot(et, "ArenaSpikes", new Vector3(6.6f, 0f, 0f), 0f);
        Geo sg = new Geo();
        Border(sg, redLine, 1.2f, 0.16f);
        sg.Mat(coverM).At(0f, 0.003f, 0f).Box(2.4f, 0.006f, 2.4f, 0.001f, false);
        Vector3[] pts = new Vector3[5];
        for (int i = 0; i < 4; i++) pts[i] = new Vector3((i % 2 * 2 - 1) * 0.62f, 0f, (i / 2 * 2 - 1) * 0.62f);
        Geo rods = new Geo();
        foreach (Vector3 q in pts)
        {
            sg.Mat(redLine).At(q.x, 0.008f, q.z, 0f, 0f, 90f).Cyl(0.17f, 0.006f, 28, 0.001f);
            sg.Mat(pitM).At(q.x, 0.011f, q.z, 0f, 0f, 90f).Cyl(0.075f, 0.006f, 20, 0.001f);
            sg.At(q.x * 0.5f, 0.008f, q.z * 0.5f + 0.02f, 0f, 0f, 90f).Cyl(0.03f, 0.006f, 12, 0.001f);
            // The point is just under the floor when the spike is down.
            rods.Mat(bladeM).At(q.x, 0f, q.z, 0f, 0f, 90f).Lathe(18, 0.003f, new Vector2(-0.75f, 0f), new Vector2(-0.75f, 0.05f), new Vector2(-0.24f, 0.05f), new Vector2(-0.012f, 0.004f), new Vector2(-0.01f, 0f));
        }
        sg.Emit(sp, "Plate").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        ArenaSpikes spikes = sp.gameObject.AddComponent<ArenaSpikes>();
        spikes.spikes = rods.Emit(sp, "Rods").transform;
        spikes.points = pts;

        // ---- Floor Flipper: set on the diagonal, throwing towards the pit. ----
        Vector3 at = new Vector3(-6.6f, 0f, -0.4f);
        BuildFloorFlipper(et, at, Quaternion.LookRotation(c - at).eulerAngles.y, coverM, k.steel, redLine);
    }

    /// <summary>The Arena Tyre on its ram in the front wall, with the Dial of Doom above it.</summary>
    static void BuildTyre(Transform et, ArenaHazards hz, WallKit k, Material rubberM)
    {
        Transform root = Spot(et, "ArenaTyre", new Vector3(0f, 0f, 13f), 0f);
        Geo g = new Geo();
        g.Mat(k.dark).At(0f, 0.72f, 0.02f).Box(1.7f, 1.4f, 0.16f, 0.02f);
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(k.steel).At(s * 0.79f, 0.72f, -0.07f).Box(0.1f, 1.4f, 0.06f, 0.01f);
            g.Mat(k.black).At(0f, 0f, 0f).Bolts(new Vector3(s * 0.79f, 0.15f, -0.1f), new Vector3(s * 0.79f, 1.3f, -0.1f), 6, Vector3.back, 0.02f);
        }
        g.Mat(k.steel).At(0f, 0.62f, -0.1f, 0f, 90f, 0f).Cyl(0.24f, 0.14f, 28, 0.02f);
        // Sign board, posts and scale of the dial.
        for (int s = -1; s <= 1; s += 2) g.Mat(k.frame).At(s * 0.95f, 1.75f, 0.1f).Box(0.1f, 1.7f, 0.1f, 0.01f, false);
        g.Mat(k.dark).At(0f, 2.05f, 0.04f).Box(2.5f, 1.05f, 0.1f, 0.02f);
        g.Mat(k.red).At(0f, 2.6f, 0.04f).Box(2.6f, 0.08f, 0.16f, 0.015f);
        g.Emit(root, "Housing").isStatic = true;
        RobotBuilder.Prints sign = new RobotBuilder.Prints();
        sign.Add(new Vector3(0f, 2.24f, -0.014f), Vector3.back, Vector3.up, 2.3f, 0.575f, 1536f, 768f, 512f, 128f);
        sign.Emit(root, "DialSign", k.print);
        Geo arm = new Geo();
        arm.Mat(k.steel).At(0f, 0f, 0f, 0f, 90f, 0f).Cyl(0.13f, 0.1f, 24, 0.015f);
        arm.Mat(k.amber).At(0f, 0.38f, -0.01f).Box(0.075f, 0.62f, 0.035f, 0.01f, false);
        Transform dial = arm.Emit(root, "Dial", new Vector3(0f, 1.72f, -0.07f)).transform;

        // A real wheel: tyre with side walls and tread, alloy rim, five bolts.
        Geo w = new Geo();
        w.Mat(rubberM).At(0f, 0f, 0f, 0f, 90f, 0f).Lathe(44, 0.012f, new Vector2(-0.13f, 0.27f), new Vector2(-0.165f, 0.34f), new Vector2(-0.15f, 0.47f), new Vector2(-0.1f, 0.52f), new Vector2(0.1f, 0.52f), new Vector2(0.15f, 0.47f), new Vector2(0.165f, 0.34f), new Vector2(0.13f, 0.27f));
        for (int i = 0; i < 30; i++) for (int s = -1; s <= 1; s += 2) { Quaternion q = Quaternion.Euler(0f, 0f, i * 12f + s * 3f); w.At(q * new Vector3(0f, 0.522f, s * 0.055f), q * Quaternion.Euler(0f, s * 24f, 0f)).Box(0.07f, 0.02f, 0.09f, 0.005f, false); }
        w.Mat(k.steel).At(0f, 0f, 0f, 0f, 90f, 0f).Lathe(40, 0.006f, new Vector2(-0.02f, 0f), new Vector2(-0.02f, 0.2f), new Vector2(-0.12f, 0.255f), new Vector2(-0.14f, 0.285f), new Vector2(0.12f, 0.285f), new Vector2(0.12f, 0f));
        for (int i = 0; i < 5; i++) { Quaternion q = Quaternion.Euler(0f, 0f, i * 72f); w.Mat(k.dark).At(q * new Vector3(0f, 0.15f, -0.03f), q).Box(0.07f, 0.12f, 0.02f, 0.006f, false); w.Mat(k.steel).At(0f, 0f, 0f).Bolt(q * new Vector3(0.05f, 0.07f, -0.03f), Vector3.back, 0.018f); }
        w.Mat(k.steel).At(0f, 0f, 0.26f, 0f, 90f, 0f).Cyl(0.07f, 0.3f, 18, 0.006f);
        GameObject tyre = w.Emit(root, "Tyre", new Vector3(0f, 0.62f, -0.37f));
        BoxCollider bc = tyre.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.98f, 0.98f, 0.32f);
        Rigidbody rb = tyre.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false;
        PitReleaseButton b = root.gameObject.AddComponent<PitReleaseButton>();
        b.hazards = hz; b.tyre = tyre.transform; b.dial = dial;
    }

    static void BuildFloorFlipper(Transform et, Vector3 pos, float yaw, Material coverM, Material steelM, Material redLine)
    {
        Transform root = Spot(et, "FloorFlipper", pos, yaw);
        Geo b = new Geo();
        b.Mat(redLine);
        for (int s = -1; s <= 1; s += 2)
        {
            b.At(s * 1.5f, 0.004f, 0f).Box(0.16f, 0.007f, 2.5f, 0.001f, false);
            b.At(0f, 0.004f, s * 1.17f).Box(2.84f, 0.007f, 0.16f, 0.001f, false);
        }
        b.Emit(root, "Border").GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Transform pivot = Spot(root, "FlipperPivot", new Vector3(0f, 0f, -1.05f), 0f);
        RobotBuilder.Part(pivot, "FlipperPanel", PrimitiveType.Cube, new Vector3(0f, -0.02f, 1.05f), new Vector3(2.8f, 0.07f, 2.1f), coverM, default(Vector3), true);
        RobotBuilder.Part(pivot, "FlipperHinge", PrimitiveType.Cylinder, new Vector3(0f, 0.005f, 0f), new Vector3(0.09f, 1.4f, 0.09f), steelM, new Vector3(0f, 0f, 90f));
        // Rams under the panel, seen when it fires.
        Geo r = new Geo();
        for (int s = -1; s <= 1; s += 2)
        {
            r.Mat(steelM).At(s * 0.8f, -0.08f, 1.0f).Box(0.1f, 0.07f, 1.9f, 0.01f, false);
            Ram(r, new Vector3(s * 0.8f, -1.1f, 0.5f), new Vector3(s * 0.8f, -0.1f, 1.3f), 0.07f, redLine, steelM);
        }
        r.Emit(pivot, "Rams");
        Transform trig = Spot(root, "FlipperTrigger", Vector3.up * 0.42f, 0f);
        FloorFlipper ff = trig.gameObject.AddComponent<FloorFlipper>();
        ff.pivot = pivot;
        ff.flipAngle = -48f;
        ff.launchUp = 6f;
        ff.launchForward = 2.9f;
        ff.damage = 5f;
    }

    // ------------------------------------------------------------------
    // House robots
    // ------------------------------------------------------------------

    /// <summary>Rebuilds only the four house robots in the Arena scene and leaves everything else as it is.</summary>
    [MenuItem("Robot Wars/Rebuild House Robots")]
    public static void RebuildHouseRobots()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath);
        }
        GameObject old = GameObject.Find("HouseRobots");
        Transform parent = old != null ? old.transform.parent : null;
        if (old != null)
        {
            foreach (MeshFilter mf in old.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && AssetDatabase.IsSubAsset(mf.sharedMesh)) AssetDatabase.RemoveObjectFromAsset(mf.sharedMesh);
            UnityEngine.Object.DestroyImmediate(old);
        }
        Geo.BeginBank("Assets/Meshes/HouseRobotMeshes.asset");
        BuildHouseRobots(parent);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>Rebuilds the ten competitor prefabs only.</summary>
    [MenuItem("Robot Wars/Rebuild Robots")]
    public static void RebuildRobots()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }
        SurfaceLibrary.EnsureTextures();
        foreach (RobotFactory.RobotSpec s in RobotFactory.Specs()) RobotBuilder.BuildRobotPrefab(s);
        AssetDatabase.SaveAssets();
    }

    static void BuildHouseRobots(Transform parent)
    {
        GameObject houseRoot = new GameObject("HouseRobots");
        houseRoot.transform.SetParent(parent, false);
        Transform ht = houseRoot.transform;
        Material steelM = SurfaceLibrary.Steel("HazardSteel", 0.34f, 0.5f);
        Material darkM = SurfaceLibrary.Paint("HouseDark", new Color(0.10f, 0.105f, 0.12f));
        Material blackM = SurfaceLibrary.Rubber();
        Material yellowM = SurfaceLibrary.Hazard("HazardYellow", 0.16f);
        Material bladeM = SurfaceLibrary.Steel("HazardBlade", 0.66f, 0.78f);
        Material redM = SurfaceLibrary.Paint("HouseRed", new Color(0.46f, 0.03f, 0.022f));
        Material glowRedM = SurfaceLibrary.Glow("GlowRed", new Color(0.95f, 0.08f, 0.04f), 7f);
        Material glowYellowM = SurfaceLibrary.Glow("GlowYellow", new Color(1f, 0.62f, 0.08f), 6f);
        Material navyM = SurfaceLibrary.Paint("HouseNavy", new Color(0.05f, 0.045f, 0.15f));
        Material shellM = SurfaceLibrary.Make("HouseShell", new Color(0.13f, 0.17f, 0.075f), new SurfaceLibrary.Look { smooth = 0.5f, edge = 0.35f, scratch = 0.5f, grime = 0.75f, bump = 0.45f, tiling = 1.4f });
        Material boneM = SurfaceLibrary.Make("HouseBone", new Color(0.62f, 0.56f, 0.42f), new SurfaceLibrary.Look { smooth = 0.5f, edge = 0.3f, scratch = 0.4f, grime = 0.7f, bump = 0.4f });
        Material ironM = SurfaceLibrary.Steel("HouseIron", 0.13f, 0.42f);
        Material brownM = SurfaceLibrary.Make("HouseBrown", new Color(0.19f, 0.12f, 0.07f), new SurfaceLibrary.Look { metallic = 0.75f, smooth = 0.4f, edge = 0.95f, scratch = 0.9f, grime = 0.8f, bump = 0.6f, bare = new Color(0.55f, 0.54f, 0.52f) });
        Material chromeM = SurfaceLibrary.Steel("HouseChrome", 0.72f, 0.88f);
        Material eyeM = SurfaceLibrary.Glow("HouseEye", new Color(1f, 0.02f, 0.01f), 1.6f);
        BuildShunt(ht, new Vector3(-10f, 0f, -10f), ironM, blackM, steelM, redM, bladeM, glowYellowM, yellowM);
        BuildMatilda(ht, new Vector3(10f, 0f, -10f), shellM, blackM, boneM, steelM, bladeM, eyeM, darkM);
        BuildDeadMetal(ht, new Vector3(-10f, 0f, 10f), brownM, blackM, chromeM, steelM, bladeM, eyeM, darkM);
        BuildSirKillalot(ht, new Vector3(10f, 0f, 10f), navyM, blackM, steelM, ironM, bladeM, eyeM, yellowM);
    }

    /// <summary>Armoured fender over a track, with a hazard edge, rivets and stays.</summary>
    static void Fender(Geo g, float x, float len, float y, float w, Material plate, Material steel, Material trim)
    {
        float a = len * 0.5f, s = Mathf.Sign(x);
        g.Mat(plate).At(x, 0f, 0f).Prism(w, 0.012f, P(-a, y - 0.14f), P(-a + 0.02f, y - 0.16f), P(-a + 0.2f, y), P(a - 0.2f, y), P(a - 0.02f, y - 0.16f), P(a, y - 0.14f), P(a - 0.18f, y + 0.045f), P(-a + 0.18f, y + 0.045f));
        g.Mat(trim).At(x + s * (w * 0.5f + 0.008f), y + 0.01f, 0f).Box(0.018f, 0.08f, len - 0.5f, 0.004f, false);
        g.Mat(steel).At(0f, 0f, 0f).Bolts(new Vector3(x + s * w * 0.32f, y + 0.045f, -a + 0.3f), new Vector3(x + s * w * 0.32f, y + 0.045f, a - 0.3f), 9, Vector3.up, 0.018f);
        for (int i = -1; i <= 1; i += 2) g.At(x - s * w * 0.35f, y - 0.1f, i * a * 0.55f).Box(0.05f, 0.22f, 0.09f, 0.008f, false);
    }

    /// <summary>Hydraulic ram: thick cylinder, bright rod, end eyes.</summary>
    static void Ram(Geo g, Vector3 a, Vector3 b, float r, Material body, Material rod)
    {
        Vector3 mid = Vector3.Lerp(a, b, 0.58f);
        g.Mat(body).At(0f, 0f, 0f).Tube(r, 16, false, a, mid);
        g.Tube(r * 1.2f, 16, false, Vector3.Lerp(a, mid, 0.9f), mid);
        g.Mat(rod).Tube(r * 0.55f, 12, false, mid, b);
        g.At(b, Quaternion.identity).Cyl(r * 1.1f, r * 2f, 16, 0.006f);
        g.At(a, Quaternion.identity).Cyl(r * 1.1f, r * 2f, 16, 0.006f);
    }

    /// <summary>Headlight in a steel ring.</summary>
    static void Lamp(Geo g, Vector3 p, float r, Material ring, Material glow)
    {
        g.Mat(ring).At(p, Quaternion.Euler(0f, 90f, 0f)).Cyl(r * 1.3f, 0.08f, 22, 0.01f);
        g.Mat(glow).At(p + Vector3.forward * 0.03f, Quaternion.Euler(0f, 90f, 0f)).Cyl(r, 0.06f, 20, 0.02f);
    }

    /// <summary>A part that turns: saw blade or drill.</summary>
    static Transform Spinner(Geo g, Transform pivot, string name, Vector3 pos)
    {
        return g.Emit(pivot, name, pos).transform;
    }

    /// <summary>A soft light on the front, because the corners of the arena are dark.</summary>
    static Light HouseLight(GameObject root, Vector3 pos, Color c)
    {
        GameObject go = new GameObject("FrontLight");
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c;
        l.intensity = 9f;
        l.range = 5.5f;
        l.shadows = LightShadows.None;
        return l;
    }

    static Vector2 P(float z, float y) { return new Vector2(z, y); }

    /// <summary>Rubber track unit with road wheels and grousers.</summary>
    static void Track(Geo g, float x, float len, float h, float w, Material rubber, Material steel, Material dark)
    {
        float a = len * 0.5f, r = h * 0.5f, y = r + 0.02f;
        g.Mat(rubber).At(x, 0f, 0f).Prism(w, 0.015f, P(-a + r * 0.6f, 0.03f), P(a - r * 0.6f, 0.03f), P(a - r * 0.1f, y - r * 0.45f), P(a, y + r * 0.1f), P(a - r * 0.15f, y + r * 0.75f), P(a - r * 0.6f, y + r), P(-a + r * 0.6f, y + r), P(-a + r * 0.15f, y + r * 0.75f), P(-a, y + r * 0.1f), P(-a + r * 0.1f, y - r * 0.45f));
        int n = Mathf.RoundToInt((len - r * 1.2f) / 0.13f);
        for (int i = 0; i <= n; i++)
        {
            float z = Mathf.Lerp(-a + r * 0.6f, a - r * 0.6f, (float)i / n);
            g.At(x, 0.025f, z).Box(w * 1.03f, 0.03f, 0.05f, 0.005f, false);
            g.At(x, y + r + 0.005f, z).Box(w * 1.03f, 0.03f, 0.05f, 0.005f, false);
        }
        float s = Mathf.Sign(x);
        for (int i = 0; i < 4; i++)
        {
            float z = Mathf.Lerp(-a + r, a - r, i / 3f);
            g.Mat(steel).At(x + s * w * 0.5f, y, z).Cyl(r * 0.62f, 0.04f, 24, 0.008f);
            g.Mat(dark).At(x + s * (w * 0.5f + 0.015f), y, z).Cyl(r * 0.25f, 0.04f, 16, 0.006f);
            for (int k = 0; k < 5; k++) g.At(0f, 0f, 0f).Bolt(new Vector3(x + s * (w * 0.5f + 0.02f), y, z) + Quaternion.Euler(k * 72f, 0f, 0f) * new Vector3(0f, r * 0.43f, 0f), Vector3.right * s, 0.012f);
        }
    }

    static Vector2[] Saw(float R, int teeth)
    {
        Vector2[] o = new Vector2[teeth * 3];
        for (int i = 0; i < teeth; i++)
            for (int k = 0; k < 3; k++)
            {
                float a = (i + k * 0.33f) * Mathf.PI * 2f / teeth, r = k == 2 ? R : R * (0.88f + 0.02f * k);
                o[i * 3 + k] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
        return o;
    }

    static Vector4 S(float z, float half, float low, float high) { return new Vector4(z, half, low, high); }

    /// <summary>Solid tyre on a steel hub, for the house robots on wheels.</summary>
    static void HouseWheel(Geo g, float x, float z, float r, float w, Material rubber, Material steel)
    {
        float s = Mathf.Sign(x);
        g.Mat(rubber).At(x, r, z).Lathe(36, 0.012f, new Vector2(-w * 0.5f, r * 0.5f), new Vector2(-w * 0.5f, r * 0.9f), new Vector2(-w * 0.38f, r * 0.985f), new Vector2(w * 0.38f, r * 0.985f), new Vector2(w * 0.5f, r * 0.9f), new Vector2(w * 0.5f, r * 0.5f));
        for (int i = 0; i < 18; i++) { Quaternion q = Quaternion.Euler(i * 20f, 0f, 0f); g.At(new Vector3(x, r, z) + q * new Vector3(0f, r * 0.985f, 0f), q * Quaternion.Euler(0f, i % 2 * 40f - 20f, 0f)).Box(w * 0.8f, 0.022f, 0.045f, 0.005f, false); }
        g.Mat(steel).At(x + s * w * 0.1f, r, z).Cyl(r * 0.52f, w * 0.75f, 28, 0.01f);
        g.At(x + s * w * 0.5f, r, z).Cyl(r * 0.2f, 0.05f, 18, 0.008f);
        for (int k = 0; k < 6; k++) g.At(0f, 0f, 0f).Bolt(new Vector3(x + s * w * 0.48f, r, z) + Quaternion.Euler(k * 60f, 0f, 0f) * new Vector3(0f, r * 0.36f, 0f), Vector3.right * s, 0.014f);
    }

    /// <summary>A cone that points along a direction.</summary>
    static void Spike(Geo g, Vector3 at, Vector3 dir, float len, float r)
    {
        g.At(at, Quaternion.FromToRotation(Vector3.right, dir.normalized)).Lathe(12, 0.002f, new Vector2(-0.01f, 0f), new Vector2(-0.01f, r), new Vector2(len, r * 0.08f), new Vector2(len * 1.01f, 0f));
    }

    static GameObject MakeHouseRoot(Transform parent, string objectName, Vector3 pos)
    {
        GameObject root = new GameObject(objectName);
        root.transform.SetParent(parent, false);
        root.transform.position = pos;
        Vector3 look = -pos; look.y = 0f;
        if (look.sqrMagnitude > 0.001f) root.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        return root;
    }

    static Transform MakePivot(GameObject root, Vector3 localPos)
    {
        GameObject p = new GameObject("WeaponPivot");
        p.transform.SetParent(root.transform, false);
        p.transform.localPosition = localPos;
        return p.transform;
    }

    static void AddHouseCollider(GameObject root, Vector3 center, Vector3 size, float mass)
    {
        BoxCollider bc = root.AddComponent<BoxCollider>();
        bc.center = center;
        bc.size = size;
        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.mass = mass;
        // Greased steel: a robot that is pushed along must not climb up the side.
        bc.sharedMaterial = RobotBuilder.WritePhysicsMaterial(RobotBuilder.MatDir + "/HouseHull.physicMaterial", "HouseHull", 0.12f, 0.14f, 0.05f, (int)PhysicsMaterialCombine.Minimum, (int)PhysicsMaterialCombine.Average);
        rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    static void BuildShunt(Transform parent, Vector3 pos, Material darkM, Material blackM, Material steelM, Material redM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_Shunt", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        // A shunting engine crossed with a bulldozer: four big wheels, riveted boiler, cab, smoke stack.
        for (int s = -1; s <= 1; s += 2) for (int k = -1; k <= 1; k += 2) { HouseWheel(g, s * 0.98f, k * 0.78f, 0.4f, 0.34f, blackM, steelM); g.At(s * 0.9f, 0.4f, k * 0.78f).Cyl(0.07f, 0.4f, 18, 0.006f); }
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.55f, 0.03f, P(-1.3f, 0.2f), P(1.1f, 0.18f), P(1.2f, 0.5f), P(1.05f, 0.92f), P(-1.2f, 0.95f), P(-1.32f, 0.7f));
        g.Mat(yellowM).At(0f, 0.86f, 1.12f, 20f, 0f, 0f).Box(1.4f, 0.12f, 0.02f, 0.004f, false);
        g.Mat(darkM).At(0f, 1.12f, 0.36f, 0f, 90f, 0f).Lathe(36, 0.012f, new Vector2(-0.66f, 0f), new Vector2(-0.66f, 0.3f), new Vector2(-0.6f, 0.34f), new Vector2(0.62f, 0.34f), new Vector2(0.62f, 0f));
        for (int i = 0; i < 4; i++) g.Mat(steelM).At(0f, 1.12f, -0.1f + i * 0.33f, 0f, 90f, 0f).Lathe(36, 0.003f, new Vector2(-0.025f, 0.33f), new Vector2(-0.025f, 0.352f), new Vector2(0.025f, 0.352f), new Vector2(0.025f, 0.33f));
        g.Mat(steelM).At(-0.17f, 1.68f, 0.12f, 0f, 0f, 90f).Lathe(26, 0.008f, new Vector2(-0.32f, 0.075f), new Vector2(0.18f, 0.085f), new Vector2(0.32f, 0.14f), new Vector2(0.36f, 0.14f), new Vector2(0.36f, 0.1f), new Vector2(0.2f, 0.05f));
        // Cab at the back with a roof, windows and a lamp.
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.3f, 0.025f, P(-1.24f, 0.94f), P(-0.3f, 0.94f), P(-0.3f, 1.62f), P(-1.24f, 1.62f));
        g.Mat(redM).At(0f, 1.64f, -0.76f).Box(1.46f, 0.06f, 1.12f, 0.02f);
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(blackM).At(s * 0.4f, 1.4f, -0.292f).Box(0.4f, 0.28f, 0.02f, 0.008f, false);
            g.Mat(blackM).At(s * 0.655f, 1.4f, -0.76f).Box(0.02f, 0.28f, 0.6f, 0.008f, false);
            g.Mat(steelM).At(0f, 0f, 0f).Bolts(new Vector3(s * 0.655f, 1.12f, -1.16f), new Vector3(s * 0.655f, 1.12f, -0.36f), 7, Vector3.right * s, 0.016f);
            g.Bolts(new Vector3(s * 0.7f, 0.934f, -0.2f), new Vector3(s * 0.7f, 0.921f, 0.95f), 8, Vector3.up, 0.018f);
            g.Bolts(new Vector3(s * 0.775f, 0.3f, -0.3f), new Vector3(s * 0.775f, 0.3f, 0.3f), 4, Vector3.right * s, 0.018f);
            // Running boards over the wheels, buffers and lamps.
            g.Mat(steelM).At(s * 0.98f, 0.87f, 0f).Box(0.46f, 0.035f, 2.5f, 0.008f);
            g.Mat(yellowM).At(s * 1.212f, 0.87f, 0f).Box(0.012f, 0.06f, 2.44f, 0.003f, false);
            Lamp(g, new Vector3(s * 0.52f, 1.02f, 1.0f), 0.08f, steelM, glowM);
            Ram(g, new Vector3(s * 0.5f, 0.6f, 0.95f), new Vector3(s * 0.5f, 0.34f, 1.42f), 0.06f, darkM, bladeM);
        }
        // Lifting scoop in front.
        g.Mat(steelM).At(0f, 0f, 0f).Prism(2.0f, 0.012f, P(1.9f, 0.03f), P(1.62f, 0.1f), P(1.46f, 0.28f), P(1.4f, 0.62f), P(1.36f, 0.62f), P(1.4f, 0.24f), P(1.58f, 0.06f), P(1.86f, 0.015f));
        g.Mat(bladeM).At(0f, 0.032f, 1.84f, 8f, 0f, 0f).Box(2.02f, 0.02f, 0.14f, 0.005f);
        for (int s = -1; s <= 1; s += 2) g.Mat(steelM).At(s * 1.0f, 0f, 0f).Prism(0.03f, 0.006f, P(1.84f, 0.02f), P(1.4f, 0.62f), P(1.36f, 0.62f), P(1.36f, 0.05f));
        for (int i = -2; i <= 2; i++) g.Mat(darkM).At(i * 0.4f, 0.4f, 1.34f).Box(0.045f, 0.44f, 0.08f, 0.008f, false);
        // Snow plough behind.
        g.Mat(yellowM).At(0f, 0f, 0f);
        for (int s = -1; s <= 1; s += 2) g.Mat(yellowM).At(s * 0.52f, 0.36f, -1.5f, -12f, s * 24f, 0f).Box(1.12f, 0.6f, 0.04f, 0.01f);
        for (int s = -1; s <= 1; s += 2) g.Mat(steelM).At(s * 0.52f, 0.08f, -1.55f, -30f, s * 24f, 0f).Box(1.14f, 0.05f, 0.05f, 0.008f, false);
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(0f, 1.55f, 0.72f));
        Geo w = new Geo();
        w.Mat(steelM).At(0f, 0f, 0f).Prism(0.11f, 0.012f, P(-0.09f, -0.1f), P(0.09f, -0.1f), P(0.09f, 0.3f), P(0.17f, 1.85f), P(0.04f, 1.85f), P(-0.07f, 0.3f));
        w.Mat(bladeM).At(0f, 0f, 0f).Prism(0.075f, 0.014f, P(0.0f, 1.68f), P(0.3f, 1.66f), P(0.62f, 1.5f), P(0.86f, 1.72f), P(0.62f, 1.96f), P(0.3f, 1.88f), P(0.0f, 1.86f), P(-0.16f, 1.77f));
        w.Mat(darkM).At(0f, 0f, 0f).Cyl(0.09f, 0.5f, 22, 0.01f);
        for (int s = -1; s <= 1; s += 2) w.Mat(redM).At(s * 0.2f, -0.24f, -0.16f, -24f, 0f, 0f).Box(0.06f, 0.62f, 0.2f, 0.012f, false);
        w.Emit(pivot, "Axe");

        AddHouseCollider(root, new Vector3(0f, 0.86f, 0.05f), new Vector3(2.38f, 1.66f, 3.2f), 340f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "SHUNT";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.5f; hr.turnSpeed = 85f;
        hr.attackRange = 2.2f; hr.attackDamage = 12f; hr.attackKnockback = 2.6f; hr.attackFlips = false;
        hr.attackCooldown = 2.8f; hr.windupTime = 0.34f; 
        hr.maxHealth = 260f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.5f, 1.7f), new Color(1f, 0.72f, 0.55f));
        hr.stabs = true;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(0f, 0f, 0f); hr.weaponAim = new Vector3(-25f, 0f, 0f); hr.weaponStrike = new Vector3(112f, 0f, 0f);
        hr.hitPoints = new[] { new Vector3(0f, 1.72f, 0.78f), new Vector3(0f, 1.74f, 0.55f), new Vector3(0f, 1.76f, 0.3f) }; hr.hitRadius = 0.05f;
    }

    static void BuildMatilda(Transform parent, Vector3 pos, Material greenM, Material blackM, Material yellowM, Material steelM, Material bladeM, Material glowM, Material darkM)
    {
        GameObject root = MakeHouseRoot(parent, "House_Matilda", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        // A smooth shell from snout to tail, half dinosaur, half boar. The wheels are hidden under its skirt.
        for (int s = -1; s <= 1; s += 2) for (int k = -1; k <= 1; k += 2) HouseWheel(g, s * 0.74f, k * 0.62f, 0.24f, 0.2f, blackM, steelM);
        g.Mat(darkM).At(0f, 0.3f, -0.05f).Box(1.5f, 0.34f, 2.2f, 0.03f);
        g.Mat(greenM).At(0f, 0f, 0f).Loft(48, 2.5f, S(-1.3f, 0.5f, 0.34f, 0.72f), S(-1.16f, 0.82f, 0.14f, 0.98f), S(-0.7f, 1.0f, 0.1f, 1.28f), S(-0.1f, 1.04f, 0.1f, 1.4f), S(0.45f, 0.98f, 0.1f, 1.32f), S(0.85f, 0.84f, 0.16f, 1.12f), S(1.05f, 0.7f, 0.3f, 0.98f));
        // Strap round the middle.
        g.Mat(steelM).At(0f, 0f, 0f).Loft(48, 2.5f, S(-0.24f, 1.045f, 0.09f, 1.405f), S(-0.18f, 1.062f, 0.085f, 1.422f), S(-0.06f, 1.066f, 0.085f, 1.424f), S(0f, 1.05f, 0.09f, 1.412f));
        // Neck frill of a triceratops, then the head.
        g.Mat(greenM).At(0f, 1.08f, 0.8f, -112f, 0f, 0f).Loft(36, 2.2f, S(-0.05f, 0.5f, -0.05f, 0.06f), S(0.2f, 0.74f, -0.05f, 0.05f), S(0.44f, 0.72f, -0.035f, 0.035f), S(0.56f, 0.5f, -0.012f, 0.012f));
        for (int i = -3; i <= 3; i++) { float a = i * 24f * Mathf.Deg2Rad; g.Mat(yellowM); float up = 0.12f + 0.4f * Mathf.Cos(a); Spike(g, new Vector3(Mathf.Sin(a) * 0.68f, 1.08f + 0.927f * up, 0.8f - 0.375f * up), new Vector3(Mathf.Sin(a), 0.927f * Mathf.Cos(a), -0.375f * Mathf.Cos(a)), 0.15f, 0.045f); }
        g.Mat(greenM).At(0f, 0f, 0f).Loft(36, 2.3f, S(0.75f, 0.56f, 0.5f, 1.3f), S(1.05f, 0.5f, 0.52f, 1.26f), S(1.35f, 0.36f, 0.56f, 1.06f), S(1.58f, 0.24f, 0.58f, 0.86f), S(1.68f, 0.13f, 0.6f, 0.76f));
        for (int s = -1; s <= 1; s += 2)
        {
            // Brows, red eyes, horns, nostrils and teeth.
            g.Mat(greenM).At(s * 0.31f, 1.16f, 1.17f, 22f, s * 16f, -s * 22f).Box(0.24f, 0.07f, 0.24f, 0.03f);
            g.Mat(blackM).At(s * 0.35f, 1.08f, 1.19f).Cyl(0.075f, 0.12f, 20, 0.03f);
            g.Mat(glowM).At(s * 0.36f, 1.085f, 1.23f, 0f, 90f - s * 35f, 0f).Cyl(0.042f, 0.08f, 18, 0.02f);
            g.Mat(yellowM).At(0f, 0f, 0f).Tube(0.05f, 12, true, new Vector3(s * 0.26f, 1.22f, 1.0f), new Vector3(s * 0.36f, 1.42f, 1.16f), new Vector3(s * 0.38f, 1.54f, 1.4f));
            Spike(g, new Vector3(s * 0.38f, 1.53f, 1.39f), new Vector3(0.02f * s, 0.42f, 1f), 0.24f, 0.05f);
            g.Mat(blackM).At(s * 0.075f, 0.76f, 1.645f, 0f, 90f, 0f).Cyl(0.026f, 0.05f, 14, 0.01f);
            for (int i = 0; i < 4; i++) { g.Mat(yellowM); Spike(g, new Vector3(s * (0.13f + i * 0.055f), 0.6f, 1.6f - i * 0.1f), Vector3.down, 0.09f, 0.022f); }
            // Two rows of plates along the back, like a stegosaurus.
            for (int i = 0; i < 6; i++)
            {
                float z = 0.45f - i * 0.29f, h = 0.2f + 0.1f * Mathf.Sin((i + 1) * 0.5f), y = i < 2 ? 1.27f + i * 0.05f : 1.38f - (i - 2) * 0.075f;
                g.Mat(yellowM).At(s * 0.2f, y, z, 0f, 0f, -s * 20f).Prism(0.035f, 0.008f, P(0.12f, -0.06f), P(0.05f, h * 0.7f), P(-0.05f, h), P(-0.13f, h * 0.55f), P(-0.13f, -0.06f));
            }
            // Folds in the hide and the hydraulics of the tusks.
            for (int i = 0; i < 3; i++) g.Mat(greenM).At(0f, 0f, 0f).Tube(0.035f, 8, true, new Vector3(s * 0.62f, 1.12f - i * 0.05f, 0.62f - i * 0.12f), new Vector3(s * 0.94f, 0.75f, 0.52f - i * 0.12f), new Vector3(s * 1.0f, 0.4f, 0.46f - i * 0.12f));
            Ram(g, new Vector3(s * 0.55f, 0.48f, 0.9f), new Vector3(s * 0.46f, 0.3f, 1.3f), 0.05f, darkM, bladeM);
        }
        g.Emit(t, "Body");

        // Hydraulic tusks: they slide under a robot and throw it.
        Transform pivot = MakePivot(root, new Vector3(0f, 0.52f, 1.05f));
        Geo w = new Geo();
        w.Mat(darkM).At(0f, 0f, 0f).Cyl(0.085f, 1.2f, 22, 0.01f);
        for (int s = -1; s <= 1; s += 2)
        {
            w.Mat(steelM).At(s * 0.42f, 0f, 0f).Prism(0.1f, 0.012f, P(-0.08f, -0.09f), P(0.3f, -0.27f), P(0.5f, -0.38f), P(0.52f, -0.26f), P(0.3f, -0.12f), P(-0.05f, 0.1f));
            w.Mat(yellowM).At(0f, 0f, 0f).Tube(0.062f, 12, true, new Vector3(s * 0.42f, -0.3f, 0.45f), new Vector3(s * 0.46f, -0.39f, 0.8f), new Vector3(s * 0.45f, -0.36f, 1.12f), new Vector3(s * 0.4f, -0.2f, 1.36f), new Vector3(s * 0.36f, 0.0f, 1.44f));
            Spike(w, new Vector3(s * 0.362f, -0.01f, 1.436f), new Vector3(-0.2f * s, 1f, 0.35f), 0.2f, 0.06f);
        }
        w.Mat(steelM).At(0f, -0.3f, 0.5f).Cyl(0.05f, 0.9f, 16, 0.006f);
        w.Emit(pivot, "Tusks");
        // Rear flywheel between two armoured arms.
        Geo arms = new Geo();
        for (int s = -1; s <= 1; s += 2) arms.Mat(steelM).At(s * 0.2f, 0f, 0f).Prism(0.07f, 0.01f, P(-1.1f, 0.4f), P(-1.1f, 0.78f), P(-1.62f, 0.68f), P(-1.74f, 0.58f), P(-1.62f, 0.48f));
        arms.Mat(greenM).At(0f, 0.86f, -1.3f, -24f, 0f, 0f).Box(0.5f, 0.04f, 0.4f, 0.012f, false);
        arms.Emit(t, "FlywheelArms");
        Geo b = new Geo();
        b.Mat(bladeM).At(0f, 0f, 0f).Prism(0.09f, 0.006f, Saw(0.48f, 6));
        b.Mat(darkM).At(0f, 0f, 0f).Cyl(0.13f, 0.3f, 24, 0.008f);
        for (int i = 0; i < 5; i++) b.Mat(darkM).At(Quaternion.Euler(i * 72f, 0f, 0f) * new Vector3(0f, 0.27f, 0f), Quaternion.identity).Cyl(0.05f, 0.096f, 14, 0.003f);
        Transform saw = Spinner(b, t, "Flywheel", new Vector3(0f, 0.58f, -1.62f));

        AddHouseCollider(root, new Vector3(0f, 0.75f, 0.05f), new Vector3(2.06f, 1.44f, 2.6f), 320f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "MATILDA";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.4f; hr.turnSpeed = 70f;
        hr.attackRange = 2.1f; hr.attackDamage = 13f; hr.attackKnockback = 2.8f; hr.attackFlips = true;
        hr.attackCooldown = 3.2f; hr.windupTime = 0.42f; 
        hr.maxHealth = 260f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.4f, 2.1f), new Color(1f, 0.82f, 0.55f));
        hr.rearBlade = saw; hr.rearBladeRadius = 0.5f;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(0f, 0f, 0f); hr.weaponAim = new Vector3(3f, 0f, 0f); hr.weaponStrike = new Vector3(-52f, 0f, 0f);
        hr.hitPoints = new[] { new Vector3(0.42f, -0.24f, 1.32f), new Vector3(-0.42f, -0.24f, 1.32f), new Vector3(0.45f, -0.36f, 1.0f), new Vector3(-0.45f, -0.36f, 1.0f), new Vector3(0.44f, -0.34f, 0.7f), new Vector3(-0.44f, -0.34f, 0.7f) }; hr.hitRadius = 0.08f;
    }

    static void BuildDeadMetal(Transform parent, Vector3 pos, Material darkM, Material blackM, Material purpleM, Material steelM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_DeadMetal", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        // Something between a lobster and a scorpion, put together from scrap: jagged plates, struts and spikes everywhere.
        for (int s = -1; s <= 1; s += 2) for (int k = -1; k <= 1; k += 2) HouseWheel(g, s * 0.86f, k * 0.66f, 0.32f, 0.26f, blackM, steelM);
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.35f, 0.03f, P(-1.08f, 0.16f), P(0.95f, 0.14f), P(1.08f, 0.4f), P(0.7f, 0.78f), P(-0.95f, 0.84f), P(-1.12f, 0.6f));
        // Overlapping back plates that end in torn points.
        for (int i = 0; i < 5; i++)
        {
            float z = 0.42f - i * 0.32f, pw = 0.62f - Mathf.Abs(i - 1.5f) * 0.05f, y = 0.92f + 0.07f * i;
            g.Mat(i % 2 == 0 ? darkM : purpleM);
            for (int s = -1; s <= 1; s += 2) g.At(s * pw * 0.5f, y, z, -14f, 0f, -s * 17f).Prism(pw, 0.006f, P(0.22f, -0.015f), P(0.22f, 0.012f), P(-0.26f, 0.012f), P(-0.26f, -0.015f));
            g.Mat(purpleM);
            for (int k = -1; k <= 1; k++) Spike(g, new Vector3(k * pw * 0.62f, y + 0.02f - Mathf.Abs(k) * 0.1f, z - 0.2f), new Vector3(k * 0.35f, 0.9f, -0.75f), 0.27f, 0.045f);
        }
        // Spiked plate standing up at the back.
        g.Mat(darkM).At(0f, 0f, -1.02f, 0f, 90f, 0f).Prism(0.03f, 0.006f, P(-0.62f, 0.6f), P(0.62f, 0.6f), P(0.7f, 1.35f), P(0.42f, 1.22f), P(0.24f, 1.58f), P(0f, 1.32f), P(-0.24f, 1.58f), P(-0.42f, 1.22f), P(-0.7f, 1.35f));
        for (int s = -1; s <= 1; s += 2)
        {
            // Jagged wheel guard, mesh and struts.
            g.Mat(darkM).At(s * 1.06f, 0f, 0f).Prism(0.025f, 0.004f, P(-1.12f, 0.2f), P(-0.62f, 0.34f), P(-0.1f, 0.18f), P(0.34f, 0.32f), P(1.0f, 0.16f), P(1.2f, 0.46f), P(0.98f, 0.62f), P(0.86f, 0.92f), P(0.55f, 0.7f), P(0.28f, 0.98f), P(-0.06f, 0.72f), P(-0.36f, 1.04f), P(-0.7f, 0.74f), P(-1.02f, 0.98f), P(-1.2f, 0.6f));
            for (int i = 0; i < 9; i++) g.Mat(purpleM).At(0f, 0f, 0f).Tube(0.009f, 5, false, new Vector3(s * 1.075f, 0.3f, -0.9f + i * 0.2f), new Vector3(s * 1.075f, 0.68f, -0.7f + i * 0.2f)).Tube(0.009f, 5, false, new Vector3(s * 1.075f, 0.68f, -0.9f + i * 0.2f), new Vector3(s * 1.075f, 0.3f, -0.7f + i * 0.2f));
            for (int i = 0; i < 4; i++) g.Mat(steelM).At(0f, 0f, 0f).Tube(0.022f, 8, false, new Vector3(s * 0.6f, 0.76f, -0.85f + i * 0.5f), new Vector3(s * 1.05f, 0.6f, -0.85f + i * 0.5f));
            for (int i = 0; i < 4; i++) { g.Mat(purpleM); Spike(g, new Vector3(s * 1.07f, 0.52f, -0.8f + i * 0.5f), new Vector3(s, 0.1f, 0f), 0.13f, 0.045f); }
            // Pincers: two arms with rows of pyramid spikes and hooked tips.
            g.Mat(purpleM).At(s * 0.62f, 0.32f, 0.9f, 0f, 0f, 90f).Prism(0.13f, 0.012f, P(-0.1f, -s * 0.09f), P(0.3f, -s * 0.38f), P(0.72f, -s * 0.33f), P(1.02f, -s * 0.02f), P(1.06f, s * 0.16f), P(0.96f, s * 0.07f), P(0.66f, -s * 0.17f), P(0.3f, -s * 0.21f), P(-0.1f, s * 0.09f));
            g.Mat(bladeM);
            for (int i = 0; i < 4; i++) Spike(g, new Vector3(s * (0.84f - 0.012f * i * i), 0.32f, 1.2f + i * 0.16f), new Vector3(-s, 0f, 0f), 0.12f, 0.05f);
            Ram(g, new Vector3(s * 0.42f, 0.5f, 0.55f), new Vector3(s * 0.78f, 0.42f, 1.12f), 0.05f, darkM, bladeM);
            g.Mat(blackM).At(0f, 0f, 0f).Tube(0.026f, 8, true, new Vector3(s * 0.4f, 0.86f, -0.5f), new Vector3(s * 0.7f, 0.98f, -0.1f), new Vector3(s * 0.6f, 0.8f, 0.45f), new Vector3(s * 0.5f, 0.5f, 0.8f));
        }
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(0f, 1.25f, 0.35f));
        Geo w = new Geo();
        for (int s = -1; s <= 1; s += 2) w.Mat(steelM).At(s * 0.1f, 0f, 0f).Prism(0.035f, 0.01f, P(-0.2f, -0.1f), P(-0.2f, 0.12f), P(1.55f, 0.09f), P(1.72f, 0f), P(1.55f, -0.09f));
        w.Mat(darkM).At(0f, 0.16f, 0.15f).Box(0.26f, 0.22f, 0.4f, 0.02f);
        w.Mat(purpleM).At(0f, 0f, 0f).Prism(0.09f, 0.01f, P(1.15f, 0.3f), P(1.4f, 0.52f), P(1.7f, 0.57f), P(1.7f, 0.53f), P(1.42f, 0.46f), P(1.2f, 0.27f));
        Geo b = new Geo();
        b.Mat(bladeM).At(0f, 0f, 0f).Prism(0.03f, 0.004f, Saw(0.5f, 24));
        b.Mat(darkM).At(0f, 0f, 0f).Cyl(0.12f, 0.16f, 24, 0.008f);
        for (int i = 0; i < 6; i++) b.Mat(purpleM).At(Quaternion.Euler(i * 60f, 0f, 0f) * new Vector3(0f, 0.3f, 0f), Quaternion.identity).Cyl(0.045f, 0.036f, 14, 0.003f);
        Transform saw = Spinner(b, pivot, "SawBlade", new Vector3(0f, 0f, 1.6f));
        w.Mat(blackM).At(0f, 0f, 0f).Tube(0.02f, 8, true, new Vector3(0f, 0.1f, -0.15f), new Vector3(0f, 0.2f, 0.4f), new Vector3(0f, 0.06f, 1.3f));
        for (int s = -1; s <= 1; s += 2)
        {
            w.Mat(darkM).At(s * 0.15f, 0.02f, 0.45f, 0f, s * -9f, s * 12f).Prism(0.02f, 0.004f, P(-0.4f, -0.2f), P(0.78f, -0.03f), P(0.8f, 0.03f), P(-0.4f, 0.36f), P(-0.62f, 0.12f));
            w.Mat(glowM).At(s * 0.185f, 0.13f, 0.36f, 0f, 0f, s * 12f).Cyl(0.04f, 0.03f, 16, 0.008f);
            for (int i = 0; i < 3; i++) { w.Mat(purpleM); Spike(w, new Vector3(s * 0.1f, 0.3f - i * 0.08f, 0.05f + i * 0.24f), new Vector3(s * 0.3f, 1f, -0.5f), 0.18f, 0.035f); }
        }
        w.Emit(pivot, "SawArm");

        AddHouseCollider(root, new Vector3(0f, 0.68f, 0f), new Vector3(2.14f, 1.3f, 2.2f), 310f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "DEAD METAL";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.6f; hr.turnSpeed = 100f;
        hr.attackRange = 1.9f; hr.attackDamage = 14f; hr.attackKnockback = 2.2f; hr.attackFlips = false;
        hr.attackCooldown = 2.8f; hr.windupTime = 0.36f; 
        hr.maxHealth = 240f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.4f, 1.7f), new Color(0.86f, 0.7f, 1f));
        hr.spinner = saw;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(-42f, 0f, 0f); hr.weaponAim = new Vector3(-62f, 0f, 0f); hr.weaponStrike = new Vector3(26f, 0f, 0f);
        hr.hitPoints = new[] { new Vector3(0f, -0.12f, 1.98f), new Vector3(0f, -0.3f, 1.86f), new Vector3(0f, -0.4f, 1.6f), new Vector3(0f, 0.1f, 1.98f) }; hr.hitRadius = 0.05f;
    }

    static void BuildSirKillalot(Transform parent, Vector3 pos, Material darkM, Material blackM, Material steelM, Material redM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_SirKillalot", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        // Half knight, half tank. Wide tracks with chunky pads carry the lower body.
        Track(g, -1.18f, 2.75f, 0.74f, 0.62f, blackM, steelM, redM); Track(g, 1.18f, 2.75f, 0.74f, 0.62f, blackM, steelM, redM);
        g.Mat(redM).At(0f, 0f, 0f).Prism(1.72f, 0.04f, P(-1.3f, 0.2f), P(1.15f, 0.2f), P(1.32f, 0.5f), P(0.95f, 0.88f), P(-1.1f, 0.95f), P(-1.32f, 0.66f));
        g.Mat(steelM).At(0f, 0f, 0f).Prism(2.3f, 0.012f, P(1.66f, 0.03f), P(1.42f, 0.24f), P(1.3f, 0.6f), P(1.26f, 0.6f), P(1.36f, 0.2f), P(1.6f, 0.015f));
        for (int s = -1; s <= 1; s += 2) Fender(g, s * 1.18f, 2.8f, 0.84f, 0.66f, darkM, steelM, yellowM);
        // Hip joint, waist and the sculpted chest (drawn upwards: local Z is the height, local -Y the front).
        g.Mat(steelM).At(0f, 1.0f, 0f, 0f, 0f, 90f).Cyl(0.52f, 0.2f, 36, 0.02f);
        for (int i = 0; i < 4; i++) g.Mat(i % 2 == 0 ? redM : steelM).At(0f, 1.12f + i * 0.085f, 0f, 0f, 0f, 90f).Cyl(0.36f + i * 0.02f, 0.075f, 32, 0.015f);
        g.Mat(darkM).At(0f, 0f, 0f, -90f, 0f, 0f).Loft(44, 2.6f, S(1.36f, 0.42f, -0.36f, 0.3f), S(1.6f, 0.56f, -0.5f, 0.38f), S(1.92f, 0.74f, -0.62f, 0.46f), S(2.18f, 0.8f, -0.54f, 0.46f), S(2.36f, 0.62f, -0.36f, 0.36f), S(2.46f, 0.3f, -0.22f, 0.22f));
        // Raised breastplate with a keel, ribs below it, collar.
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(steelM).At(s * 0.27f, 1.98f, 0.55f, -8f, s * 24f, -s * 8f).Loft(28, 2.8f, S(-0.09f, 0.16f, -0.12f, 0.12f), S(-0.03f, 0.27f, -0.24f, 0.22f), S(0.05f, 0.25f, -0.22f, 0.2f), S(0.09f, 0.12f, -0.1f, 0.1f));
            for (int i = 0; i < 4; i++) g.Mat(steelM).At(s * 0.22f, 1.7f - i * 0.085f, 0.5f - i * 0.05f, 22f, s * 22f, -s * 10f).Box(0.36f - i * 0.03f, 0.055f, 0.05f, 0.014f, false);
        }
        g.Mat(darkM).At(0f, 0f, 0f).Prism(0.05f, 0.012f, P(0.5f, 1.62f), P(0.66f, 1.92f), P(0.6f, 2.2f), P(0.42f, 2.32f), P(0.42f, 1.62f));
        g.Mat(steelM).At(0f, 2.44f, 0f, 0f, 0f, 90f).Lathe(32, 0.01f, new Vector2(-0.08f, 0.2f), new Vector2(-0.08f, 0.4f), new Vector2(0.08f, 0.3f), new Vector2(0.08f, 0.2f));
        // Helmet: long beak of a visor, three red lights a side, horns swept back and a crest.
        g.Mat(darkM).At(0f, 0f, 0f, -90f, 0f, 0f).Loft(36, 2.3f, S(2.44f, 0.22f, -0.24f, 0.24f), S(2.6f, 0.27f, -0.3f, 0.3f), S(2.8f, 0.27f, -0.3f, 0.32f), S(2.96f, 0.2f, -0.2f, 0.26f), S(3.04f, 0.07f, -0.06f, 0.12f));
        g.Mat(steelM).At(0f, 0f, 0f).Loft(28, 2.4f, S(0.12f, 0.29f, 2.5f, 2.86f), S(0.3f, 0.25f, 2.48f, 2.82f), S(0.52f, 0.13f, 2.46f, 2.7f), S(0.7f, 0.035f, 2.45f, 2.56f));
        g.Mat(darkM).At(0f, 0f, 0f).Prism(0.035f, 0.008f, P(0.66f, 2.56f), P(0.3f, 2.86f), P(0.1f, 3.06f), P(-0.3f, 3.24f), P(-0.78f, 3.2f), P(-0.42f, 3.06f), P(-0.7f, 2.96f), P(-0.36f, 2.88f), P(-0.2f, 2.8f), P(0.3f, 2.74f));
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(blackM).At(s * 0.2f, 2.745f, 0.37f, 10f, s * 62f, 0f).Box(0.26f, 0.07f, 0.03f, 0.01f, false);
            for (int i = 0; i < 3; i++) g.Mat(glowM).At(s * (0.165f + i * 0.035f), 2.745f + i * 0.004f, 0.45f - i * 0.07f, 0f, 90f - s * 28f, 0f).Cyl(0.02f, 0.05f, 12, 0.006f);
            g.Mat(bladeM).At(0f, 0f, 0f).Tube(0.05f, 12, true, new Vector3(s * 0.22f, 2.84f, 0.02f), new Vector3(s * 0.4f, 2.98f, -0.1f), new Vector3(s * 0.46f, 3.14f, -0.34f));
            Spike(g, new Vector3(s * 0.458f, 3.13f, -0.32f), new Vector3(s * 0.12f, 0.6f, -1f), 0.32f, 0.05f);
            // Shoulder pads in three layers with a spike.
            for (int i = 0; i < 3; i++) g.Mat(i == 1 ? steelM : darkM).At(s * (0.86f + i * 0.08f), 2.24f - i * 0.1f, 0f, 0f, 0f, -s * (20f + i * 16f)).Loft(28, 2.6f, S(-0.36f + i * 0.02f, 0.08f, -0.02f, 0.06f), S(-0.24f, 0.24f, -0.05f, 0.13f), S(0.24f, 0.24f, -0.05f, 0.13f), S(0.36f - i * 0.02f, 0.08f, -0.02f, 0.06f));
            g.Mat(bladeM); Spike(g, new Vector3(s * 0.94f, 2.34f, 0f), new Vector3(s * 0.5f, 1f, 0f), 0.24f, 0.05f);
            g.Mat(steelM).At(s * 1.02f, 2.06f, 0.03f).Cyl(0.17f, 0.34f, 26, 0.02f);
            // Cage behind the back with spikes along the top.
            for (int i = 0; i < 4; i++) g.Mat(steelM).At(0f, 0f, 0f).Tube(0.022f, 8, true, new Vector3(s * (0.12f + i * 0.17f), 1.0f, -0.95f), new Vector3(s * (0.13f + i * 0.18f), 1.7f, -1.02f), new Vector3(s * (0.12f + i * 0.15f), 2.3f, -0.62f), new Vector3(s * (0.1f + i * 0.13f), 2.4f, -0.34f));
            for (int i = 0; i < 4; i++) { g.Mat(bladeM); Spike(g, new Vector3(s * (0.12f + i * 0.15f), 2.3f, -0.62f), new Vector3(s * 0.12f, 1f, -0.7f), 0.2f, 0.028f); }
            Ram(g, new Vector3(s * 0.62f, 0.95f, -0.3f), new Vector3(s * 0.46f, 1.66f, -0.34f), 0.05f, redM, bladeM);
            Lamp(g, new Vector3(s * 0.6f, 0.72f, 1.12f), 0.08f, steelM, glowM);
        }
        for (int i = 0; i < 6; i++) g.Mat(steelM).At(0f, 0f, 0f).Tube(0.012f, 6, false, new Vector3(-0.66f, 1.12f + i * 0.2f, -0.965f - (i < 4 ? i * 0.02f : 0.06f - (i - 3) * 0.13f)), new Vector3(0.66f, 1.12f + i * 0.2f, -0.965f - (i < 4 ? i * 0.02f : 0.06f - (i - 3) * 0.13f)));
        g.Mat(redM).At(0f, 1.75f, -0.62f).Box(0.7f, 0.8f, 0.3f, 0.04f);
        // Left arm: a rescue cutter with two hooked jaws.
        g.Mat(redM).At(-1.16f, 2.0f, 0.5f, 10f, 0f, 0f).Box(0.24f, 0.28f, 0.95f, 0.04f);
        g.Mat(darkM).At(-1.16f, 2.06f, 0.52f, 10f, 0f, 0f).Loft(24, 3f, S(-0.36f, 0.1f, -0.1f, 0.1f), S(-0.2f, 0.17f, -0.16f, 0.17f), S(0.2f, 0.16f, -0.16f, 0.16f), S(0.36f, 0.1f, -0.1f, 0.1f));
        g.Mat(steelM).At(-1.16f, 1.89f, 1.0f, 0f, 90f, 0f).Cyl(0.17f, 0.3f, 26, 0.015f);
        g.At(-1.16f, 1.86f, 1.2f).Cyl(0.11f, 0.24f, 22, 0.01f);
        for (int s = -1; s <= 1; s += 2)
            g.Mat(bladeM).At(-1.16f, 1.86f, 1.18f, 6f, 0f, 90f).Prism(0.09f, 0.012f, P(-0.02f, s * 0.02f), P(0.06f, s * 0.2f), P(0.3f, s * 0.3f), P(0.6f, s * 0.26f), P(0.86f, s * 0.05f), P(0.74f, s * 0.08f), P(0.66f, s * 0.14f), P(0.6f, s * 0.1f), P(0.52f, s * 0.16f), P(0.45f, s * 0.11f), P(0.36f, s * 0.16f), P(0.22f, s * 0.1f), P(0.1f, s * 0.02f));
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(1.2f, 2.2f, 0.1f));
        Geo w = new Geo();
        w.Mat(darkM).At(0f, 0f, 0.6f).Box(0.28f, 0.3f, 1.2f, 0.03f);
        w.Mat(steelM).At(0f, 0f, 1.35f, 0f, 90f, 0f).Cyl(0.24f, 0.5f, 28, 0.015f);
        w.Mat(redM).At(0f, 0f, 1.2f, 0f, 90f, 0f).Cyl(0.255f, 0.08f, 28, 0.008f);
        Ram(w, new Vector3(0f, 0.22f, 0.1f), new Vector3(0f, 0.24f, 1.05f), 0.045f, darkM, bladeM);
        // Fluted drill lance.
        Geo b = new Geo();
        b.Mat(bladeM).At(0f, 0f, 0f, 0f, -90f, 0f).Lathe(28, 0.01f, new Vector2(0f, 0f), new Vector2(0f, 0.17f), new Vector2(0.2f, 0.16f), new Vector2(1.15f, 0.015f), new Vector2(1.17f, 0f));
        for (int i = 0; i < 4; i++)
        {
            Vector3[] helix = new Vector3[9];
            for (int k = 0; k < 9; k++) { float a = i * 90f + k * 55f, rr = Mathf.Lerp(0.168f, 0.03f, k / 8f); helix[k] = new Vector3(0f, 0f, 0.12f + k * 0.12f) + Quaternion.Euler(0f, 0f, a) * new Vector3(rr, 0f, 0f); }
            b.Mat(steelM).At(0f, 0f, 0f).Tube(0.022f, 6, true, helix);
        }
        Transform drill = Spinner(b, pivot, "Drill", new Vector3(0f, 0f, 1.6f));
        w.Emit(pivot, "Lance");

        AddHouseCollider(root, new Vector3(0f, 1.4f, 0.1f), new Vector3(2.9f, 2.74f, 2.9f), 470f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "SIR KILLALOT";
        hr.engageRadius = 6f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.0f; hr.turnSpeed = 55f;
        hr.attackRange = 2.3f; hr.attackDamage = 18f; hr.attackKnockback = 3f; hr.attackFlips = false;
        hr.attackCooldown = 3.6f; hr.windupTime = 0.5f; 
        hr.maxHealth = 380f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 2.0f, 2.1f), new Color(1f, 0.72f, 0.6f));
        hr.spinner = drill; hr.spinAxis = Vector3.forward; hr.stabs = true;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(-25f, 0f, 0f); hr.weaponAim = new Vector3(-48f, 0f, 0f); hr.weaponStrike = new Vector3(44f, -14f, 0f);
        hr.hitPoints = new[] { new Vector3(0f, 0f, 2.72f), new Vector3(0f, 0f, 2.45f), new Vector3(0f, 0f, 2.15f) }; hr.hitRadius = 0.045f;
    }
}
#endif

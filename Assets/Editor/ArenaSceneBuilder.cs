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

    /// <summary>One side of the arena: steel kick wall, hazard cap rail, posts and polycarbonate screens. local +Z faces out.</summary>
    static void AddWall(Transform parent, string id, float yaw, Material steel, Material cap, Material frame, Material lexan, PhysicsMaterial phys)
    {
        const float half = 13f, low = 0.95f, high = 3.6f;
        GameObject root = new GameObject("Wall_" + id);
        root.transform.SetParent(parent, false);
        root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        root.layer = RobotController.WallLayer;
        BoxCollider bc = root.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 2.5f, half + 0.3f);
        bc.size = new Vector3(27.2f, 5f, 0.6f);
        bc.sharedMaterial = phys;

        Geo g = new Geo();
        for (int i = 0; i < 10; i++)
        {
            float x = -11.7f + i * 2.6f;
            g.Mat(steel).At(x, low * 0.5f, half + 0.06f).Box(2.585f, low, 0.12f, 0.012f);
            for (int s = -1; s <= 1; s += 2)
                g.Mat(frame).At(0f, 0f, 0f).Bolts(new Vector3(x + s * 1.18f, 0.15f, half), new Vector3(x + s * 1.18f, 0.8f, half), 3, Vector3.back, 0.022f);
        }
        g.Mat(cap).At(0f, low + 0.05f, half + 0.09f).Box(26.3f, 0.1f, 0.22f, 0.015f);
        g.Mat(frame).At(0f, 0.045f, half - 0.03f, 45f, 0f, 0f).Box(26f, 0.09f, 0.09f, 0.008f, false);
        g.Emit(root.transform, "KickWall").isStatic = true;

        Geo f = new Geo().Mat(frame);
        for (int i = 0; i <= 10; i++)
        {
            float x = -13f + i * 2.6f;
            f.At(x, (low + high) * 0.5f, half + 0.12f).Box(0.09f, high - low, 0.12f, 0.01f, false);
            f.At(x, 1.5f, half + 0.6f, 24f, 0f, 0f).Box(0.06f, 3.1f, 0.06f, 0.006f, false);
        }
        f.At(0f, high, half + 0.12f).Box(26.2f, 0.12f, 0.14f, 0.012f, false);
        f.At(0f, low + 0.14f, half + 0.12f).Box(26.2f, 0.07f, 0.1f, 0.008f, false);
        GameObject screen = f.Emit(root.transform, "Screen_" + id);
        screen.isStatic = true;
        GameObject pane = new Geo().Mat(lexan).At(0f, (low + high) * 0.5f, half + 0.12f).Box(26f, high - low, 0.012f, 0.002f, false).Emit(screen.transform, "Polycarbonate");
        pane.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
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

    /// <summary>Lighting truss, lamp heads, dark hall and the crowd around the arena.</summary>
    static void BuildHall(Transform et, Material frame, Material dark, Material lamp)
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

        // Tiered stands with a seated crowd.
        Geo s = new Geo();
        System.Random rnd = new System.Random(5);
        Material[] cloth = new Material[5];
        Color[] cc = { new Color(0.05f, 0.055f, 0.07f), new Color(0.12f, 0.03f, 0.03f), new Color(0.03f, 0.05f, 0.13f), new Color(0.14f, 0.13f, 0.12f), new Color(0.04f, 0.04f, 0.04f) };
        for (int i = 0; i < cloth.Length; i++) cloth[i] = SurfaceLibrary.Plastic("CrowdCloth" + i, cc[i], 0.15f);
        Material skin = SurfaceLibrary.Plastic("CrowdSkin", new Color(0.3f, 0.19f, 0.14f), 0.3f);
        for (int side = 0; side < 4; side++)
        {
            if (side == 2) continue; // the camera works from the south side
            Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
            for (int row = 0; row < 7; row++)
            {
                float z = 17.5f + row * 1.05f, h = 0.7f + row * 0.62f;
                s.Mat(dark).At(q * new Vector3(0f, h * 0.5f, z), q).Box(34f, h, 1.05f, 0.02f, false);
                for (int i = 0; i < 44; i++)
                {
                    if (rnd.NextDouble() < 0.14) continue;
                    float x = -16f + i * 0.74f + (float)rnd.NextDouble() * 0.2f, tall = 0.58f + (float)rnd.NextDouble() * 0.14f;
                    float lean = (float)rnd.NextDouble() * 16f - 8f;
                    s.Mat(cloth[rnd.Next(cloth.Length)]).At(q * new Vector3(x, h + tall * 0.5f, z), q * Quaternion.Euler(0f, lean, lean * 0.4f)).Box(0.42f, tall, 0.26f, 0.09f, false);
                    s.Mat(skin).At(q * new Vector3(x, h + tall + 0.14f, z - 0.02f), q).Box(0.17f, 0.23f, 0.19f, 0.06f, false);
                }
            }
        }
        GameObject stands = s.Emit(et, "Stands");
        stands.isStatic = true;
        stands.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        // Hall floor outside the arena.
        GameObject outer = new Geo().Mat(dark).At(0f, -0.35f, 0f).Box(80f, 0.1f, 80f, 0.02f, false).Emit(et, "HallFloor");
        outer.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static void BuildScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Arena surfaces.
        Material floorM = SurfaceLibrary.Make("ArenaFloor", new Color(0.205f, 0.2f, 0.195f), new SurfaceLibrary.Look { metallic = 0.65f, smooth = 0.5f, edge = 0.3f, scratch = 0.9f, grime = 0.6f, bump = 0.4f, tiling = 0.5f, panel = 1.3f, bare = new Color(0.42f, 0.42f, 0.43f) });
        Material wallM = SurfaceLibrary.Make("ArenaWall", new Color(0.09f, 0.098f, 0.112f), new SurfaceLibrary.Look { smooth = 0.5f, edge = 0.8f, scratch = 0.9f, grime = 0.6f, tiling = 0.7f });
        Material trimM = SurfaceLibrary.Hazard("ArenaTrim", 0.4f);
        Material centerM = SurfaceLibrary.Make("ArenaCenter", new Color(0.3f, 0.025f, 0.02f), new SurfaceLibrary.Look { smooth = 0.42f, edge = 0.2f, scratch = 1f, grime = 0.9f, tiling = 0.6f });
        Material lineM = SurfaceLibrary.Make("ArenaLine", new Color(0.62f, 0.6f, 0.55f), new SurfaceLibrary.Look { smooth = 0.4f, edge = 0.5f, scratch = 1f, grime = 0.95f, tiling = 0.7f });
        Material frameM = SurfaceLibrary.Make("ArenaPillar", new Color(0.03f, 0.03f, 0.033f), new SurfaceLibrary.Look { smooth = 0.45f, edge = 0.7f, grime = 0.4f });
        Material hallM = SurfaceLibrary.Plastic("HallDark", new Color(0.03f, 0.031f, 0.036f), 0.2f);
        Material lampM = SurfaceLibrary.Glow("LampGlow", new Color(1f, 0.95f, 0.87f), 9f);
        Material lexanM = SurfaceLibrary.Glass("ArenaPolycarbonate", new Color(0.35f, 0.42f, 0.46f, 0.05f), 0.92f);

        // Hazard and house robot materials.
        Material steelM = SurfaceLibrary.Steel("HazardSteel", 0.34f, 0.5f);
        Material darkM = SurfaceLibrary.Paint("HazardDark", new Color(0.055f, 0.058f, 0.065f));
        Material blackM = SurfaceLibrary.Rubber();
        Material yellowM = SurfaceLibrary.Hazard("HazardYellow", 0.16f);
        Material bladeM = SurfaceLibrary.Steel("HazardBlade", 0.66f, 0.78f);
        Material pitM = SurfaceLibrary.Plastic("PitDark", new Color(0.006f, 0.006f, 0.007f), 0.1f);
        Material coverM = SurfaceLibrary.Make("PitCover", new Color(0.2f, 0.2f, 0.21f), new SurfaceLibrary.Look { metallic = 0.8f, smooth = 0.5f, edge = 0.8f, scratch = 0.9f, grime = 0.7f });
        Material buttonM = SurfaceLibrary.Glow("PitButton", new Color(0.8f, 0.04f, 0.03f), 1.6f);
        Material warningM = SurfaceLibrary.Glow("HazardWarning", new Color(1f, 0.32f, 0.03f), 8f);

        string physPath = RobotBuilder.MatDir + "/ArenaPhysics.physicMaterial";
        PhysicsMaterial phys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(physPath);
        if (phys == null || Mathf.Abs(phys.dynamicFriction - 0.55f) > 0.001f || Mathf.Abs(phys.bounciness - 0.08f) > 0.001f || phys.bounceCombine != PhysicsMaterialCombine.Average)
        {
            phys = RobotBuilder.WritePhysicsMaterial(physPath, "ArenaPhysics", 0.55f, 0.65f, 0.08f, (int)PhysicsMaterialCombine.Average, (int)PhysicsMaterialCombine.Average);
        }

        // ---------- arena geometry ----------
        GameObject env = new GameObject("Arena");
        Transform et = env.transform;

        // Floor is built around the pit hole (hole spans x -1..1, z 8.8..10.8 near the north wall).
        string[] floorNames = { "Floor_N", "Floor_S", "Floor_W", "Floor_E" };
        Vector3[] floorPos =
        {
            new Vector3(0f, -0.25f, 12.05f),
            new Vector3(0f, -0.25f, -2.25f),
            new Vector3(-7.15f, -0.25f, 9.8f),
            new Vector3(7.15f, -0.25f, 9.8f)
        };
        Vector3[] floorSize =
        {
            new Vector3(26f, 0.5f, 1.9f),
            new Vector3(26f, 0.5f, 21.5f),
            new Vector3(11.7f, 0.5f, 2.6f),
            new Vector3(11.7f, 0.5f, 2.6f)
        };
        for (int i = 0; i < floorNames.Length; i++)
        {
            GameObject fp = RobotBuilder.Part(et, floorNames[i], PrimitiveType.Cube, floorPos[i], floorSize[i], floorM, default(Vector3), true);
            fp.GetComponent<Collider>().sharedMaterial = phys;
            fp.isStatic = true;
        }

        // Painted floor markings (no colliders).
        Geo marks = new Geo();
        marks.Mat(centerM).At(0f, 0.004f, 0f, 0f, 0f, 90f).Lathe(72, 0.001f, new Vector2(-0.004f, 3.5f), new Vector2(0.004f, 3.5f), new Vector2(0.004f, 2.3f), new Vector2(-0.004f, 2.3f));
        marks.Mat(lineM);
        for (int s = -1; s <= 1; s += 2)
        {
            marks.At(s * 8f, 0.004f, 0f).Box(9f, 0.006f, 0.09f, 0.001f, false);
            marks.At(0f, 0.004f, s < 0 ? -8f : 5.6f).Box(0.09f, 0.006f, s < 0 ? 9f : 4.2f, 0.001f, false);
        }
        GameObject marksGo = marks.Emit(et, "FloorMarkings");
        marksGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        AddWall(et, "N", 0f, wallM, trimM, frameM, lexanM, phys);
        AddWall(et, "E", 90f, wallM, trimM, frameM, lexanM, phys);
        AddWall(et, "S", 180f, wallM, trimM, frameM, lexanM, phys);
        AddWall(et, "W", 270f, wallM, trimM, frameM, lexanM, phys);
        BuildHall(et, frameM, hallM, lampM);

        // Armoured corner posts.
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                GameObject pillar = RobotBuilder.Part(et, "Pillar", PrimitiveType.Cylinder, new Vector3(sx * 12.75f, 1.85f, sz * 12.75f), new Vector3(0.75f, 1.85f, 0.75f), frameM, default(Vector3), true);
                pillar.GetComponent<Collider>().sharedMaterial = phys;
                pillar.isStatic = true;
                RobotBuilder.Part(et, "PillarBand", PrimitiveType.Cylinder, new Vector3(sx * 12.75f, 0.7f, sz * 12.75f), new Vector3(0.8f, 0.16f, 0.8f), trimM);
            }
        }

        // ---------- hazards ----------
        BuildHazards(et, phys, pitM, coverM, steelM, darkM, blackM, yellowM, bladeM, buttonM, warningM);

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
        RenderSettings.fogDensity = 0.016f;

        GameObject sunGo = new GameObject("KeyLight");
        sunGo.transform.rotation = Quaternion.Euler(62f, -28f, 0f);
        Light sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.955f, 0.89f);
        sun.intensity = 3f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.92f;
        RenderSettings.sun = sun;

        // Cool back light from the north rig separates the robots from the floor; warm light fills from the south.
        AddSpot(new Vector3(-9f, 10f, 11f), new Vector3(-1.5f, 0f, -1f), new Color(0.82f, 0.9f, 1f), 330f, 66f, false);
        AddSpot(new Vector3(9f, 10f, 11f), new Vector3(1.5f, 0f, -1f), new Color(0.82f, 0.9f, 1f), 330f, 66f, false);
        AddSpot(new Vector3(-11f, 10f, -10f), new Vector3(-1f, 0f, 2f), new Color(1f, 0.8f, 0.66f), 190f, 68f, false);
        AddSpot(new Vector3(11f, 10f, -10f), new Vector3(1f, 0f, 2f), new Color(1f, 0.8f, 0.66f), 190f, 68f, false);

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
        cam.farClipPlane = 90f;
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

    static void BuildHazards(Transform et, PhysicsMaterial phys, Material pitM, Material coverM, Material steelM, Material darkM, Material blackM, Material yellowM, Material bladeM, Material buttonM, Material warningM)
    {
        // ---- The Pit ----
        Vector3 c = ArenaHazards.PitCenter;
        GameObject shaftBottom =         RobotBuilder.Part(et, "PitBottom", PrimitiveType.Cube, new Vector3(c.x, -2.45f, c.z), new Vector3(3.0f, 0.3f, 3.0f), pitM, default(Vector3), true);
        shaftBottom.isStatic = true;
        RobotBuilder.Part(et, "PitShaft_W", PrimitiveType.Cube, new Vector3(c.x - 1.35f, -1.2f, c.z), new Vector3(0.1f, 2.6f, 2.8f), pitM);
        RobotBuilder.Part(et, "PitShaft_E", PrimitiveType.Cube, new Vector3(c.x + 1.35f, -1.2f, c.z), new Vector3(0.1f, 2.6f, 2.8f), pitM);
        RobotBuilder.Part(et, "PitShaft_S", PrimitiveType.Cube, new Vector3(c.x, -1.2f, c.z - 1.35f), new Vector3(2.6f, 2.6f, 0.1f), pitM);
        RobotBuilder.Part(et, "PitShaft_N", PrimitiveType.Cube, new Vector3(c.x, -1.2f, c.z + 1.35f), new Vector3(2.6f, 2.6f, 0.1f), pitM);

        // Hazard stripes around the hole.
        RobotBuilder.Part(et, "PitEdge_N", PrimitiveType.Cube, new Vector3(0f, 0.02f, 11.17f), new Vector3(3.05f, 0.035f, 0.12f), yellowM);
        RobotBuilder.Part(et, "PitEdge_S", PrimitiveType.Cube, new Vector3(0f, 0.02f, 8.43f), new Vector3(3.05f, 0.035f, 0.12f), yellowM);
        RobotBuilder.Part(et, "PitEdge_W", PrimitiveType.Cube, new Vector3(-1.37f, 0.02f, 9.8f), new Vector3(0.12f, 0.035f, 2.6f), yellowM);
        RobotBuilder.Part(et, "PitEdge_E", PrimitiveType.Cube, new Vector3(1.37f, 0.02f, 9.8f), new Vector3(0.12f, 0.035f, 2.6f), yellowM);

        // Sliding cover, closed at the start of the fight.
        GameObject cover = RobotBuilder.Part(et, "PitCover", PrimitiveType.Cube, new Vector3(0f, -0.05f, 9.8f), new Vector3(2.8f, 0.14f, 2.8f), coverM, default(Vector3), true);
        cover.GetComponent<Collider>().sharedMaterial = phys;
        Rigidbody coverRb = cover.AddComponent<Rigidbody>();
        coverRb.isKinematic = true;
        coverRb.useGravity = false;
        coverRb.mass = 400f;
        coverRb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        RobotBuilder.Part(et, "PitCoverStripe", PrimitiveType.Cube, new Vector3(0f, 0.022f, 9.8f), new Vector3(2.8f, 0.02f, 0.35f), yellowM);

        GameObject hzGo = new GameObject("ArenaHazards");
        hzGo.transform.SetParent(et, false);
        ArenaHazards hz = hzGo.AddComponent<ArenaHazards>();
        hz.pitCover = cover.transform;
        hz.coverOpenOffset = new Vector3(2.95f, 0f, 0f);

        // Pit release button on the north wall.
        RobotBuilder.Part(et, "PitButtonHousing", PrimitiveType.Cube, new Vector3(3.2f, 0.95f, 12.91f), new Vector3(1.0f, 1.0f, 0.16f), steelM);
        GameObject btn = RobotBuilder.Part(et, "PitButtonVisual", PrimitiveType.Cube, new Vector3(3.2f, 0.95f, 12.74f), new Vector3(0.62f, 0.62f, 0.24f), buttonM);
        RobotBuilder.Part(et, "PitButtonLabel", PrimitiveType.Cube, new Vector3(3.2f, 1.55f, 12.93f), new Vector3(0.9f, 0.16f, 0.06f), yellowM);
        GameObject trig = new GameObject("PitReleaseTrigger");
        trig.transform.SetParent(et, false);
        trig.transform.position = new Vector3(3.2f, 0.95f, 12.5f);
        BoxCollider tbc = trig.AddComponent<BoxCollider>();
        tbc.size = new Vector3(1.8f, 1.6f, 1.3f);
        tbc.isTrigger = true;
        PitReleaseButton prb = trig.AddComponent<PitReleaseButton>();
        prb.hazards = hz;
        prb.buttonVisual = btn.transform;
        prb.buttonRenderer = btn.GetComponent<Renderer>();

        // ---- Drop-Zone hammers ----
        BuildHammer(et, "Hammer_A", new Vector3(-5.8f, 0f, 3.2f), 0f, steelM, darkM, yellowM, warningM);
        BuildHammer(et, "Hammer_B", new Vector3(5.8f, 0f, -3.2f), 180f, steelM, darkM, yellowM, warningM);

        // ---- Floor Flipper ----
        BuildFloorFlipper(et, new Vector3(-6.2f, 0f, -5.6f), 0f, coverM, steelM, yellowM);
    }

    static void BuildHammer(Transform et, string name, Vector3 padPos, float yaw, Material steelM, Material darkM, Material yellowM, Material warningM)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(et, false);
        root.transform.position = padPos;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        Transform rt = root.transform;

        // Gantry frame.
        for (int sx = -1; sx <= 1; sx += 2)
        {
            HBeam(rt, "Post", new Vector3(sx * 1.55f, 2.2f, -0.45f), 4.4f, 0.28f, steelM, Vector3.zero);
            RobotBuilder.Part(rt, "PostStripe", PrimitiveType.Cube, new Vector3(sx * 1.55f, 1.1f, -0.3f), new Vector3(0.3f, 0.4f, 0.04f), yellowM);
            RobotBuilder.Part(rt, "PostBase", PrimitiveType.Cube, new Vector3(sx * 1.55f, 0.1f, -0.45f), new Vector3(0.5f, 0.2f, 0.5f), darkM);
        }
        HBeam(rt, "Beam", new Vector3(0f, 4.45f, -0.45f), 3.4f, 0.32f, steelM, new Vector3(0f, 0f, 90f));
        RobotBuilder.Part(rt, "BeamStripe", PrimitiveType.Cube, new Vector3(0f, 4.62f, -0.45f), new Vector3(1.2f, 0.06f, 0.36f), yellowM);

        // Hammer arm and head, hinged under the beam.
        GameObject pivotGo = new GameObject("HammerPivot");
        pivotGo.transform.SetParent(rt, false);
        pivotGo.transform.localPosition = new Vector3(0f, 4.05f, -0.45f);
        Rigidbody rb = pivotGo.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.mass = 250f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Transform pivot = pivotGo.transform;
        pivot.localRotation = Quaternion.Euler(-72f, 0f, 0f);
        RobotBuilder.Part(pivot, "Arm", PrimitiveType.Cube, new Vector3(0f, 0f, 1.45f), new Vector3(0.22f, 0.22f, 2.9f), steelM);
        RobotBuilder.Part(pivot, "ArmRod", PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 1.2f), new Vector3(0.1f, 0.6f, 0.1f), yellowM, new Vector3(90f, 0f, 0f));
        GameObject head = RobotBuilder.Part(pivot, "HammerHead", PrimitiveType.Cube, new Vector3(0f, 0f, 2.9f), new Vector3(1.6f, 0.55f, 0.75f), steelM, default(Vector3), true);
        Collider headCol = head.GetComponent<Collider>();
        if (headCol != null) headCol.isTrigger = true; // Damage and knockback come from the hammer script, not physics ejection.
        RobotBuilder.Part(pivot, "HeadBand", PrimitiveType.Cube, new Vector3(0f, 0f, 2.9f), new Vector3(1.66f, 0.18f, 0.8f), yellowM);
        RobotBuilder.Part(pivot, "HeadFace", PrimitiveType.Cube, new Vector3(0f, 0f, 3.29f), new Vector3(1.6f, 0.55f, 0.08f), steelM);

        // Warning lamp.
        GameObject warning = RobotBuilder.Part(rt, "WarningLight", PrimitiveType.Sphere, new Vector3(0f, 4.66f, -0.3f), new Vector3(0.32f, 0.32f, 0.32f), warningM);
        warning.SetActive(false);

        // Pressure pad on the floor.
        RobotBuilder.Part(rt, "PadBase", PrimitiveType.Cube, new Vector3(0f, 0.012f, 0.64f), new Vector3(2.0f, 0.03f, 2.0f), darkM);
        RobotBuilder.Part(rt, "PadEdgeN", PrimitiveType.Cube, new Vector3(0f, 0.03f, 1.6f), new Vector3(2.0f, 0.02f, 0.1f), yellowM);
        RobotBuilder.Part(rt, "PadEdgeS", PrimitiveType.Cube, new Vector3(0f, 0.03f, -0.32f), new Vector3(2.0f, 0.02f, 0.1f), yellowM);
        RobotBuilder.Part(rt, "PadEdgeW", PrimitiveType.Cube, new Vector3(-0.95f, 0.03f, 0.64f), new Vector3(0.1f, 0.02f, 1.8f), yellowM);
        RobotBuilder.Part(rt, "PadEdgeE", PrimitiveType.Cube, new Vector3(0.95f, 0.03f, 0.64f), new Vector3(0.1f, 0.02f, 1.8f), yellowM);

        GameObject trigGo = new GameObject("HammerPadTrigger");
        trigGo.transform.SetParent(rt, false);
        trigGo.transform.localPosition = new Vector3(0f, 0.35f, 0.64f);
        BoxCollider bc = trigGo.AddComponent<BoxCollider>();
        bc.size = new Vector3(2.0f, 0.75f, 2.0f);
        bc.isTrigger = true;
        ArenaHammer hammer = trigGo.AddComponent<ArenaHammer>();
        hammer.pivot = pivot;
        hammer.head = head.transform;
        hammer.warningLight = warning;
        hammer.restEuler = new Vector3(-72f, 0f, 0f);
        hammer.aimEuler = new Vector3(-96f, 0f, 0f);
        hammer.strikeEuler = new Vector3(68f, 0f, 0f);
        hammer.damage = 20f;
        hammer.knockback = 4f;
        hammer.hitRadius = 1.65f;
    }

    static void BuildFloorFlipper(Transform et, Vector3 pos, float yaw, Material coverM, Material steelM, Material yellowM)
    {
        GameObject root = new GameObject("FloorFlipper");
        root.transform.SetParent(et, false);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        GameObject pivotGo = new GameObject("FlipperPivot");
        pivotGo.transform.SetParent(root.transform, false);
        pivotGo.transform.localPosition = new Vector3(0f, 0f, -1.05f);
        Transform pivot = pivotGo.transform;
        RobotBuilder.Part(pivot, "FlipperPanel", PrimitiveType.Cube, new Vector3(0f, -0.02f, 1.05f), new Vector3(2.8f, 0.07f, 2.1f), coverM, default(Vector3), true);
        RobotBuilder.Part(pivot, "FlipperHinge", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.14f, 1.4f, 0.14f), steelM, new Vector3(0f, 0f, 90f));
        RobotBuilder.Part(pivot, "FlipperStripeW", PrimitiveType.Cube, new Vector3(-1.25f, 0.02f, 1.05f), new Vector3(0.24f, 0.02f, 2.0f), yellowM);
        RobotBuilder.Part(pivot, "FlipperStripeE", PrimitiveType.Cube, new Vector3(1.25f, 0.02f, 1.05f), new Vector3(0.24f, 0.02f, 2.0f), yellowM);

        GameObject trig = new GameObject("FlipperTrigger");
        trig.transform.SetParent(root.transform, false);
        trig.transform.localPosition = new Vector3(0f, 0.42f, 0f);
        BoxCollider bc = trig.AddComponent<BoxCollider>();
        bc.size = new Vector3(2.8f, 0.85f, 2.1f);
        bc.isTrigger = true;
        FloorFlipper ff = trig.AddComponent<FloorFlipper>();
        ff.pivot = pivot;
        ff.flipAngle = -52f;
        ff.launchUp = 6f;
        ff.launchForward = 2.6f;
        ff.damage = 5f;
    }

    static void HBeam(Transform parent, string name, Vector3 pos, float length, float size, Material mat, Vector3 euler)
    {
        Geo g = new Geo().Mat(mat);
        g.At(0f, 0f, 0f).Box(size * 0.1f, length, size, 0.006f);
        for (int s = -1; s <= 1; s += 2) g.At(0f, 0f, s * size * 0.46f).Box(size, length, size * 0.09f, 0.006f);
        g.Emit(parent, name, pos, euler);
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
        Material greenM = SurfaceLibrary.Paint("HouseGreen", new Color(0.10f, 0.23f, 0.08f));
        Material purpleM = SurfaceLibrary.Paint("HousePurple", new Color(0.17f, 0.085f, 0.25f));
        Material glowRedM = SurfaceLibrary.Glow("GlowRed", new Color(0.95f, 0.08f, 0.04f), 7f);
        Material glowYellowM = SurfaceLibrary.Glow("GlowYellow", new Color(1f, 0.62f, 0.08f), 6f);
        BuildShunt(ht, new Vector3(-10.2f, 0f, -10.2f), darkM, blackM, steelM, redM, bladeM, glowRedM, yellowM);
        BuildMatilda(ht, new Vector3(10.2f, 0f, -10.2f), greenM, blackM, yellowM, steelM, bladeM, glowYellowM, darkM);
        BuildDeadMetal(ht, new Vector3(-10.2f, 0f, 10.2f), darkM, blackM, purpleM, steelM, bladeM, glowYellowM, yellowM);
        BuildSirKillalot(ht, new Vector3(10.2f, 0f, 10.2f), darkM, blackM, steelM, redM, bladeM, glowRedM, yellowM);
    }

    /// <summary>Armoured fender over a track, with a hazard edge, rivets and stays.</summary>
    static void Fender(Geo g, float x, float len, float y, float w, Material plate, Material steel, Material trim)
    {
        float a = len * 0.5f, s = Mathf.Sign(x);
        g.Mat(plate).At(x, 0f, 0f).Prism(w, 0.012f, P(-a, y - 0.14f), P(-a + 0.02f, y - 0.16f), P(-a + 0.2f, y), P(a - 0.2f, y), P(a - 0.02f, y - 0.16f), P(a, y - 0.14f), P(a - 0.18f, y + 0.045f), P(-a + 0.18f, y + 0.045f));
        g.Mat(trim).At(x + s * (w * 0.5f + 0.008f), y + 0.01f, 0f).Box(0.018f, 0.08f, len - 0.5f, 0.004f, false);
        g.Mat(steel).Bolts(new Vector3(x + s * w * 0.32f, y + 0.045f, -a + 0.3f), new Vector3(x + s * w * 0.32f, y + 0.045f, a - 0.3f), 9, Vector3.up, 0.018f);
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
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.mass = mass;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    static void BuildShunt(Transform parent, Vector3 pos, Material darkM, Material blackM, Material steelM, Material redM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_Shunt", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        Track(g, -1.05f, 2.7f, 0.72f, 0.42f, blackM, steelM, darkM); Track(g, 1.05f, 2.7f, 0.72f, 0.42f, blackM, steelM, darkM);
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.62f, 0.03f, P(-1.2f, 0.25f), P(1.0f, 0.2f), P(1.15f, 0.55f), P(0.75f, 0.95f), P(-1.0f, 1.0f), P(-1.25f, 0.8f));
        // Curved bulldozer scoop.
        g.Mat(redM).At(0f, 0f, 0f).Prism(2.1f, 0.012f, P(1.72f, 0.03f), P(1.5f, 0.18f), P(1.4f, 0.42f), P(1.42f, 0.7f), P(1.55f, 0.92f), P(1.48f, 0.94f), P(1.33f, 0.72f), P(1.3f, 0.4f), P(1.42f, 0.12f), P(1.68f, 0.015f));
        g.Mat(steelM).At(0f, 0.045f, 1.66f, 20f, 0f, 0f).Box(2.14f, 0.03f, 0.16f, 0.006f);
        for (int s = -1; s <= 1; s += 2) g.Mat(steelM).At(0f, 0f, 0f).Tube(0.05f, 12, false, new Vector3(s * 0.62f, 0.5f, 0.9f), new Vector3(s * 0.62f, 0.45f, 1.36f));
        // Cab, spine and exhausts.
        g.Mat(redM).At(0f, 0f, 0f).Prism(1.05f, 0.025f, P(-1.0f, 0.95f), P(0.3f, 0.95f), P(0.12f, 1.42f), P(-0.2f, 1.55f), P(-0.85f, 1.5f));
        for (int i = 0; i < 6; i++) g.Mat(darkM).At(0f, 1.5f, -0.72f + i * 0.1f).Box(0.7f, 0.05f, 0.03f, 0.005f, false);
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(steelM).At(0f, 0f, 0f).Tube(0.05f, 14, false, new Vector3(s * 0.62f, 0.9f, -0.85f), new Vector3(s * 0.62f, 1.75f, -0.92f));
            g.Mat(steelM).At(s * 0.19f, 0f, 0f).Prism(0.05f, 0.01f, P(-0.1f, 1.45f), P(0.4f, 1.2f), P(0.26f, 1.74f), P(0.06f, 1.76f));
            g.Bolts(new Vector3(s * 0.75f, 0.97f, 0.62f), new Vector3(s * 0.75f, 1.0f, -0.9f), 6, Vector3.up, 0.02f);
        }
        g.Mat(glowM).At(0f, 1.63f, -0.45f, 0f, 0f, 90f).Cyl(0.07f, 0.12f, 18, 0.03f);
        for (int s = -1; s <= 1; s += 2)
        {
            Fender(g, s * 1.05f, 2.75f, 0.80f, 0.46f, redM, steelM, yellowM);
            Ram(g, new Vector3(s * 0.36f, 0.72f, 0.86f), new Vector3(s * 0.36f, 0.62f, 1.38f), 0.055f, darkM, bladeM);
            Lamp(g, new Vector3(s * 0.36f, 1.12f, 0.28f), 0.085f, steelM, glowM);
            // Door, side windows and grab rail.
            g.Mat(darkM).At(s * 0.53f, 1.26f, -0.42f).Box(0.02f, 0.24f, 0.62f, 0.006f, false);
            g.Mat(steelM).At(0f, 0f, 0f).Tube(0.016f, 8, true, new Vector3(s * 0.6f, 1.02f, 0.0f), new Vector3(s * 0.62f, 1.44f, -0.1f), new Vector3(s * 0.62f, 1.44f, -0.76f), new Vector3(s * 0.6f, 1.02f, -0.86f));
            g.Mat(yellowM).At(s * 0.8f, 0.5f, 1.505f, -8f, 0f, 0f).Box(0.3f, 0.34f, 0.012f, 0.003f, false);
        }
        // Scoop stiffeners and bolts, front grille, rear radiator.
        for (int i = -2; i <= 2; i++) g.Mat(redM).At(i * 0.42f, 0.44f, 1.31f).Box(0.045f, 0.66f, 0.1f, 0.008f, false);
        g.Mat(steelM).Bolts(new Vector3(-0.95f, 0.86f, 1.5f), new Vector3(0.95f, 0.86f, 1.5f), 11, Vector3.forward, 0.02f);
        for (int i = 0; i < 6; i++) g.Mat(steelM).At(0f, 0.36f + i * 0.09f, -1.26f).Box(1.1f, 0.03f, 0.05f, 0.005f, false);
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(0f, 1.65f, 0.15f));
        Geo w = new Geo();
        w.Mat(steelM).At(0f, 0f, 0f).Prism(0.11f, 0.012f, P(-0.09f, -0.1f), P(0.09f, -0.1f), P(0.09f, 0.3f), P(0.2f, 1.45f), P(0.08f, 1.45f), P(-0.07f, 0.3f));
        w.Mat(bladeM).At(0f, 0f, 0f).Prism(0.075f, 0.014f, P(0.0f, 1.28f), P(0.32f, 1.24f), P(0.72f, 0.96f), P(0.8f, 1.3f), P(0.72f, 1.62f), P(0.32f, 1.48f), P(0.0f, 1.46f), P(-0.16f, 1.37f));
        w.Mat(darkM).At(0f, 0f, 0f).Cyl(0.09f, 0.5f, 22, 0.01f);
        w.Emit(pivot, "Axe");

        AddHouseCollider(root, new Vector3(0f, 0.95f, 0f), new Vector3(2.3f, 1.9f, 2.8f), 500f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "SHUNT";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.5f; hr.turnSpeed = 85f;
        hr.attackRange = 2.6f; hr.attackDamage = 7f; hr.attackKnockback = 2.6f; hr.attackFlips = false;
        hr.attackCooldown = 2.8f; hr.windupTime = 0.34f; hr.hitReach = 2.4f; hr.hitRadius = 1.5f;
        hr.hitHalfAngle = 65f; hr.hitHeight = 0.5f;
        hr.maxHealth = 260f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.5f, 1.7f), new Color(1f, 0.72f, 0.55f));
        hr.stabs = true;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(0f, 0f, 0f); hr.weaponAim = new Vector3(-25f, 0f, 0f); hr.weaponStrike = new Vector3(100f, 0f, 0f);
    }

    static void BuildMatilda(Transform parent, Vector3 pos, Material greenM, Material blackM, Material yellowM, Material steelM, Material bladeM, Material glowM, Material darkM)
    {
        GameObject root = MakeHouseRoot(parent, "House_Matilda", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        Track(g, -1.02f, 2.5f, 0.62f, 0.38f, blackM, steelM, yellowM); Track(g, 1.02f, 2.5f, 0.62f, 0.38f, blackM, steelM, yellowM);
        // Boar-like armoured shell with a sloping back and overlapping plates.
        g.Mat(greenM).At(0f, 0f, 0f).Prism(1.55f, 0.05f, P(-1.2f, 0.22f), P(1.1f, 0.2f), P(1.3f, 0.5f), P(1.1f, 0.95f), P(0.55f, 1.3f), P(-0.2f, 1.42f), P(-0.9f, 1.2f), P(-1.25f, 0.75f));
        for (int i = 0; i < 6; i++)
        {
            float k = i / 5f, z = Mathf.Lerp(0.65f, -0.95f, k), y = 1.24f + 0.2f * Mathf.Sin(k * Mathf.PI * 0.9f + 0.2f);
            g.Mat(greenM).At(0f, y, z, 28f, 0f, 0f).Box(1.2f - 0.08f * Mathf.Abs(i - 2), 0.05f, 0.42f, 0.02f);
            g.Mat(steelM).At(0f, 0f, 0f).Prism(0.05f, 0.01f, P(z - 0.14f, y), P(z + 0.12f, y), P(z - 0.1f, y + 0.24f));
        }
        // Head with tusks, brow and glowing eyes.
        g.Mat(greenM).At(0f, 0f, 0f).Prism(0.82f, 0.05f, P(0.7f, 0.85f), P(1.35f, 0.62f), P(1.62f, 0.72f), P(1.6f, 0.95f), P(1.25f, 1.28f), P(0.75f, 1.36f));
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(bladeM).At(0f, 0f, 0f).Tube(0.055f, 12, true, new Vector3(s * 0.42f, 0.72f, 1.25f), new Vector3(s * 0.56f, 0.6f, 1.55f), new Vector3(s * 0.52f, 0.72f, 1.85f), new Vector3(s * 0.42f, 0.98f, 1.95f));
            g.Mat(steelM).At(s * 0.27f, 1.15f, 1.38f, 40f, 0f, s * 12f).Box(0.26f, 0.05f, 0.14f, 0.015f, false);
            g.Mat(glowM).At(s * 0.27f, 1.07f, 1.42f, 0f, 90f, 0f).Cyl(0.055f, 0.06f, 18, 0.02f);
        }
        g.Mat(steelM).At(0f, 0f, 0f).Prism(1.9f, 0.01f, P(1.05f, 0.42f), P(1.05f, 0.3f), P(1.8f, 0.02f), P(1.82f, 0.045f));
        g.Mat(yellowM).At(0f, 0.13f, 1.62f, 26f, 0f, 0f).Box(1.85f, 0.012f, 0.18f, 0.003f, false);
        for (int s = -1; s <= 1; s += 2)
        {
            Fender(g, s * 1.02f, 2.55f, 0.72f, 0.42f, greenM, steelM, yellowM);
            // Riveted flank armour, exhaust and ears.
            g.Mat(darkM).At(s * 0.79f, 0.92f, -0.1f, 0f, 0f, s * 6f).Box(0.035f, 0.42f, 1.3f, 0.01f);
            g.Mat(steelM).Bolts(new Vector3(s * 0.82f, 1.08f, -0.66f), new Vector3(s * 0.82f, 1.08f, 0.46f), 7, Vector3.right * s, 0.02f);
            g.Bolts(new Vector3(s * 0.83f, 0.76f, -0.66f), new Vector3(s * 0.83f, 0.76f, 0.46f), 7, Vector3.right * s, 0.02f);
            g.Mat(steelM).At(0f, 0f, 0f).Tube(0.045f, 12, true, new Vector3(s * 0.55f, 0.9f, -1.1f), new Vector3(s * 0.62f, 1.1f, -1.3f), new Vector3(s * 0.62f, 1.45f, -1.32f));
            g.Mat(greenM).At(s * 0.36f, 1.4f, 0.86f, -24f, 0f, -s * 24f).Box(0.2f, 0.24f, 0.05f, 0.02f);
            Ram(g, new Vector3(s * 0.7f, 0.5f, 0.95f), new Vector3(s * 0.7f, 0.2f, 1.5f), 0.05f, darkM, bladeM);
        }
        // Snout with nostrils and teeth.
        g.Mat(darkM).At(0f, 0.82f, 1.62f).Box(0.42f, 0.24f, 0.06f, 0.02f);
        for (int s = -1; s <= 1; s += 2) g.Mat(steelM).At(s * 0.1f, 0.84f, 1.65f, 0f, 90f, 0f).Cyl(0.05f, 0.03f, 16, 0.006f);
        for (int i = -2; i <= 2; i++) g.Mat(bladeM).At(i * 0.13f, 0.6f, 1.46f, 30f, 0f, 0f).Box(0.05f, 0.13f, 0.04f, 0.012f, false);
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(0f, 1.25f, -1.0f));
        Geo w = new Geo();
        for (int s = -1; s <= 1; s += 2) w.Mat(steelM).At(s * 0.13f, 0f, 0f).Prism(0.04f, 0.01f, P(0.15f, -0.08f), P(0.15f, 0.12f), P(-1.5f, 0.34f), P(-1.66f, 0.25f), P(-1.5f, 0.16f));
        w.Mat(darkM).At(0f, 0.13f, -0.35f).Box(0.34f, 0.2f, 0.4f, 0.02f);
        w.Mat(yellowM).At(0f, 0.36f, -1.3f, -8f, 0f, 0f).Box(0.2f, 0.03f, 0.66f, 0.006f, false);
        Geo b = new Geo();
        b.Mat(bladeM).At(0f, 0f, 0f).Prism(0.05f, 0.005f, Saw(0.46f, 16));
        b.Mat(yellowM).At(0f, 0f, 0f).Cyl(0.13f, 0.14f, 24, 0.008f);
        for (int i = 0; i < 5; i++) b.Mat(darkM).At(Quaternion.Euler(i * 72f, 0f, 0f) * new Vector3(0f, 0.27f, 0f), Quaternion.identity).Cyl(0.05f, 0.056f, 14, 0.003f);
        Transform saw = Spinner(b, pivot, "TailBlade", new Vector3(0f, 0.25f, -1.55f));
        w.Emit(pivot, "TailSaw");

        AddHouseCollider(root, new Vector3(0f, 0.95f, 0f), new Vector3(2.3f, 1.9f, 2.8f), 480f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "MATILDA";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.4f; hr.turnSpeed = 70f;
        hr.attackRange = 2.7f; hr.attackDamage = 8f; hr.attackKnockback = 2.8f; hr.attackFlips = true;
        hr.attackCooldown = 3.2f; hr.windupTime = 0.42f; hr.hitReach = 2.7f; hr.hitRadius = 1.7f;
        hr.hitHalfAngle = 68f; hr.hitHeight = 0.5f;
        hr.maxHealth = 260f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.4f, 2.1f), new Color(1f, 0.82f, 0.55f));
        hr.spinner = saw;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(-10f, 0f, 0f); hr.weaponAim = new Vector3(25f, 0f, 0f); hr.weaponStrike = new Vector3(175f, 0f, 0f);
    }

    static void BuildDeadMetal(Transform parent, Vector3 pos, Material darkM, Material blackM, Material purpleM, Material steelM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_DeadMetal", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        Track(g, -0.98f, 2.2f, 0.6f, 0.36f, blackM, steelM, darkM); Track(g, 0.98f, 2.2f, 0.6f, 0.36f, blackM, steelM, darkM);
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.5f, 0.03f, P(-1.05f, 0.2f), P(1.0f, 0.2f), P(1.15f, 0.45f), P(0.8f, 0.85f), P(-0.9f, 0.88f), P(-1.1f, 0.6f));
        // Ribbed skeletal shell.
        for (int i = 0; i < 6; i++)
        {
            float z = 0.6f - i * 0.28f, r = 0.72f - Mathf.Abs(i - 2.3f) * 0.05f;
            g.Mat(steelM).At(0f, 0f, 0f).Tube(0.045f, 12, true, new Vector3(-r, 0.7f, z), new Vector3(-r * 0.86f, 1.12f, z - 0.04f), new Vector3(0f, 1.4f, z - 0.1f), new Vector3(r * 0.86f, 1.12f, z - 0.04f), new Vector3(r, 0.7f, z));
        }
        g.Mat(purpleM).At(0f, 0f, 0f).Prism(1.05f, 0.06f, P(-0.95f, 0.8f), P(0.75f, 0.8f), P(0.55f, 1.12f), P(0.0f, 1.28f), P(-0.7f, 1.2f));
        g.Mat(steelM).Tube(0.05f, 12, false, new Vector3(0f, 1.42f, 0.55f), new Vector3(0f, 1.38f, -0.95f));
        // Pincers.
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(steelM).At(s * 0.55f, 0.42f, 0.95f, 0f, 0f, 90f).Prism(0.09f, 0.012f, P(-0.1f, -0.12f), P(0.4f, -0.12f - s * 0.16f), P(0.95f, -0.04f + s * 0.02f), P(1.0f, 0.02f + s * 0.1f), P(0.45f, 0.04f - s * 0.12f), P(-0.1f, 0.12f));
            g.Mat(bladeM).At(s * 0.5f, 0.42f, 1.95f, 0f, -s * 40f, 0f).Box(0.06f, 0.16f, 0.22f, 0.01f, false);
            g.Mat(glowM).At(s * 0.3f, 1.0f, 0.78f, 0f, 90f, 0f).Cyl(0.06f, 0.06f, 18, 0.015f);
        }
        for (int s = -1; s <= 1; s += 2)
        {
            Fender(g, s * 0.98f, 2.25f, 0.70f, 0.4f, purpleM, steelM, yellowM);
            Ram(g, new Vector3(s * 0.62f, 0.62f, 0.55f), new Vector3(s * 0.52f, 0.46f, 1.35f), 0.05f, darkM, bladeM);
            // Horns, jaw teeth, hoses.
            g.Mat(bladeM).At(0f, 0f, 0f).Tube(0.045f, 12, true, new Vector3(s * 0.4f, 1.08f, 0.62f), new Vector3(s * 0.62f, 1.3f, 0.72f), new Vector3(s * 0.66f, 1.58f, 0.92f));
            for (int i = 0; i < 3; i++) g.Mat(bladeM).At(s * (0.12f + i * 0.15f), 0.72f, 0.98f, 28f, 0f, 0f).Box(0.06f, 0.16f, 0.05f, 0.014f, false);
            g.Mat(blackM).At(0f, 0f, 0f).Tube(0.028f, 8, true, new Vector3(s * 0.45f, 0.9f, -0.6f), new Vector3(s * 0.8f, 1.05f, -0.3f), new Vector3(s * 0.75f, 0.8f, 0.4f), new Vector3(s * 0.55f, 0.55f, 0.8f));
            g.Mat(steelM).Bolts(new Vector3(s * 0.46f, 1.13f, 0.42f), new Vector3(s * 0.46f, 1.19f, -0.62f), 6, Vector3.up, 0.02f);
        }
        // Ribcage engine block and rear fan.
        g.Mat(darkM).At(0f, 0.95f, -0.98f).Box(0.7f, 0.4f, 0.14f, 0.02f);
        g.Mat(steelM).At(0f, 0.95f, -1.06f, 0f, 90f, 0f).Cyl(0.17f, 0.05f, 24, 0.01f);
        g.Emit(t, "Body");

        Transform pivot = MakePivot(root, new Vector3(0f, 1.25f, 0.35f));
        Geo w = new Geo();
        for (int s = -1; s <= 1; s += 2) w.Mat(steelM).At(s * 0.1f, 0f, 0f).Prism(0.035f, 0.01f, P(-0.2f, -0.1f), P(-0.2f, 0.12f), P(1.25f, 0.09f), P(1.42f, 0f), P(1.25f, -0.09f));
        w.Mat(darkM).At(0f, 0.16f, 0.15f).Box(0.26f, 0.22f, 0.4f, 0.02f);
        w.Mat(purpleM).At(0f, 0f, 0f).Prism(0.09f, 0.01f, P(0.85f, 0.3f), P(1.1f, 0.52f), P(1.4f, 0.57f), P(1.4f, 0.53f), P(1.12f, 0.46f), P(0.9f, 0.27f));
        Geo b = new Geo();
        b.Mat(bladeM).At(0f, 0f, 0f).Prism(0.03f, 0.004f, Saw(0.5f, 24));
        b.Mat(darkM).At(0f, 0f, 0f).Cyl(0.12f, 0.16f, 24, 0.008f);
        for (int i = 0; i < 6; i++) b.Mat(purpleM).At(Quaternion.Euler(i * 60f, 0f, 0f) * new Vector3(0f, 0.3f, 0f), Quaternion.identity).Cyl(0.045f, 0.036f, 14, 0.003f);
        Transform saw = Spinner(b, pivot, "SawBlade", new Vector3(0f, 0f, 1.3f));
        w.Mat(blackM).At(0f, 0f, 0f).Tube(0.02f, 8, true, new Vector3(0f, 0.1f, -0.15f), new Vector3(0f, 0.2f, 0.4f), new Vector3(0f, 0.06f, 1.0f));
        w.Emit(pivot, "SawArm");

        AddHouseCollider(root, new Vector3(0f, 0.9f, 0f), new Vector3(2.2f, 1.8f, 2.4f), 460f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "DEAD METAL";
        hr.engageRadius = 5.5f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.6f; hr.turnSpeed = 100f;
        hr.attackRange = 2.4f; hr.attackDamage = 7f; hr.attackKnockback = 2.2f; hr.attackFlips = false;
        hr.attackCooldown = 2.8f; hr.windupTime = 0.36f; hr.hitReach = 2.4f; hr.hitRadius = 1.45f;
        hr.hitHalfAngle = 65f; hr.hitHeight = 0.5f;
        hr.maxHealth = 240f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 1.4f, 1.7f), new Color(0.86f, 0.7f, 1f));
        hr.spinner = saw;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(-42f, 0f, 0f); hr.weaponAim = new Vector3(-62f, 0f, 0f); hr.weaponStrike = new Vector3(24f, 0f, 0f);
    }

    static void BuildSirKillalot(Transform parent, Vector3 pos, Material darkM, Material blackM, Material steelM, Material redM, Material bladeM, Material glowM, Material yellowM)
    {
        GameObject root = MakeHouseRoot(parent, "House_SirKillalot", pos);
        Transform t = root.transform;
        Geo g = new Geo();
        Track(g, -1.3f, 2.95f, 0.8f, 0.5f, blackM, steelM, redM); Track(g, 1.3f, 2.95f, 0.8f, 0.5f, blackM, steelM, redM);
        g.Mat(darkM).At(0f, 0f, 0f).Prism(2.0f, 0.04f, P(-1.35f, 0.25f), P(1.2f, 0.25f), P(1.4f, 0.55f), P(1.0f, 0.95f), P(-1.2f, 1.0f), P(-1.4f, 0.7f));
        // Waist, segmented breastplate and gorget.
        g.Mat(steelM).At(0f, 1.15f, 0f, 0f, 0f, 90f).Cyl(0.42f, 0.4f, 32, 0.02f);
        for (int i = 0; i < 3; i++) g.Mat(i % 2 == 0 ? steelM : darkM).At(0f, 1.38f + i * 0.1f, 0.02f).Box(1.0f + i * 0.1f, 0.13f, 0.86f + i * 0.04f, 0.03f);
        g.Mat(darkM).At(0f, 0f, 0f).Prism(1.35f, 0.06f, P(-0.5f, 1.62f), P(0.42f, 1.62f), P(0.62f, 1.95f), P(0.5f, 2.35f), P(0.2f, 2.5f), P(-0.4f, 2.48f), P(-0.58f, 2.1f));
        g.Mat(redM).At(0f, 0f, 0f).Prism(0.62f, 0.02f, P(0.40f, 1.66f), P(0.47f, 1.62f), P(0.67f, 1.95f), P(0.55f, 2.34f), P(0.48f, 2.34f), P(0.6f, 1.95f));
        // Great helm with visor slits and crest.
        g.Mat(steelM).At(0f, 2.76f, 0.02f, 0f, 0f, 90f).Lathe(28, 0.02f, new Vector2(-0.28f, 0f), new Vector2(-0.28f, 0.25f), new Vector2(0.1f, 0.29f), new Vector2(0.26f, 0.2f), new Vector2(0.33f, 0f));
        g.Mat(darkM).At(0f, 0f, 0f).Prism(0.05f, 0.01f, P(0.33f, 2.5f), P(0.36f, 2.9f), P(0.1f, 3.14f), P(-0.28f, 3.02f), P(-0.3f, 2.8f), P(0.0f, 2.98f), P(0.26f, 2.85f), P(0.27f, 2.5f));
        for (int s = -1; s <= 1; s += 2)
        {
            g.Mat(glowM).At(s * 0.13f, 2.8f, 0.275f, 0f, s * 24f, s * 8f).Box(0.13f, 0.03f, 0.04f, 0.008f, false);
            // Layered shoulder plates.
            for (int i = 0; i < 3; i++) g.Mat(i == 1 ? redM : steelM).At(s * (0.88f + i * 0.09f), 2.42f - i * 0.12f, 0f, 0f, 0f, -s * (18f + i * 20f)).Box(0.42f, 0.06f, 0.66f - i * 0.05f, 0.025f);
            g.Mat(darkM).At(s * 1.05f, 2.15f, 0.05f).Cyl(0.2f, 0.36f, 24, 0.02f);
        }
        // Left arm with hydraulic claw.
        g.Mat(darkM).At(-1.2f, 2.05f, 0.65f, 8f, 0f, 0f).Box(0.26f, 0.28f, 1.15f, 0.03f);
        g.Mat(steelM).At(0f, 0f, 0f).Tube(0.045f, 12, false, new Vector3(-1.2f, 2.28f, 0.2f), new Vector3(-1.2f, 2.16f, 1.1f));
        for (int s = -1; s <= 1; s += 2) g.Mat(bladeM).At(-1.2f, 1.96f, 1.2f, 0f, 0f, 90f).Prism(0.1f, 0.012f, P(0f, 0f), P(0.1f, s * 0.24f), P(0.45f, s * 0.26f), P(0.72f, s * 0.05f), P(0.42f, s * 0.13f), P(0.15f, s * 0.08f));
        for (int s = -1; s <= 1; s += 2)
        {
            Fender(g, s * 1.3f, 3.0f, 0.90f, 0.54f, darkM, steelM, yellowM);
            Lamp(g, new Vector3(s * 0.7f, 0.8f, 1.16f), 0.09f, steelM, glowM);
            Ram(g, new Vector3(s * 0.4f, 1.02f, 0.5f), new Vector3(s * 0.34f, 1.66f, 0.34f), 0.05f, darkM, bladeM);
            // Shoulder spikes, rivets, exhaust stacks.
            for (int i = 0; i < 3; i++) g.Mat(bladeM).At(s * (0.8f + i * 0.13f), 2.52f - i * 0.05f, 0f, 0f, 0f, 90f - s * 14f).Lathe(14, 0.004f, new Vector2(0f, 0f), new Vector2(0f, 0.05f), new Vector2(0.2f, 0.006f), new Vector2(0.21f, 0f));
            g.Mat(steelM).Bolts(new Vector3(s * 0.52f, 1.74f, 0.56f), new Vector3(s * 0.52f, 2.24f, 0.62f), 5, Vector3.forward, 0.022f);
            g.Mat(steelM).At(0f, 0f, 0f).Tube(0.06f, 14, true, new Vector3(s * 0.34f, 1.7f, -0.56f), new Vector3(s * 0.38f, 2.0f, -0.74f), new Vector3(s * 0.38f, 2.66f, -0.78f));
        }
        // Skirt plates, belt and backpack.
        for (int i = -2; i <= 2; i++) g.Mat(i % 2 == 0 ? redM : steelM).At(i * 0.24f, 1.2f, 0.5f, -14f, 0f, 0f).Box(0.21f, 0.34f, 0.04f, 0.012f);
        g.Mat(yellowM).At(0f, 0.78f, 1.27f, -36f, 0f, 0f).Box(1.1f, 0.16f, 0.014f, 0.004f, false);
        g.Mat(darkM).At(0f, 1.98f, -0.66f).Box(0.6f, 0.62f, 0.2f, 0.03f);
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

        AddHouseCollider(root, new Vector3(0f, 1.45f, 0f), new Vector3(2.9f, 2.9f, 3.2f), 800f);
        HouseRobot hr = root.AddComponent<HouseRobot>();
        hr.displayName = "SIR KILLALOT";
        hr.engageRadius = 6f; hr.maxRoam = 2.4f; hr.moveSpeed = 1.0f; hr.turnSpeed = 55f;
        hr.attackRange = 3.0f; hr.attackDamage = 11f; hr.attackKnockback = 3f; hr.attackFlips = false;
        hr.attackCooldown = 3.6f; hr.windupTime = 0.5f; hr.hitReach = 3.2f; hr.hitRadius = 1.9f;
        hr.hitHalfAngle = 70f; hr.hitHeight = 0.9f;
        hr.maxHealth = 380f;
        hr.eyeLight = HouseLight(root, new Vector3(0f, 2.0f, 2.1f), new Color(1f, 0.72f, 0.6f));
        hr.spinner = drill; hr.spinAxis = Vector3.forward; hr.stabs = true;
        hr.weaponPivot = pivot; hr.weaponRest = new Vector3(-25f, 0f, 0f); hr.weaponAim = new Vector3(-48f, 0f, 0f); hr.weaponStrike = new Vector3(28f, 0f, 0f);
    }
}
#endif

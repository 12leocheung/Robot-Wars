using System.Collections.Generic;
using UnityEngine;

/// <summary>Runtime effects: bouncing hot sparks, fire, smoke, explosions and tyre marks.</summary>
public class ArenaFX : MonoBehaviour
{
    public static ArenaFX Instance { get; private set; }
    public static bool GrindOn = true; // test switch, see FpsLog

    /// <summary>Remembers where one tyre last left a mark.</summary>
    public class SkidState { public bool active; public Vector3 pos, side; public float alpha; }

    private Material sparkMat, fireMat, smokeMat, arcMat;
    private ParticleSystem sparkPS, emberPS, smokePS, firePS, arcPS, dustPS, grindPS;
    private Transform floorPlane;

    // Light flashes are pooled.
    private class FlashLight { public Light l; public float t, life, power; }
    private readonly List<FlashLight> flashes = new List<FlashLight>();

    // Tyre marks: one ring-buffer mesh on the floor.
    private const int MaxMarks = 1400;
    private Mesh skidMesh;
    private readonly Vector3[] sv = new Vector3[MaxMarks * 4];
    private readonly Color[] sc = new Color[MaxMarks * 4];
    private int skidNext;
    private bool skidDirty;

    public static ArenaFX Ensure()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("ArenaFX");
        return go.AddComponent<ArenaFX>();
    }

    void Awake()
    {
        Instance = this;
        sparkMat = Load("Spark"); fireMat = Load("Fire"); smokeMat = Load("Smoke"); arcMat = Load("Arc");
        floorPlane = new GameObject("FloorPlane").transform;
        floorPlane.SetParent(transform, false);
        floorPlane.position = new Vector3(0f, 0.015f, 0f);

        sparkPS = MakeBurstSystem("Sparks", sparkMat, 0.15f, 0.75f, new Vector2(3f, 15f), new Vector2(0.012f, 0.032f), 1f, 32f, 0.03f, 1000);
        Streaks(sparkPS, 0.022f);
        Bounce(sparkPS, 0.45f);
        CoolDown(sparkPS);
        // The rooster tail of a weapon grinding on another robot: a tight fast stream that air drag slows down.
        grindPS = MakeBurstSystem("Grind", sparkMat, 0.2f, 0.85f, new Vector2(5f, 17f), new Vector2(0.012f, 0.028f), 1.1f, 11f, 0.02f, 2000);
        Streaks(grindPS, 0.028f);
        Bounce(grindPS, 0.5f);
        CoolDown(grindPS);
        ParticleSystem.LimitVelocityOverLifetimeModule air = grindPS.limitVelocityOverLifetime;
        air.enabled = true;
        air.drag = 1.1f;
        // Slower glowing steel chips that skitter across the floor.
        emberPS = MakeBurstSystem("Embers", sparkMat, 0.7f, 2.2f, new Vector2(1.5f, 7f), new Vector2(0.012f, 0.026f), 1f, 60f, 0.05f, 260);
        Streaks(emberPS, 0.012f);
        Bounce(emberPS, 0.35f);
        CoolDown(emberPS);

        smokePS = MakeBurstSystem("SmokeBurst", smokeMat, 0.9f, 2.6f, new Vector2(0.2f, 1.1f), new Vector2(0.25f, 0.6f), -0.05f, 30f, 0.12f, 160);
        Fade(smokePS, new Color(0.13f, 0.13f, 0.135f, 0.42f), new Color(0.24f, 0.24f, 0.25f, 0.2f), 0.6f, 2.6f);
        Drift(smokePS);
        dustPS = MakeBurstSystem("Dust", smokeMat, 0.5f, 1.4f, new Vector2(0.4f, 1.8f), new Vector2(0.14f, 0.4f), -0.01f, 40f, 0.1f, 140);
        Fade(dustPS, new Color(0.3f, 0.29f, 0.27f, 0.2f), new Color(0.35f, 0.34f, 0.32f, 0.08f), 0.5f, 2.6f);
        Drift(dustPS);
        firePS = MakeBurstSystem("FireBurst", fireMat, 0.25f, 0.7f, new Vector2(0.6f, 3.2f), new Vector2(0.3f, 0.8f), -0.3f, 35f, 0.15f, 200);
        Fade(firePS, new Color(1f, 0.9f, 0.75f, 0.9f), new Color(0.9f, 0.45f, 0.2f, 0.18f), 0.6f, 1.4f);
        Drift(firePS);

        arcPS = MakeBurstSystem("Arcs", arcMat, 0.05f, 0.22f, new Vector2(3f, 10f), new Vector2(0.012f, 0.026f), 0.6f, 65f, 0.04f, 160);
        Streaks(arcPS, 0.03f);

        BuildSkidMesh();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (skidMesh != null) Destroy(skidMesh);
    }

    static Material Load(string name)
    {
        Material m = Resources.Load<Material>("FX/" + name);
        return m != null ? m : new Material(Shader.Find("Sprites/Default"));
    }

    void Update()
    {
        for (int i = 0; i < flashes.Count; i++)
        {
            FlashLight f = flashes[i];
            if (!f.l.enabled) continue;
            f.t += Time.deltaTime;
            float k = 1f - f.t / f.life;
            if (k <= 0f) f.l.enabled = false;
            else f.l.intensity = f.power * k * k;
        }
    }

    void LateUpdate()
    {
        if (!skidDirty) return;
        skidDirty = false;
        skidMesh.vertices = sv;
        skidMesh.colors = sc;
    }

    // ---------- tyre marks ----------
    void BuildSkidMesh()
    {
        skidMesh = new Mesh { name = "SkidMarks" };
        skidMesh.MarkDynamic();
        int[] tr = new int[MaxMarks * 6];
        for (int i = 0; i < MaxMarks; i++)
        {
            int v = i * 4, t = i * 6;
            tr[t] = v; tr[t + 1] = v + 2; tr[t + 2] = v + 1;
            tr[t + 3] = v + 1; tr[t + 4] = v + 2; tr[t + 5] = v + 3;
        }
        skidMesh.vertices = sv;
        skidMesh.colors = sc;
        skidMesh.triangles = tr;
        skidMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
        GameObject go = new GameObject("SkidMarks");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = skidMesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        Material m = new Material(Load("Skid"));
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    /// <summary>Extends one tyre's rubber mark. An alpha of zero ends the mark.</summary>
    public void Skid(SkidState s, Vector3 point, Vector3 normal, Vector3 side, float halfWidth, float alpha)
    {
        if (alpha < 0.03f || normal.y < 0.9f || Mathf.Abs(point.y) > 0.06f) { s.active = false; return; }
        point.y = 0.034f;
        if (!s.active)
        {
            s.active = true; s.pos = point; s.side = side * halfWidth; s.alpha = 0f;
            return;
        }
        if ((point - s.pos).sqrMagnitude < 0.0064f) return;
        Vector3 sd = side * halfWidth;
        int v = skidNext * 4;
        sv[v] = s.pos - s.side; sv[v + 1] = s.pos + s.side; sv[v + 2] = point - sd; sv[v + 3] = point + sd;
        sc[v] = sc[v + 1] = new Color(1f, 1f, 1f, s.alpha);
        sc[v + 2] = sc[v + 3] = new Color(1f, 1f, 1f, alpha);
        skidNext = (skidNext + 1) % MaxMarks;
        s.pos = point; s.side = sd; s.alpha = alpha;
        skidDirty = true;
    }

    // ---------- bursts ----------
    static void Emit(ParticleSystem ps, Vector3 pos, Vector3 dir, int count)
    {
        if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
        ps.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized, Mathf.Abs(dir.normalized.y) > 0.98f ? Vector3.forward : Vector3.up));
        ps.Emit(count);
    }

    /// <summary>Low dust cloud kicked up from the floor by wheelspin or a sideways slide.</summary>
    public void Dust(Vector3 pos, Vector3 dir, float scale = 1f)
    {
        dir.y = 0.25f;
        Emit(dustPS, pos, dir, Mathf.Clamp(Mathf.RoundToInt(3f * scale), 1, 8));
    }

    /// <summary>Electrical short-circuit sparks: blue-white arcs and a soft blue flash.</summary>
    public void Arcs(Vector3 pos, Vector3 dir, int count = 12)
    {
        Emit(arcPS, pos, dir, Mathf.Clamp(count / 2, 1, 12));
        Flash(pos, new Color(0.55f, 0.75f, 1f), 2f, 2.5f, 0.08f);
        GameAudio.Play("zap", pos, Mathf.Clamp(count / 30f, 0.12f, 0.5f));
    }

    public void Sparks(Vector3 pos, Vector3 dir, float scale = 1f)
    {
        Emit(sparkPS, pos, dir, Mathf.RoundToInt(Mathf.Clamp(15f * scale, 3f, 48f)));
        Emit(emberPS, pos, dir + Vector3.up * 0.5f, Mathf.RoundToInt(Mathf.Clamp(1.4f * scale, 0f, 5f)));
        Flash(pos, new Color(1f, 0.68f, 0.32f), 2.6f * scale, 4f, 0.09f);
    }

    /// <summary>Call every physics step while a weapon is pressed on metal: an unbroken stream of sparks. power is 0 to 1.</summary>
    public void Grind(Vector3 pos, Vector3 dir, float power, float dt)
    {
        if (!GrindOn) return;
        float want = Mathf.Lerp(200f, 1000f, power) * dt * Random.Range(0.6f, 1.4f);
        int n = Mathf.FloorToInt(want + Random.value);
        if (n <= 0) return;
        Emit(grindPS, pos, dir, n);
        // Some fly off to the sides.
        if (Random.value < 0.5f) Emit(sparkPS, pos, dir + Random.insideUnitSphere * 0.8f, 1 + n / 4);
        if (Random.value < dt * 14f) Flash(pos, new Color(1f, 0.68f, 0.32f), Mathf.Lerp(1.2f, 3f, power) * Random.Range(0.7f, 1.2f), 3.5f, 0.14f);
    }

    /// <summary>Thin stream of sparks from metal dragging along the floor or a wall.</summary>
    public void Scrape(Vector3 pos, Vector3 dir, float scale)
    {
        Emit(sparkPS, pos, dir, Mathf.RoundToInt(Mathf.Lerp(1f, 3f, scale)));
    }

    public void SmokePuff(Vector3 pos) { Emit(smokePS, pos, Vector3.up, 2); }
    public void FireBurst(Vector3 pos, int count) { Emit(firePS, pos, Vector3.up, count); }

    public void Explosion(Vector3 pos)
    {
        GameAudio.Play("explosion", pos, 1f);
        Sparks(pos, Vector3.up, 3f);
        FireBurst(pos, 11);
        for (int i = 0; i < 3; i++) Emit(smokePS, pos + Random.insideUnitSphere * 0.4f, Vector3.up, 5);
        Flash(pos, new Color(1f, 0.58f, 0.25f), 18f, 11f, 0.35f);
    }

    /// <summary>Creates a looping fire or smoke emitter attached to a robot.</summary>
    public ParticleSystem AttachLoop(Transform parent, Vector3 worldPos, bool fire, float scale)
    {
        GameObject go = new GameObject(fire ? "FireFX" : "SmokeFX");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(worldPos, Quaternion.LookRotation(Vector3.up, Vector3.forward));
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = fire ? new ParticleSystem.MinMaxCurve(0.25f, 0.65f) : new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
        main.startSpeed = fire ? new ParticleSystem.MinMaxCurve(0.9f, 2.4f) : new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
        main.startSize = fire ? new ParticleSystem.MinMaxCurve(0.14f * scale, 0.38f * scale) : new ParticleSystem.MinMaxCurve(0.25f * scale, 0.5f * scale);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = fire ? -0.3f : -0.04f;
        main.maxParticles = 45;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = fire ? 22f * scale : 7f * scale;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = fire ? 10f : 14f;
        sh.radius = 0.16f * scale;
        if (fire) Fade(ps, new Color(1f, 0.9f, 0.7f, 0.85f), new Color(0.9f, 0.45f, 0.2f, 0.16f), 1.1f, 0.6f);
        else Fade(ps, new Color(0.05f, 0.05f, 0.052f, 0.5f), new Color(0.17f, 0.17f, 0.18f, 0.22f), 0.6f, 3.2f);
        Drift(ps);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = fire ? fireMat : smokeMat;
        if (fire)
        {
            // Tongues of flame are drawn out along their rise.
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 1.9f;
            r.velocityScale = 0.06f;
        }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();

        if (fire)
        {
            GameObject lightGo = new GameObject("FireLight");
            lightGo.transform.SetParent(go.transform, false);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.52f, 0.2f);
            l.range = 5f;
            l.shadows = LightShadows.None;
            lightGo.AddComponent<FireFlicker>().power = 1.8f * scale;
            AudioSource crackle = GameAudio.Source(go.transform, "FireSound", "fire", true);
            crackle.volume = 0.45f * scale;
            crackle.Play();
        }
        return ps;
    }

    void Flash(Vector3 pos, Color color, float intensity, float range, float duration)
    {
        FlashLight f = null;
        foreach (FlashLight x in flashes) if (!x.l.enabled) { f = x; break; }
        if (f == null)
        {
            if (flashes.Count >= 5) f = flashes[0];
            else
            {
                f = new FlashLight { l = new GameObject("Flash").AddComponent<Light>() };
                f.l.transform.SetParent(transform, false);
                f.l.type = LightType.Point;
                f.l.shadows = LightShadows.None;
                flashes.Add(f);
            }
        }
        f.l.transform.position = pos + Vector3.up * 0.15f;
        f.l.color = color; f.l.range = range;
        f.l.intensity = f.power = intensity;
        f.t = 0f; f.life = duration;
        f.l.enabled = true;
    }

    // ---------- particle setup ----------
    ParticleSystem MakeBurstSystem(string name, Material mat, float lifeMin, float lifeMax, Vector2 speed, Vector2 size, float gravity, float coneAngle, float radius, int maxParticles)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = Color.white;
        main.gravityModifier = gravity;
        main.maxParticles = maxParticles;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 0f;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = coneAngle;
        sh.radius = radius;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    static void Streaks(ParticleSystem ps, float velocityScale)
    {
        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = velocityScale;
        r.lengthScale = 1.2f;
    }

    void Bounce(ParticleSystem ps, float bounce)
    {
        ParticleSystem.CollisionModule c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.Planes;
        c.AddPlane(floorPlane);
        c.bounce = new ParticleSystem.MinMaxCurve(bounce * 0.5f, bounce);
        c.dampen = 0.25f;
        c.lifetimeLoss = 0.12f;
        c.radiusScale = 0.2f;
    }

    // White-hot steel cools through orange to dull red.
    static void CoolDown(ParticleSystem ps)
    {
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 1f, 0.95f), 0f), new GradientColorKey(new Color(1f, 0.75f, 0.45f), 0.4f), new GradientColorKey(new Color(0.7f, 0.18f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule c = ps.colorOverLifetime;
        c.enabled = true;
        c.color = new ParticleSystem.MinMaxGradient(g);
    }

    static void Drift(ParticleSystem ps)
    {
        ParticleSystem.MainModule main = ps.main;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
        ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.drag = 1.4f;
    }

    static void Fade(ParticleSystem ps, Color start, Color end, float startScale, float endScale)
    {
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(start.a, 0.12f), new GradientAlphaKey(end.a, 0.6f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(g);
        ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, startScale), new Keyframe(1f, endScale)));
    }
}

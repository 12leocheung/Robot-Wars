using UnityEngine;

/// <summary>Flame Pit: a grille in the floor. Columns of fire come up when a robot is on it, and burn whatever stays there.</summary>
public class FlamePit : MonoBehaviour
{
    public float half = 1.3f;
    public float warnTime = 0.35f;
    public float burnTime = 1.7f;
    public float cooldown = 1.6f;
    public float damagePerSecond = 11f;

    private ParticleSystem[] jets;
    private Light glow;
    private int state; // 0 waiting, 1 pilot light, 2 burning
    private float timer, idle = 6f, tick;

    void Start()
    {
        Material mat = Resources.Load<Material>("FX/Fire");
        jets = new ParticleSystem[5];
        for (int i = 0; i < jets.Length; i++)
        {
            GameObject go = new GameObject("Jet");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = i == 4 ? Vector3.zero : new Vector3((i % 2 * 2 - 1) * half * 0.52f, 0f, (i / 2 * 2 - 1) * half * 0.52f);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 5.6f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.maxParticles = 60;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 75f;
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 5f; sh.radius = 0.1f;
            ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.45f, 1f), new Keyframe(1f, 0.25f)));
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.92f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.14f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.12f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 1.7f; r.velocityScale = 0.05f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            jets[i] = ps;
        }
        GameObject lg = new GameObject("FlameLight");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = Vector3.up * 1.1f;
        glow = lg.AddComponent<Light>();
        glow.type = LightType.Point; glow.color = new Color(1f, 0.5f, 0.18f); glow.range = 9f; glow.intensity = 0f;
        glow.shadows = LightShadows.None;
    }

    bool On(RobotHealth r)
    {
        Vector3 p = transform.InverseTransformPoint(r.transform.position);
        return Mathf.Abs(p.x) < half + 0.35f && Mathf.Abs(p.z) < half + 0.35f && p.y > -0.5f && p.y < 1.8f;
    }

    bool Occupied()
    {
        foreach (RobotHealth r in RobotHealth.All) if (r != null && !r.IsDead && On(r)) return true;
        return false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        timer -= dt;
        switch (state)
        {
            case 0:
                idle -= dt;
                bool show = idle <= 0f && ArenaGame.Instance != null && ArenaGame.Instance.Fighting;
                if (timer <= 0f && (Occupied() || show))
                {
                    state = 1; timer = warnTime; idle = Random.Range(11f, 18f);
                    if (ArenaFX.Instance != null) ArenaFX.Instance.Sparks(transform.position + Vector3.up * 0.1f, Vector3.up, 0.6f);
                }
                break;
            case 1:
                if (timer <= 0f) { state = 2; timer = burnTime; GameAudio.Play("flame", transform.position, 0.9f); foreach (ParticleSystem p in jets) p.Play(); }
                break;
            default:
                // The damage comes in small steps while the robot is really in the fire.
                tick -= dt;
                if (tick <= 0f)
                {
                    tick = 0.2f;
                    for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
                    {
                        RobotHealth r = RobotHealth.All[i];
                        if (r != null && !r.IsDead && On(r)) r.TakeDamage(damagePerSecond * 0.2f * HouseRobot.DamageScale, r.transform.position + Vector3.down * 0.15f, Vector3.up, HitKind.Fire, null);
                    }
                }
                if (timer <= 0f) { state = 0; timer = cooldown; foreach (ParticleSystem p in jets) p.Stop(); }
                break;
        }
        glow.intensity = Mathf.MoveTowards(glow.intensity, state == 2 ? 26f + 9f * Mathf.PerlinNoise(Time.time * 13f, 0f) : (state == 1 ? 3f : 0f), 160f * dt);
    }
}

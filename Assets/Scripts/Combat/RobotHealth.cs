using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Health, damage, fire and death for one robot.</summary>
public class RobotHealth : MonoBehaviour
{
    public RobotConfig config;
    public float currentHealth = 100f;

    public bool IsDead { get; private set; }
    public bool IsBurning { get; private set; }
    public float HealthFraction
    {
        get { return config != null && config.maxHealth > 0f ? Mathf.Clamp01(currentHealth / config.maxHealth) : 0f; }
    }
    public float BurnPerSecond { get; set; }
    // Fires burn for a limited time, then go out on their own.
    public float burnDuration = 5f;

    [Header("Battery")]
    public float batteryMax = 100f;
    public float batteryHealth = 100f;
    public bool BatteryLost { get; private set; }
    public float BatteryFraction { get { return batteryMax > 0f ? Mathf.Clamp01(batteryHealth / batteryMax) : 0f; } }
    // A weak battery gives less power to the drive and weapon; a dead battery gives none.
    public float PowerFactor { get { return BatteryLost ? 0f : Mathf.Lerp(0.5f, 1f, BatteryFraction); } }

    // Electronics: a damaged motherboard makes the drive and weapon cut in and out.
    public bool MotherboardDamaged { get; private set; }
    public bool MotherboardRipped { get; private set; }
    public bool BatteryExploded { get; private set; }
    public bool EngineDamaged { get; private set; }
    public bool EngineRipped { get; private set; }
    public float DriveGlitchFactor { get; private set; }
    public float WeaponGlitchFactor { get; private set; }
    // Damaged engine cuts top speed and acceleration; a torn-off engine is worse.
    public float EngineFactor { get { return EngineRipped ? 0.35f : (EngineDamaged ? 0.62f : 1f); } }
    public float MotherboardFraction { get { return Mathf.Clamp01(motherboardHealth / 100f); } }
    public float EngineFraction { get { return Mathf.Clamp01(engineHealth / 100f); } }
    private readonly Dictionary<string, float> wheelHealth = new Dictionary<string, float>();
    /// <summary>Remaining health (0..1) of one wheel, used by the damage diagram.</summary>
    public float WheelFraction(string name)
    {
        float f;
        return wheelHealth.TryGetValue(name, out f) ? Mathf.Clamp01(f) : 1f;
    }

    public event Action<RobotHealth, float> OnDamaged;
    public event Action<RobotHealth> OnDied;

    private RobotDamageVisual visual;
    private int nextRipStage;
    private int nextPartStage;
    // Health fractions at which a body part (bumper, rail, exhaust...) is torn off.
    private static readonly float[] PartRipAt = { 0.80f, 0.65f, 0.50f, 0.38f, 0.25f, 0.12f };
    private ParticleSystem fireFx;
    private ParticleSystem smokeFx;
    private float burnAccum;
    private float burnTimeLeft;
    private float motherboardHealth = 100f;
    private float engineHealth = 100f;
    private float engineSmokeTimer;
    private float glitchTimer;
    private bool glitchOff;
    private float arcTimer;
    private float batterySmokeTimer;
    private bool fuseLit;
    private float fuseTimer;
    private Vector3 fusePos;
    private Vector3 fuseDir;

    void Awake()
    {
        config = GetComponent<RobotConfig>();
        visual = GetComponent<RobotDamageVisual>();
        if (config != null) currentHealth = config.maxHealth;
        batteryHealth = batteryMax;
        BurnPerSecond = 1.6f;
        DriveGlitchFactor = 1f;
        WeaponGlitchFactor = 1f;
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 dir, float knockback, bool flipUp, bool applyForce = true)
    {
        if (IsDead || amount <= 0f) return;

        currentHealth -= amount;
        if (OnDamaged != null) OnDamaged(this, amount);

        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(point, dir, Mathf.Clamp(amount / 12f, 0.6f, 2f));

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null && applyForce)
        {
            float force = amount * Mathf.Max(0.5f, knockback) * 4f;
            rb.AddForceAtPosition((dir.normalized + Vector3.up * (flipUp ? 1.3f : 0.25f)) * force, point, ForceMode.Impulse);
            if (flipUp)
            {
                // Flippers throw the opponent up and over.
                rb.AddForceAtPosition(Vector3.up * (rb.mass * 4.4f), transform.position + transform.forward * 0.9f, ForceMode.Impulse);
            }
        }

        float fraction = config != null && config.maxHealth > 0f ? currentHealth / config.maxHealth : 0f;

        // Battery and wheel damage depend on where the hit lands.
        if (visual != null)
        {
            Transform bat = visual.FindAttached("Battery");
            if (bat != null && (point - bat.position).sqrMagnitude < 0.58f * 0.58f)
            {
                batteryHealth = Mathf.Max(0f, batteryHealth - amount * 0.35f);
                if (batteryHealth <= 0f) OnBatteryDestroyed(point, dir);
                // A hard hit on a weak battery starts a short fuse: smoke, sparks, then an explosion.
                else if (amount >= 9f && batteryHealth < 55f && !fuseLit && !BatteryLost && UnityEngine.Random.value < 0.4f)
                {
                    StartBatteryFuse(bat.position, dir);
                }
            }
            // Motherboard hits: sparks at the board, and the drive starts to fail.
            Transform mb = visual.FindAttached("Motherboard");
            if (mb != null && (point - mb.position).sqrMagnitude < 0.58f * 0.58f)
            {
                motherboardHealth -= amount * 1.15f;
                if (fx != null) fx.Arcs(point, dir, 10);
                if (motherboardHealth <= 45f) DamageMotherboard(mb.position, dir);
            }
            // Engine hits: smoke and loss of power.
            Transform eng = visual.FindAttached("Engine");
            if (eng != null && (point - eng.position).sqrMagnitude < 0.6f * 0.6f)
            {
                engineHealth -= amount * 1.1f;
                if (fx != null) fx.SmokePuff(point);
                if (engineHealth <= 45f) DamageEngine(eng.position, dir);
            }
            // Hits near a wheel wear that wheel down; the diagram shows each wheel's state.
            Transform hitWheel = NearestWheel(point, 0.5f);
            if (amount >= 4f && hitWheel != null)
            {
                wheelHealth[hitWheel.name] = Mathf.Max(0f, WheelFraction(hitWheel.name) - amount * 0.85f / 100f * 3f);
            }
            // Wheels only come off from a hard hit that lands right on the wheel, and only once the robot is damaged.
            if (amount >= 10f && fraction < 0.9f)
            {
                float wheelChance = Mathf.Clamp01((amount - 8f) / 26f) * 0.5f;
                if (UnityEngine.Random.value < wheelChance) visual.RipWheelAt(point, dir, fx, 0.4f);
            }
        }

        // Random fire hit or badly damaged robot: ignite.
        if (!IsBurning && (fraction < 0.30f || UnityEngine.Random.value < 0.06f))
        {
            Ignite();
        }

        // Dent the struck body part on every hit.
        if (visual != null) visual.Dent(point, dir, amount);

        // Rip off armor panels at 75%, 50% and 25% health.
        while (nextRipStage < 3 && fraction <= 1f - (nextRipStage + 1) * 0.25f)
        {
            nextRipStage++;
            if (visual != null) visual.RipPanel(point, dir, fx);
        }

        // Tear off body parts as the robot loses health.
        while (nextPartStage < PartRipAt.Length && fraction <= PartRipAt[nextPartStage])
        {
            nextPartStage++;
            if (visual != null) visual.RipPart(point, dir, fx);
        }

        if (currentHealth <= 0f) Die(point, dir);
    }

    Transform NearestWheel(Vector3 point, float radius)
    {
        Transform best = null;
        float bestDist = radius * radius;
        foreach (Transform w in transform)
        {
            if (w == null || !w.name.StartsWith("Wheel_")) continue;
            float d = (w.position - point).sqrMagnitude;
            if (d <= bestDist)
            {
                bestDist = d;
                best = w;
            }
        }
        return best;
    }

    void Ignite()
    {
        if (IsBurning || IsDead) return;
        IsBurning = true;
        burnTimeLeft = burnDuration;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            Vector3 pos = transform.position + transform.up * 0.35f;
            if (fireFx == null) fireFx = fx.AttachLoop(transform, pos, true, 1f);
            if (smokeFx == null) smokeFx = fx.AttachLoop(transform, pos, false, 1f);
        }
    }

    /// <summary>Called when the battery is torn off or runs flat: the robot loses power and the battery burns.</summary>
    public void OnBatteryDestroyed(Vector3 point, Vector3 dir)
    {
        if (BatteryLost || IsDead) return;
        BatteryLost = true;
        batteryHealth = 0f;
        RobotController ctrl = GetComponent<RobotController>();
        if (ctrl != null) ctrl.powerCut = true;
        ArenaFX fx = ArenaFX.Instance;
        if (visual != null) visual.RipBattery(point, dir, fx);
        if (fx != null)
        {
            fx.FireBurst(point, 18);
            fx.SmokePuff(point);
            fx.Arcs(point, dir, 12);
        }
        // A shorted battery pack catches fire and burns for a while.
        BurnPerSecond = 5f;
        Ignite();
        burnTimeLeft = 6f;
        // It may go into thermal runaway and explode after a short, sparking fuse.
        if (UnityEngine.Random.value < 0.6f) StartBatteryFuse(point, dir);
    }

    void StartBatteryFuse(Vector3 pos, Vector3 dir)
    {
        if (fuseLit || BatteryExploded || IsDead) return;
        fuseLit = true;
        fuseTimer = UnityEngine.Random.Range(0.55f, 1.0f);
        fusePos = pos;
        fuseDir = dir;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.FireBurst(pos, 10);
            fx.SmokePuff(pos);
            fx.Arcs(pos, dir, 14);
        }
    }

    void DamageEngine(Vector3 pos, Vector3 dir)
    {
        if (EngineDamaged) return;
        EngineDamaged = true;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.SmokePuff(pos);
            fx.Sparks(pos, dir, 1.2f);
        }
    }

    /// <summary>Called when the engine is torn out of the robot: heavy loss of drive power.</summary>
    public void OnEngineRipped(Vector3 pos, Vector3 dir)
    {
        EngineRipped = true;
        EngineDamaged = true;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.SmokePuff(pos);
            fx.Sparks(pos, dir, 1.5f);
        }
    }

    void DamageMotherboard(Vector3 pos, Vector3 dir)
    {
        if (MotherboardDamaged) return;
        MotherboardDamaged = true;
        glitchTimer = UnityEngine.Random.Range(0.2f, 0.5f);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.Arcs(pos, dir, 22);
            fx.SmokePuff(pos);
        }
    }

    /// <summary>Called when the motherboard is torn off the robot: drive and weapon fail badly.</summary>
    public void OnMotherboardRipped(Vector3 pos, Vector3 dir)
    {
        MotherboardRipped = true;
        MotherboardDamaged = true;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.Arcs(pos, dir, 24);
            fx.SmokePuff(pos);
        }
    }

    void ExplodeBattery()
    {
        fuseLit = false;
        if (BatteryExploded || IsDead) return;
        BatteryExploded = true;
        Vector3 pos = fusePos;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.Explosion(pos);
            fx.AttachLoop(transform, pos, true, 1.4f);
        }
        ArenaCamera.Shake(0.45f);
        if (visual != null) visual.Scorch(0.45f);
        // Blast waves hit every robot near the battery, including this one.
        const float radius = 3.8f;
        RobotHealth[] all = FindObjectsByType<RobotHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            RobotHealth other = all[i];
            if (other == null || other.IsDead) continue;
            Vector3 delta = other.transform.position - pos;
            float d = delta.magnitude;
            if (d > radius) continue;
            float falloff = 1f - d / radius;
            Vector3 dir = d > 0.01f ? delta / d : Vector3.up;
            // Direct hit on the exploding robot hurts it less than its neighbours take from the blast.
            float dmg = (other == this ? 18f : 38f) * Mathf.Lerp(0.35f, 1f, falloff);
            Rigidbody orb = other.GetComponent<Rigidbody>();
            if (orb != null)
            {
                orb.AddForceAtPosition((dir + Vector3.up * 0.45f) * dmg * 6f, other.transform.position + Vector3.up * 0.2f, ForceMode.Impulse);
            }
            RocketBlast(other, dmg, pos, dir);
        }
    }

    void RocketBlast(RobotHealth victim, float amount, Vector3 pos, Vector3 dir)
    {
        victim.TakeDamage(amount, pos, dir, 3f, false);
    }

    void Update()
    {
        if (IsDead) return;

        // Battery drains while the drive and weapon are used.
        if (!BatteryLost && batteryHealth > 0f)
        {
            RobotController ctrl = GetComponent<RobotController>();
            if (ctrl != null)
            {
                float drain = (Mathf.Abs(ctrl.throttle) + Mathf.Abs(ctrl.steer) > 0.05f ? 0.15f : 0f) + (ctrl.weaponHeld ? 0.25f : 0f);
                if (drain > 0f)
                {
                    batteryHealth = Mathf.Max(0f, batteryHealth - drain * Time.deltaTime);
                    if (batteryHealth <= 0f) OnBatteryDestroyed(transform.position, Vector3.up);
                }
            }
        }

        // Battery fuse: sparks and fire, then the explosion.
        if (fuseLit)
        {
            fuseTimer -= Time.deltaTime;
            batterySmokeTimer -= Time.deltaTime;
            if (batterySmokeTimer <= 0f)
            {
                batterySmokeTimer = 0.12f;
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null)
                {
                    fx.SmokePuff(fusePos);
                    fx.Arcs(fusePos, UnityEngine.Random.onUnitSphere, 8);
                    fx.FireBurst(fusePos, 4);
                }
            }
            if (fuseTimer <= 0f)
            {
                ExplodeBattery();
                if (IsDead) return;
            }
        }

        // Damaged battery: leaking smoke and sparks from the pack.
        if (!BatteryLost && !BatteryExploded && batteryHealth < 40f && visual != null)
        {
            Transform bat = visual.FindAttached("Battery");
            if (bat != null)
            {
                batterySmokeTimer -= Time.deltaTime;
                if (batterySmokeTimer <= 0f)
                {
                    batterySmokeTimer = UnityEngine.Random.Range(0.35f, 0.7f);
                    ArenaFX fx = ArenaFX.Instance;
                    if (fx != null)
                    {
                        fx.SmokePuff(bat.position);
                        if (UnityEngine.Random.value < 0.5f) fx.Arcs(bat.position, Vector3.up, 6);
                    }
                }
            }
        }

        // Damaged engine: smoke pours out of the engine bay.
        if (EngineDamaged && visual != null)
        {
            Transform eng = visual.FindAttached("Engine");
            Vector3 ep = eng != null ? eng.position : transform.position + transform.up * 0.25f;
            engineSmokeTimer -= Time.deltaTime;
            if (engineSmokeTimer <= 0f)
            {
                engineSmokeTimer = UnityEngine.Random.Range(0.12f, EngineRipped ? 0.3f : 0.5f);
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null)
                {
                    fx.SmokePuff(ep);
                    if (UnityEngine.Random.value < 0.2f) fx.FireBurst(ep, 3);
                }
            }
        }

        // Damaged motherboard: drive and weapon cut in and out with random sparks at the board.
        if (MotherboardDamaged)
        {
            glitchTimer -= Time.deltaTime;
            if (glitchTimer <= 0f)
            {
                glitchOff = !glitchOff;
                float baseDrive = MotherboardRipped ? 0.4f : 0.65f;
                float baseWeapon = MotherboardRipped ? 0.55f : 0.8f;
                if (glitchOff)
                {
                    DriveGlitchFactor = 0f;
                    WeaponGlitchFactor = 0f;
                    glitchTimer = UnityEngine.Random.Range(0.12f, MotherboardRipped ? 0.9f : 0.55f);
                    Transform mb = visual != null ? visual.FindAttached("Motherboard") : null;
                    Vector3 p = mb != null ? mb.position : transform.position + transform.up * 0.3f;
                    ArenaFX fx = ArenaFX.Instance;
                    if (fx != null) fx.Arcs(p, UnityEngine.Random.onUnitSphere, 10);
                }
                else
                {
                    DriveGlitchFactor = baseDrive;
                    WeaponGlitchFactor = baseWeapon;
                    glitchTimer = UnityEngine.Random.Range(0.35f, MotherboardRipped ? 1.0f : 1.6f);
                }
            }
            arcTimer -= Time.deltaTime;
            if (arcTimer <= 0f)
            {
                arcTimer = UnityEngine.Random.Range(0.25f, 0.9f);
                Transform mb = visual != null ? visual.FindAttached("Motherboard") : null;
                if (mb != null)
                {
                    ArenaFX fx = ArenaFX.Instance;
                    if (fx != null)
                    {
                        fx.Arcs(mb.position, transform.right * UnityEngine.Random.Range(-1f, 1f) + Vector3.up, UnityEngine.Random.Range(3, 8));
                        if (UnityEngine.Random.value < 0.25f) fx.SmokePuff(mb.position);
                    }
                }
            }
        }
        else
        {
            DriveGlitchFactor = 1f;
            WeaponGlitchFactor = 1f;
        }

        if (IsBurning)
        {
            // Fire burns the robot for a few seconds, then goes out on its own.
            currentHealth -= BurnPerSecond * Time.deltaTime;
            burnTimeLeft -= Time.deltaTime;
            burnAccum += Time.deltaTime;
            if (burnAccum > 0.5f)
            {
                burnAccum = 0f;
                if (OnDamaged != null) OnDamaged(this, BurnPerSecond * 0.5f);
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null) fx.Sparks(transform.position + transform.up * 0.3f + UnityEngine.Random.insideUnitSphere * 0.3f, Vector3.up, 0.6f);
            }
            if (currentHealth <= 0f)
            {
                Die(transform.position, Vector3.up);
                return;
            }
            if (burnTimeLeft <= 0f) Extinguish();
        }
    }

    void Extinguish()
    {
        IsBurning = false;
        burnTimeLeft = 0f;
        BurnPerSecond = 1.6f;
        if (fireFx != null)
        {
            fireFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(fireFx.gameObject, 2f);
            fireFx = null;
        }
        if (smokeFx != null)
        {
            ParticleSystem.EmissionModule em = smokeFx.emission;
            em.enabled = false;
            Destroy(smokeFx.gameObject, 3f);
            smokeFx = null;
        }
    }

    void Die(Vector3 point, Vector3 dir)
    {
        if (IsDead) return;
        IsDead = true;
        IsBurning = false;
        currentHealth = 0f;

        if (fireFx != null) Destroy(fireFx.gameObject, 1.5f);
        if (smokeFx != null) Destroy(smokeFx.gameObject, 8f);
        fireFx = null;
        smokeFx = null;

        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.Explosion(transform.position + Vector3.up * 0.3f);
            fx.AttachLoop(transform, transform.position + transform.up * 0.4f, true, 1.6f);
            fx.AttachLoop(transform, transform.position + transform.up * 0.4f, false, 1.8f);
        }

        ArenaCamera.Shake(0.5f);
        // Tear the remaining panels and parts loose on death.
        if (visual != null)
        {
            visual.Scorch(0.75f);
            visual.RipPart(point, dir, fx);
            visual.RipPart(point + UnityEngine.Random.insideUnitSphere, dir, fx);
            visual.RipPart(point + UnityEngine.Random.insideUnitSphere, dir, fx);
            visual.RipPanel(point, dir, fx);
            visual.RipPanel(point + UnityEngine.Random.insideUnitSphere, Vector3.up, fx);
            visual.RipRandomWheel(dir, fx);
            visual.RipRandomWheel(dir, fx);
        }

        RobotController ctrl = GetComponent<RobotController>();
        if (ctrl != null) ctrl.inputEnabled = false;

        if (OnDied != null) OnDied(this);
    }
}

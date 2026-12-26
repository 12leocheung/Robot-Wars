using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Health, damage, fire and death for one robot.</summary>
public class RobotHealth : MonoBehaviour, IHittable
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
    private readonly Dictionary<string, float> guardHealth = new Dictionary<string, float>();
    private float weaponHealth = 100f;
    /// <summary>Remaining health (0..1) of the weapon. It only suffers once the robot itself is badly beaten up.</summary>
    public float WeaponFraction { get { return Mathf.Clamp01(weaponHealth / 100f); } }
    public bool WeaponLost { get; private set; }
    // Below this share of the robot's health its weapon mounts are exposed.
    public const float WeaponExposedAt = 0.45f;
    /// <summary>Remaining health (0..1) of one wheel, used by the damage diagram.</summary>
    public float WheelFraction(string name)
    {
        float f;
        return wheelHealth.TryGetValue(name, out f) ? Mathf.Clamp01(f) : 1f;
    }

    public event Action<RobotHealth, float> OnDamaged;
    public event Action<RobotHealth> OnDied;

    private RobotDamageVisual visual;
    private RobotController ctrl;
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
        Body = GetComponent<Rigidbody>();
        ctrl = GetComponent<RobotController>();
        if (config != null) currentHealth = config.maxHealth;
        batteryHealth = batteryMax;
        BurnPerSecond = 0.7f;
        DriveGlitchFactor = 1f;
        WeaponGlitchFactor = 1f;
    }

    /// <summary>Every competitor robot in the arena, living or dead.</summary>
    public static readonly List<RobotHealth> All = new List<RobotHealth>();
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public Rigidbody Body { get; private set; }
    public bool isPlayer;
    /// <summary>Total damage this robot has done to other robots. The judges use it.</summary>
    public float DamageDealt { get; private set; }
    public RobotHealth LastAttacker { get; private set; }
    public float LastAttackedAt { get; private set; }

    /// <summary>Knocks the robot out without a blow: it has dropped into the pit.</summary>
    public void Eliminate()
    {
        if (IsDead) return;
        quiet = true;
        currentHealth = 0f;
        Die(transform.position, Vector3.up);
        if (OnDamaged != null) OnDamaged(this, 0f);
    }
    private bool quiet;

    /// <summary>Applies the damage of one blow. The caller works out the energy; the armour, the place that was hit
    /// and the kind of blow decide what it does. Knockback is up to the caller.</summary>
    public void TakeDamage(float amount, Vector3 point, Vector3 dir, HitKind kind, RobotHealth attacker)
    {
        if (IsDead || amount <= 0f) return;

        bool armoured = visual != null && visual.ArmourAt(point);
        if (kind == HitKind.Blunt || kind == HitKind.Cut) amount *= armoured ? 0.75f : 1.2f;
        if (isPlayer && attacker != null) amount *= MatchSettings.EnemyDamageScale;
        // A really big blow bends the frame, not only the plate it lands on.
        float heavy = kind == HitKind.Fire ? 0f : Mathf.InverseLerp(7f, 20f, amount);
        amount *= 1f + 0.55f * heavy;
        if (attacker != null && attacker != this)
        {
            attacker.DamageDealt += Mathf.Min(amount, currentHealth);
            LastAttacker = attacker;
            LastAttackedAt = Time.time;
        }

        currentHealth -= amount;
        if (OnDamaged != null) OnDamaged(this, amount);

        ArenaFX fx = ArenaFX.Instance;
        // Only a running blade makes sparks. Rams, claws and landings do not.
        if (fx != null && kind == HitKind.Cut) fx.Sparks(point, dir, Mathf.Clamp(amount / 8f, 0.2f, 1.8f));
        GameAudio.Blow(point, amount, kind);
        // A spike goes through the plate and into whatever is behind it.
        float parts = kind == HitKind.Stab ? 1.4f : 1f;

        float fraction = config != null && config.maxHealth > 0f ? currentHealth / config.maxHealth : 0f;

        // Battery and wheel damage depend on where the hit lands.
        if (visual != null)
        {
            Transform bat = visual.FindAttached("Battery");
            if (bat != null && (point - bat.position).sqrMagnitude < 0.58f * 0.58f)
            {
                batteryHealth = Mathf.Max(0f, batteryHealth - amount * 0.28f * parts);
                if (batteryHealth <= 0f) OnBatteryDestroyed(point, dir);
                // A hard hit on a weak battery starts a short fuse: smoke, sparks, then an explosion.
                else if (amount >= 9f && batteryHealth < 40f && !IsBurning && UnityEngine.Random.value < 0.25f) BatteryFire(bat.position, dir);
            }
            // Motherboard hits: sparks at the board, and the drive starts to fail.
            Transform mb = visual.FindAttached("Motherboard");
            if (mb != null && (point - mb.position).sqrMagnitude < 0.58f * 0.58f)
            {
                motherboardHealth -= amount * 1.15f * parts;
                if (fx != null) fx.Arcs(point, dir, 10);
                if (motherboardHealth <= 45f) DamageMotherboard(mb.position, dir);
            }
            // Engine hits: smoke and loss of power.
            Transform eng = visual.FindAttached("Engine");
            if (eng != null && (point - eng.position).sqrMagnitude < 0.6f * 0.6f)
            {
                engineHealth -= amount * 1.1f * parts;
                if (fx != null) fx.SmokePuff(point);
                if (engineHealth <= 45f) DamageEngine(eng.position, dir);
            }
            // The shock of a heavy blow travels through the whole robot.
            if (heavy > 0f)
            {
                if (!BatteryLost) batteryHealth = Mathf.Max(1f, batteryHealth - amount * 0.35f * heavy);
                engineHealth -= amount * 0.7f * heavy;
                motherboardHealth -= amount * 0.6f * heavy;
                if (engineHealth <= 45f && eng != null) DamageEngine(eng.position, dir);
                if (motherboardHealth <= 45f && mb != null) DamageMotherboard(mb.position, dir);
            }
            HurtWheel(point, dir, amount, kind, fx);
            HurtWeapon(point, dir, amount, kind, fraction);
        }

        // A heavy hit now and then starts a small fire, more often on a badly damaged robot.
        if (!IsBurning && amount >= 5f && UnityEngine.Random.value < (fraction < 0.30f ? 0.15f : 0.015f))
        {
            Ignite();
        }

        // Dent the struck body part on every hit.
        if (visual != null && kind != HitKind.Fire)
        {
            visual.Dent(point, dir, amount);
            float hole = kind == HitKind.Stab ? Mathf.Clamp(0.022f + amount * 0.003f, 0.025f, 0.055f)
                : kind == HitKind.Cut && amount >= 5f ? Mathf.Clamp(0.028f + amount * 0.0022f, 0.03f, 0.08f)
                : kind == HitKind.Blunt && amount >= 10f ? 0.05f : 0f;
            if (hole > 0f) visual.Puncture(point, dir, hole);
        }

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

    /// <summary>A blow on or beside a wheel first has to get through whatever protects it: a guard rail, a mudguard, a side pod.
    /// Only a bare wheel gets hurt: its hub bends and its bolts shear, it runs more and more crooked, and once nothing holds it
    /// any more it comes off. That always takes at least three good hits.</summary>
    void HurtWheel(Vector3 point, Vector3 dir, float amount, HitKind kind, ArenaFX fx)
    {
        if (kind == HitKind.Fire) return;
        Transform w = NearestWheel(point, WheelReach);
        if (w == null) return;
        float direct = Mathf.InverseLerp(WheelReach, 0.32f, (w.position - point).magnitude);
        Transform guard = visual.GuardFor(w.name);
        if (guard != null)
        {
            float g;
            if (!guardHealth.TryGetValue(guard.name, out g)) g = 1f;
            g -= Mathf.Min(amount * 0.038f * Mathf.Max(direct, 0.35f), 0.7f);
            guardHealth[guard.name] = g;
            if (g <= 0f) visual.RipNamed(guard, point, dir, fx);
            return;
        }
        float loss = Mathf.Min(amount * (kind == HitKind.Blunt ? 0.028f * config.bluntWear : 0.042f * config.cutWear) * direct, 0.4f);
        float left = WheelFraction(w.name) - loss;
        wheelHealth[w.name] = Mathf.Max(0f, left);
        if (config.tracked)
        {
            // One belt runs over all the wheels of a side, so they share its condition.
            char side = w.name[w.name.Length - 1];
            foreach (Transform o in transform)
                if (o.name.StartsWith("Wheel_") && o.name[o.name.Length - 1] == side) wheelHealth[o.name] = Mathf.Max(0f, left);
        }
        if (left > 0.001f) return;
        if (config.tracked) visual.LoseTrack(w.localPosition.x < 0f ? "L" : "R", dir, fx);
        else visual.LoseWheel(w, dir, Mathf.Clamp01(amount / 9f), fx);
    }

    /// <summary>The weapon is built to take blows. Only when the frame round it is badly damaged do its shaft, bearings and motor
    /// suffer: by how hard the blow was and how near to the weapon it landed.</summary>
    void HurtWeapon(Vector3 point, Vector3 dir, float amount, HitKind kind, float fraction)
    {
        if (WeaponLost || kind == HitKind.Fire || fraction > WeaponExposedAt) return;
        float near = visual.WeaponCloseness(point);
        if (near <= 0f) return;
        weaponHealth -= Mathf.Min(amount * (kind == HitKind.Blunt ? 1.7f : 2.3f) * near, 55f);
        if (weaponHealth > 0f) return;
        weaponHealth = 0f;
        WeaponLost = true;
        visual.LoseWeapon(point, dir, amount, ArenaFX.Instance);
    }
    const float WheelReach = 0.62f;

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
            if (fireFx == null) fireFx = fx.AttachLoop(transform, pos, true, 0.7f);
            if (smokeFx == null) smokeFx = fx.AttachLoop(transform, pos, false, 0.8f);
        }
    }

    /// <summary>Called when the battery is torn off or runs flat: the robot loses power and the battery burns.</summary>
    public void OnBatteryDestroyed(Vector3 point, Vector3 dir)
    {
        if (BatteryLost || IsDead) return;
        BatteryLost = true;
        batteryHealth = 0f;
        if (ctrl != null) ctrl.powerCut = true;
        ArenaFX fx = ArenaFX.Instance;
        if (visual != null) visual.RipBattery(point, dir, fx);
        if (fx != null)
        {
            fx.FireBurst(point, 6);
            fx.SmokePuff(point);
            fx.Arcs(point, dir, 12);
        }
        // A shorted battery pack catches fire and burns for a while.
        BurnPerSecond = 1.5f;
        Ignite();
        burnTimeLeft = 4f;
        // Now and then it goes into thermal runaway and explodes after a short, sparking fuse.
        if (UnityEngine.Random.value < ExplodeChance) StartBatteryFuse(point, dir);
    }

    // How often a burning battery ends in an explosion.
    const float ExplodeChance = 0.08f;

    /// <summary>The pack catches fire while it is still in the robot.</summary>
    void BatteryFire(Vector3 pos, Vector3 dir)
    {
        BurnPerSecond = 1.2f;
        Ignite();
        if (UnityEngine.Random.value < ExplodeChance) StartBatteryFuse(pos, dir);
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
            fx.FireBurst(pos, 4);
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
            fx.Arcs(pos, dir, 8);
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
            fx.Arcs(pos, dir, 10);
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
            Destroy(fx.AttachLoop(transform, pos, true, 0.8f).gameObject, 2.5f);
        }
        ArenaCamera.Shake(0.3f);
        if (visual != null) visual.Scorch(0.45f);
        // Blast waves hit every robot near the battery, including this one.
        const float radius = 3.8f;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            RobotHealth other = All[i];
            if (other.IsDead) continue;
            Vector3 delta = other.transform.position - pos;
            float d = delta.magnitude;
            if (d > radius) continue;
            float falloff = 1f - d / radius;
            Vector3 dir = d > 0.01f ? delta / d : Vector3.up;
            float dmg = (other == this ? 24f : 15f) * Mathf.Lerp(0.35f, 1f, falloff);
            other.Body.AddForceAtPosition((dir + Vector3.up * 0.45f) * other.Body.mass * 2.2f * falloff, other.transform.position + Vector3.up * 0.2f, ForceMode.Impulse);
            other.TakeDamage(dmg, pos, dir, HitKind.Blunt, null);
        }
    }

    void Update()
    {
        if (IsDead) return;

        // Driving and the weapon use up about a third of the battery over a whole match. Only damage can flatten it.
        if (!BatteryLost && batteryHealth > 25f)
        {
            if (ctrl != null && ctrl.inputEnabled)
            {
                float use = (Mathf.Abs(ctrl.throttle) + Mathf.Abs(ctrl.steer) > 0.05f ? 0.4f : 0f) + (ctrl.weaponHeld ? 0.6f : 0f);
                batteryHealth = Mathf.Max(25f, batteryHealth - use * 35f / MatchSettings.MatchSeconds * Time.deltaTime);
            }
        }

        // Battery fuse: sparks and fire, then the explosion.
        if (fuseLit)
        {
            fuseTimer -= Time.deltaTime;
            batterySmokeTimer -= Time.deltaTime;
            if (batterySmokeTimer <= 0f)
            {
                batterySmokeTimer = 0.25f;
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null)
                {
                    fx.SmokePuff(fusePos);
                    fx.Arcs(fusePos, UnityEngine.Random.onUnitSphere, 8);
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
                engineSmokeTimer = UnityEngine.Random.Range(0.35f, EngineRipped ? 0.7f : 1.1f);
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null)
                {
                    fx.SmokePuff(ep);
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
        BurnPerSecond = 0.7f;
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
        if (quiet)
        {
            // Switched off: nothing blows up at the bottom of the pit, it only smokes.
            if (fx != null) Destroy(fx.AttachLoop(transform, transform.position + transform.up * 0.3f, false, 1.2f).gameObject, 9f);
            if (ctrl != null) ctrl.inputEnabled = false;
            if (OnDied != null) OnDied(this);
            return;
        }
        if (fx != null)
        {
            fx.Explosion(transform.position + Vector3.up * 0.3f);
            Destroy(fx.AttachLoop(transform, transform.position + transform.up * 0.3f, true, 0.8f).gameObject, 4f);
            Destroy(fx.AttachLoop(transform, transform.position + transform.up * 0.3f, false, 1.1f).gameObject, 12f);
        }

        ArenaCamera.Shake(0.35f);
        // Tear the remaining panels and parts loose on death.
        if (visual != null)
        {
            visual.Scorch(0.75f);
            visual.RipPart(point, dir, fx);
            visual.RipPart(point + UnityEngine.Random.insideUnitSphere, dir, fx);
            visual.RipPart(point + UnityEngine.Random.insideUnitSphere, dir, fx);
            visual.RipPanel(point, dir, fx);
            visual.RipPanel(point + UnityEngine.Random.insideUnitSphere, Vector3.up, fx);
            if (!config.tracked && UnityEngine.Random.value < 0.35f) visual.RipRandomWheel(dir, fx);
        }

        if (ctrl != null) ctrl.inputEnabled = false;

        if (OnDied != null) OnDied(this);
    }
}

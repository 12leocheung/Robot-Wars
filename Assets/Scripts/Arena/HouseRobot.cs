using System;
using UnityEngine;

/// <summary>A Robot Wars house robot: guards its corner, drives at robots that come close and strikes with its weapon.
/// It can be fought: blows push it, dent it and wear it down. But it remembers who hit it, and an angry house robot leaves its
/// corner and hunts that robot down.</summary>
public class HouseRobot : MonoBehaviour, IHittable
{
    public string displayName = "House Robot";
    public float engageRadius = 5.5f;
    public float maxRoam = 2.4f;
    public float moveSpeed = 1.4f;
    public float turnSpeed = 80f;
    public float attackRange = 2.3f;
    public float attackDamage = 16f;
    public float attackKnockback = 4.5f;
    public bool attackFlips = false;
    public float attackCooldown = 1.9f;
    public float windupTime = 0.38f;
    public float strikeTime = 0.14f;
    public float holdTime = 0.2f;
    public float recoverTime = 0.7f;
    [Tooltip("Points on the blade, in weapon pivot space. Damage is done only where one of these touches a robot.")]
    public Vector3[] hitPoints = new Vector3[0];
    public float hitRadius = 0.15f;
    public Transform rearBlade;     // spinning flywheel that cuts whatever touches it
    public float rearBladeRadius = 0.5f;
    public Transform weaponPivot;
    public Vector3 weaponRest = Vector3.zero;
    public Vector3 weaponAim = new Vector3(-20f, 0f, 0f);
    public Vector3 weaponStrike = new Vector3(80f, 0f, 0f);

    [Header("Condition")]
    public float maxHealth = 260f;
    public bool stabs;              // lance or saw tip that goes through armour
    public Transform spinner;       // saw blade or drill that turns
    public Vector3 spinAxis = Vector3.right;
    public Light eyeLight;

    /// <summary>House robots and arena hazards hit softer on easier settings.</summary>
    public static float DamageScale { get { return MatchSettings.Level == Difficulty.Easy ? 0.55f : (MatchSettings.Level == Difficulty.Hard ? 1.1f : 0.8f); } }
    public static event Action<HouseRobot> OnKnockedOut;

    public string DisplayName { get { return displayName; } }
    public bool IsDead { get; private set; }
    public Rigidbody Body { get { return body; } }
    public float HealthFraction { get { return Mathf.Clamp01(health / maxHealth); } }

    private float health;
    private float stagger;
    private float spin;
    private float smokeTimer;
    private RobotDamageVisual visual;

    private Rigidbody body;
    private float yawRate;
    private Vector3 homePos;
    private Quaternion homeRot;
    private RobotHealth target;
    private int state; // 0 idle, 1 windup, 2 strike, 3 hold, 4 recover
    private float timer;
    private float cooldown;
    private float rogueLeft;
    private float bladeCooldown;
    private float grind;
    private float aimOffset;        // the weapon may sit to one side of the body
    private RobotHealth held;       // what the weapon is touching
    private static readonly Collider[] hits = new Collider[24];

    /// <summary>For ten seconds the robot leaves its corner and goes after anyone (Dial of Doom).</summary>
    public void GoRogue(float seconds) { rogueLeft = seconds; cooldown = 0f; }
    public bool Rogue { get { return rogueLeft > 0f || Angry; } }

    /// <summary>0 = calm, 1 = furious.</summary>
    public float Anger { get { return anger; } }
    public bool Angry { get { return grudge != null && !grudge.IsDead && grudgeLeft > 0f; } }
    public RobotHealth Grudge { get { return Angry ? grudge : null; } }

    private RobotHealth grudge;     // who hit it last
    private float grudgeLeft, anger, backOff, eyeRest;
    private Color eyeColor;

    /// <summary>One knock annoys it, a real blow or a second knock sends it after the attacker.</summary>
    void Provoke(RobotHealth by, float amount)
    {
        if (by == null || by.IsDead) return;
        bool was = Angry;
        anger = Mathf.Clamp01(anger + 0.16f + amount * 0.045f);
        if (anger < 0.3f) return;
        grudge = by;
        grudgeLeft = Mathf.Lerp(7f, 16f, anger);
        cooldown = Mathf.Min(cooldown, 0.4f);
        if (!was && ArenaGame.Instance != null) ArenaGame.Instance.Announce(displayName + " IS ANGRY!");
    }

    void Calm(float dt)
    {
        if (grudgeLeft > 0f) grudgeLeft -= dt;
        else anger = Mathf.MoveTowards(anger, 0f, dt * 0.08f);
        if (grudge != null && (grudge.IsDead || grudge.transform.position.y < -0.4f)) { grudge = null; grudgeLeft = 0f; anger *= 0.4f; }
        if (eyeLight == null) return;
        // The glow in front of it turns red and starts to throb.
        float a = Angry ? 0.5f + 0.5f * anger : 0f;
        eyeLight.color = Color.Lerp(eyeColor, new Color(1f, 0.06f, 0.03f), a);
        eyeLight.intensity = eyeRest * (1f + a * (1.2f + 0.6f * Mathf.Sin(Time.time * 9f)));
    }

    /// <summary>A working house robot at random, closer ones more likely.</summary>
    public static HouseRobot PickRogue(Vector3 near)
    {
        HouseRobot best = null;
        float score = float.MaxValue;
        foreach (HouseRobot h in FindObjectsByType<HouseRobot>())
        {
            float s = Vector3.Distance(h.transform.position, near) * UnityEngine.Random.Range(0.5f, 1.5f);
            if (!h.IsDead && s < score) { score = s; best = h; }
        }
        return best;
    }

    void Start()
    {
        if (weaponPivot == null || hitPoints.Length == 0) return;
        Vector3 mid = Vector3.zero;
        foreach (Vector3 p in hitPoints) mid += transform.InverseTransformPoint(PointAt(Quaternion.Euler(weaponStrike), p));
        aimOffset = Mathf.Atan2(mid.x, mid.z) * Mathf.Rad2Deg;
    }

    /// <summary>Where a blade point is for a given weapon angle.</summary>
    Vector3 PointAt(Quaternion local, Vector3 p) { return weaponPivot.parent.TransformPoint(weaponPivot.localPosition + local * p); }

    /// <summary>The robot that the blade touches at this weapon angle, if any.</summary>
    RobotHealth Touching(Quaternion local, float extra, out Vector3 point)
    {
        point = Vector3.zero;
        foreach (Vector3 p in hitPoints)
        {
            Vector3 w = PointAt(local, p);
            RobotHealth r = RobotAt(w, hitRadius + extra);
            if (r != null) { point = w; return r; }
        }
        return null;
    }

    static RobotHealth RobotAt(Vector3 w, float radius)
    {
        int n = Physics.OverlapSphereNonAlloc(w, radius, hits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            RobotHealth r = hits[i].GetComponentInParent<RobotHealth>();
            if (r != null && !r.IsDead) return r;
        }
        return null;
    }

    /// <summary>Would a blow now land on the target? Looks along the last part of the swing.</summary>
    bool CanLand()
    {
        if (target == null) return false;
        for (int i = 0; i <= 4; i++)
        {
            Vector3 at;
            if (Touching(Quaternion.Slerp(Quaternion.Euler(weaponRest), Quaternion.Euler(weaponStrike), 0.5f + i * 0.125f), 0.02f, out at) != null) return true;
        }
        return false;
    }

    /// <summary>Swings the weapon in small steps and stops it at the first thing it touches.</summary>
    bool Swing(float degrees)
    {
        Quaternion end = Quaternion.Euler(weaponStrike);
        while (degrees > 0f)
        {
            Vector3 at;
            RobotHealth r = Touching(weaponPivot.localRotation, 0f, out at);
            if (r != null) { Land(r, at); return true; }
            if (Quaternion.Angle(weaponPivot.localRotation, end) < 0.1f) break;
            weaponPivot.localRotation = Quaternion.RotateTowards(weaponPivot.localRotation, end, Mathf.Min(4f, degrees));
            degrees -= 4f;
        }
        return false;
    }

    void Land(RobotHealth r, Vector3 at)
    {
        held = r; grind = 0.12f;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Rigidbody rb = r.Body;
        Vector3 push = fwd * attackKnockback + Vector3.up * (attackFlips ? 4.2f : 0.5f);
        rb.AddForceAtPosition(push * Mathf.Min(rb.mass, 170f), Vector3.Lerp(rb.worldCenterOfMass, at, attackFlips ? 0.45f : 0.2f), ForceMode.Impulse);
        Vector3 dir = stabs ? weaponPivot.TransformDirection(Vector3.down) : (attackFlips ? Vector3.up : (fwd + Vector3.down * 0.6f).normalized);
        if (stabs && dir.y > -0.2f) dir = (fwd + Vector3.down * 0.5f).normalized;
        // A saw does the rest of its damage while it stays in the cut.
        r.TakeDamage(attackDamage * DamageScale * (1f + 0.9f * anger) * (Saws ? 0.55f : 1f), at, dir, stabs ? HitKind.Stab : (Saws ? HitKind.Cut : HitKind.Blunt), null);
        ArenaCamera.Shake(0.1f);
    }

    bool Saws { get { return spinner != null && !attackFlips; } }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        visual = gameObject.AddComponent<RobotDamageVisual>();
        health = maxHealth;
        gameObject.layer = RobotController.RobotLayer;
        // A real mass that can be shoved about, driven with a limited force: it can hold a robot against a wall but never press it through
        // the floor. It stays upright on its tracks.
        body.isKinematic = false;
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        body.linearDamping = 0f;
        body.angularDamping = 0.5f;
        body.maxDepenetrationVelocity = 1.5f;
        body.sleepThreshold = 0f;
        if (eyeLight != null) { eyeColor = eyeLight.color; eyeRest = eyeLight.intensity; }
        homePos = new Vector3(transform.position.x, 0f, transform.position.z);
        homeRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    /// <summary>Competitors can fight back: hits dent it, knock it off its stride and in the end put it out of the match.</summary>
    public void TakeDamage(float amount, Vector3 point, Vector3 dir, HitKind kind, RobotHealth attacker)
    {
        if (IsDead || amount <= 0f) return;
        health -= amount;
        Provoke(attacker, amount);
        stagger = Mathf.Max(stagger, Mathf.Clamp(amount * 0.06f, 0f, 0.9f));
        if (state == 1 && amount > 3f) { state = 4; timer = recoverTime; } // a good hit breaks off the attack
        body.AddForceAtPosition(Vector3.ProjectOnPlane(dir, Vector3.up).normalized * Mathf.Clamp(amount * 0.12f, 0f, 2.6f) * body.mass, new Vector3(point.x, body.worldCenterOfMass.y, point.z), ForceMode.Impulse);
        visual.Dent(point, dir, amount * 1.4f);
        if (kind == HitKind.Stab || (kind == HitKind.Cut && amount >= 7f)) visual.Puncture(point, dir, 0.05f);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null && kind == HitKind.Cut) fx.Sparks(point, -dir, Mathf.Clamp(amount / 8f, 0.2f, 1.6f));
        GameAudio.Blow(point, amount, kind);
        if (health > 0f) return;

        IsDead = true;
        health = 0f;
        if (eyeLight != null) eyeLight.enabled = false;
        if (fx != null)
        {
            fx.Explosion(transform.position + Vector3.up * 1.2f);
            Destroy(fx.AttachLoop(transform, transform.position + Vector3.up * 1.2f, false, 1.6f).gameObject, 14f);
        }
        ArenaCamera.Shake(0.3f);
        visual.Scorch(0.5f);
        if (OnKnockedOut != null) OnKnockedOut(this);
    }

    void OnDestroy() { if (visual != null) Destroy(visual); }

    void Update()
    {
        float dt = Time.deltaTime;
        Sound(dt);
        spin = Mathf.MoveTowards(spin, IsDead ? 0f : (target != null || state != 0 ? 1500f : 220f), 900f * dt);
        if (spinner != null) spinner.Rotate(spinAxis, spin * dt, Space.Self);
        if (IsDead)
        {
            // Power gone: the weapon sinks and stays down.
            if (weaponPivot != null) weaponPivot.localRotation = Quaternion.RotateTowards(weaponPivot.localRotation, Quaternion.Euler(weaponStrike), 40f * dt);
            return;
        }
        if (HealthFraction < 0.4f && (smokeTimer -= dt) <= 0f)
        {
            smokeTimer = UnityEngine.Random.Range(0.4f, 0.9f);
            if (ArenaFX.Instance != null) ArenaFX.Instance.SmokePuff(transform.position + Vector3.up * 1.2f);
        }
        if (cooldown > 0f) cooldown -= dt;
        if (rogueLeft > 0f) rogueLeft -= dt;
        if (backOff > 0f) backOff -= dt;
        Calm(dt);
        RearBlade(dt);
        if (stagger > 0f) { stagger -= dt; return; }

        if (weaponPivot != null)
        {
            Vector3 e;
            float speed;
            switch (state)
            {
                case 1: e = weaponAim; speed = 220f; break;
                case 2: e = weaponStrike; speed = 0f; break;           // Swing() moves it
                case 3: e = weaponPivot.localEulerAngles; speed = 0f; break; // stays in the target
                default: e = weaponRest; speed = state == 0 ? 160f : 420f; break;
            }
            weaponPivot.localRotation = Quaternion.RotateTowards(weaponPivot.localRotation, Quaternion.Euler(e), speed * dt);
        }

        switch (state)
        {
            case 0:
                FindTarget();
                if (target != null && cooldown <= 0f && CanLand())
                {
                    state = 1; timer = windupTime * (1f - 0.3f * anger); cooldown = attackCooldown * (1f - 0.45f * anger);
                }
                break;
            case 1:
                timer -= dt;
                if (timer <= 0f) { state = 2; timer = strikeTime * 2.2f; held = null; }
                break;
            case 2:
                timer -= dt;
                if (Swing(attackFlips ? 900f * dt : 1100f * dt)) { state = 3; timer = Saws ? 0.55f : holdTime; }
                else if (timer <= 0f)
                {
                    // Missed: no damage, only a scrape where the tip came down.
                    Vector3 tip = weaponPivot.TransformPoint(hitPoints[0]);
                    if (tip.y < 0.3f && ArenaFX.Instance != null) ArenaFX.Instance.Dust(new Vector3(tip.x, 0.03f, tip.z), transform.forward, 0.7f);
                    state = 3; timer = holdTime;
                }
                break;
            case 3:
                timer -= dt;
                if (held != null && Saws) Grind(dt);
                if (timer <= 0f) { state = 4; timer = recoverTime; }
                break;
            default:
                timer -= dt;
                if (timer <= 0f)
                {
                    // Fair play: whoever is squeezed against a wall gets room to drive out.
                    Vector3 inward;
                    if (target != null && RobotController.WallProximity(target.transform.position, out inward) < 1.8f) backOff = 1.3f;
                    state = 0; target = null;
                }
                break;
        }
    }

    private AudioSource tracks, blade;

    /// <summary>Heavy drive motors, and the whine of a saw, drill or flywheel.</summary>
    void Sound(float dt)
    {
        if (tracks == null)
        {
            tracks = GameAudio.Source(transform, "TrackSound", "motor", true);
            tracks.volume = 0f; tracks.Play();
            if (spinner != null || rearBlade != null) { blade = GameAudio.Source(transform, "BladeSound", "spinner", true); blade.volume = 0f; blade.Play(); }
        }
        float go = IsDead ? 0f : Mathf.Clamp01(body.linearVelocity.magnitude / moveSpeed + Mathf.Abs(yawRate) / turnSpeed * 0.6f);
        tracks.volume = Mathf.MoveTowards(tracks.volume, go * 0.3f, dt * 1.2f);
        tracks.pitch = 0.4f + 0.25f * go;
        if (blade == null) return;
        blade.volume = Mathf.InverseLerp(150f, 1500f, spin) * 0.4f;
        blade.pitch = 0.35f + spin / 1500f * 0.9f;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (IsDead) { Drive(Vector3.zero, 0f, 1400f, dt); return; }
        Vector3 pos = body.position;
        Vector3 faceDir = Vector3.zero;
        Vector3 moveDir = Vector3.zero;

        if (stagger > 0f) { }
        else if (state == 0)
        {
            if (target != null)
            {
                Vector3 to = target.transform.position - pos; to.y = 0f;
                faceDir = to;
                if (backOff > 0f) moveDir = -to.normalized;
                else if (!CanLand() && !Blocked() && (Rogue || FlatDist(pos, homePos) < maxRoam || Vector3.Dot(to, homePos - pos) > 0f) && to.sqrMagnitude > 0.01f)
                    moveDir = to.normalized;
            }
            else
            {
                float dHome = FlatDist(pos, homePos);
                if (dHome > 0.25f)
                {
                    Vector3 toHome = homePos - pos; toHome.y = 0f;
                    moveDir = toHome.normalized;
                    faceDir = toHome;
                }
                else
                {
                    faceDir = homeRot * Vector3.forward;
                }
            }
        }
        else if (state == 1 && target != null)
        {
            Vector3 to = target.transform.position - pos; to.y = 0f;
            faceDir = to;
        }

        float rate = turnSpeed * (1f + 0.5f * anger), want = 0f;
        if (faceDir.sqrMagnitude > 0.001f)
        {
            float off = Mathf.DeltaAngle(target != null ? aimOffset : 0f, Vector3.SignedAngle(body.rotation * Vector3.forward, faceDir, Vector3.up));
            want = Mathf.Clamp(off * 3f, -rate, rate);
        }
        // Heavy tracked machine: it builds up and sheds turning speed.
        yawRate = Mathf.MoveTowards(yawRate, want, rate * 3f * dt);
        Drive(moveDir * moveSpeed * (1f + 0.7f * anger), yawRate, stagger > 0f ? 700f : Mathf.Lerp(1500f, 2100f, anger), dt);
    }

    /// <summary>Track motors with a limited pull. Walls, the pit and other machines stop it like anything else.</summary>
    void Drive(Vector3 go, float turn, float force, float dt)
    {
        Vector3 p = body.position, v = body.linearVelocity;
        Vector3 pit = p - ArenaHazards.PitCenter; pit.y = 0f;
        // It never drives into the pit, and the tracks bite at the edge when something pushes it there.
        if (pit.magnitude < 2.8f)
        {
            Vector3 out_ = pit.sqrMagnitude > 0.01f ? pit.normalized : Vector3.back;
            go = Vector3.ProjectOnPlane(go, out_) + out_ * 0.8f;
            float inTo = Vector3.Dot(v, out_);
            if (inTo < 0f) { v -= out_ * inTo; body.linearVelocity = v; }
        }
        Vector3 pull = (go - v) * body.mass / 0.12f;
        pull.y = 0f;
        body.AddForce(Vector3.ClampMagnitude(pull, force), ForceMode.Force);
        // The tracks hold it straight; a blow at a corner still swings it round.
        float spinNow = body.angularVelocity.y;
        body.AddTorque(0f, Mathf.Clamp((turn * Mathf.Deg2Rad - spinNow) / 0.08f, -14f, 14f), 0f, ForceMode.Acceleration);
    }

    void FindTarget()
    {
        target = null;
        if (Angry && grudge.transform.position.y > -0.4f) { target = grudge; return; }
        float best = Rogue ? 40f : engageRadius;
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            if (!Rogue && FlatDist(p, homePos) > engageRadius + 1.2f) continue;
            float d = FlatDist(p, transform.position);
            if (d < best) { best = d; target = rh; }
        }
    }

    /// <summary>Body already against the target: no point in pushing on.</summary>
    bool Blocked() { return target != null && FlatDist(target.transform.position, transform.position) < attackRange; }

    /// <summary>The saw keeps cutting for as long as it is really touching.</summary>
    void Grind(float dt)
    {
        grind -= dt;
        if (grind > 0f) return;
        grind = 0.12f;
        Vector3 at;
        if (held.IsDead || Touching(weaponPivot.localRotation, 0.02f, out at) != held) { held = null; return; }
        held.TakeDamage(attackDamage * DamageScale * 0.12f, at, (transform.forward + Vector3.down).normalized, stabs ? HitKind.Stab : (Saws ? HitKind.Cut : HitKind.Blunt), null);
    }

    void RearBlade(float dt)
    {
        if (rearBlade == null) return;
        rearBlade.Rotate(Vector3.right, spin * dt, Space.Self);
        bladeCooldown -= dt;
        if (bladeCooldown > 0f || spin < 600f) return;
        RobotHealth r = RobotAt(rearBlade.position, rearBladeRadius);
        if (r == null) return;
        bladeCooldown = 1.1f;
        Vector3 back = -transform.forward;
        Vector3 at = rearBlade.position + back * rearBladeRadius * 0.8f;
        r.Body.AddForceAtPosition((back * 3.4f + Vector3.up * 2.2f) * Mathf.Min(r.Body.mass, 170f), Vector3.Lerp(r.Body.worldCenterOfMass, at, 0.35f), ForceMode.Impulse);
        r.TakeDamage(attackDamage * DamageScale, at, (back + Vector3.up).normalized, HitKind.Cut, null);
    }

    static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}

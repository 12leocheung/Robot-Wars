using System;
using UnityEngine;

/// <summary>A Robot Wars house robot: guards its corner, drives at robots that come close and strikes with its weapon.</summary>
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
    public float hitReach = 2.5f;
    public float hitRadius = 1.5f;
    public float hitHalfAngle = 68f;
    public float hitHeight = 0.5f;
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
    private Vector3 velocity;
    private float yawRate;
    private Vector3 homePos;
    private Quaternion homeRot;
    private RobotHealth target;
    private int state; // 0 idle, 1 windup, 2 strike, 3 hold, 4 recover
    private float timer;
    private float cooldown;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        visual = gameObject.AddComponent<RobotDamageVisual>();
        health = maxHealth;
        gameObject.layer = RobotController.RobotLayer;
        homePos = new Vector3(transform.position.x, 0f, transform.position.z);
        homeRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    /// <summary>Competitors can fight back: hits dent it, knock it off its stride and in the end put it out of the match.</summary>
    public void TakeDamage(float amount, Vector3 point, Vector3 dir, HitKind kind, RobotHealth attacker)
    {
        if (IsDead || amount <= 0f) return;
        health -= amount;
        stagger = Mathf.Max(stagger, Mathf.Clamp(amount * 0.08f, 0.2f, 1.1f));
        if (state == 1) { state = 4; timer = recoverTime; } // a good hit breaks off the attack
        velocity += Vector3.ProjectOnPlane(dir, Vector3.up).normalized * Mathf.Clamp(amount * 0.06f, 0.1f, 1f);
        visual.Dent(point, dir, amount * 1.4f);
        if (kind == HitKind.Stab) visual.Puncture(point, dir, 0.06f);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(point, -dir, Mathf.Clamp(amount / 8f, 0.2f, 1.6f));
        if (health > 0f) return;

        IsDead = true;
        health = 0f;
        velocity = Vector3.zero;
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
        if (stagger > 0f) { stagger -= dt; return; }

        if (weaponPivot != null)
        {
            Vector3 e;
            float speed;
            switch (state)
            {
                case 1: e = weaponAim; speed = 220f; break;
                case 2: e = weaponStrike; speed = 1700f; break;
                default: e = weaponRest; speed = state == 0 ? 160f : 420f; break;
            }
            weaponPivot.localRotation = Quaternion.RotateTowards(weaponPivot.localRotation, Quaternion.Euler(e), speed * dt);
        }

        switch (state)
        {
            case 0:
                FindTarget();
                if (target != null && cooldown <= 0f && InAttackRange(target.transform.position))
                {
                    state = 1; timer = windupTime; cooldown = attackCooldown;
                }
                break;
            case 1:
                timer -= dt;
                if (timer <= 0f) { state = 2; timer = strikeTime; }
                break;
            case 2:
                timer -= dt;
                if (timer <= 0f) { DoHit(); state = 3; timer = holdTime; }
                break;
            case 3:
                timer -= dt;
                if (timer <= 0f) { state = 4; timer = recoverTime; }
                break;
            default:
                timer -= dt;
                if (timer <= 0f) { state = 0; target = null; }
                break;
        }
    }

    void FixedUpdate()
    {
        if (IsDead) return;
        float dt = Time.fixedDeltaTime;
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
                if (!InAttackRange(target.transform.position) && FlatDist(pos, homePos) < maxRoam && to.sqrMagnitude > 0.01f)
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

        if (faceDir.sqrMagnitude > 0.001f)
        {
            // Heavy tracked machine: it builds up and sheds turning speed.
            float off = Vector3.SignedAngle(body.rotation * Vector3.forward, faceDir, Vector3.up);
            yawRate = Mathf.MoveTowards(yawRate, Mathf.Clamp(off * 3f, -turnSpeed, turnSpeed), turnSpeed * 3f * dt);
        }
        else yawRate = Mathf.MoveTowards(yawRate, 0f, turnSpeed * 3f * dt);
        if (Mathf.Abs(yawRate) > 0.01f) body.MoveRotation(Quaternion.Euler(0f, yawRate * dt, 0f) * body.rotation);

        velocity = Vector3.MoveTowards(velocity, moveDir * moveSpeed, moveSpeed * 2.5f * dt);
        if (velocity.sqrMagnitude > 0.0001f)
        {
            Vector3 np = pos + velocity * dt;
            np.x = Mathf.Clamp(np.x, -11.6f, 11.6f);
            np.z = Mathf.Clamp(np.z, -11.6f, 11.6f);
            // Never drive into the pit.
            Vector3 pc = ArenaHazards.PitCenter;
            Vector2 pitD = new Vector2(np.x - pc.x, np.z - pc.z);
            const float keepOut = 2.7f;
            if (pitD.magnitude < keepOut)
            {
                Vector2 push = pitD.sqrMagnitude > 0.001f ? pitD.normalized : Vector2.right;
                np.x = pc.x + push.x * keepOut;
                np.z = pc.z + push.y * keepOut;
            }
            np.y = pos.y;
            body.MovePosition(np);
        }
    }

    void FindTarget()
    {
        target = null;
        float best = engageRadius;
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            if (FlatDist(p, homePos) > engageRadius + 1.2f) continue;
            float d = FlatDist(p, transform.position);
            if (d < best) { best = d; target = rh; }
        }
    }

    bool InAttackRange(Vector3 targetPos)
    {
        Vector3 to = targetPos - transform.position; to.y = 0f;
        return to.magnitude <= attackRange;
    }

    void DoHit()
    {
        Vector3 origin = transform.position + Vector3.up * hitHeight;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 hitPos = origin + fwd * hitReach;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Dust(hitPos, fwd, 0.8f);
        ArenaCamera.Shake(0.1f);

        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            Vector3 to = p - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > hitReach + hitRadius) continue;
            if (d > 0.01f && Vector3.Angle(fwd, to) > hitHalfAngle) continue;
            Vector3 dir = d > 0.01f ? to / d : fwd;
            Rigidbody rb = rh.Body;
            Vector3 point = rb.ClosestPointOnBounds(origin + fwd * Mathf.Min(d, hitReach));
            Vector3 push = dir * attackKnockback + Vector3.up * (attackFlips ? 4.2f : 1.0f);
            rb.AddForceAtPosition(push * Mathf.Min(rb.mass, 170f), Vector3.Lerp(rb.worldCenterOfMass, point, attackFlips ? 0.45f : 0.2f), ForceMode.Impulse);
            rh.TakeDamage(attackDamage * DamageScale, point, stabs ? fwd : (dir + Vector3.down * 0.6f).normalized, stabs ? HitKind.Stab : HitKind.Cut, null);
        }
    }

    static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}

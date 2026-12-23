using UnityEngine;

/// <summary>A Robot Wars house robot: guards its corner, drives at robots that come close and strikes with its weapon.</summary>
public class HouseRobot : MonoBehaviour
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
        homePos = new Vector3(transform.position.x, 0f, transform.position.z);
        homeRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    public string DisplayName { get { return displayName; } }

    void Update()
    {
        float dt = Time.deltaTime;
        if (cooldown > 0f) cooldown -= dt;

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
        float dt = Time.fixedDeltaTime;
        Vector3 pos = body.position;
        Vector3 faceDir = Vector3.zero;
        Vector3 moveDir = Vector3.zero;

        if (state == 0)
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
        RobotHealth[] all = FindObjectsByType<RobotHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            RobotHealth rh = all[i];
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
        if (fx != null)
        {
            fx.Sparks(hitPos + Vector3.up * 0.4f, Vector3.up, 1.5f);
            fx.Dust(hitPos, fwd, 1.3f);
            fx.SmokePuff(hitPos);
        }
        ArenaCamera.Shake(0.15f);

        RobotHealth[] all = FindObjectsByType<RobotHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            RobotHealth rh = all[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            Vector3 to = p - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > hitReach + hitRadius) continue;
            if (d > 0.01f && Vector3.Angle(fwd, to) > hitHalfAngle) continue;
            Vector3 dir = d > 0.01f ? to / d : fwd;
            dir.y = attackFlips ? 0.4f : 0.18f;
            dir.Normalize();
            rh.TakeDamage(attackDamage, p + Vector3.up * 0.45f, dir, attackKnockback, attackFlips);
        }
    }

    static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}

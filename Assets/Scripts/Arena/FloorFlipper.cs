using UnityEngine;

/// <summary>Floor Flipper: a hinged floor panel that throws robots up. Driving onto it arms it: the plate lifts and rattles for about a
/// second while the gas pressure builds, so a quick driver can still get off.</summary>
public class FloorFlipper : MonoBehaviour
{
    public Transform pivot;
    public float flipAngle = -52f;
    public float launchUp = 8.5f;
    public float launchForward = 4.5f;
    public float damage = 5f;
    public float cooldown = 3.2f;
    public float windupTime = 1f;

    private int state; // 0 idle, 1 windup, 2 strike, 3 hold, 4 recover
    private float timer;
    private float cooldownTimer;
    private bool launched;

    // The floor under the panel carries the robots. A solid panel would swing through them and pin them down.
    void Awake()
    {
        if (pivot != null) foreach (Collider c in pivot.GetComponentsInChildren<Collider>()) c.enabled = false;
    }

    /// <summary>Checks whether a live robot is on the panel. Works even if the robot is asleep.</summary>
    bool RobotOnPanel()
    {
        if (pivot == null) return false;
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            Vector3 local = pivot.InverseTransformPoint(p);
            if (Mathf.Abs(local.x) < 1.45f && local.z > -0.05f && local.z < 2.15f && local.y > -0.6f && local.y < 1.5f) return true;
        }
        return false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (cooldownTimer > 0f) cooldownTimer -= dt;

        float target;
        float speed;
        switch (state)
        {
            case 0:
                target = 0f; speed = 300f;
                if (cooldownTimer <= 0f && RobotOnPanel()) { state = 1; timer = windupTime; GameAudio.Play("hiss", transform.position, 0.45f, 0.9f); cooldownTimer = cooldown + windupTime; }
                break;
            case 1:
                // The plate lifts a finger's width and shakes.
                target = Mathf.Sin(Time.time * 70f) * 0.7f - 0.9f; speed = 300f;
                timer -= dt;
                if (timer <= 0f) { state = 2; timer = 0.16f; launched = false; }
                break;
            case 2:
                target = flipAngle; speed = 240f; // keeps pace with the robot it throws
                if (!launched) { launched = true; Launch(); }
                timer -= dt;
                if (timer <= 0f) { state = 3; timer = 0.14f; }
                break;
            case 3:
                target = flipAngle; speed = 300f;
                timer -= dt;
                if (timer <= 0f) { state = 4; timer = 0.55f; }
                break;
            default:
                target = 0f; speed = 420f;
                timer -= dt;
                if (timer <= 0f) state = 0;
                break;
        }

        if (pivot != null)
        {
            pivot.localRotation = Quaternion.RotateTowards(pivot.localRotation, Quaternion.Euler(target, 0f, 0f), speed * dt);
        }
    }

    void Launch()
    {
        if (pivot == null) return;
        Vector3 center = pivot.TransformPoint(0f, 0f, 1.05f);
        Vector3 right = pivot.right;
        Vector3 fwd = pivot.forward;
        GameAudio.Play("pneumatic", center, 1f, 0.75f);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
        {
            fx.Dust(center + Vector3.up * 0.1f, fwd, 1.4f);
        }

        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead || rh.transform.position.y < -0.5f) continue;
            Vector3 d = rh.transform.position - center;
            d.y = 0f;
            if (Mathf.Abs(Vector3.Dot(d, right)) > 1.75f || Mathf.Abs(Vector3.Dot(d, fwd)) > 1.35f) continue;
            Rigidbody rb = rh.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.AddForceAtPosition((Vector3.up * launchUp + fwd * launchForward) * rb.mass, Vector3.Lerp(rb.worldCenterOfMass, center + fwd * 0.9f, 0.28f), ForceMode.Impulse);
            }
            rh.TakeDamage(damage * 0.5f, rh.transform.position + Vector3.down * 0.2f, Vector3.up, HitKind.Blunt, null);
        }
    }
}

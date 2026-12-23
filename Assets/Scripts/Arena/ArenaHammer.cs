using System.Collections.Generic;
using UnityEngine;

/// <summary>Drop-Zone hammer: a pressure pad triggers a heavy overhead hammer after a short warning.</summary>
public class ArenaHammer : MonoBehaviour
{
    public Transform pivot;
    public Transform head;
    public GameObject warningLight;
    public Vector3 restEuler = new Vector3(-72f, 0f, 0f);
    public Vector3 aimEuler = new Vector3(-96f, 0f, 0f);
    public Vector3 strikeEuler = new Vector3(68f, 0f, 0f);
    public float windupTime = 0.55f;
    public float holdTime = 0.22f;
    public float recoverTime = 0.75f;
    public float cooldown = 2.3f;
    public float damage = 20f;
    public float knockback = 5f;
    public float hitRadius = 1.65f;

    private static readonly Collider[] buffer = new Collider[24];
    private readonly HashSet<RobotHealth> hitSet = new HashSet<RobotHealth>();
    private int state; // 0 idle, 1 windup, 2 strike, 3 hold, 4 recover
    private float timer;
    private float cooldownTimer;
    private bool hitDone;

    void Awake()
    {
        Transform rig = transform.parent;
        if (rig == null || pivot == null) return;
        // The gantry legs are solid steel.
        Transform beam = null;
        foreach (Transform t in rig)
        {
            if (t.name == "Beam") beam = t;
            if ((t.name == "Post" || t.name == "PostBase") && t.GetComponent<Collider>() == null) t.gameObject.AddComponent<BoxCollider>();
        }
        // Hang the arm low enough for the head to reach a robot, and swing it clear of the beam.
        pivot.localPosition = new Vector3(0f, 3.45f, -0.45f);
        restEuler = new Vector3(-58f, 0f, 0f);
        aimEuler = new Vector3(-70f, 0f, 0f);
        strikeEuler = new Vector3(76f, 0f, 0f);
        pivot.localRotation = Quaternion.Euler(restEuler);
        hitRadius = 1.2f;
        Renderer steel = beam != null ? beam.GetComponent<Renderer>() : null;
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject bracket = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bracket.GetComponent<Collider>());
            bracket.name = "Bracket";
            bracket.transform.SetParent(rig, false);
            bracket.transform.localPosition = new Vector3(s * 0.19f, 3.86f, -0.45f);
            bracket.transform.localScale = new Vector3(0.08f, 1.0f, 0.24f);
            if (steel != null) bracket.GetComponent<Renderer>().sharedMaterial = steel.sharedMaterial;
        }
    }

    /// <summary>True when the falling head has reached a robot.</summary>
    bool HeadTouchesRobot()
    {
        if (head == null) return false;
        return Physics.CheckBox(head.position, new Vector3(0.8f, 0.27f, 0.38f), head.rotation, 1 << RobotController.RobotLayer, QueryTriggerInteraction.Ignore);
    }

    /// <summary>Checks whether a live robot is standing on the pad. Works even if the robot is asleep.</summary>
    bool RobotOnPad()
    {
        List<RobotHealth> all = RobotHealth.All;
        for (int i = 0; i < all.Count; i++)
        {
            RobotHealth rh = all[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y < -0.8f) continue;
            Vector3 local = transform.InverseTransformPoint(p);
            if (Mathf.Abs(local.x) < 1.05f && Mathf.Abs(local.z) < 1.05f && local.y > -0.7f && local.y < 1.3f) return true;
        }
        return false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (cooldownTimer > 0f) cooldownTimer -= dt;
        if (warningLight != null)
        {
            bool on = state == 1 && Mathf.Sin(Time.time * 38f) > 0f;
            if (warningLight.activeSelf != on) warningLight.SetActive(on);
        }

        Vector3 target;
        float speed;
        switch (state)
        {
            case 0:
                target = restEuler; speed = 300f;
                if (cooldownTimer <= 0f && RobotOnPad())
                {
                    state = 1; timer = windupTime; cooldownTimer = cooldown;
                }
                break;
            case 1:
                target = aimEuler; speed = 180f;
                timer -= dt;
                if (timer <= 0f) { state = 2; hitDone = false; }
                break;
            case 2:
                target = pivot.localEulerAngles; speed = 0f;
                // Small steps, so the head stops on the robot instead of passing through it.
                float left = 1500f * dt;
                while (left > 0f && !hitDone)
                {
                    pivot.localRotation = Quaternion.RotateTowards(pivot.localRotation, Quaternion.Euler(strikeEuler), Mathf.Min(left, 5f));
                    left -= 5f;
                    if (HeadTouchesRobot() || Quaternion.Angle(pivot.localRotation, Quaternion.Euler(strikeEuler)) < 0.5f)
                    {
                        hitDone = true;
                        DoHit();
                        state = 3; timer = holdTime;
                    }
                }
                break;
            case 3:
                target = pivot.localEulerAngles; speed = 0f;
                timer -= dt;
                if (timer <= 0f) { state = 4; timer = recoverTime; }
                break;
            default:
                target = restEuler; speed = 320f;
                timer -= dt;
                if (timer <= 0f) { state = 0; }
                break;
        }

        if (pivot != null)
        {
            pivot.localRotation = Quaternion.RotateTowards(pivot.localRotation, Quaternion.Euler(target), speed * dt);
        }
    }

    void DoHit()
    {
        Vector3 pos = head != null ? head.position : transform.position + Vector3.up * 1.3f;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Dust(pos, Vector3.forward, 1f);
        ArenaCamera.Shake(0.2f);

        hitSet.Clear();
        int count = Physics.OverlapSphereNonAlloc(pos, hitRadius, buffer, ~0, QueryTriggerInteraction.Ignore);
        knockback = Mathf.Max(knockback, 5f);
        for (int i = 0; i < count; i++)
        {
            Collider col = buffer[i];
            if (col == null) continue;
            RobotHealth rh = col.GetComponentInParent<RobotHealth>();
            if (rh == null || rh.IsDead || !hitSet.Add(rh)) continue;
            Vector3 dir = rh.transform.position - pos;
            dir.y = 0f;
            if (dir.magnitude < 0.25f) dir += transform.forward * 0.3f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();
            Vector3 point = col.ClosestPoint(pos);
            // A quarter-tonne head: the robot is slammed down and thrown clear of the pad.
            Rigidbody rb = rh.Body;
            rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, 3f);
            rb.AddForceAtPosition((dir * knockback + Vector3.up * 2.2f) * rb.mass, Vector3.Lerp(rb.worldCenterOfMass, point, 0.35f), ForceMode.Impulse);
            rh.TakeDamage(damage * 0.5f * HouseRobot.DamageScale, point, Vector3.down, HitKind.Blunt, null);
        }
    }
}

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
    public float strikeTime = 0.14f;
    public float holdTime = 0.22f;
    public float recoverTime = 0.75f;
    public float cooldown = 2.3f;
    public float damage = 20f;
    public float knockback = 4f;
    public float hitRadius = 1.65f;

    private static readonly Collider[] buffer = new Collider[16];
    private readonly HashSet<RobotHealth> hitSet = new HashSet<RobotHealth>();
    private int state; // 0 idle, 1 windup, 2 strike, 3 hold, 4 recover
    private float timer;
    private float cooldownTimer;
    private bool hitDone;

    /// <summary>Checks whether a live robot is standing on the pad. Works even if the robot is asleep.</summary>
    bool RobotOnPad()
    {
        RobotHealth[] all = FindObjectsByType<RobotHealth>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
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
                if (timer <= 0f) { state = 2; timer = strikeTime; hitDone = false; }
                break;
            case 2:
                target = strikeEuler; speed = 1900f;
                timer -= dt;
                if (timer <= 0f)
                {
                    if (!hitDone) { hitDone = true; DoHit(); }
                    state = 3; timer = holdTime;
                }
                break;
            case 3:
                target = strikeEuler; speed = 300f;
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
        if (fx != null)
        {
            fx.Sparks(pos, Vector3.up, 1.6f);
            fx.Dust(pos, Vector3.forward, 1.4f);
            fx.SmokePuff(pos);
        }
        ArenaCamera.Shake(0.25f);

        hitSet.Clear();
        int count = Physics.OverlapSphereNonAlloc(pos, hitRadius, buffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider col = buffer[i];
            if (col == null) continue;
            RobotHealth rh = col.GetComponentInParent<RobotHealth>();
            if (rh == null || rh.IsDead || !hitSet.Add(rh)) continue;
            Vector3 dir = rh.transform.position - pos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();
            rh.TakeDamage(damage, col.ClosestPoint(pos), dir + Vector3.down * 0.25f, knockback, false);
        }
    }
}

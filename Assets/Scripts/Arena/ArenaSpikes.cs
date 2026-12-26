using System.Collections.Generic;
using UnityEngine;

/// <summary>Arena Spikes: five pneumatic spikes that fire up through the floor together. A robot on top arms them;
/// the tips show and the gas hisses for about a second before they strike.</summary>
public class ArenaSpikes : MonoBehaviour
{
    public Transform spikes;          // moves up and down as one
    public Vector3[] points;          // where each spike stands
    public float height = 0.62f;
    public float half = 1.25f;
    public float warnTime = 1f;
    public float cooldown = 3.5f;
    public float damage = 6f;
    public float kick = 3.6f;

    private static readonly Collider[] buf = new Collider[24];
    private readonly HashSet<RobotHealth> struck = new HashSet<RobotHealth>();
    private int state; // 0 waiting, 1 warning, 2 up, 3 held, 4 down
    private float timer, rest, y;

    void Update()
    {
        float dt = Time.deltaTime;
        rest -= dt; timer -= dt;
        switch (state)
        {
            case 0:
                if (rest > 0f) break;
                foreach (RobotHealth r in RobotHealth.All)
                {
                    if (r == null || r.IsDead) continue;
                    Vector3 p = transform.InverseTransformPoint(r.transform.position);
                    if (Mathf.Abs(p.x) < half && Mathf.Abs(p.z) < half && p.y > -0.5f && p.y < 1.2f) { state = 1; timer = warnTime; GameAudio.Play("hiss", transform.position, 0.4f, 1.15f); break; }
                }
                break;
            case 1:
                y = Mathf.MoveTowards(y, 0.03f, 0.1f * dt);
                if (timer > 0f) break;
                GameAudio.Play("pneumatic", transform.position, 0.9f, 1.15f);
                GameAudio.Play("clank", transform.position, 0.6f, 0.7f);
                state = 2; struck.Clear();
                ArenaFX fx = ArenaFX.Instance;
                if (fx != null) for (int i = 0; i < points.Length; i++) fx.Sparks(transform.TransformPoint(points[i] * 0.55f + Vector3.up * 0.04f), Vector3.up, 0.7f);
                break;
            case 2:
                y = Mathf.MoveTowards(y, height, 11f * dt);
                Strike();
                if (y >= height) { state = 3; timer = 0.22f; }
                break;
            case 3:
                if (timer <= 0f) state = 4;
                break;
            default:
                y = Mathf.MoveTowards(y, 0f, 2.4f * dt);
                if (y <= 0f) { state = 0; rest = cooldown; }
                break;
        }
        if (spikes != null) spikes.localPosition = Vector3.up * y;
    }

    // Each spike hits only what its point really touches.
    void Strike()
    {
        foreach (Vector3 q in points)
        {
            Vector3 a = transform.TransformPoint(q), b = a + Vector3.up * y;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, 0.06f, buf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RobotHealth r = buf[i].GetComponentInParent<RobotHealth>();
                if (r == null || !struck.Add(r)) continue;
                Rigidbody rb = r.Body;
                rb.AddForceAtPosition(Vector3.up * kick * rb.mass, Vector3.Lerp(rb.worldCenterOfMass, b, 0.5f), ForceMode.Impulse);
                if (!r.IsDead) r.TakeDamage(damage * HouseRobot.DamageScale, b, Vector3.up, HitKind.Stab, null);
            }
        }
    }
}

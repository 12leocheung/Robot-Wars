using System.Collections.Generic;
using UnityEngine;

/// <summary>A torn-off part on the arena floor. Robots shove it aside instead of climbing onto it, and it is cleared away after a while.</summary>
public class Debris : MonoBehaviour
{
    public const int Max = 16;
    const float Life = 14f, Shrink = 0.7f;

    private static readonly List<Debris> all = new List<Debris>();
    private Rigidbody rb;
    private float age;
    private Vector3 fullScale;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        fullScale = transform.localScale;
        all.RemoveAll(d => d == null);
        all.Add(this);
        if (all.Count > Max) all[0].age = Mathf.Max(all[0].age, Life);
    }

    void OnDestroy() { all.Remove(this); }

    void FixedUpdate()
    {
        age += Time.fixedDeltaTime;
        if (age > Life)
        {
            transform.localScale = fullScale * Mathf.Clamp01(1f - (age - Life) / Shrink);
            if (age > Life + Shrink) { Destroy(gameObject); return; }
        }
        if (transform.position.y > 0.7f) return;

        List<RobotController> robots = RobotController.All;
        for (int i = 0; i < robots.Count; i++)
        {
            RobotController r = robots[i];
            Vector3 p = r.transform.InverseTransformPoint(rb.worldCenterOfMass);
            float hx = r.config.bodyWidth * 0.5f + 0.35f, hz = r.config.bodyLength * 0.5f + 0.25f;
            if (Mathf.Abs(p.x) > hx || Mathf.Abs(p.z) > hz || Mathf.Abs(p.y) > 0.8f) continue;
            // Leave through the nearest side, carried along with the robot.
            Vector3 local = hx - Mathf.Abs(p.x) < hz - Mathf.Abs(p.z) ? new Vector3(p.x < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, p.z < 0f ? -1f : 1f);
            Vector3 away = Vector3.ProjectOnPlane(r.transform.TransformDirection(local), Vector3.up).normalized;
            Vector3 want = Vector3.ProjectOnPlane(r.body.linearVelocity, Vector3.up) + away * 2.6f;
            want.y = rb.linearVelocity.y;
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, want, 0.35f);
        }
    }
}

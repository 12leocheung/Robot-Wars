using System.Collections.Generic;
using UnityEngine;

/// <summary>A torn-off part on the arena floor. It is solid: robots push it along, weapons knock it away, and it stays until the
/// end of the fight. Only with "keep debris" switched off in the settings are old parts cleared away.</summary>
public class Debris : MonoBehaviour
{
    const int Few = 14;
    const float PartLife = 14f, WheelLife = 30f, Shrink = 0.7f;

    private static readonly List<Debris> all = new List<Debris>();
    private Rigidbody rb;
    private float age, nextSound, stuck;
    private bool wheel, going;
    public bool metal; // a steel wheel rings, a tyre thuds
    private Vector3 fullScale;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        fullScale = transform.localScale;
        wheel = name.StartsWith("Wheel_");
        all.RemoveAll(d => d == null);
        all.Add(this);
        if (!MatchSettings.KeepDebris && all.Count > Few) all[0].going = true;
    }

    void OnDestroy() { all.Remove(this); }

    void OnCollisionEnter(Collision c)
    {
        float v = c.relativeVelocity.magnitude;
        if (v < 0.9f || Time.time < nextSound) return;
        nextSound = Time.time + 0.12f;
        GameAudio.Play(wheel && !metal ? "rubber" : rb.mass > 6f ? "clunk" : "clank", transform.position, Mathf.InverseLerp(0.5f, 6f, v) * (wheel ? 0.7f : 0.55f), wheel ? 1f : Mathf.Lerp(1.25f, 0.85f, rb.mass / 14f));
    }

    void FixedUpdate()
    {
        if (!MatchSettings.KeepDebris && !going)
        {
            age += Time.fixedDeltaTime;
            if (age > (wheel ? WheelLife : PartLife)) { going = true; age = 0f; }
        }
        else if (going)
        {
            age += Time.fixedDeltaTime;
            transform.localScale = fullScale * Mathf.Clamp01(1f - age / Shrink);
            if (age > Shrink) Destroy(gameObject);
            return;
        }
        if (rb.IsSleeping()) return;
        Vector3 at = rb.worldCenterOfMass;
        // Squeezed through the floor by a heavy robot: back on top.
        if (at.y < -0.05f && Mathf.Abs(at.x) < 13f && Mathf.Abs(at.z) < 13f && (Mathf.Abs(at.x) > 1.4f || Mathf.Abs(at.z - ArenaHazards.PitCenter.z) > 1.4f))
        {
            rb.position += Vector3.up * (0.12f - at.y);
            rb.linearVelocity = Vector3.zero;
            return;
        }
        // Wedged under a hull it would lift the robot off its wheels, so it slips out at the nearest side.
        List<RobotController> robots = RobotController.All;
        bool under = false;
        for (int i = 0; i < robots.Count; i++)
        {
            RobotController r = robots[i];
            Vector3 p = r.transform.InverseTransformPoint(at);
            float hx = r.config.bodyWidth * 0.5f, hz = r.config.bodyLength * 0.5f;
            if (Mathf.Abs(p.x) > hx || Mathf.Abs(p.z) > hz || Mathf.Abs(p.y) > 0.4f) continue;
            under = true;
            Vector3 local = hx - Mathf.Abs(p.x) < hz - Mathf.Abs(p.z) ? new Vector3(p.x < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, p.z < 0f ? -1f : 1f);
            Vector3 away = Vector3.ProjectOnPlane(r.transform.TransformDirection(local), Vector3.up).normalized;
            Vector3 want = Vector3.ProjectOnPlane(r.body.linearVelocity, Vector3.up) + away * 2.6f;
            want.y = rb.linearVelocity.y;
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, want, 0.35f);
        }
        // Stuck there for good: let it pass through until it is free.
        stuck = under ? stuck + Time.fixedDeltaTime : 0f;
        bool ghost = stuck > 0.5f;
        if (ghost != passing)
        {
            passing = ghost;
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.excludeLayers = ghost ? 1 << RobotController.RobotLayer : 0;
        }
    }
    private bool passing;
}

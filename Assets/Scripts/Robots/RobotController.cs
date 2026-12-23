using System.Collections.Generic;
using UnityEngine;

/// <summary>Drives a robot through its tyres (motor torque, slip and a friction limit per wheel) and runs its weapon.
/// Weapon hits use the energy stored in the spinning or swinging mass.</summary>
[RequireComponent(typeof(Rigidbody))]
public class RobotController : MonoBehaviour
{
    public float throttle;
    public float steer;
    public bool weaponHeld;
    public bool inputEnabled = true;
    public bool powerCut;
    public bool wallEscapeAssist;

    [HideInInspector] public RobotConfig config;
    [HideInInspector] public RobotHealth opponent;

    public const int WallLayer = 8;
    public const int WeaponLayer = 9;

    // Tyre and motor model.
    const float TyreGrip = 1.0f;          // peak friction, rubber on steel plate
    const float TyreSlideGrip = 0.78f;    // friction once the tyre is sliding fast
    const float SlipStiffness = 700f;     // N per m/s of slip
    const float WheelInertia = 0.9f;      // wheel plus geared motor rotor, kg m^2
    const float GyroScale = 0.35f;        // share of the real gyroscopic torque passed to the chassis
    const float RestCompression = 0.008f; // tyre squash under static load, m

    class Wheel
    {
        public Transform t;
        public bool left;
        public float omega;
        public bool grounded;
        public ArenaFX.SkidState skid = new ArenaFX.SkidState();
    }

    /// <summary>Weapons collide with arena walls only. Hits on robots are handled by the energy model below.</summary>
    public static void ConfigureWeaponLayers()
    {
        for (int i = 0; i < 32; i++)
        {
            if (i != WallLayer) Physics.IgnoreLayerCollision(WeaponLayer, i, true);
        }
    }

    public Rigidbody body { get; private set; }
    public float WeaponSpeedDeg { get; private set; }
    public bool WeaponHot { get; private set; }
    public int GroundedWheels { get; private set; }

    private Rigidbody weaponBody;
    private HingeJoint weaponJoint;
    private readonly List<Wheel> wheels = new List<Wheel>();
    private RobotHealth health;
    private float pulseTimer;
    private int pulsePhase; // 0 = idle, 1 = strike, 2 = return
    private bool strikeLanded;
    private float nextHitTime;
    private float pinnedTime;
    private Vector3 startPos;
    private Quaternion startRot;
    private float motorHeat;
    private float dustTimer;
    private float engineSmokeTimer;
    private float nextWeaponSpark;
    private float nextRamTime;
    private float nextScrapeTime;
    private float strandedTime;
    private static readonly Collider[] overlapBuffer = new Collider[24];
    private static readonly RaycastHit[] rayBuffer = new RaycastHit[8];

    /// <summary>Distance to the nearest arena wall and the direction that points back into the arena.</summary>
    public static float WallProximity(Vector3 pos, out Vector3 inward)
    {
        const float half = 13f;
        float min = half - Mathf.Abs(pos.x);
        float zDist = half - Mathf.Abs(pos.z);
        inward = Vector3.zero;
        Vector3 inX = new Vector3(-Mathf.Sign(pos.x), 0f, 0f);
        Vector3 inZ = new Vector3(0f, 0f, -Mathf.Sign(pos.z));
        if (min <= zDist)
        {
            inward = inX;
            if (zDist < 1.5f) inward += inZ;
        }
        else
        {
            inward = inZ;
            if (min < 1.5f) inward += inX;
            min = zDist;
        }
        inward.y = 0f;
        if (inward.sqrMagnitude > 0.001f) inward.Normalize();
        return min;
    }

    void Awake()
    {
        ConfigureWeaponLayers();
        config = GetComponent<RobotConfig>();
        body = GetComponent<Rigidbody>();
        health = GetComponent<RobotHealth>();
        if (config != null)
        {
            body.mass = config.mass;
            body.centerOfMass = config.centerOfMass;
        }
        body.maxAngularVelocity = 25f;
        body.solverIterations = 14;
        body.solverVelocityIterations = 4;

        Transform w = transform.Find("Weapon");
        if (w != null)
        {
            weaponBody = w.GetComponent<Rigidbody>();
            weaponJoint = w.GetComponent<HingeJoint>();
            weaponBody.maxAngularVelocity = 150f; // not stored in the prefab
            weaponBody.solverIterations = 14;
            weaponBody.solverVelocityIterations = 4;
            if (config.IsSpinnerType())
            {
                // Spinning weapons are balanced about their shaft.
                weaponBody.centerOfMass = Vector3.zero;
                weaponBody.inertiaTensor = Vector3.one * Mathf.Max(0.2f, config.weaponInertia);
                weaponBody.inertiaTensorRotation = Quaternion.identity;
            }
        }

        foreach (Transform t in transform)
        {
            if (t.name.StartsWith("Wheel_")) wheels.Add(new Wheel { t = t, left = t.localPosition.x < 0f });
        }
        startPos = transform.position;
        startRot = transform.rotation;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        bool dead = health != null && health.IsDead;
        UpdateDriving(dt, dead);
        if (dead)
        {
            StopWeapon();
            return;
        }
        UpdateWeapon(dt);
        ApplyGyro();
        CheckWeaponHit(dt);
        UpdateSelfRighting(dt);

        // Safety: if the robot falls out of the arena, put it back. (The pit eliminates robots above this depth.)
        if (transform.position.y < -7f)
        {
            body.position = startPos;
            body.rotation = startRot;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(startPos, startRot);
        }
    }

    bool Attached(Wheel w) { return w.t != null && w.t.parent == transform; }

    void UpdateDriving(float dt, bool dead)
    {
        bool active = inputEnabled && !powerCut && !dead;
        float power = health != null ? health.PowerFactor : 1f;
        float glitch = health != null ? health.DriveGlitchFactor : 1f;
        float engine = health != null ? health.EngineFactor : 1f;
        float heat = motorHeat > 0.7f ? Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(0.7f, 1f, motorHeat)) : 1f;
        float th = active ? Mathf.Clamp(throttle, -1f, 1f) * glitch : 0f;
        float st = active ? Mathf.Clamp(steer, -1f, 1f) * glitch : 0f;
        if (th < 0f) th *= 0.75f;

        // On its back the robot still drives if the tyres reach the floor; reverse the motors so the nose leads.
        bool inverted = transform.up.y < 0f;
        if (inverted) th = -th;

        float r = Mathf.Max(0.1f, config.wheelRadius);
        float topOmega = config.driveSpeed / r;
        float speedScale = Mathf.Lerp(0.55f, 1f, power) * engine;
        float turnSurface = config.turnSpeed * Mathf.Deg2Rad * config.bodyWidth * 0.9f; // m/s of tyre speed for the turn
        float stall = config.driveAccel * body.mass * 0.27f * r * power * engine * heat;

        float quarter = body.mass * 0.25f;
        float k = quarter * 9.81f / RestCompression;
        float damp = Mathf.Sqrt(k * quarter);
        Vector3 down = inverted ? transform.up : -transform.up;
        Vector3 axle = transform.right;

        GroundedWheels = 0;
        float maxSlip = 0f, strain = 0f;
        Vector3 slipPoint = transform.position;
        ArenaFX fx = ArenaFX.Instance;
        int n = 0;
        for (int i = 0; i < wheels.Count; i++)
        {
            Wheel w = wheels[i];
            if (!Attached(w)) continue;
            n++;
            // Closed-loop speed controller feeding a DC motor: torque falls as speed rises.
            float target = Mathf.Clamp((th * config.driveSpeed + (w.left ? st : -st) * turnSurface) / r * speedScale, -topOmega * 1.15f, topOmega * 1.15f);
            float err = target - w.omega;
            float avail;
            if (!active) avail = stall * 0.12f; // coasting against gearbox drag
            else
            {
                bool driving = err * w.omega > 0f;
                avail = stall * (driving ? Mathf.Clamp01(1f - 0.85f * Mathf.Abs(w.omega) / topOmega) : 1f);
            }
            float torque = Mathf.Clamp(err * WheelInertia * 0.6f / dt, -avail, avail);

            Vector3 centre = w.t.position;
            RaycastHit hit;
            w.grounded = GroundRay(centre, down, r + 0.004f, out hit) && Vector3.Dot(hit.normal, -down) > 0.35f;
            float fLong = 0f;
            if (w.grounded)
            {
                GroundedWheels++;
                Vector3 v = body.GetPointVelocity(hit.point);
                if (hit.rigidbody != null) v -= hit.rigidbody.GetPointVelocity(hit.point);
                float load = k * (r - hit.distance) - damp * Vector3.Dot(v, hit.normal);
                load = Mathf.Clamp(load, 0f, quarter * 9.81f * 7f);

                Vector3 roll = Vector3.Cross(axle, hit.normal).normalized;
                Vector3 side = Vector3.Cross(hit.normal, roll);
                float vLong = Vector3.Dot(v, roll), vLat = Vector3.Dot(v, side);
                Vector2 slip = new Vector2(w.omega * r - vLong, -vLat);
                float slipMag = slip.magnitude;
                Vector2 f = slip * SlipStiffness;
                float limit = load * Mathf.Lerp(TyreGrip, TyreSlideGrip, Mathf.InverseLerp(0.6f, 2.5f, slipMag));
                if (f.magnitude > limit) f = f.normalized * limit;
                fLong = f.x;
                Vector3 force = hit.normal * load + roll * f.x + side * f.y;
                body.AddForceAtPosition(force, hit.point, ForceMode.Force);
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic) hit.rigidbody.AddForceAtPosition(-force, hit.point, ForceMode.Force);

                if (slipMag > maxSlip) { maxSlip = slipMag; slipPoint = hit.point; }
                strain += Mathf.Abs(torque) / Mathf.Max(1f, stall) * (Mathf.Abs(vLong) < 0.6f ? 1f : 0f);
                if (fx != null) fx.Skid(w.skid, hit.point, hit.normal, side, r * 0.26f, hit.rigidbody == null ? Mathf.InverseLerp(0.7f, 3f, slipMag) * 0.32f : 0f);
            }
            else if (fx != null) fx.Skid(w.skid, centre, Vector3.up, axle, 0f, 0f);

            w.omega += (torque - fLong * r) / WheelInertia * dt;
            w.omega = Mathf.Clamp(w.omega, -topOmega * 1.6f, topOmega * 1.6f);
            w.t.Rotate(Vector3.right, w.omega * Mathf.Rad2Deg * dt, Space.Self);
        }

        // Motors heat up when they push hard without turning.
        bool straining = active && n > 0 && Mathf.Abs(throttle) > 0.3f && strain / n > 0.45f;
        motorHeat = Mathf.Clamp01(motorHeat + (straining ? 0.22f : -0.18f) * dt);

        // Light help for a player pinned flat against a wall.
        if (wallEscapeAssist && active && (Mathf.Abs(throttle) > 0.2f || Mathf.Abs(steer) > 0.2f))
        {
            Vector3 inward;
            float wall = WallProximity(transform.position, out inward);
            if (wall < 1.6f && Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude < 0.8f) pinnedTime += dt;
            else pinnedTime = 0f;
            if (pinnedTime > 0.4f) body.AddForce(inward * body.mass * 5f, ForceMode.Force);
        }
        else pinnedTime = 0f;

        if (fx == null || dead) return;
        if (maxSlip > 1.8f)
        {
            dustTimer -= dt;
            if (dustTimer <= 0f)
            {
                dustTimer = 0.07f;
                fx.Dust(slipPoint, -transform.forward * Mathf.Sign(throttle + 0.01f) + transform.right * Random.Range(-0.5f, 0.5f), Mathf.Clamp01(maxSlip / 5f));
            }
        }
        if (motorHeat > 0.5f)
        {
            engineSmokeTimer -= dt;
            if (engineSmokeTimer <= 0f)
            {
                engineSmokeTimer = Mathf.Lerp(0.4f, 0.12f, Mathf.InverseLerp(0.5f, 1f, motorHeat));
                fx.SmokePuff(transform.position + transform.up * 0.25f - transform.forward * 0.35f);
            }
        }
    }

    /// <summary>Nearest surface under a wheel, ignoring this robot, weapons and light debris.</summary>
    bool GroundRay(Vector3 origin, Vector3 dir, float length, out RaycastHit best)
    {
        best = default(RaycastHit);
        int count = Physics.RaycastNonAlloc(origin, dir, rayBuffer, length, ~(1 << WeaponLayer), QueryTriggerInteraction.Ignore);
        float d = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Rigidbody rb = rayBuffer[i].rigidbody;
            if (rb == body || (rb != null && !rb.isKinematic && rb.mass < 30f)) continue;
            if (rayBuffer[i].distance < d) { d = rayBuffer[i].distance; best = rayBuffer[i]; }
        }
        return d < float.MaxValue;
    }

    /// <summary>A spinning weapon resists being tilted: hard turns lift the side of the robot.</summary>
    void ApplyGyro()
    {
        if (weaponBody == null || !config.IsSpinnerType()) return;
        Vector3 axis = weaponBody.transform.TransformDirection(weaponJoint.axis);
        Vector3 spin = axis * Vector3.Dot(weaponBody.angularVelocity - body.angularVelocity, axis) * config.weaponInertia;
        Vector3 torque = -Vector3.Cross(body.angularVelocity, spin) * GyroScale;
        body.AddTorque(Vector3.ClampMagnitude(torque, body.mass * 4f), ForceMode.Force);
    }

    /// <summary>Self-righting arm: a robot stuck on its back or side for a while flicks itself over.</summary>
    void UpdateSelfRighting(float dt)
    {
        float up = transform.up.y;
        bool upset = up < 0.45f && inputEnabled && !powerCut;
        bool still = body.linearVelocity.magnitude < 2.5f && body.angularVelocity.magnitude < 3f;
        if (!upset) { strandedTime = 0f; return; }
        if (!still) return;
        strandedTime += dt;
        if (strandedTime < 1.6f) return;
        strandedTime = 0f;
        float lift = Mathf.Lerp(3.4f, 2.6f, Mathf.InverseLerp(-1f, 0.45f, up));
        float airTime = 2f * lift / 9.81f;
        Vector3 fwd = transform.forward;
        float roll = Vector3.SignedAngle(transform.up, Vector3.up, fwd) * Mathf.Deg2Rad;
        Vector3 axis = fwd;
        if (Mathf.Abs(fwd.y) > 0.8f)
        {
            // Standing on its nose or tail: tip back onto the wheels instead.
            axis = Vector3.Cross(transform.up, Vector3.up).normalized;
            roll = Vector3.Angle(transform.up, Vector3.up) * Mathf.Deg2Rad;
        }
        body.linearVelocity += Vector3.up * lift;
        body.angularVelocity = axis * (roll / airTime * 1.1f);
        // The weapon has to move with the chassis, or its weight drags the nose back down.
        if (weaponBody != null)
        {
            weaponBody.linearVelocity = body.GetPointVelocity(weaponBody.worldCenterOfMass);
            weaponBody.angularVelocity = body.angularVelocity;
        }
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Dust(transform.position, transform.right, 1f);
    }

    /// <summary>Ramming: a fast collision between robots hurts them both. A fast hit into a wall or the floor hurts the robot.</summary>
    void OnCollisionEnter(Collision collision)
    {
        if (health == null || health.IsDead || Time.time < nextRamTime || collision.contactCount == 0) return;
        ContactPoint cp = collision.GetContact(0);
        // Only the closing speed along the contact normal does damage; glancing blows slide off.
        float rel = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, cp.normal));
        if (rel < 2.2f) return;
        Vector3 hitDir = Vector3.ProjectOnPlane(-cp.normal, Vector3.up);
        if (hitDir.sqrMagnitude < 0.001f) hitDir = -transform.forward;
        hitDir.Normalize();

        RobotHealth other = collision.collider != null ? collision.collider.GetComponentInParent<RobotHealth>() : null;
        if (other != null && other != health)
        {
            if (other.IsDead) return;
            nextRamTime = Time.time + 0.35f;
            Rigidbody orb = other.GetComponent<Rigidbody>();
            float theirMass = orb != null ? orb.mass : body.mass;
            // Impact energy in kJ, shared between the two robots.
            float energy = 0.5f * body.mass * theirMass / (body.mass + theirMass) * rel * rel / 1000f;
            float dmg = Mathf.Min(1.5f + energy * 9f, 18f) * Mathf.Clamp(body.mass / (body.mass + theirMass) * 2f, 0.6f, 1.4f);
            other.TakeDamage(dmg, cp.point, hitDir, 0f, false, false);
            ArenaCamera.Shake(rel * 0.02f);
        }
        else if (other == null && collision.rigidbody == null && rel > 4f)
        {
            nextRamTime = Time.time + 0.4f;
            float energy = 0.5f * body.mass * rel * rel / 1000f;
            health.TakeDamage(Mathf.Min(energy * 4.5f, 14f), cp.point, cp.normal, 0f, false, false);
            ArenaCamera.Shake(rel * 0.02f);
        }
    }

    /// <summary>Bare hull dragging along the floor or a wall throws sparks.</summary>
    void OnCollisionStay(Collision collision)
    {
        if (Time.time < nextScrapeTime || collision.contactCount == 0 || collision.rigidbody != null) return;
        ContactPoint cp = collision.GetContact(0);
        if (cp.thisCollider is MeshCollider) return; // tyre
        Vector3 v = Vector3.ProjectOnPlane(body.GetPointVelocity(cp.point), cp.normal);
        if (v.magnitude < 1.6f) return;
        nextScrapeTime = Time.time + 0.06f;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Scrape(cp.point, (-v.normalized + cp.normal * 0.4f).normalized, Mathf.Clamp01(v.magnitude / 6f));
    }

    /// <summary>Sparks fly where a spinning weapon grinds on an arena wall.</summary>
    void CheckWeaponWall()
    {
        Vector3 pos = weaponBody.worldCenterOfMass;
        int count = Physics.OverlapSphereNonAlloc(pos, config.weaponRadius + 0.04f, overlapBuffer, 1 << WallLayer, QueryTriggerInteraction.Ignore);
        if (count <= 0) return;
        nextWeaponSpark = Time.time + 0.06f;
        Vector3 p = overlapBuffer[0].ClosestPoint(pos);
        Vector3 vel = Vector3.Cross(weaponBody.angularVelocity, p - pos);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(p, (vel.normalized + (pos - p).normalized * 0.4f).normalized, 1.2f);
    }

    void UpdateWeapon(float dt)
    {
        if (weaponBody == null || weaponJoint == null)
        {
            WeaponHot = false;
            WeaponSpeedDeg = 0f;
            return;
        }

        WeaponSpeedDeg = (weaponBody.angularVelocity - body.angularVelocity).magnitude * Mathf.Rad2Deg;
        float weaponGlitch = health != null ? health.WeaponGlitchFactor : 1f;
        bool held = inputEnabled && !powerCut && weaponHeld && weaponGlitch > 0.5f;
        float power = (health != null ? health.PowerFactor : 1f) * Mathf.Lerp(1f, weaponGlitch, 0.5f);
        JointMotor motor = weaponJoint.motor;

        if (config.IsSpinnerType())
        {
            weaponJoint.useMotor = true;
            motor.freeSpin = !held;
            if (held)
            {
                // Motor torque drops towards top speed, so the last few thousand rpm take longest.
                float ratio = Mathf.Clamp01(WeaponSpeedDeg / Mathf.Max(1f, config.weaponSpinSpeed));
                motor.force = config.weaponTorque * Mathf.Lerp(0.17f, 0.05f, ratio) * Mathf.Max(0.3f, power);
                motor.targetVelocity = config.weaponSpinSpeed * Mathf.Lerp(0.55f, 1f, power);
            }
            else
            {
                motor.force = config.weaponTorque * 0.008f; // bearing drag
                motor.targetVelocity = 0f;
                motor.freeSpin = false;
            }
            weaponJoint.motor = motor;
            WeaponHot = WeaponSpeedDeg > Mathf.Max(150f, Mathf.Abs(config.weaponSpinSpeed) * 0.22f);
            if (WeaponHot && Time.time >= nextWeaponSpark) CheckWeaponWall();
            return;
        }

        // Pulse weapon: hammer, crusher or flipper. Repeats while the button is held.
        if (held && pulsePhase == 0)
        {
            pulsePhase = 1;
            strikeLanded = false;
            pulseTimer = Mathf.Max(0.05f, config.attackTime);
        }
        if (pulsePhase == 1)
        {
            pulseTimer -= dt;
            motor.targetVelocity = config.weaponSpinSpeed * Mathf.Lerp(0.55f, 1f, power);
            motor.force = config.weaponTorque * Mathf.Max(0.3f, power);
            WeaponHot = true;
            if (pulseTimer <= 0f)
            {
                pulsePhase = 2;
                pulseTimer = Mathf.Max(0.05f, config.returnTime);
            }
        }
        else if (pulsePhase == 2)
        {
            pulseTimer -= dt;
            motor.targetVelocity = -config.weaponSpinSpeed * 0.45f;
            motor.force = config.weaponTorque * 0.4f;
            WeaponHot = false;
            if (pulseTimer <= 0f) pulsePhase = 0;
        }
        else
        {
            // Idle: hold the arm against gravity.
            WeaponHot = false;
            motor.targetVelocity = 0f;
            motor.force = config.weaponTorque * 2.5f;
        }
        weaponJoint.useMotor = true;
        weaponJoint.motor = motor;
    }

    void CheckWeaponHit(float dt)
    {
        if (!WeaponHot || weaponBody == null || opponent == null || opponent.IsDead) return;
        if (config.IsSpinnerType()) CheckSpinnerHit();
        else CheckPulseHit(dt);
    }

    void CheckSpinnerHit()
    {
        if (Time.time < nextHitTime) return;
        Vector3 hub = weaponBody.position;
        Vector3 axis = weaponBody.transform.TransformDirection(weaponJoint.axis).normalized;
        float reach = config.weaponRadius;
        float halfWidth = config.weaponType == WeaponType.Drum ? config.bodyWidth * 0.5f : 0.09f;
        int count = Physics.OverlapSphereNonAlloc(hub, Mathf.Max(reach, halfWidth) + 0.05f, overlapBuffer, ~(1 << WeaponLayer), QueryTriggerInteraction.Ignore);
        Vector3 bestPoint = Vector3.zero;
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col.GetComponentInParent<RobotHealth>() != opponent) continue;
            Vector3 p = col.ClosestPoint(hub);
            Vector3 d = p - hub;
            float along = Vector3.Dot(d, axis);
            float radial = (d - axis * along).magnitude;
            if (Mathf.Abs(along) > halfWidth || radial > reach + 0.03f) continue;
            if (radial < best) { best = radial; bestPoint = p; }
        }
        if (best == float.MaxValue) return;
        nextHitTime = Time.time + 0.14f;

        // The tooth strikes at the tip of the weapon.
        Vector3 radialDir = Vector3.ProjectOnPlane(bestPoint - hub, axis);
        radialDir = radialDir.sqrMagnitude > 1e-4f ? radialDir.normalized : transform.forward;
        float omega = Vector3.Dot(weaponBody.angularVelocity - body.angularVelocity, axis);
        Vector3 tip = Vector3.Cross(axis * omega, radialDir * reach);
        float tipSpeed = tip.magnitude;
        Rigidbody vb = opponent.GetComponent<Rigidbody>();
        float inertia = Mathf.Max(0.2f, config.weaponInertia);
        float effective = inertia / (reach * reach);
        // Impulse of a partly elastic impact between the weapon's rim mass and the victim.
        float impulse = Mathf.Min(1.15f * tipSpeed / (1f / effective + 1f / vb.mass), 800f);
        float ratio = Mathf.Clamp(Mathf.Abs(omega) * Mathf.Rad2Deg / Mathf.Max(1f, config.weaponSpinSpeed), 0f, 1.1f);

        Vector3 dir = (tip.normalized + radialDir * 0.35f + Vector3.up * 0.12f).normalized;
        vb.AddForceAtPosition(dir * impulse, bestPoint, ForceMode.Impulse);
        // The attacker takes the kick through its weapon shaft.
        body.AddForceAtPosition(-dir * impulse * 0.55f, hub, ForceMode.Impulse);
        float left = Mathf.Max(Mathf.Abs(omega) * 0.25f, Mathf.Abs(omega) - impulse * reach / inertia);
        weaponBody.angularVelocity = body.angularVelocity + axis * (Mathf.Sign(omega) * left);

        float damage = config.weaponDamage * 1.3f * ratio * ratio;
        opponent.TakeDamage(Mathf.Max(1f, damage), bestPoint, dir, 0f, false, false);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(bestPoint, tip.normalized, 1f + 2.2f * ratio);
        ArenaCamera.Shake(0.06f + 0.22f * ratio);
    }

    void CheckPulseHit(float dt)
    {
        Vector3 hitPos = weaponBody.transform.TransformPoint(config.weaponReach);
        int count = Physics.OverlapSphereNonAlloc(hitPos, config.weaponRadius, overlapBuffer, ~(1 << WeaponLayer), QueryTriggerInteraction.Ignore);
        Collider found = null;
        for (int i = 0; i < count && found == null; i++)
        {
            if (overlapBuffer[i].GetComponentInParent<RobotHealth>() == opponent) found = overlapBuffer[i];
        }
        if (found == null) return;
        Vector3 point = found.ClosestPoint(hitPos);
        Rigidbody vb = opponent.GetComponent<Rigidbody>();

        if (config.weaponType == WeaponType.Crusher)
        {
            // While the jaw is closed the two robots are locked together.
            Vector3 dv = body.GetPointVelocity(point) - vb.GetPointVelocity(point);
            Vector3 f = Vector3.ClampMagnitude(dv * vb.mass * 8f, 1800f);
            vb.AddForceAtPosition(f, point, ForceMode.Force);
            body.AddForceAtPosition(-f, point, ForceMode.Force);
        }
        if (strikeLanded) return;
        float power = health != null ? health.PowerFactor : 1f;
        switch (config.weaponType)
        {
            case WeaponType.Flipper:
            {
                strikeLanded = true;
                // Gas ram throws from the near edge, so the victim rises and rolls over.
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                Vector3 j = (Vector3.up * 4.7f + fwd * 1.5f) * (Mathf.Min(vb.mass, 170f) * Mathf.Lerp(0.6f, 1f, power));
                Vector3 at = Vector3.Lerp(vb.worldCenterOfMass, point, 0.45f);
                vb.AddForceAtPosition(j, at, ForceMode.Impulse);
                body.AddForceAtPosition(-j * 0.3f, weaponBody.position, ForceMode.Impulse);
                opponent.TakeDamage(config.weaponDamage * 0.8f, point, Vector3.up, 0f, false, false);
                ArenaCamera.Shake(0.14f);
                break;
            }
            case WeaponType.Hammer:
            {
                Vector3 tip = weaponBody.GetPointVelocity(hitPos) - body.GetPointVelocity(hitPos);
                if (tip.magnitude < 3f) return; // still winding up
                strikeLanded = true;
                float ratio = Mathf.Clamp(tip.magnitude / Mathf.Max(1f, config.weaponSpinSpeed * Mathf.Deg2Rad * 0.92f), 0.3f, 1.1f);
                vb.AddForceAtPosition(tip * weaponBody.mass * 1.4f, point, ForceMode.Impulse);
                opponent.TakeDamage(config.weaponDamage * 0.92f * ratio, point, tip.normalized, 0f, false, false);
                ArenaCamera.Shake(0.2f * ratio);
                break;
            }
            default:
            {
                strikeLanded = true;
                opponent.TakeDamage(config.weaponDamage * 0.66f * Mathf.Lerp(0.5f, 1f, power), point, -weaponBody.transform.up, 0f, false, false);
                ArenaCamera.Shake(0.08f);
                break;
            }
        }
    }

    void StopWeapon()
    {
        WeaponHot = false;
        if (weaponJoint == null) return;
        JointMotor motor = weaponJoint.motor;
        motor.targetVelocity = 0f;
        motor.force = config != null && config.IsSpinnerType() ? config.weaponTorque * 0.02f : 8f;
        weaponJoint.motor = motor;
    }
}

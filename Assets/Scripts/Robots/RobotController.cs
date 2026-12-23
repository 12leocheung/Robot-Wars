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

    public const int WallLayer = 8;
    public const int WeaponLayer = 9;
    public const int RobotLayer = 10;
    public const int DebrisLayer = 11;
    /// <summary>Floor, walls, posts and other solid arena structure.</summary>
    public const int SolidMask = (1 << 0) | (1 << WallLayer);
    const int HitMask = SolidMask | (1 << RobotLayer);

    // Tyre and motor model.
    const float TyreGrip = 1.0f;          // peak friction, rubber on steel plate
    const float TyreSlideGrip = 0.78f;    // friction once the tyre is sliding fast
    const float SlipStiffness = 700f;     // N per m/s of slip
    const float WheelInertia = 0.9f;      // wheel plus geared motor rotor, kg m^2
    const float GyroScale = 0.15f;        // share of the real gyroscopic torque passed to the chassis
    const float RestCompression = 0.008f; // tyre squash under static load, m

    class Wheel
    {
        public Transform t;
        public bool left;
        public float omega;
        public bool grounded;
        public ArenaFX.SkidState skid = new ArenaFX.SkidState();
    }

    /// <summary>Every robot controller in the arena.</summary>
    public static readonly List<RobotController> All = new List<RobotController>();
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    /// <summary>Weapons are stopped by the floor, walls, posts and other robots. Loose parts never jam a robot.</summary>
    public static void ConfigureWeaponLayers()
    {
        for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(WeaponLayer, i, i == WeaponLayer || i == DebrisLayer);
        Physics.IgnoreLayerCollision(RobotLayer, DebrisLayer, true);
    }

    static void SetLayer(Transform t, int layer)
    {
        if (t.name == "Weapon") return;
        t.gameObject.layer = layer;
        foreach (Transform c in t) SetLayer(c, layer);
    }

    public Rigidbody body { get; private set; }
    public float WeaponSpeedDeg { get; private set; }
    public bool WeaponHot { get; private set; }
    public int GroundedWheels { get; private set; }
    /// <summary>Turning speed in degrees per second. Kept in a range that every driver can handle.</summary>
    public float TurnRate { get { return Mathf.Lerp(135f, 185f, Mathf.InverseLerp(70f, 220f, config.turnSpeed)); } }
    /// <summary>The robot is on its back or side and cannot drive away.</summary>
    public bool NeedsRighting { get; private set; }
    /// <summary>Arms and vertical discs can push the robot back over. Bars and drums run upside down instead.</summary>
    public bool CanSelfRight { get { return config.weaponType != WeaponType.HorizontalBar && config.weaponType != WeaponType.Drum; } }
    /// <summary>The crusher has its beak in another robot.</summary>
    public bool Gripping { get { return gripped != null; } }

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
    private float nextWallHit;
    private float jammed;
    private IHittable gripped;
    private Vector3 gripLocal;
    private float gripTime, gripTick, gripRest;
    private float rightEffort, rightTime, rightRest;
    private float weaponHalfWidth;
    private float nextRamTime;
    private float nextScrapeTime;
    private static readonly Collider[] overlapBuffer = new Collider[48];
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
        SetLayer(transform, RobotLayer);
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
            MakeWeaponSolid(w);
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

    /// <summary>A spinning weapon is as solid as the space it sweeps, so it gets a smooth disc collider: it rubs along what it
    /// touches instead of catching its corners. The energy model below handles the actual blow.</summary>
    void MakeWeaponSolid(Transform w)
    {
        PhysicsMaterial slick = new PhysicsMaterial("WeaponSlick") { dynamicFriction = 0.02f, staticFriction = 0.02f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
        BoxCollider box = w.GetComponentInChildren<BoxCollider>();
        if (box == null) return;
        box.sharedMaterial = slick;
        if (!config.IsSpinnerType())
        {
            weaponHalfWidth = 0.1f;
            weaponBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // a fast hammer must not skip through a wall
            // The crusher's beak goes into the other robot, so only the arena stops it.
            if (config.weaponType == WeaponType.Crusher) box.excludeLayers = 1 << RobotLayer;
            if (config.weaponType == WeaponType.Flipper)
            {
                // Rests just clear of the floor and never swings down through it.
                JointLimits l = weaponJoint.limits;
                l.max = 0f;
                weaponJoint.limits = l;
                box.size = new Vector3(box.size.x, 0.02f, box.size.z * 0.9f);
                box.center += new Vector3(0f, 0.006f, -0.03f);
            }
            return;
        }
        bool flat = config.weaponType == WeaponType.HorizontalBar;
        weaponHalfWidth = (flat ? box.size.y : box.size.x) * 0.5f;
        const int n = 28;
        // Low discs and drums clear the floor by two centimetres; leave room for the nose dipping on its tyres.
        float sweep = config.weaponRadius * (flat ? 1f : 0.96f);
        Vector3[] v = new Vector3[n * 2];
        int[] t = new int[n * 6 + (n - 2) * 6];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n, x = Mathf.Cos(a) * sweep, y = Mathf.Sin(a) * sweep;
            v[i] = flat ? new Vector3(x, weaponHalfWidth, y) : new Vector3(weaponHalfWidth, x, y);
            v[i + n] = flat ? new Vector3(x, -weaponHalfWidth, y) : new Vector3(-weaponHalfWidth, x, y);
        }
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            t[k++] = i; t[k++] = j; t[k++] = i + n; t[k++] = j; t[k++] = j + n; t[k++] = i + n;
        }
        for (int i = 1; i < n - 1; i++)
        {
            t[k++] = 0; t[k++] = i; t[k++] = i + 1; t[k++] = n; t[k++] = n + i + 1; t[k++] = n + i;
        }
        GameObject go = box.gameObject;
        MeshCollider mc = go.AddComponent<MeshCollider>();
        sweepMesh = new Mesh { name = "WeaponSweep", vertices = v, triangles = t };
        mc.sharedMesh = sweepMesh;
        mc.convex = true;
        mc.sharedMaterial = slick;
        box.enabled = false;
    }

    private Mesh sweepMesh;
    void OnDestroy() { if (sweepMesh != null) Destroy(sweepMesh); }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        bool dead = health != null && health.IsDead;
        // Blows that land together must not throw a robot out of the arena.
        Vector3 vel = body.linearVelocity;
        if (vel.y > 6.2f) body.linearVelocity = new Vector3(vel.x, 6.2f, vel.z);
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
        float turnSurface = TurnRate * Mathf.Deg2Rad * config.bodyWidth * 0.9f; // m/s of tyre speed for the turn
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

        // Skid steering scrubs the tyres sideways, which used to leave long and nose-heavy robots unable to turn.
        // A yaw-rate controller (like the gyro in a real radio control kit) makes them all answer the stick alike.
        if (active && GroundedWheels >= 2)
        {
            Vector3 up = inverted ? -transform.up : transform.up;
            float speedShare = Mathf.Clamp01(body.linearVelocity.magnitude / config.driveSpeed);
            float want = st * TurnRate * Mathf.Deg2Rad * Mathf.Lerp(1f, 0.75f, speedShare) * Mathf.Lerp(0.6f, 1f, power) * Mathf.Lerp(0.6f, 1f, engine);
            float yaw = Vector3.Dot(body.angularVelocity, up);
            float arm = weaponBody != null ? transform.InverseTransformPoint(weaponBody.worldCenterOfMass).z : 0f;
            float inertia = body.inertiaTensor.y + (weaponBody != null ? weaponBody.mass * arm * arm : 0f);
            float limit = (inertia * 16f + body.mass * 4.5f) * power * GroundedWheels / Mathf.Max(1, n);
            body.AddTorque(up * Mathf.Clamp((want - yaw) * inertia * (Mathf.Abs(st) > 0.05f ? 22f : 9f), -limit, limit), ForceMode.Force);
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
        int count = Physics.RaycastNonAlloc(origin, dir, rayBuffer, length, HitMask, QueryTriggerInteraction.Ignore);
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

    /// <summary>Self-righting works like the real thing: the driver fires the weapon, which levers the robot over on its edge.
    /// A robot on its side can also be rocked with the steering. Nothing happens on its own.</summary>
    void UpdateSelfRighting(float dt)
    {
        float up = transform.up.y;
        bool drives = GroundedWheels >= 2 && Mathf.Abs(up) > 0.5f;
        if (up > 0.55f || body.linearVelocity.magnitude > 4f)
        {
            NeedsRighting = false;
            rightEffort = rightTime = 0f;
            return;
        }
        NeedsRighting = !drives;
        if (rightRest > 0f) { rightRest -= dt; rightEffort = 0f; return; }
        bool onSide = up > -0.55f;
        bool rocking = onSide && (Mathf.Abs(steer) > 0.3f || Mathf.Abs(throttle) > 0.3f);
        bool levering = CanSelfRight && weaponHeld;
        if (!inputEnabled || powerCut || !(rocking || levering)) { rightEffort = 0f; return; }

        // The gas or hydraulic pressure builds up, and it runs out if the robot does not go over.
        rightEffort = Mathf.MoveTowards(rightEffort, 1f, dt / 0.45f);
        rightTime += dt;
        if (rightTime > 2.6f) { rightTime = 0f; rightRest = 1.2f; return; }

        Vector3 fwd = transform.forward;
        Vector3 axis = fwd;
        float side = Mathf.Sign(Vector3.SignedAngle(transform.up, Vector3.up, fwd));
        float lever = config.bodyWidth * 0.5f + 0.25f;
        if (Mathf.Abs(fwd.y) > 0.7f)
        {
            axis = Vector3.Cross(transform.up, Vector3.up).normalized; // standing on its nose or tail
            side = 1f;
            lever = config.bodyLength * 0.5f + 0.2f;
        }
        float mass = body.mass + (weaponBody != null ? weaponBody.mass : 0f);
        float rate = Vector3.Dot(body.angularVelocity, axis) * side;
        float torque = Mathf.Clamp01((2.6f - rate) / 1.2f) * mass * 9.81f * lever * 1.55f * rightEffort * Mathf.Lerp(0.8f, 1f, health != null ? health.PowerFactor : 1f);
        body.AddTorque(axis * side * torque, ForceMode.Force);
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
            float dmg = Mathf.Min(energy * 2.2f, 5f) * Mathf.Clamp(body.mass / (body.mass + theirMass) * 2f, 0.6f, 1.4f);
            other.TakeDamage(dmg, cp.point, hitDir, HitKind.Blunt, health);
            ArenaCamera.Shake(rel * 0.012f);
        }
        else if (other == null && collision.rigidbody == null && rel > 4f)
        {
            nextRamTime = Time.time + 0.4f;
            float energy = 0.5f * body.mass * rel * rel / 1000f;
            health.TakeDamage(Mathf.Min(energy * 1.2f, 4.5f), cp.point, cp.normal, HitKind.Blunt, null);
            ArenaCamera.Shake(rel * 0.012f);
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
        nextScrapeTime = Time.time + 0.16f;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Scrape(cp.point, (-v.normalized + cp.normal * 0.4f).normalized, Mathf.Clamp01(v.magnitude / 6f));
    }

    /// <summary>Finds where a collider meets the space swept by the spinning weapon.</summary>
    bool TouchesSweep(Collider col, Vector3 hub, Vector3 axis, float reach, out Vector3 point)
    {
        point = hub;
        MeshCollider mc = col as MeshCollider;
        if (mc != null && !mc.convex) return false;
        Vector3 p = col.ClosestPoint(hub);
        // Look again from inside the weapon's own slice, so wide targets are not missed.
        Vector3 d = p - hub;
        float along = Vector3.Dot(d, axis);
        p = col.ClosestPoint(hub + (d - axis * along) + axis * Mathf.Clamp(along, -weaponHalfWidth, weaponHalfWidth));
        d = p - hub;
        along = Vector3.Dot(d, axis);
        if (Mathf.Abs(along) > weaponHalfWidth + 0.025f || (d - axis * along).magnitude > reach) return false;
        point = p;
        return true;
    }

    /// <summary>Everything a spinning weapon touches takes energy out of it: a blow first, then it grinds down and jams.</summary>
    void CheckSpinner(float dt)
    {
        jammed = Mathf.Max(0f, jammed - dt);
        Vector3 hub = weaponBody.position;
        Vector3 axis = weaponBody.transform.TransformDirection(weaponJoint.axis).normalized;
        float omega = Vector3.Dot(weaponBody.angularVelocity - body.angularVelocity, axis);
        if (Mathf.Abs(omega) < 1f) return;
        float reach = config.weaponRadius;
        int count = Physics.OverlapSphereNonAlloc(hub, Mathf.Max(reach, weaponHalfWidth) + 0.06f, overlapBuffer, HitMask, QueryTriggerInteraction.Ignore);
        IHittable target = null;
        Vector3 at = Vector3.zero, solidAt = Vector3.zero;
        float best = float.MaxValue;
        bool solid = false;
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col.attachedRigidbody == body) continue;
            IHittable h = col.GetComponentInParent<IHittable>();
            Vector3 p;
            if (!TouchesSweep(col, hub, axis, h != null ? reach + 0.05f : (config.weaponType == WeaponType.HorizontalBar ? reach + 0.015f : reach * 0.96f + 0.004f), out p)) continue;
            if (h == null) { solid = true; solidAt = p; continue; }
            float dist = (p - hub).sqrMagnitude;
            if (dist < best) { best = dist; target = h; at = p; }
        }
        if (target == null && !solid) return;

        // Metal pressed against metal brakes the weapon until it all but stops.
        jammed = 0.12f;
        float keep = Mathf.Exp(-5f * dt);
        if (target != null)
        {
            if (WeaponHot && Time.time >= nextHitTime) keep *= SpinnerBlow(target, at, hub, axis, omega);
        }
        else if (WeaponHot && Time.time >= nextWallHit)
        {
            nextWallHit = Time.time + 0.3f;
            Vector3 radial = Vector3.ProjectOnPlane(solidAt - hub, axis).normalized;
            float ratio = SpinRatio(omega);
            body.AddForceAtPosition(-radial * Mathf.Min(body.mass, 150f) * 1.6f * ratio, hub, ForceMode.Impulse);
            keep *= 0.55f;
            ArenaFX fx = ArenaFX.Instance;
            if (fx != null) fx.Sparks(solidAt, (Vector3.Cross(axis * omega, radial).normalized - radial * 0.4f).normalized, 0.3f + ratio * 0.7f);
            ArenaCamera.Shake(0.08f * ratio);
        }
        weaponBody.angularVelocity = body.angularVelocity + axis * (omega * keep);
    }

    float SpinRatio(float omega) { return Mathf.Clamp(Mathf.Abs(omega) * Mathf.Rad2Deg / Mathf.Max(1f, config.weaponSpinSpeed), 0f, 1.1f); }

    /// <summary>One tooth strike. How deep the tooth bites depends on the closing speed, and the damage is the share of the
    /// weapon's stored energy that goes into the target. Returns the share of the spin speed that is left.</summary>
    float SpinnerBlow(IHittable target, Vector3 at, Vector3 hub, Vector3 axis, float omega)
    {
        nextHitTime = Time.time + 0.22f;
        Vector3 radial = Vector3.ProjectOnPlane(at - hub, axis);
        radial = radial.sqrMagnitude > 1e-4f ? radial.normalized : transform.forward;
        Rigidbody vb = target.Body;
        float reach = config.weaponRadius;
        Vector3 tip = Vector3.Cross(axis * omega, radial * reach);

        // Two teeth: the target moves in by closing speed x half a turn before the next one arrives.
        float closing = Mathf.Max(0f, Vector3.Dot(body.GetPointVelocity(hub) - vb.GetPointVelocity(at), radial));
        float bite = closing * Mathf.PI / Mathf.Max(5f, Mathf.Abs(omega));
        float share = Mathf.Lerp(0.3f, 0.92f, Mathf.Clamp01(bite / 0.12f)) * Random.Range(0.85f, 1f);
        float ratio = SpinRatio(omega);

        float inertia = Mathf.Max(0.2f, config.weaponInertia);
        float effective = inertia / (reach * reach);
        float impulse = Mathf.Min(1.15f * tip.magnitude / (1f / effective + 1f / vb.mass), 720f) * Mathf.Sqrt(share);
        Vector3 dir = (tip.normalized + radial * 0.35f + Vector3.up * 0.12f).normalized;
        if (!vb.isKinematic) vb.AddForceAtPosition(dir * impulse, at, ForceMode.Impulse);
        // The attacker takes the kick through its weapon shaft.
        body.AddForceAtPosition(-dir * impulse * 0.5f, hub, ForceMode.Impulse);

        target.TakeDamage(config.weaponDamage * SpinnerDamage * ratio * ratio * share, at, dir, HitKind.Cut, health);
        ArenaCamera.Shake((0.04f + 0.18f * ratio) * share);
        // Never keeps more than a third of its speed after biting properly, so it has to spin up again.
        return Mathf.Lerp(0.75f, 0.2f, Mathf.InverseLerp(0.3f, 0.92f, share));
    }

    // Share of the weapon rating (see RobotFactory) that a perfect hit takes off the target's health.
    const float SpinnerDamage = 0.5f;
    const float HammerDamage = 0.27f;
    const float FlipperDamage = 0.32f;
    const float CrusherDamage = 0.065f;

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
            if (held && jammed <= 0f)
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
            return;
        }

        // Pulse weapon: hammer, crusher or flipper. Repeats while the button is held.
        if (gripRest > 0f) gripRest -= dt;
        if (held && pulsePhase == 0 && gripRest <= 0f)
        {
            pulsePhase = 1;
            strikeLanded = false;
            pulseTimer = Mathf.Max(0.05f, config.attackTime);
        }
        if (pulsePhase == 1 && gripped != null)
        {
            // Beak in the other robot: keep squeezing for as long as the button is held.
            WeaponHot = true;
            motor.targetVelocity = 9f;
            motor.force = config.weaponTorque * Mathf.Max(0.3f, power);
            if (!UpdateGrip(dt, held, power)) { pulsePhase = 2; pulseTimer = Mathf.Max(0.05f, config.returnTime); }
        }
        else if (pulsePhase == 1)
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
        if (weaponBody == null) return;
        if (config.IsSpinnerType()) CheckSpinner(dt);
        else if (WeaponHot && !strikeLanded) CheckPulseHit();
    }

    void CheckPulseHit()
    {
        Vector3 hitPos = weaponBody.transform.TransformPoint(config.weaponReach);
        int count = Physics.OverlapSphereNonAlloc(hitPos, config.weaponType == WeaponType.Flipper ? config.weaponRadius : config.weaponRadius * 0.7f, overlapBuffer, HitMask, QueryTriggerInteraction.Ignore);
        IHittable target = null;
        Vector3 point = hitPos;
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col.attachedRigidbody == body) continue;
            IHittable h = col.GetComponentInParent<IHittable>();
            if (h == null || h.IsDead) continue;
            Vector3 p = col.ClosestPoint(hitPos);
            float d = (p - hitPos).sqrMagnitude;
            if (d < best) { best = d; target = h; point = p; }
        }
        if (target == null) return;
        Rigidbody vb = target.Body;
        float power = health != null ? health.PowerFactor : 1f;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        switch (config.weaponType)
        {
            case WeaponType.Flipper:
            {
                if (transform.up.y < 0.3f) return; // levering itself over
                strikeLanded = true;
                // Gas ram throws from the near edge, so the victim rises and rolls over.
                Vector3 j = (Vector3.up * 4.7f + fwd * 1.5f) * (Mathf.Min(vb.mass, 170f) * Mathf.Lerp(0.6f, 1f, power));
                if (!vb.isKinematic) vb.AddForceAtPosition(j, Vector3.Lerp(vb.worldCenterOfMass, point, 0.45f), ForceMode.Impulse);
                body.AddForceAtPosition(-j * 0.3f, weaponBody.position, ForceMode.Impulse);
                // The plate itself does little harm; the landing does the rest (see OnCollisionEnter).
                target.TakeDamage(config.weaponDamage * FlipperDamage * power, point, Vector3.up, HitKind.Blunt, health);
                gripRest = config.attackTime + config.returnTime + 1f; // the gas buffer refills
                ArenaCamera.Shake(0.12f);
                break;
            }
            case WeaponType.Hammer:
            {
                Vector3 tip = weaponBody.GetPointVelocity(hitPos) - body.GetPointVelocity(hitPos);
                if (tip.magnitude < 3f) return; // still winding up
                strikeLanded = true;
                float ratio = Mathf.Clamp(tip.magnitude / Mathf.Max(1f, config.weaponSpinSpeed * Mathf.Deg2Rad * 0.92f), 0.2f, 1.1f);
                // The head drives the target down and shoves it away; the target bounces off the floor.
                Vector3 push = fwd * 3.4f + Vector3.up * 1.5f + Vector3.Project(tip, Vector3.up) * 0.05f;
                if (!vb.isKinematic) vb.AddForceAtPosition(push * Mathf.Min(vb.mass, 170f) * ratio, Vector3.Lerp(vb.worldCenterOfMass, point, 0.35f), ForceMode.Impulse);
                body.AddForce(-fwd * body.mass * 0.7f * ratio, ForceMode.Impulse);
                // Kinetic energy grows with the square of the speed. The pointed head punches through the plate.
                target.TakeDamage(config.weaponDamage * HammerDamage * ratio * ratio, point, tip.normalized, HitKind.Stab, health);
                // The arm bounces back off the hull.
                weaponBody.angularVelocity = body.angularVelocity - (weaponBody.angularVelocity - body.angularVelocity) * 0.3f;
                pulsePhase = 2;
                pulseTimer = Mathf.Max(0.05f, config.returnTime);
                gripRest = pulseTimer + 0.5f;
                ArenaCamera.Shake(0.18f * ratio);
                break;
            }
            default:
            {
                strikeLanded = true;
                gripped = target;
                gripLocal = vb.transform.InverseTransformPoint(point);
                gripTime = 0f;
                gripTick = 0.42f;
                target.TakeDamage(config.weaponDamage * CrusherDamage * 0.8f * power, point, -weaponBody.transform.up, HitKind.Stab, health);
                ArenaCamera.Shake(0.07f);
                break;
            }
        }
    }

    /// <summary>The crusher holds on and drives its beak deeper. Letting go after a long squeeze tears a part out.</summary>
    bool UpdateGrip(float dt, bool held, float power)
    {
        Rigidbody vb = gripped.Body;
        if (vb == null) { gripped = null; return false; }
        Vector3 beak = weaponBody.transform.TransformPoint(config.weaponReach);
        Vector3 wound = vb.transform.TransformPoint(gripLocal);
        gripTime += dt;
        bool slipped = (beak - wound).magnitude > 0.65f;
        if (!held || slipped || gripped.IsDead || gripTime > 2.6f)
        {
            RobotDamageVisual dv = vb.GetComponent<RobotDamageVisual>();
            if (dv != null && gripTime > 1.6f && !gripped.IsDead) dv.RipPart(wound, transform.position - wound, ArenaFX.Instance);
            gripped = null;
            gripRest = 0.9f;
            return false;
        }
        // The two robots are locked together at the beak.
        Vector3 f = (beak - wound) * 9000f + (body.GetPointVelocity(beak) - vb.GetPointVelocity(wound)) * 700f;
        f = Vector3.ClampMagnitude(f, 2200f);
        if (!vb.isKinematic) vb.AddForceAtPosition(f, wound, ForceMode.Force);
        body.AddForceAtPosition(-f, beak, ForceMode.Force);

        gripTick -= dt;
        if (gripTick <= 0f)
        {
            gripTick = 0.42f;
            float pressure = Mathf.Lerp(0.5f, 1f, gripTime / 2f);
            gripped.TakeDamage(config.weaponDamage * CrusherDamage * pressure * power, wound, -weaponBody.transform.up, HitKind.Stab, health);
        }
        return true;
    }

    void StopWeapon()
    {
        WeaponHot = false;
        gripped = null;
        if (weaponJoint == null) return;
        JointMotor motor = weaponJoint.motor;
        motor.targetVelocity = 0f;
        motor.force = config != null && config.IsSpinnerType() ? config.weaponTorque * 0.02f : 8f;
        weaponJoint.motor = motor;
    }
}

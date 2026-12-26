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
    const float GyroScale = 0.15f;        // share of the real gyroscopic torque passed to the chassis

    class Wheel
    {
        public Transform t;
        public bool left;
        public float omega, angle, bend;
        public bool isSkid;          // a skid or caster: carries weight, drives nothing
        public Vector3 at;          // where a skid touches the floor, in robot space
        public bool grounded;
        public ArenaFX.SkidState skid = new ArenaFX.SkidState();
    }

    /// <summary>Every robot controller in the arena.</summary>
    public static readonly List<RobotController> All = new List<RobotController>();
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    /// <summary>Weapons are stopped by the floor, walls, posts and other robots. Loose parts on the floor are solid for the hull;
    /// a weapon knocks them away instead (see Fling), so they never jam it.</summary>
    public static void ConfigureWeaponLayers()
    {
        for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(WeaponLayer, i, i == WeaponLayer || i == DebrisLayer);
        Physics.IgnoreLayerCollision(RobotLayer, DebrisLayer, false);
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
    public bool CanSelfRight { get { return !weaponDead && weaponBody != null && config.weaponType != WeaponType.HorizontalBar && config.weaponType != WeaponType.Drum; } }
    /// <summary>Wheels (or tracks) that still drive the robot.</summary>
    public int WorkingWheels { get; private set; }
    /// <summary>Not one wheel left that could move the robot.</summary>
    public bool DriveLost { get { return WorkingWheels == 0; } }
    /// <summary>Another robot has its claw in this one.</summary>
    public float HeldUntil { get; private set; }
    /// <summary>The crusher has its beak in another robot.</summary>
    public bool Gripping { get { return gripped != null; } }
    /// <summary>How hard the hydraulic claw is working, 0 to 1.</summary>
    public float ClawPressure { get; private set; }
    /// <summary>Average speed of the driven wheels as a share of top speed.</summary>
    public float WheelSpeedShare { get; private set; }

    private BoxCollider hull;
    private Rigidbody weaponBody;
    private HingeJoint weaponJoint;
    private readonly List<Wheel> wheels = new List<Wheel>();
    private RobotHealth health;
    private bool weaponDead;
    private int driven;         // driving wheels when the robot was whole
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
    private ConfigurableJoint gripJoint;
    private float gripTime, gripTick, gripRest, gripAngle, gripDepth, gripHold;
    private float rightEffort, rightTime, rightRest;
    private float weaponHalfWidth;
    private float nextRamTime;
    private float nextScrapeTime;
    private int flipTries;
    private float nextFloorKick, nextWobble;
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
        // Angled wall across each corner.
        float corner = (23.4f - Mathf.Abs(pos.x) - Mathf.Abs(pos.z)) * 0.7071f;
        if (corner < min) { min = corner; inward = inX + inZ; }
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
        hull = GetComponent<BoxCollider>();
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
            if (t.name.StartsWith("Wheel_")) wheels.Add(new Wheel { t = t, left = t.localPosition.x < 0f, bend = Random.Range(4f, 8f) });
        }
        WorkingWheels = driven = wheels.Count;
        if (config != null && config.skids != null)
            foreach (Vector3 s in config.skids) wheels.Add(new Wheel { isSkid = true, at = s });
        startPos = transform.position;
        startRot = transform.rotation;
        gameObject.AddComponent<RobotDetail>();
        gameObject.AddComponent<RobotSound>();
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
        KeepAboveFloor();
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

    /// <summary>Whatever pushes a robot down - a house robot on top of it, a hammer, a missing wheel - it can never be pressed
    /// into the floor: a corner of the hull that sinks below the surface is lifted straight back out.</summary>
    void KeepAboveFloor()
    {
        Vector3 p = body.position;
        Vector3 pit = ArenaHazards.PitCenter;
        if (ArenaHazards.PitOpen && Mathf.Abs(p.x - pit.x) < 1.9f && Mathf.Abs(p.z - pit.z) < 1.9f) return;
        if (hull == null) return;
        Quaternion q = body.rotation;
        Vector3 c = hull.center, e = hull.size * 0.5f;
        float deep = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 k = q * (c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
            if (k.y > -0.05f) continue; // an upper corner
            RaycastHit hit;
            if (Physics.Raycast(p + k + Vector3.up * 0.9f, Vector3.down, out hit, 0.9f, 1 << 0, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.95f && hit.point.y < p.y + 0.45f)
                deep = Mathf.Max(deep, 0.9f - hit.distance);
        }
        if (deep < 0.03f) return;
        Vector3 up = Vector3.up * Mathf.Min(deep - 0.01f, 0.25f);
        body.position = p + up;
        Vector3 v = body.linearVelocity;
        if (v.y < 0f) body.linearVelocity = new Vector3(v.x, 0f, v.z);
        if (weaponBody == null) return;
        weaponBody.position += up;
        v = weaponBody.linearVelocity;
        if (v.y < 0f) weaponBody.linearVelocity = new Vector3(v.x, 0f, v.z);
    }

    bool Attached(Wheel w) { if (w.isSkid) return true; return w.t != null && w.t.parent == transform; }

    /// <summary>Turning speed of one wheel in radians per second.</summary>
    public float WheelOmega(Transform t)
    {
        foreach (Wheel w in wheels) if (w.t == t) return w.omega;
        return 0f;
    }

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
        float stall = config.driveAccel * body.mass * 0.27f * r * power * engine * heat * 4f / Mathf.Max(1, driven);

        float quarter = body.mass / Mathf.Max(4, driven);
        float k = quarter * 9.81f / config.tyreSquash;
        float damp = Mathf.Sqrt(k * quarter) * config.tyreDamping;
        Vector3 down = inverted ? transform.up : -transform.up;
        Vector3 axle = transform.right;

        GroundedWheels = 0;
        float maxSlip = 0f, strain = 0f, turning = 0f;
        Vector3 slipPoint = transform.position;
        ArenaFX fx = ArenaFX.Instance;
        int n = 0, working = 0;
        for (int i = 0; i < wheels.Count; i++)
        {
            Wheel w = wheels[i];
            if (!Attached(w)) continue;
            if (w.isSkid) { Skid(w, k, damp, quarter); continue; }
            n++;
            // The road wheels of a thrown track still carry the robot, but nothing turns them.
            bool thrown = config.tracked && health != null && health.WheelFraction(w.t.name) <= 0.001f;
            if (!thrown) working++;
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
            // A hub that is nearly torn off runs crooked and passes on less of the motor's pull.
            float loose = health != null ? Mathf.InverseLerp(0.45f, 0.05f, health.WheelFraction(w.t.name)) : 0f;
            avail *= thrown ? 0f : 1f - 0.4f * loose;
            float torque = Mathf.Clamp(err * config.wheelInertia * 0.6f / dt, -avail, avail);

            Vector3 centre = w.t.position;
            RaycastHit hit;
            w.grounded = GroundRay(centre, down, r + 0.004f, out hit) && Vector3.Dot(hit.normal, -down) > 0.35f;
            float fLong = 0f;
            if (w.grounded)
            {
                if (!thrown) GroundedWheels++;
                Vector3 v = body.GetPointVelocity(hit.point);
                if (hit.rigidbody != null) v -= hit.rigidbody.GetPointVelocity(hit.point);
                float load = k * (r - hit.distance) - damp * Vector3.Dot(v, hit.normal);
                load = Mathf.Clamp(load, 0f, quarter * 9.81f * 7f);

                Vector3 roll = Vector3.Cross(axle, hit.normal).normalized;
                Vector3 side = Vector3.Cross(hit.normal, roll);
                float vLong = Vector3.Dot(v, roll), vLat = Vector3.Dot(v, side);
                Vector2 slip = new Vector2(w.omega * r - vLong, -vLat);
                float slipMag = slip.magnitude;
                Vector2 f = slip * config.tyreStiffness;
                float limit = load * Mathf.Lerp(config.tyreGrip, config.tyreSlideGrip, Mathf.InverseLerp(0.6f, 2.5f, slipMag));
                if (thrown) limit *= 0.45f;
                if (f.magnitude > limit) f = f.normalized * limit;
                fLong = f.x;
                Vector3 force = hit.normal * load + roll * f.x + side * f.y;
                body.AddForceAtPosition(force, hit.point, ForceMode.Force);
                if (hit.rigidbody != null && !hit.rigidbody.isKinematic) hit.rigidbody.AddForceAtPosition(-force, hit.point, ForceMode.Force);

                if (slipMag > maxSlip) { maxSlip = slipMag; slipPoint = hit.point; }
                strain += Mathf.Abs(torque) / Mathf.Max(1f, stall) * (Mathf.Abs(vLong) < 0.6f ? 1f : 0f);
                if (fx != null) fx.Skid(w.skid, hit.point, hit.normal, side, config.wheelWidth * 0.42f, hit.rigidbody == null ? Mathf.InverseLerp(0.7f, 3f, slipMag) * 0.32f : 0f);
            }
            else if (fx != null) fx.Skid(w.skid, centre, Vector3.up, axle, 0f, 0f);

            w.omega += (torque - fLong * r) / config.wheelInertia * dt;
            w.omega = Mathf.Clamp(w.omega, -topOmega * 1.6f, topOmega * 1.6f);
            turning += Mathf.Abs(w.omega) / topOmega;
            w.angle = Mathf.Repeat(w.angle + w.omega * Mathf.Rad2Deg * dt, 360f);
            w.t.localRotation = Quaternion.AngleAxis(w.angle, Vector3.right) * Quaternion.Euler(0f, 0f, w.bend * loose);
        }
        WheelSpeedShare = n > 0 ? turning / n : 0f;
        WorkingWheels = working;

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
            float limit = (inertia * 16f + body.mass * 4.5f) * power * GroundedWheels / Mathf.Max(1, driven);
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
                if (config.metalWheels) fx.Sparks(slipPoint, (Vector3.up * 0.4f - transform.forward * Mathf.Sign(throttle + 0.01f)).normalized, 0.15f + 0.08f * Mathf.Min(maxSlip, 6f));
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

    /// <summary>A polished skid under the nose of a two-wheeled robot: a spring with hardly any friction.</summary>
    void Skid(Wheel w, float k, float damp, float quarter)
    {
        const float r = 0.12f;
        // Machines that also run upside down have a second skid on top.
        Vector3 up = transform.up * (w.at.y < 0f ? 1f : -1f);
        Vector3 centre = transform.TransformPoint(w.at) + up * r;
        RaycastHit hit;
        w.grounded = GroundRay(centre, -up, r + 0.004f, out hit) && Vector3.Dot(hit.normal, up) > 0.35f;
        if (!w.grounded) return;
        Vector3 v = body.GetPointVelocity(hit.point);
        float load = Mathf.Clamp(k * (r - hit.distance) - damp * Vector3.Dot(v, hit.normal), 0f, quarter * 9.81f * 7f);
        Vector3 slide = Vector3.ProjectOnPlane(v, hit.normal);
        body.AddForceAtPosition(hit.normal * load - Vector3.ClampMagnitude(slide * 300f, load * 0.14f), hit.point, ForceMode.Force);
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
        bool drives = GroundedWheels >= Mathf.Min(2, driven) && Mathf.Abs(up) > 0.5f;
        if (up > 0.55f || body.linearVelocity.magnitude > 4f)
        {
            NeedsRighting = false;
            rightEffort = rightTime = 0f;
            if (up > 0.8f && GroundedWheels >= 2) flipTries = 0;
            return;
        }
        NeedsRighting = !drives;
        if (rightRest > 0f) { rightRest -= dt; rightEffort = 0f; return; }
        bool onSide = up > -0.55f;
        bool rocking = onSide && (Mathf.Abs(steer) > 0.3f || Mathf.Abs(throttle) > 0.3f);
        bool levering = CanSelfRight && weaponHeld && config.weaponType != WeaponType.Flipper; // flippers jump instead, see FlipOver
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

    /// <summary>A flipper on its back fires its gas ram against the floor. Each shot throws it up nose first; a good one brings it
    /// over onto its wheels, a weak one drops it back and the driver has to try again.</summary>
    void FlipOver()
    {
        if (transform.up.y > 0.55f || body.linearVelocity.magnitude > 2.5f) return;
        RaycastHit hit;
        if (!GroundRay(transform.position + Vector3.up * 0.2f, Vector3.down, 1.25f, out hit)) return;
        float power = health != null ? health.PowerFactor : 1f;
        float shot = Random.Range(0.5f, 0.92f) * Mathf.Lerp(0.75f, 1f, power) + 0.09f * flipTries;
        flipTries = Mathf.Min(flipTries + 1, 5);
        Vector3 axis = Vector3.Cross(transform.up, Vector3.up);
        bool onBack = axis.magnitude < 0.5f;
        // On its back the plate pushes the nose up; on its side it only has to tip over.
        axis = onBack ? Vector3.Cross(Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up).normalized : axis.normalized;
        Throw(Vector3.up * (onBack ? 3.7f : 2.3f) * shot, axis * (onBack ? 6f : 3.4f) * shot);
        GameAudio.Play("thud", hit.point, 0.8f);
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) { fx.Dust(hit.point, transform.forward, 1f); fx.SmokePuff(weaponBody.position); }
        ArenaCamera.Shake(0.1f);
    }

    /// <summary>Changes the speed of the robot and its weapon together, so the weapon joint is not strained.</summary>
    void Throw(Vector3 speed, Vector3 spin)
    {
        body.AddForce(speed, ForceMode.VelocityChange);
        body.AddTorque(spin, ForceMode.VelocityChange);
        if (weaponBody == null) return;
        weaponBody.AddForce(speed + Vector3.Cross(spin, weaponBody.worldCenterOfMass - body.worldCenterOfMass), ForceMode.VelocityChange);
        weaponBody.AddTorque(spin, ForceMode.VelocityChange);
    }

    // Share of the weapon's energy that goes into lifting the robot when a tooth digs into the floor.
    const float FloorKickShare = 0.2f;

    /// <summary>Upside down, a running weapon is next to the floor. When it catches, its energy goes into the robot itself:
    /// a heavy fast bar throws the whole machine into the air, a slow one only scrapes.</summary>
    bool FloorKick(Vector3 hub, Vector3 axis, float omega)
    {
        if (!WeaponHot || transform.up.y > 0.35f) return false;
        // The bar shakes the upturned robot on its tyres until the tip dips far enough to catch.
        if (GroundedWheels >= 2 && Time.time > nextWobble)
        {
            nextWobble = Time.time + Random.Range(0.5f, 1.3f);
            float dip = Random.Range(1.4f, 2.7f) * Mathf.Min(1f, SpinRatio(omega)) * (config.weaponType == WeaponType.Drum ? 1.6f : 1f);
            Vector3 noseDown = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(transform.forward, Vector3.up)).normalized;
            Throw(Vector3.zero, noseDown * dip + transform.forward * Random.Range(-0.5f, 0.5f));
        }
        if (Time.time < nextFloorKick) return false;
        // Lowest point of the space the weapon sweeps.
        Vector3 rim = Vector3.ProjectOnPlane(Vector3.down, axis);
        Vector3 tip = hub + (rim.magnitude > 0.05f ? rim.normalized * config.weaponRadius : Vector3.zero) - axis * Mathf.Sign(axis.y) * weaponHalfWidth * Mathf.Abs(axis.y);
        RaycastHit hit;
        if (!Physics.Raycast(tip + Vector3.up * 0.25f, Vector3.down, out hit, 0.29f, SolidMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f) return false;

        float mass = body.mass + weaponBody.mass;
        float energy = 0.5f * Mathf.Max(0.2f, config.weaponInertia) * omega * omega;
        float up = Mathf.Min(Mathf.Sqrt(2f * energy * FloorKickShare * Random.Range(0.55f, 1.15f) / mass), 5.4f);
        if (up < 0.9f) return false; // not enough to lift its own weight
        nextFloorKick = Time.time + 0.45f;
        Vector3 back = -Vector3.ProjectOnPlane(Vector3.Cross(axis * omega, tip - hub), Vector3.up).normalized;
        Vector3 lift = Vector3.up * up + back * up * 0.3f;
        // The kick comes in at the weapon end, so the robot also tumbles.
        Vector3 spin = Vector3.Cross(Vector3.ProjectOnPlane(hub - body.worldCenterOfMass, Vector3.up).normalized, Vector3.up) * up * 0.95f;
        Throw(lift, spin + Random.insideUnitSphere * up * 0.25f);
        jammed = 0.12f;
        weaponBody.angularVelocity -= axis * omega * 0.4f;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(hit.point, (Vector3.up - back).normalized, 0.5f + up * 0.2f);
        GameAudio.Play("cut", hit.point, 0.3f + up * 0.13f, 0.85f);
        GameAudio.Play("thud", hit.point, 0.2f + up * 0.13f);
        ArenaCamera.Shake(0.05f * up);
        return true;
    }

    /// <summary>Ramming: a fast collision between robots hurts them both. A fast hit into a wall or the floor hurts the robot.</summary>
    void OnCollisionEnter(Collision collision)
    {
        if (health == null || health.IsDead || Time.time < nextRamTime || collision.contactCount == 0) return;
        ContactPoint cp = collision.GetContact(0);
        // Only the closing speed along the contact normal does damage; glancing blows slide off.
        float rel = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, cp.normal));
        if (rel > 1.1f) GameAudio.Play("thud", cp.point, Mathf.InverseLerp(0.6f, 5f, rel));
        if (rel < 2.2f) return;
        Vector3 hitDir = Vector3.ProjectOnPlane(-cp.normal, Vector3.up);
        if (hitDir.sqrMagnitude < 0.001f) hitDir = -transform.forward;
        hitDir.Normalize();

        IHittable other = collision.collider != null ? collision.collider.GetComponentInParent<IHittable>() : null;
        if (other != null && other != (IHittable)health)
        {
            if (other.IsDead) return;
            nextRamTime = Time.time + 0.35f;
            float theirMass = other.Body != null ? other.Body.mass : body.mass;
            // Impact energy in kJ, shared between the two robots.
            float energy = 0.5f * body.mass * theirMass / (body.mass + theirMass) * rel * rel / 1000f;
            float dmg = Mathf.Min(energy * 2.6f, 9f) * Mathf.Clamp(body.mass / (body.mass + theirMass) * 2f, 0.6f, 1.4f);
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

    /// <summary>Bare hull dragging along the floor, a wall or another robot throws sparks.</summary>
    void OnCollisionStay(Collision collision)
    {
        if (Time.time < nextScrapeTime || collision.contactCount == 0) return;
        Rigidbody other = collision.rigidbody;
        if (other != null && other.gameObject.layer == DebrisLayer) return;
        ContactPoint cp = collision.GetContact(0);
        if (cp.thisCollider is MeshCollider || (other != null && cp.otherCollider is MeshCollider)) return; // tyre
        Vector3 v = Vector3.ProjectOnPlane(body.GetPointVelocity(cp.point) - (other != null ? other.GetPointVelocity(cp.point) : Vector3.zero), cp.normal);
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
        bool driven = inputEnabled && !powerCut && !weaponDead && weaponHeld;
        if (Mathf.Abs(omega) > 3f) spinSign = Mathf.Sign(omega);
        if (Mathf.Abs(omega) < 1f ? !driven : FloorKick(hub, axis, omega) || Clash(hub, axis, omega)) return;
        float reach = config.weaponRadius;
        if (WeaponHot) Fling(hub, reach + 0.05f, axis * omega);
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
            // As long as the weapon stays on the other robot it keeps grinding: sparks all the time and paint coming off.
            float power = Mathf.Max(SpinRatio(omega), driven ? 0.5f : 0f);
            Vector3 radial = Vector3.ProjectOnPlane(at - hub, axis).normalized, tangent = Vector3.Cross(axis * spinSign, radial);
            if (ArenaFX.Instance != null && power > 0.05f) ArenaFX.Instance.Grind(at, tangent - radial * 0.25f + Vector3.up * 0.12f, Mathf.Clamp01(power), dt);
            if (Time.time >= nextGrindMark)
            {
                nextGrindMark = Time.time + 0.3f;
                RobotDamageVisual skin = target.transform.GetComponentInChildren<RobotDamageVisual>();
                if (skin != null) skin.Scuff(at, tangent, 0.1f + 0.06f * power, 0.4f + 0.3f * power);
            }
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
            GameAudio.Play("cut", solidAt, 0.25f + 0.55f * ratio, 1.1f);
            if (fx != null) fx.Sparks(solidAt, (Vector3.Cross(axis * omega, radial).normalized - radial * 0.4f).normalized, 0.3f + ratio * 0.7f);
            ArenaCamera.Shake(0.08f * ratio);
        }
        weaponBody.angularVelocity = body.angularVelocity + axis * (omega * keep);
    }

    private static readonly Collider[] looseBuffer = new Collider[16];

    /// <summary>Loose parts that get into the weapon are sent flying.</summary>
    void Fling(Vector3 hub, float reach, Vector3 spin)
    {
        int count = Physics.OverlapSphereNonAlloc(hub, reach, looseBuffer, 1 << DebrisLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Rigidbody rb = looseBuffer[i].attachedRigidbody;
            if (rb == null || rb == weaponBody) continue;
            Vector3 at = looseBuffer[i].ClosestPoint(hub), arm = at - hub;
            if (spin != Vector3.zero && Mathf.Abs(Vector3.Dot(arm, spin.normalized)) > weaponHalfWidth + 0.04f) continue;
            Vector3 tip = spin != Vector3.zero ? Vector3.Cross(spin, arm) : Vector3.up * 5f + transform.forward * 3f;
            if (Vector3.Dot(rb.linearVelocity, tip.normalized) > 3f) continue; // already on its way
            Vector3 v = Vector3.ClampMagnitude(tip * 0.35f, 11f) * Random.Range(0.6f, 1f) + arm.normalized * 2f + Vector3.up * Random.Range(1f, 3f);
            rb.AddForceAtPosition(v * rb.mass, at, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 9f, ForceMode.VelocityChange);
            GameAudio.Play("clank", at, 0.7f);
            if (ArenaFX.Instance != null) ArenaFX.Instance.Sparks(at, v.normalized, 0.5f);
        }
    }

    /// <summary>Two running spinners meet tooth to tooth. Neither has anywhere to put its energy, so both stop dead, both robots
    /// are thrown apart and both take the full force of the two weapons together.</summary>
    bool Clash(Vector3 hub, Vector3 axis, float omega)
    {
        if (!WeaponHot || Time.time < nextClash) return false;
        for (int i = 0; i < All.Count; i++)
        {
            RobotController o = All[i];
            if (o == this || o.weaponBody == null || o.weaponDead || !o.config.IsSpinnerType() || o.health == null || o.health.IsDead) continue;
            Vector3 hub2 = o.weaponBody.position, axis2 = o.weaponBody.transform.TransformDirection(o.weaponJoint.axis).normalized;
            float r1 = config.weaponRadius, r2 = o.config.weaponRadius;
            if ((hub2 - hub).sqrMagnitude > (r1 + r2 + 0.3f) * (r1 + r2 + 0.3f)) continue;
            // The point of my sweep that is nearest to the other hub, and then the other way round.
            Vector3 p = InSweep(hub, axis, r1, weaponHalfWidth, hub2);
            p = InSweep(hub2, axis2, r2, o.weaponHalfWidth, p);
            p = InSweep(hub, axis, r1, weaponHalfWidth, p);
            Vector3 q = InSweep(hub2, axis2, r2, o.weaponHalfWidth, p);
            if ((p - q).sqrMagnitude > 0.03f * 0.03f) continue;
            float omega2 = Vector3.Dot(o.weaponBody.angularVelocity - o.body.angularVelocity, axis2);
            float a = SpinRatio(omega), b = o.SpinRatio(omega2);
            nextClash = o.nextClash = Time.time + 0.5f;
            nextHitTime = o.nextHitTime = Time.time + 0.35f;
            float e1 = 0.5f * config.weaponInertia * omega * omega, e2 = 0.5f * o.config.weaponInertia * omega2 * omega2;
            Vector3 apart = Vector3.ProjectOnPlane(hub - hub2, Vector3.up);
            apart = apart.sqrMagnitude > 0.01f ? apart.normalized : -transform.forward;
            // A share of the energy of both weapons turns into the speed at which the robots fly apart.
            float m1 = body.mass + weaponBody.mass, m2 = o.body.mass + o.weaponBody.mass, reduced = m1 * m2 / (m1 + m2);
            float speed = Mathf.Clamp(Mathf.Sqrt(2f * (e1 + e2) * 0.32f / reduced), 9f, 20f);
            Vector3 side = Vector3.Cross(Vector3.up, apart) * Random.Range(-0.35f, 0.35f);
            Throw((apart + side + Vector3.up * 0.32f) * speed * m2 / (m1 + m2), Vector3.up * Random.Range(-1f, 1f) * speed * 0.5f + Random.insideUnitSphere * speed * 0.15f);
            o.Throw((-apart - side + Vector3.up * 0.32f) * speed * m1 / (m1 + m2), Vector3.up * Random.Range(-1f, 1f) * speed * 0.5f + Random.insideUnitSphere * speed * 0.15f);
            weaponBody.angularVelocity = body.angularVelocity - axis * omega * 0.12f;
            o.weaponBody.angularVelocity = o.body.angularVelocity - axis2 * omega2 * 0.12f;
            jammed = o.jammed = 0.35f;
            ArenaFX fx = ArenaFX.Instance;
            if (fx != null)
            {
                fx.Sparks(p, Vector3.up, 2.4f);
                fx.Sparks(p, Vector3.Cross(Vector3.up, apart), 2f);
                fx.Sparks(p, -Vector3.Cross(Vector3.up, apart), 2f);
            }
            GameAudio.Play("clash", p, 1f);
            ArenaCamera.Shake(0.4f);
            // Each takes the other's blow and the kick-back of its own.
            float toMe = o.config.weaponDamage * b * b + 0.6f * config.weaponDamage * a * a, toThem = config.weaponDamage * a * a + 0.6f * o.config.weaponDamage * b * b;
            health.TakeDamage(toMe * SpinnerDamage * 2.1f, p, apart, HitKind.Cut, o.health);
            o.health.TakeDamage(toThem * SpinnerDamage * 2.1f, p, -apart, HitKind.Cut, health);
            return true;
        }
        return false;
    }
    private float nextClash, nextGrindMark, spinSign = 1f;

    /// <summary>The point nearest to p inside the flat round space that a weapon sweeps.</summary>
    static Vector3 InSweep(Vector3 hub, Vector3 axis, float radius, float halfWidth, Vector3 p)
    {
        Vector3 d = p - hub;
        float along = Mathf.Clamp(Vector3.Dot(d, axis), -halfWidth, halfWidth);
        return hub + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(d, axis), radius) + axis * along;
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
    const float SpinnerDamage = 0.62f;
    const float HammerDamage = 0.36f;
    const float FlipperDamage = 0.4f;
    const float CrusherDamage = 0.085f;

    public static float PunchOf(RobotConfig c)
    {
        switch (c.weaponType)
        {
            case WeaponType.Hammer: return c.weaponDamage * HammerDamage;
            case WeaponType.Flipper: return c.weaponDamage * FlipperDamage + 3f; // and the landing
            case WeaponType.Crusher: return c.weaponDamage * CrusherDamage * 5.5f;
            default: return c.weaponDamage * SpinnerDamage;
        }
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
        bool held = inputEnabled && !powerCut && !weaponDead && weaponHeld && weaponGlitch > 0.5f;
        // A battered weapon turns slower and strikes weaker.
        float power = (health != null ? health.PowerFactor * Mathf.Lerp(0.5f, 1f, health.WeaponFraction * 1.6f) : 1f) * Mathf.Lerp(1f, weaponGlitch, 0.5f);
        JointMotor motor = weaponJoint.motor;
        if (weaponDead)
        {
            // The drive is gone: a spinner runs down, an arm drops under its own weight.
            LetGo();
            WeaponHot = false;
            ClawPressure = 0f;
            motor.targetVelocity = 0f;
            motor.force = config.IsSpinnerType() ? config.weaponTorque * 0.02f : 6f;
            weaponJoint.motor = motor;
            return;
        }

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

        if (gripRest > 0f) gripRest -= dt;
        if (config.weaponType == WeaponType.Crusher)
        {
            UpdateClaw(dt, held, power, ref motor);
            weaponJoint.useMotor = true;
            weaponJoint.motor = motor;
            return;
        }

        // Pulse weapon: hammer or flipper. Repeats while the button is held.
        if (held && pulsePhase == 0 && gripRest <= 0f)
        {
            pulsePhase = 1;
            strikeLanded = false;
            pulseTimer = Mathf.Max(0.05f, config.attackTime);
            GameAudio.Play("pneumatic", weaponBody.position, config.weaponType == WeaponType.Flipper ? 0.8f : 0.55f, config.weaponType == WeaponType.Flipper ? 1f : 1.25f);
            if (config.weaponType == WeaponType.Flipper) FlipOver();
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
        if (weaponBody == null) return;
        if (config.IsSpinnerType()) CheckSpinner(dt);
        else if (WeaponHot && !strikeLanded && config.weaponType != WeaponType.Crusher) CheckPulseHit();
    }

    void CheckPulseHit()
    {
        Vector3 hitPos = weaponBody.transform.TransformPoint(config.weaponReach);
        Fling(hitPos, config.weaponRadius * 0.7f, Vector3.zero);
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
        }
    }

    // The claw closes at the speed of its pump, stops on the armour, and then has to force its way in.
    const float ClawClose = 105f, ClawOpen = 75f;     // degrees per second
    const float ClawBite = 0.055f, ClawDeep = 0.17f;  // metres per second, metres

    /// <summary>Hydraulic claw. It shuts slowly while the button is held. When the point of the beak really meets another robot it
    /// stops there and holds: the two robots are then fixed together at that spot and the beak sinks in as the pressure builds.</summary>
    void UpdateClaw(float dt, bool held, float power, ref JointMotor motor)
    {
        float angle = ArmAngle;
        JointLimits lim = weaponJoint.limits;
        motor.force = config.weaponTorque * 2.5f;
        if (gripped != null)
        {
            WeaponHot = true;
            if (Squeeze(dt, held, power))
            {
                // Follow the wound inwards. The arm turns about 1 radian per metre at the beak.
                float want = Mathf.Min(gripAngle + gripDepth / config.weaponReach.magnitude * Mathf.Rad2Deg, lim.max);
                motor.targetVelocity = Mathf.Clamp((want - angle) * 10f, -30f, 30f);
                return;
            }
        }
        if (held && transform.up.y < 0.4f)
        {
            // On its back the arm pushes open against the floor, which levers the robot over (see UpdateSelfRighting).
            WeaponHot = false;
            ClawPressure = 0.7f;
            motor.targetVelocity = angle <= lim.min + 2f ? 0f : -ClawOpen * 2f;
            return;
        }
        if (held && gripRest <= 0f)
        {
            WeaponHot = true;
            ClawPressure = 0.25f;
            motor.targetVelocity = ClawClose * Mathf.Lerp(0.6f, 1f, power);
            if (angle >= lim.max - 1.5f) gripRest = 0.55f; // shut on thin air: open up for another go
            else BiteInto();
            return;
        }
        WeaponHot = false;
        bool open = angle <= lim.min + 2f;
        ClawPressure = open ? 0f : 0.12f;
        motor.targetVelocity = open ? 0f : -ClawOpen;
    }

    /// <summary>Has the beak come down on somebody? Only the last part of the beak can catch.</summary>
    void BiteInto()
    {
        for (int k = 0; k < 3; k++)
        {
            Vector3 tip = weaponBody.transform.TransformPoint(config.weaponReach + new Vector3(0f, 0.09f, -0.02f) * k);
            int count = Physics.OverlapSphereNonAlloc(tip, 0.045f, overlapBuffer, HitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlapBuffer[i];
                if (col.attachedRigidbody == body || col.attachedRigidbody == null) continue;
                IHittable h = col.GetComponentInParent<IHittable>();
                if (h == null || h.IsDead || h.Body == null) continue;
                gripped = h;
                gripTime = gripDepth = 0f;
                gripTick = 0.3f;
                gripHold = 3.6f;
                gripAngle = ArmAngle;
                gripJoint = gameObject.AddComponent<ConfigurableJoint>();
                gripJoint.connectedBody = h.Body;
                gripJoint.anchor = transform.InverseTransformPoint(tip);
                gripJoint.xMotion = gripJoint.yMotion = gripJoint.zMotion = ConfigurableJointMotion.Locked;
                // A robot held at one point can still twist a little, against a stiff damped spring.
                gripJoint.rotationDriveMode = RotationDriveMode.Slerp;
                gripJoint.slerpDrive = new JointDrive { positionSpring = 5000f, positionDamper = 600f, maximumForce = 3500f };
                gripJoint.enableCollision = true;
                // The beak goes into the armour, so the arm must not be pushed out of it at the same time.
                BeakThrough(h.Body, true);
                gripJoint.breakForce = 26000f; // a really hard blow knocks them apart
                gripJoint.breakTorque = 16000f;
                h.TakeDamage(config.weaponDamage * CrusherDamage * 0.4f, tip, -weaponBody.transform.up, HitKind.Stab, health);
                GameAudio.Play("clank", tip, 0.6f, 0.8f);
                ArenaCamera.Shake(0.04f);
                return;
            }
        }
    }

    /// <summary>One step of the squeeze. Returns false once the claw lets go.</summary>
    bool Squeeze(float dt, bool held, float power)
    {
        Rigidbody vb = gripped.Body;
        gripTime += dt;
        // Whoever is caught can wrench free, sooner if they drive hard. A deep bite holds better.
        RobotController other = vb != null ? vb.GetComponent<RobotController>() : null;
        float struggle = other != null && other.inputEnabled && !other.powerCut ? Mathf.Clamp01(Mathf.Abs(other.throttle) + 0.5f * Mathf.Abs(other.steer)) : 0f;
        if (other != null) other.HeldUntil = Time.time + 0.5f;
        gripHold -= dt * (0.6f + 0.9f * struggle * Mathf.Lerp(1.2f, 0.7f, gripDepth / ClawDeep));
        bool torn = gripJoint == null;
        if (vb == null || !held || torn || gripped.IsDead || gripHold <= 0f)
        {
            // Pulled apart while the beak was deep inside, it takes a piece along.
            RobotDamageVisual dv = vb != null ? vb.GetComponent<RobotDamageVisual>() : null;
            Vector3 beak = weaponBody.transform.TransformPoint(config.weaponReach);
            if (dv != null && gripDepth > ClawDeep * 0.8f && !gripped.IsDead) dv.RipPart(beak, transform.position - beak, ArenaFX.Instance);
            LetGo();
            gripRest = 0.9f;
            return false;
        }
        gripDepth = Mathf.MoveTowards(gripDepth, ClawDeep, ClawBite * Mathf.Lerp(0.5f, 1f, power) * dt);
        ClawPressure = Mathf.Lerp(0.4f, 1f, gripDepth / ClawDeep);
        gripTick -= dt;
        if (gripTick <= 0f)
        {
            gripTick = Random.Range(0.32f, 0.5f); // the plate gives way in jerks
            Vector3 at = weaponBody.transform.TransformPoint(config.weaponReach);
            gripped.TakeDamage(config.weaponDamage * CrusherDamage * Mathf.Lerp(0.5f, 1f, gripDepth / ClawDeep) * power, at, -weaponBody.transform.up, HitKind.Stab, health);
        }
        return true;
    }

    private readonly List<Collider> pierced = new List<Collider>();

    /// <summary>Unity reports "not a number" when a hinge stands at almost exactly 0 degrees.</summary>
    float ArmAngle { get { float a = weaponJoint.angle; return float.IsNaN(a) ? 0f : a; } }

    void BeakThrough(Rigidbody other, bool on)
    {
        Collider[] mine = weaponBody.GetComponentsInChildren<Collider>();
        if (on) other.GetComponentsInChildren(pierced);
        foreach (Collider p in pierced)
            if (p != null) foreach (Collider m in mine) Physics.IgnoreCollision(m, p, on);
        if (!on) pierced.Clear();
    }

    void LetGo()
    {
        if (pierced.Count > 0 && weaponBody != null) BeakThrough(null, false);
        gripped = null;
        if (gripJoint != null) Destroy(gripJoint);
        gripJoint = null;
    }

    /// <summary>The weapon is finished: either torn right off, or hanging dead on its shaft.</summary>
    public void WeaponGone(bool off)
    {
        weaponDead = true;
        LetGo();
        WeaponHot = false;
        ClawPressure = 0f;
        pulsePhase = 0;
        if (!off) return;
        if (weaponJoint != null) DestroyImmediate(weaponJoint);
        weaponJoint = null;
        weaponBody = null;
        WeaponSpeedDeg = 0f;
    }

    void StopWeapon()
    {
        WeaponHot = false;
        LetGo();
        ClawPressure = 0f;
        if (weaponJoint == null) return;
        JointMotor motor = weaponJoint.motor;
        motor.targetVelocity = 0f;
        motor.force = config != null && config.IsSpinnerType() ? config.weaponTorque * 0.02f : 8f;
        weaponJoint.motor = motor;
    }
}

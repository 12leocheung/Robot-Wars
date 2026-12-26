using UnityEngine;

/// <summary>Computer driver: picks a target, drives at it, keeps away until its spinner is up to speed, and fires in range. When it is stuck it
/// tries one way out after another. Works for any number of robots.</summary>
public class RobotBrain : MonoBehaviour
{
    [HideInInspector] public RobotController controller;
    [HideInInspector] public Transform target;

    private float stuckTimer;
    private float reverseTimer;
    private float sideTimer;
    private float sideDir = 1f;
    private float weaponTimer;
    private float pinTimer;
    private float hesitateTimer;
    private float hesitateCooldown;

    private float retargetTimer;
    private float rightTimer;
    private RobotHealth self;

    // Getting away when nothing moves any more.
    private Vector3 anchor, anchorNose;
    private float anchorTime, escapeTimer, escapeAgain;
    private int escapePlan;
    private Vector3 escapeDir;
    private RobotHealth avoid;
    private float avoidUntil;

    // Staying clear while the weapon spins up.
    private float dodgeTime, dodgeThink;
    private Vector3 dodgeDir;

    /// <summary>What the driver is doing now (for tests).</summary>
    public string Mood { get; private set; }

    /// <summary>The most open way out from here: far from walls, robots, house robots and the pit.</summary>
    Vector3 OpenWay(float reach)
    {
        Vector3 best = transform.forward;
        float top = float.MinValue, turn = Random.Range(0f, 30f);
        Vector3 from = transform.position; from.y = 0.3f;
        for (int i = 0; i < 12; i++)
        {
            Vector3 d = Quaternion.Euler(0f, turn + i * 30f, 0f) * Vector3.forward, end = from + d * reach, inward;
            float score = Mathf.Min(RobotController.WallProximity(end, out inward), 3f) * 1.4f;
            foreach (RobotHealth h in RobotHealth.All)
                if (h != self) score += Mathf.Min(Vector3.Distance(h.transform.position, end), 5f) * (h.IsDead ? 0.2f : 0.7f);
            foreach (HouseRobot h in Houses()) if (h != null) score += Mathf.Min(Vector3.Distance(h.transform.position, end), 4.5f) * 0.6f;
            if (ArenaHazards.PitOpen) score += Mathf.Min(Vector3.Distance(ArenaHazards.PitCenter, end), 4f) * 1.2f;
            RaycastHit hit;
            if (Physics.Raycast(from + d * 1.25f, d, out hit, reach - 1.25f, ~0, QueryTriggerInteraction.Ignore) && hit.normal.y < 0.5f) score -= 4f;
            if (score > top) { top = score; best = d; }
        }
        return best;
    }

    private static HouseRobot[] houses;
    static HouseRobot[] Houses()
    {
        if (houses == null || houses.Length == 0 || houses[0] == null) houses = FindObjectsByType<HouseRobot>();
        return houses;
    }

    /// <summary>Drives towards a direction, backwards when that is quicker (the weapon then still faces the others).</summary>
    void Head(Vector3 dir, float power)
    {
        float a = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), dir, Vector3.up);
        bool back = Mathf.Abs(a) > 105f;
        if (back) a = Mathf.DeltaAngle(180f, a);
        controller.throttle = (back ? -power : power) * Mathf.Clamp(1.2f - Mathf.Abs(a) / 75f, 0.15f, 1f);
        controller.steer = Mathf.Clamp(a / 35f, -1f, 1f);
    }

    /// <summary>Has not got anywhere for a while: try the next plan, each a little wilder than the last.</summary>
    bool Escape(float dt)
    {
        Vector3 p = transform.position;
        if ((p - anchor).sqrMagnitude > 0.7f * 0.7f || Vector3.Angle(transform.forward, anchorNose) > 110f || controller.Gripping || Time.time < controller.HeldUntil)
        {
            anchor = p; anchorNose = transform.forward; anchorTime = 0f;
            if (escapeAgain <= 0f) escapePlan = 0;
        }
        else anchorTime += dt;
        if (escapeAgain > 0f) escapeAgain -= dt;
        if (escapeTimer <= 0f)
        {
            if (anchorTime < (escapePlan == 0 ? 1.8f : 0.9f)) return false;
            escapePlan++;
            escapeTimer = Random.Range(1f, 1.5f);
            escapeAgain = 6f;
            anchorTime = 0f;
            escapeDir = OpenWay(3.2f);
            if (escapePlan >= 2 && target != null)
            {
                // This opponent leads nowhere: leave it alone for a while.
                avoid = target.GetComponent<RobotHealth>(); avoidUntil = Time.time + 6f;
                retargetTimer = 0f;
            }
        }
        escapeTimer -= dt;
        float beat = Mathf.Sin(Time.time * 7f);
        switch ((escapePlan - 1) % 4)
        {
            case 0: Head(escapeDir, 1f); break;                                                        // towards open floor
            case 1: controller.throttle = -1f; controller.steer = Vector3.Dot(escapeDir, transform.right) > 0f ? -0.8f : 0.8f; break; // reverse out in a curve
            case 2: controller.throttle = beat > 0f ? 1f : -1f; controller.steer = beat > 0f ? 0.7f : -0.7f; break; // rock it loose
            default: controller.throttle = 0.2f; controller.steer = Mathf.Sin(Time.time * 1.7f) > 0f ? 1f : -1f; break; // spin on the spot
        }
        // The weapon can free it too: a flipper pushes off, a hammer kicks, a spinner chews through.
        bool arm = !controller.config.IsSpinnerType();
        controller.weaponHeld = arm ? escapePlan >= 2 && Mathf.Repeat(Time.time, 1.6f) < 0.3f : true;
        Mood = "escape " + escapePlan;
        return true;
    }

    /// <summary>A spinner that is not up to speed is easy prey: keep away from everybody until it is.</summary>
    bool SpinUp(float dt, float dist)
    {
        bool spinner = controller.config.IsSpinnerType() && self != null && !self.WeaponLost;
        float speed = controller.WeaponSpeedDeg / Mathf.Max(1f, controller.config.weaponSpinSpeed);
        float ready = MatchSettings.Level == Difficulty.Easy ? 0.35f : (MatchSettings.Level == Difficulty.Hard ? 0.7f : 0.55f);
        if (!spinner || speed > ready || transform.up.y < 0f) { dodgeTime = Mathf.Max(0f, dodgeTime - dt * 2f); return false; }
        // Not for ever: a weapon that will not spin up has to go in slow.
        if (dodgeTime > 7f) { if (speed < ready * 0.5f) return false; dodgeTime = 3f; }
        dodgeTime += dt;
        controller.weaponHeld = true;
        if (dist > 6f) { anchorTime = 0f; controller.throttle = 0f; controller.steer = Mathf.Clamp(Vector3.SignedAngle(transform.forward, target.position - transform.position, Vector3.up) / 60f, -0.6f, 0.6f); Mood = "spin up"; return true; }
        if ((dodgeThink -= dt) <= 0f) { dodgeThink = 0.5f; dodgeDir = OpenWay(3.6f); }
        Head(dodgeDir, 0.95f * Speed);
        Mood = "dodge";
        return true;
    }

    /// <summary>Goes round the house robots, unless one is what it is after.</summary>
    void AvoidHouses(Vector3 fwd, ref float throttle, ref float steer)
    {
        foreach (HouseRobot h in Houses())
        {
            if (h == null) continue;
            Vector3 to = h.transform.position - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > 3.6f || d < 0.01f) continue;
            bool after = h.Grudge == self && !h.IsDead;
            if (!after && Vector3.Dot(fwd, to / d) < 0.1f) continue;
            float a = Vector3.SignedAngle(fwd, -to / d, Vector3.up);
            steer = Mathf.Clamp(a / 40f, -1f, 1f);
            throttle = Mathf.Abs(a) < 80f ? 1f : (d < 2.6f ? -0.8f : 0.3f);
        }
    }

    float Speed { get { return MatchSettings.Level == Difficulty.Easy ? 0.68f : (MatchSettings.Level == Difficulty.Hard ? 1f : 0.88f); } }

    /// <summary>Closest robot that is still running. Whoever hit us last looks closer than they are.</summary>
    void PickTarget()
    {
        retargetTimer = Random.Range(1.2f, 2.4f);
        float best = float.MaxValue;
        Transform pick = null;
        foreach (RobotHealth h in RobotHealth.All)
        {
            if (h == self || h.IsDead) continue;
            float d = Vector3.Distance(h.transform.position, transform.position);
            if (self != null && self.LastAttacker == h && Time.time - self.LastAttackedAt < 6f) d *= 0.6f;
            if (h == avoid && Time.time < avoidUntil) d += 20f;
            if (h.transform.position.y < -0.3f) continue;
            if (h.transform == target) d *= 0.8f; // do not dither between two targets
            if (d < best) { best = d; pick = h.transform; }
        }
        target = pick;
    }

    /// <summary>On its back or side: work the weapon and the steering until it goes over, like a human driver.</summary>
    void DriveUpright()
    {
        rightTimer += Time.deltaTime;
        controller.throttle = 0f;
        controller.steer = Mathf.Sin(rightTimer * 2.5f) > 0f ? 1f : -1f;
        // It takes a moment to react, longer on easy.
        controller.weaponHeld = controller.CanSelfRight && rightTimer > (MatchSettings.Level == Difficulty.Easy ? 2.2f : 1f);
    }

    /// <summary>Steers around gantry legs, posts and walls that are in the way of the target.</summary>
    void AvoidPosts(Vector3 fwd, float dist, ref float throttle, ref float steer)
    {
        Vector3 from = transform.position + Vector3.up * 0.1f;
        float look = Mathf.Min(2.8f, dist);
        RaycastHit hit;
        if (!Physics.SphereCast(from, 0.45f, fwd, out hit, look, 1 << 0, QueryTriggerInteraction.Ignore) || hit.normal.y > 0.4f) return;
        float side = Vector3.Dot(hit.point - transform.position, transform.right);
        steer = side > 0f ? -1f : 1f;
        throttle = Mathf.Min(throttle, hit.distance < 0.9f ? 0.25f : 0.6f);
    }

    void Start()
    {
        self = GetComponent<RobotHealth>();
        sideDir = Random.value < 0.5f ? -1f : 1f;
        hesitateCooldown = Random.Range(2.5f, 5f);
    }

    void Update()
    {
        if (controller == null) return;
        retargetTimer -= Time.deltaTime;
        RobotHealth th = target != null ? target.GetComponent<RobotHealth>() : null;
        if (retargetTimer <= 0f || th == null || th.IsDead) PickTarget();
        // Tall wheels may still reach the floor upside down, but the weapon is useless there, so turn over if possible.
        if (controller.NeedsRighting || (controller.CanSelfRight && controller.transform.up.y < -0.5f)) { { Mood = "upright"; DriveUpright(); anchorTime = 0f; return; } }
        rightTimer = 0f;
        if (target == null) { controller.throttle = controller.steer = 0f; controller.weaponHeld = false; return; }

        Vector3 to = target.position - transform.position;
        to.y = 0f;
        float dist = to.magnitude;
        Vector3 dir = to.sqrMagnitude > 0.001f ? to.normalized : transform.forward;
        float angle = Vector3.SignedAngle(transform.forward, dir, Vector3.up);

        if (Escape(Time.deltaTime) || SpinUp(Time.deltaTime, dist)) { PitGuard(); return; }
        Mood = "attack";

        Vector3 inwardSelf, inwardTarget;
        float playerWall = RobotController.WallProximity(target.position, out inwardTarget);
        float selfWall = RobotController.WallProximity(transform.position, out inwardSelf);
        float speed = controller.body != null ? controller.body.linearVelocity.magnitude : 0f;

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        // Direction back into the arena and how strongly the nose points at a wall.
        float angleToInward = Vector3.SignedAngle(fwd, inwardSelf, Vector3.up);
        float steerInward = Mathf.Clamp(angleToInward / 35f, -1f, 1f);
        float facingWall = -Vector3.Dot(fwd, inwardSelf);
        // 0 = far from a wall, 1 = right against a wall.
        float wallWeight = Mathf.Clamp01((2.4f - selfWall) / 1.2f);

        pinTimer -= Time.deltaTime;
        // Is the enemy between the player and the wall (on the wall side)?
        bool enemyOnWallSide = Vector3.Dot(transform.position - target.position, inwardTarget) < 0.25f;
        bool playerAtWall = playerWall < 1.8f;

        // Do not push the player into a wall. If the player is near a wall and we are on the wall side
        // (or the player is flat on the wall), back away from the wall for a moment.
        if (reverseTimer <= 0f && pinTimer <= 0f && playerAtWall && dist < 2.2f && (enemyOnWallSide || playerWall < 0.95f))
        {
            reverseTimer = 0.65f;
            pinTimer = 1.0f;
            stuckTimer = 0f;
        }
        // Pushing hard but not moving (shoved against a wall or another robot): back off.
        if (reverseTimer <= 0f && Mathf.Abs(controller.throttle) > 0.2f && speed < 0.6f && selfWall < 1.2f)
        {
            reverseTimer = 0.5f;
            stuckTimer = 0f;
        }

        // The AI is not a perfect driver: short random hesitations give the player openings.
        hesitateCooldown -= Time.deltaTime;
        if (hesitateCooldown <= 0f && reverseTimer <= 0f)
        {
            float skill = MatchSettings.Level == Difficulty.Easy ? 0.6f : (MatchSettings.Level == Difficulty.Hard ? 2.2f : 1f);
            hesitateCooldown = Random.Range(2.5f, 5.5f) * skill;
            hesitateTimer = Random.Range(0.25f, 0.5f) / skill;
        }
        if (hesitateTimer > 0f) hesitateTimer -= Time.deltaTime;

        // Yaw torque is absolute, so a positive steer always turns the nose right (toward a positive angle).
        // Wider steering gain than a perfect driver, so it turns in looser arcs.
        float steerToTarget = Mathf.Clamp(angle / 42f, -1f, 1f);
        float throttle;
        float steer;

        if (reverseTimer > 0f)
        {
            reverseTimer -= Time.deltaTime;
            // While backing up, steer the other way so the nose swings back toward the arena centre.
            throttle = -0.95f;
            steer = wallWeight > 0.2f ? -steerInward : -steerToTarget;
        }
        else if (wallWeight > 0.35f && facingWall > 0.15f)
        {
            // Nose pointed into the wall and close to it: turn away and stop grinding into it.
            throttle = selfWall < 1.0f ? 0.2f : 0.45f;
            steer = steerInward;
        }
        else if (playerAtWall && !enemyOnWallSide && dist < 1.7f)
        {
            // Player is against a wall on our open side: ease off instead of shoving them flat.
            throttle = -0.3f;
            steer = steerToTarget;
        }
        else if (playerAtWall && !enemyOnWallSide && dist < 2.4f)
        {
            // Close but not pushing: approach gently so the player keeps room to drive out.
            throttle = 0.45f;
            steer = steerToTarget;
        }
        else if (Mathf.Abs(angle) > 100f)
        {
            // Player is behind: pivot on the spot instead of driving in circles around them.
            throttle = 0.15f;
            steer = angle >= 0f ? 1f : -1f;
        }
        else if (controller.Gripping)
        {
            // Beak in the other robot: drag it along backwards.
            throttle = -0.55f;
            steer = 0f;
        }
        else if (dist < 1.25f)
        {
            // Very close: ease off instead of grinding against the player.
            throttle = -0.25f;
            steer = steerToTarget;
        }
        else
        {
            // Drive at the player and steer toward them. Add a small weave so it does not lock into an orbit.
            throttle = 0.85f;
            steer = steerToTarget;
            sideTimer -= Time.deltaTime;
            if (sideTimer <= 0f)
            {
                sideTimer = Random.Range(1.0f, 2.2f);
                sideDir = -sideDir;
            }
            if (dist < 5f) steer += sideDir * 0.3f;
        }

        if (reverseTimer <= 0f) AvoidPosts(fwd, dist, ref throttle, ref steer);
        throttle *= Speed;

        if (hesitateTimer > 0f && reverseTimer <= 0f)
        {
            throttle *= 0.2f;
        }

        // Do not drive along the wall: blend the steering toward the arena centre.
        if (reverseTimer <= 0f && wallWeight > 0.01f)
        {
            steer = Mathf.Lerp(steer, steerInward, wallWeight * 0.8f);
        }
        // Slight steering wobble so the AI is not a laser-accurate driver.
        steer += Mathf.Sin(Time.time * 2.1f + sideDir * 3f) * 0.1f;

        AvoidHouses(fwd, ref throttle, ref steer);
        if (reverseTimer <= 0f)
        {
            if (Mathf.Abs(throttle) > 0.2f && speed < 0.9f)
            {
                stuckTimer += Time.deltaTime;
                if (stuckTimer > 0.9f)
                {
                    reverseTimer = 0.7f;
                    stuckTimer = 0f;
                }
            }
            else
            {
                stuckTimer = 0f;
            }
        }

        controller.throttle = throttle;
        controller.steer = Mathf.Clamp(steer, -1f, 1f);

        PitGuard();

        if (controller.config.IsSpinnerType())
        {
            // Spinners: start the weapon when close and keep it running for a few seconds.
            if (dist < 6.5f || reverseTimer > 0f) weaponTimer = 3f;
            else weaponTimer -= Time.deltaTime;
            // Upside down the weapon throws its own robot about, so it only runs for an attack.
            controller.weaponHeld = weaponTimer > 0f && (transform.up.y > 0f || dist < 3f);
        }
        else
        {
            // Arms fire when the target is in front and in reach, not at thin air.
            bool claw = controller.config.weaponType == WeaponType.Crusher;
            controller.weaponHeld = controller.Gripping || (dist < (claw ? 2.35f : 2.7f) && Mathf.Abs(angle) < (claw ? 26f : 40f));
        }
    }

    /// <summary>Steers clear of the open pit, forwards and backwards.</summary>
    void PitGuard()
    {
        if (!ArenaHazards.PitOpen) return;
        Vector3 to = ArenaHazards.PitCenter - transform.position; to.y = 0f;
        float d = to.magnitude;
        if (d > 3.4f || d < 0.01f) return;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float ahead = Vector3.Dot(fwd, to / d);
        if (ahead * controller.throttle <= 0.05f && d > 2.4f) return;
        if (ahead > 0f)
        {
            controller.throttle = d < 2.6f ? -0.9f : Mathf.Min(controller.throttle, 0.3f);
            controller.steer = Mathf.Clamp(Vector3.SignedAngle(fwd, -to / d, Vector3.up) / 35f, -1f, 1f);
        }
        else controller.throttle = 0.9f;
    }
}

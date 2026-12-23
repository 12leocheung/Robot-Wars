using UnityEngine;

/// <summary>Simple enemy driver: drives straight at the player, pivots when the player is behind it, and fires its weapon in range.</summary>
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

    void Start()
    {
        sideDir = Random.value < 0.5f ? -1f : 1f;
        hesitateCooldown = Random.Range(2.5f, 5f);
    }

    void Update()
    {
        if (controller == null || target == null) return;

        Vector3 to = target.position - transform.position;
        to.y = 0f;
        float dist = to.magnitude;
        Vector3 dir = to.sqrMagnitude > 0.001f ? to.normalized : transform.forward;
        float angle = Vector3.SignedAngle(transform.forward, dir, Vector3.up);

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
            hesitateCooldown = Random.Range(2.5f, 5.5f);
            hesitateTimer = Random.Range(0.2f, 0.4f);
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

        // Steer clear of the open pit.
        if (ArenaHazards.PitOpen)
        {
            Vector3 toPit = ArenaHazards.PitCenter - transform.position;
            toPit.y = 0f;
            float pd = toPit.magnitude;
            if (pd < 3.4f && pd > 0.01f && Vector3.Dot(fwd, toPit / pd) > 0.05f)
            {
                float awayAng = Vector3.SignedAngle(fwd, -toPit / pd, Vector3.up);
                steer = Mathf.Clamp(awayAng / 35f, -1f, 1f);
                throttle = Mathf.Min(throttle, 0.4f);
            }
        }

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

        if (controller.config != null && controller.config.IsSpinnerType())
        {
            // Spinners: start the weapon when close and keep it running for a few seconds.
            if (dist < 4.5f || reverseTimer > 0f) weaponTimer = 3f;
            else weaponTimer -= Time.deltaTime;
            controller.weaponHeld = weaponTimer > 0f;
        }
        else
        {
            controller.weaponHeld = dist < 4f || reverseTimer > 0f;
        }
    }
}

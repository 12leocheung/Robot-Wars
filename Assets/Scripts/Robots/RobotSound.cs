using UnityEngine;

/// <summary>Drive motors, spinning weapon and hydraulic pump of one robot. The pitch follows the real speed.</summary>
public class RobotSound : MonoBehaviour
{
    private RobotController robot;
    private RobotHealth health;
    private AudioSource motor, weapon;
    private float load;

    void Start()
    {
        robot = GetComponent<RobotController>();
        health = GetComponent<RobotHealth>();
        motor = GameAudio.Source(transform, "MotorSound", "motor", true);
        motor.volume = 0f;
        motor.time = Random.value * 0.9f;
        motor.Play();
        bool spins = robot.config.IsSpinnerType();
        if (!spins && robot.config.weaponType != WeaponType.Crusher) return;
        weapon = GameAudio.Source(transform, "WeaponSound", spins ? "spinner" : "hydraulic", true);
        weapon.volume = 0f;
        weapon.Play();
    }

    void Update()
    {
        bool dead = health != null && health.IsDead;
        float speed = dead ? 0f : robot.WheelSpeedShare;
        load = Mathf.MoveTowards(load, speed, Time.deltaTime * 3f);
        motor.volume = Mathf.Clamp01(load * 1.6f) * 0.24f;
        motor.pitch = 0.55f + load * 0.95f;
        if (weapon == null) return;
        if (robot.config.IsSpinnerType())
        {
            float spin = Mathf.Clamp01(robot.WeaponSpeedDeg / Mathf.Max(1f, robot.config.weaponSpinSpeed));
            weapon.volume = Mathf.Clamp01(spin * 1.5f) * 0.5f;
            weapon.pitch = 0.3f + spin * 1.15f;
        }
        else
        {
            // The pump labours as the pressure rises.
            float work = dead ? 0f : robot.ClawPressure;
            weapon.volume = Mathf.MoveTowards(weapon.volume, work > 0f ? 0.25f + 0.3f * work : 0f, Time.deltaTime * 3f);
            weapon.pitch = Mathf.MoveTowards(weapon.pitch, 1.15f - 0.35f * work, Time.deltaTime * 1.5f);
        }
    }
}

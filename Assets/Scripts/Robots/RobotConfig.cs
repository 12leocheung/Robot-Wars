using UnityEngine;

public enum WeaponType
{
    HorizontalBar,
    VerticalDisc,
    Drum,
    Hammer,
    Flipper,
    Crusher
}

/// <summary>Stats and identity of one combat robot. Lives on the robot prefab root.</summary>
public class RobotConfig : MonoBehaviour
{
    [Header("Identity")]
    public string robotName = "Robot";
    public string weaponName = "Weapon";
    public WeaponType weaponType = WeaponType.HorizontalBar;

    [Header("Stats")]
    public float maxHealth = 100f;
    public float driveSpeed = 6f;
    public float driveAccel = 16f;
    public float turnSpeed = 130f;
    public float mass = 120f;
    public float bodyWidth = 1.8f;
    public float bodyLength = 2.5f;

    [Header("Weapon")]
    public float weaponDamage = 14f;
    public float weaponSpinSpeed = 2000f;
    public float weaponTorque = 800f;

    [Header("Physics (set by RobotBuilder)")]
    public float wheelRadius = 0.28f;
    public Vector3 centerOfMass = new Vector3(0f, -0.09f, 0f);
    public float weaponRadius = 0.5f;
    public Vector3 weaponReach = Vector3.zero;
    public float weaponInertia = 2f;

    [Header("Pulse weapon timing (hammer / crusher / flipper)")]
    public float attackTime = 0.35f;
    public float returnTime = 0.6f;

    [Header("Colors (used by UI)")]
    public Color primaryColor = Color.red;
    public Color accentColor = Color.yellow;

    public bool IsSpinnerType()
    {
        return weaponType == WeaponType.HorizontalBar
            || weaponType == WeaponType.VerticalDisc
            || weaponType == WeaponType.Drum;
    }
}

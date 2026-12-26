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

    [Header("Wheels (set by RobotBuilder)")]
    public string wheelName = "Wheels";
    public string wheelNote = "";
    public float wheelWidth = 0.17f;
    public float tyreGrip = 1f;           // friction while it holds
    public float tyreSlideGrip = 0.78f;   // friction once it is sliding fast
    public float tyreStiffness = 700f;    // how sharply it answers, N per m/s of slip
    public float tyreSquash = 0.008f;     // how far it is pressed in at rest, m
    public float tyreDamping = 1f;        // low = bouncy
    public float wheelInertia = 0.9f;     // slow to spin up when high, kg m^2
    public float wheelMass = 7f;
    public float cutWear = 1f, bluntWear = 1f; // how fast blades and blows ruin it
    public bool metalWheels;
    public bool tracked;                // caterpillar tracks: both belts must go before it stops
    public Vector3[] skids = new Vector3[0]; // where a two-wheeled robot slides on its nose
    public string wheelCount = "4 WHEELS";
    public string build = "";           // one line about the machine, for the menu and the line-up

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

    /// <summary>Damage of one perfect blow. A crusher bites again and again, so its whole grip is counted.</summary>
    public float WeaponPunch { get { return RobotController.PunchOf(this); } }

    public bool IsSpinnerType()
    {
        return weaponType == WeaponType.HorizontalBar
            || weaponType == WeaponType.VerticalDisc
            || weaponType == WeaponType.Drum;
    }
}

using UnityEngine;

/// <summary>The figures of a robot as shown in the menus, in one place so that every page says the same.</summary>
public static class RobotStats
{
    public const int Speed = 0, Power = 1, Armour = 2, Hit = 3, Ready = 4, Grip = 5, Wheels = 6, Weight = 7;
    public static readonly string[] Names = { "TOP SPEED", "PULLING POWER", "ARMOUR", "WEAPON HIT", "WEAPON READY", "GRIP", "WHEEL STRENGTH", "WEIGHT" };

    /// <summary>Length of the bar, 0 to 1. Longer is always more (or quicker, for the weapon).</summary>
    public static float Share(RobotConfig b, int stat)
    {
        float v;
        switch (stat)
        {
            case Speed: v = Mathf.InverseLerp(3.2f, 8.6f, b.driveSpeed); break;
            case Power: v = Mathf.InverseLerp(1300f, 3200f, b.driveAccel * b.mass); break;
            case Armour: v = Mathf.InverseLerp(110f, 250f, b.maxHealth); break;
            case Hit: v = Mathf.InverseLerp(0f, 15f, b.WeaponPunch); break;
            case Ready: v = Mathf.InverseLerp(3f, 0.2f, ReadyTime(b)); break;
            case Grip: v = Mathf.InverseLerp(0.7f, 1.35f, b.tyreGrip); break;
            case Wheels: v = Mathf.InverseLerp(2.7f, 0.8f, b.cutWear + b.bluntWear); break;
            default: v = Mathf.InverseLerp(70f, 195f, b.mass); break;
        }
        return Mathf.Lerp(0.06f, 1f, v);
    }

    /// <summary>Seconds until a spinner is up to speed, or until an arm can strike again.</summary>
    static float ReadyTime(RobotConfig b)
    {
        return b.IsSpinnerType() ? 7.4f * b.weaponInertia * b.weaponSpinSpeed * Mathf.Deg2Rad / Mathf.Max(1f, b.weaponTorque) : b.attackTime + b.returnTime;
    }

    public static string Figure(RobotConfig b, int stat)
    {
        switch (stat)
        {
            case Speed: return (b.driveSpeed * 2.237f).ToString("F0") + " MPH";
            case Armour: return Mathf.RoundToInt(b.maxHealth).ToString();
            case Hit: return Mathf.RoundToInt(b.WeaponPunch).ToString();
            case Ready: return ReadyTime(b).ToString("F1") + " S";
            case Weight: return Mathf.RoundToInt(b.mass) + " KG";
            default: return Mathf.RoundToInt(Mathf.Lerp(1f, 10f, Share(b, stat))) + " / 10";
        }
    }
}

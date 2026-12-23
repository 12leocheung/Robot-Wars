#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Builds the 10 robot prefabs out of primitives, URP materials, rigidbodies and hinge joints.</summary>
public static class RobotFactory
{
    public class RobotSpec
    {
        public string name, weaponName;
        public WeaponType type;
        public Color p, s, a;
        public float mass, health, driveSpeed, driveAccel, turnSpeed, damage, spin, torque;
        public float bodyW, bodyH, bodyL, wheelR, barLen, wMass, attack, ret;
        public float limMin = -10f, limMax = 150f;
    }

    public static List<RobotSpec> Specs()
    {
        List<RobotSpec> l = new List<RobotSpec>();

        l.Add(new RobotSpec { name = "Ripsaw", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.55f, 0.03f, 0.03f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.72f, 0.08f),
            mass = 130f, health = 180f, driveSpeed = 6.5f, driveAccel = 18f, turnSpeed = 155f, damage = 16f, spin = 3600f, torque = 1100f,
            bodyW = 1.15f, bodyH = 0.42f, bodyL = 1.7f, wheelR = 0.28f, barLen = 1.44f, wMass = 30f, attack = 0.35f, ret = 0.6f });

        l.Add(new RobotSpec { name = "Dreadnought", weaponName = "Drum Spinner", type = WeaponType.Drum,
            p = new Color(0.16f, 0.2f, 0.27f), s = new Color(0.3f, 0.32f, 0.36f), a = new Color(0.95f, 0.42f, 0.06f),
            mass = 150f, health = 200f, driveSpeed = 5.6f, driveAccel = 15f, turnSpeed = 85f, damage = 14f, spin = 4200f, torque = 1200f,
            bodyW = 1.2f, bodyH = 0.46f, bodyL = 1.75f, wheelR = 0.3f, barLen = 0f, wMass = 40f, attack = 0.35f, ret = 0.6f });

        l.Add(new RobotSpec { name = "Nightmare", weaponName = "Vertical Disc", type = WeaponType.VerticalDisc,
            p = new Color(0.28f, 0.08f, 0.42f), s = new Color(0.72f, 0.72f, 0.78f), a = new Color(0.1f, 0.9f, 0.95f),
            mass = 115f, health = 160f, driveSpeed = 6.8f, driveAccel = 19f, turnSpeed = 210f, damage = 18f, spin = 3400f, torque = 1000f,
            bodyW = 1.05f, bodyH = 0.4f, bodyL = 1.6f, wheelR = 0.27f, barLen = 0f, wMass = 24f, attack = 0.35f, ret = 0.6f });

        l.Add(new RobotSpec { name = "Slammer", weaponName = "Pneumatic Hammer", type = WeaponType.Hammer,
            p = new Color(0.07f, 0.3f, 0.12f), s = new Color(0.06f, 0.06f, 0.07f), a = new Color(0.75f, 0.78f, 0.82f),
            mass = 140f, health = 185f, driveSpeed = 6f, driveAccel = 16f, turnSpeed = 100f, damage = 20f, spin = 900f, torque = 750f,
            bodyW = 1.15f, bodyH = 0.44f, bodyL = 1.7f, wheelR = 0.28f, barLen = 0f, wMass = 9f, attack = 0.3f, ret = 0.7f, limMin = -10f, limMax = 125f });

        l.Add(new RobotSpec { name = "The Ripper", weaponName = "Hydraulic Crusher", type = WeaponType.Crusher,
            p = new Color(0.38f, 0.04f, 0.05f), s = new Color(0.4f, 0.42f, 0.46f), a = new Color(0.9f, 0.15f, 0.1f),
            mass = 145f, health = 190f, driveSpeed = 5.8f, driveAccel = 15f, turnSpeed = 105f, damage = 17f, spin = 420f, torque = 900f,
            bodyW = 1.15f, bodyH = 0.44f, bodyL = 1.7f, wheelR = 0.28f, barLen = 0f, wMass = 12f, attack = 0.35f, ret = 0.55f, limMin = -35f, limMax = 22f });

        l.Add(new RobotSpec { name = "Firestorm", weaponName = "Flipper", type = WeaponType.Flipper,
            p = new Color(0.95f, 0.32f, 0.04f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.95f, 0.95f),
            mass = 125f, health = 180f, driveSpeed = 6.6f, driveAccel = 18f, turnSpeed = 180f, damage = 8f, spin = -760f, torque = 1300f,
            bodyW = 1.15f, bodyH = 0.4f, bodyL = 1.7f, wheelR = 0.28f, barLen = 0f, wMass = 9f, attack = 0.2f, ret = 0.5f, limMin = -82f, limMax = 4f });

        l.Add(new RobotSpec { name = "Tornado", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.05f, 0.3f, 0.34f), s = new Color(0.85f, 0.87f, 0.9f), a = new Color(1f, 0.55f, 0.08f),
            mass = 135f, health = 185f, driveSpeed = 6.2f, driveAccel = 17f, turnSpeed = 140f, damage = 14f, spin = 3900f, torque = 1000f,
            bodyW = 1.2f, bodyH = 0.44f, bodyL = 1.65f, wheelR = 0.29f, barLen = 1.3f, wMass = 26f, attack = 0.35f, ret = 0.6f });

        l.Add(new RobotSpec { name = "Panic", weaponName = "Flipper", type = WeaponType.Flipper,
            p = new Color(0.92f, 0.75f, 0.08f), s = new Color(0.06f, 0.06f, 0.07f), a = new Color(0.85f, 0.1f, 0.08f),
            mass = 120f, health = 170f, driveSpeed = 7f, driveAccel = 20f, turnSpeed = 220f, damage = 9f, spin = -800f, torque = 1200f,
            bodyW = 1.1f, bodyH = 0.38f, bodyL = 1.6f, wheelR = 0.27f, barLen = 0f, wMass = 8f, attack = 0.18f, ret = 0.45f, limMin = -84f, limMax = 4f });

        l.Add(new RobotSpec { name = "Chaos", weaponName = "Vertical Disc", type = WeaponType.VerticalDisc,
            p = new Color(0.48f, 0.62f, 0.08f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.72f, 0.1f),
            mass = 130f, health = 180f, driveSpeed = 6.4f, driveAccel = 18f, turnSpeed = 165f, damage = 17f, spin = 3800f, torque = 1050f,
            bodyW = 1.15f, bodyH = 0.42f, bodyL = 1.68f, wheelR = 0.28f, barLen = 0f, wMass = 24f, attack = 0.35f, ret = 0.6f });

        l.Add(new RobotSpec { name = "Tombstone", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.05f, 0.05f, 0.06f), s = new Color(0.62f, 0.08f, 0.08f), a = new Color(0.95f, 0.9f, 0.85f),
            mass = 160f, health = 210f, driveSpeed = 5.4f, driveAccel = 14f, turnSpeed = 70f, damage = 19f, spin = 3200f, torque = 1300f,
            bodyW = 1.1f, bodyH = 0.42f, bodyL = 1.85f, wheelR = 0.3f, barLen = 1.6f, wMass = 34f, attack = 0.35f, ret = 0.6f });

        return l;
    }
}
#endif

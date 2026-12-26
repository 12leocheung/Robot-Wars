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
        public WheelSpec wheel;
        public int wheels = 4;                 // 2, 4 or 6
        public Guard guard = Guard.Rail;
        public string build;                   // one line about the machine
    }

    /// <summary>What protects the wheels: a steel rail along the side, a deep skirt, a closed pod that hides the wheels inside the
    /// robot, or a mudguard over each wheel.</summary>
    public enum Guard { Rail, Skirt, Pod, Fender }

    public enum Tyre { Slick, Truck, Urethane, Tractor, Spiked, Balloon, Twin, Nylon, DirtBike, Honeycomb, Track }

    /// <summary>One kind of wheel: how it looks and how it behaves. Every robot has its own.</summary>
    public class WheelSpec
    {
        public Tyre tyre;
        public string name, note;
        public float r, width;                       // m, and width as a share of the radius
        public float grip = 1f, slide = 0.78f, stiff = 700f, squash = 0.008f, damping = 1f, inertia = 0.9f, mass = 7f, speed = 1f;
        public float cut = 1f, blunt = 1f;           // wear from blades and from blows
    }

    static WheelSpec Wheels(string robot)
    {
        switch (robot)
        {
            // Bar spinners keep their radius: the bar has to clear the front wheels.
            case "Ripsaw": return new WheelSpec { tyre = Tyre.Slick, name = "Racing slicks", note = "huge grip, but lets go suddenly", r = 0.28f, width = 0.82f, grip = 1.28f, slide = 0.68f, stiff = 850f, inertia = 0.95f, mass = 6.5f, cut = 1.45f, blunt = 0.9f };
            case "Dreadnought": return new WheelSpec { tyre = Tyre.Track, name = "Caterpillar tracks", note = "unstoppable push, slow, must be thrown to stop it", r = 0.29f, width = 0.72f, grip = 1.3f, slide = 1.12f, stiff = 800f, inertia = 1.6f, mass = 9f, speed = 0.9f, cut = 0.6f, blunt = 0.6f };
            case "Nightmare": return new WheelSpec { tyre = Tyre.Urethane, name = "Giant urethane wheels", note = "only two of them, but tall and very quick", r = 0.40f, width = 0.27f, grip = 1.3f, slide = 0.9f, stiff = 1100f, squash = 0.008f, inertia = 1.5f, mass = 8f, cut = 0.75f, blunt = 0.85f };
            case "Slammer": return new WheelSpec { tyre = Tyre.Tractor, name = "Six tractor tyres", note = "keep pulling even with one or two missing", r = 0.27f, width = 0.6f, grip = 1.06f, slide = 1f, stiff = 480f, squash = 0.01f, inertia = 1f, mass = 8f, speed = 0.97f, cut = 0.9f, blunt = 0.8f };
            case "The Ripper": return new WheelSpec { tyre = Tyre.Spiked, name = "Spiked steel wheels", note = "blades hardly hurt them, skid with sparks", r = 0.29f, width = 0.46f, grip = 1.14f, slide = 0.55f, stiff = 800f, squash = 0.006f, inertia = 1.35f, mass = 12f, cut = 0.35f, blunt = 0.95f };
            case "Firestorm": return new WheelSpec { tyre = Tyre.Balloon, name = "Internal balloon tyres", note = "hidden in side pods, soft once those are gone", r = 0.25f, width = 0.62f, grip = 1.16f, slide = 0.86f, stiff = 550f, squash = 0.012f, damping = 0.7f, inertia = 0.7f, mass = 4f, cut = 1.5f, blunt = 0.7f };
            case "Tornado": return new WheelSpec { tyre = Tyre.Twin, name = "Twin tyres", note = "two tyres on each hub, steady and strong", r = 0.29f, width = 0.8f, grip = 1.04f, slide = 0.86f, stiff = 750f, inertia = 1.15f, mass = 9f, cut = 0.65f, blunt = 0.75f };
            case "Panic": return new WheelSpec { tyre = Tyre.Nylon, name = "Nylon drift wheels", note = "fast and light, slide through corners", r = 0.26f, width = 0.42f, grip = 0.92f, slide = 0.72f, stiff = 700f, squash = 0.006f, inertia = 0.6f, mass = 3.5f, speed = 1.07f, cut = 0.7f, blunt = 1.05f };
            case "Chaos": return new WheelSpec { tyre = Tyre.DirtBike, name = "Dirt bike wheels", note = "tall and quick, blows break the spokes", r = 0.34f, width = 0.36f, grip = 1.08f, slide = 0.9f, stiff = 600f, squash = 0.01f, damping = 0.8f, inertia = 1f, mass = 4.5f, speed = 1.05f, cut = 0.9f, blunt = 1.25f };
            default: return new WheelSpec { tyre = Tyre.Honeycomb, name = "Two airless honeycombs", note = "no air inside, so nothing to burst", r = 0.3f, width = 0.7f, grip = 1.2f, slide = 0.92f, stiff = 900f, squash = 0.01f, inertia = 1.05f, mass = 8f, cut = 0.6f, blunt = 0.65f };
        }
    }

    public static List<RobotSpec> Specs()
    {
        List<RobotSpec> l = new List<RobotSpec>();

        l.Add(new RobotSpec { name = "Ripsaw", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.55f, 0.03f, 0.03f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.72f, 0.08f),
            mass = 120f, health = 170f, driveSpeed = 7f, driveAccel = 19f, turnSpeed = 165f, damage = 16f, spin = 3600f, torque = 1100f,
            bodyW = 1.05f, bodyH = 0.38f, bodyL = 1.66f, barLen = 1.44f, wMass = 30f, attack = 0.35f, ret = 0.6f,
            build = "Middleweight brawler with a long reach" });

        l.Add(new RobotSpec { name = "Dreadnought", weaponName = "Drum Spinner", type = WeaponType.Drum,
            p = new Color(0.16f, 0.2f, 0.27f), s = new Color(0.3f, 0.32f, 0.36f), a = new Color(0.95f, 0.42f, 0.06f),
            mass = 190f, health = 245f, driveSpeed = 4.9f, driveAccel = 14f, turnSpeed = 75f, damage = 17f, spin = 4200f, torque = 1300f,
            bodyW = 1.15f, bodyH = 0.4f, bodyL = 1.9f, barLen = 0f, wMass = 44f, attack = 0.35f, ret = 0.6f, guard = Guard.Skirt, wheels = 6,
            build = "A tank: slow, heavy and very hard to stop" });

        l.Add(new RobotSpec { name = "Nightmare", weaponName = "Giant Vertical Disc", type = WeaponType.VerticalDisc,
            p = new Color(0.28f, 0.08f, 0.42f), s = new Color(0.72f, 0.72f, 0.78f), a = new Color(0.1f, 0.9f, 0.95f),
            mass = 125f, health = 150f, driveSpeed = 6.6f, driveAccel = 19f, turnSpeed = 215f, damage = 21f, spin = 3400f, torque = 1050f,
            bodyW = 1f, bodyH = 0.4f, bodyL = 1.5f, barLen = 0f, wMass = 26f, attack = 0.35f, ret = 0.6f, guard = Guard.Fender, wheels = 2,
            build = "All weapon: a huge disc on two tall wheels" });

        l.Add(new RobotSpec { name = "Slammer", weaponName = "Pneumatic Hammer", type = WeaponType.Hammer,
            p = new Color(0.07f, 0.3f, 0.12f), s = new Color(0.06f, 0.06f, 0.07f), a = new Color(0.75f, 0.78f, 0.82f),
            mass = 165f, health = 215f, driveSpeed = 5.6f, driveAccel = 16f, turnSpeed = 95f, damage = 22f, spin = 900f, torque = 750f,
            bodyW = 1.05f, bodyH = 0.44f, bodyL = 1.98f, barLen = 0f, wMass = 9f, attack = 0.3f, ret = 0.7f, limMin = -10f, limMax = 125f, wheels = 6,
            build = "Long six-wheeled bruiser with a war hammer" });

        l.Add(new RobotSpec { name = "The Ripper", weaponName = "Hydraulic Crusher", type = WeaponType.Crusher,
            p = new Color(0.38f, 0.04f, 0.05f), s = new Color(0.4f, 0.42f, 0.46f), a = new Color(0.9f, 0.15f, 0.1f),
            mass = 145f, health = 190f, driveSpeed = 5.9f, driveAccel = 16f, turnSpeed = 120f, damage = 17f, spin = 420f, torque = 900f,
            bodyW = 1f, bodyH = 0.42f, bodyL = 1.82f, barLen = 0f, wMass = 12f, attack = 0.35f, ret = 0.55f, limMin = -35f, limMax = 22f, guard = Guard.Fender,
            build = "Narrow hunter that bites and does not let go" });

        l.Add(new RobotSpec { name = "Firestorm", weaponName = "Flipper", type = WeaponType.Flipper,
            p = new Color(0.95f, 0.32f, 0.04f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.95f, 0.95f),
            mass = 135f, health = 195f, driveSpeed = 6.4f, driveAccel = 18f, turnSpeed = 170f, damage = 14f, spin = -760f, torque = 1300f,
            bodyW = 1.08f, bodyH = 0.34f, bodyL = 1.66f, barLen = 0f, wMass = 9f, attack = 0.2f, ret = 0.5f, limMin = -82f, limMax = 4f, guard = Guard.Pod,
            build = "Wide and low, its wheels hidden inside the shell" });

        l.Add(new RobotSpec { name = "Tornado", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.05f, 0.3f, 0.34f), s = new Color(0.85f, 0.87f, 0.9f), a = new Color(1f, 0.55f, 0.08f),
            mass = 130f, health = 190f, driveSpeed = 6.8f, driveAccel = 20f, turnSpeed = 150f, damage = 13f, spin = 3900f, torque = 1000f,
            bodyW = 1.2f, bodyH = 0.3f, bodyL = 1.62f, barLen = 1.24f, wMass = 22f, attack = 0.35f, ret = 0.6f,
            build = "Flat box that drives just as well upside down" });

        l.Add(new RobotSpec { name = "Panic", weaponName = "Flipper", type = WeaponType.Flipper,
            p = new Color(0.92f, 0.75f, 0.08f), s = new Color(0.06f, 0.06f, 0.07f), a = new Color(0.85f, 0.1f, 0.08f),
            mass = 95f, health = 140f, driveSpeed = 8f, driveAccel = 24f, turnSpeed = 230f, damage = 12f, spin = -800f, torque = 1150f,
            bodyW = 1f, bodyH = 0.34f, bodyL = 1.52f, barLen = 0f, wMass = 8f, attack = 0.18f, ret = 0.45f, limMin = -84f, limMax = 4f, guard = Guard.Fender,
            build = "The lightest and fastest thing in the arena" });

        l.Add(new RobotSpec { name = "Chaos", weaponName = "Vertical Disc", type = WeaponType.VerticalDisc,
            p = new Color(0.48f, 0.62f, 0.08f), s = new Color(0.07f, 0.07f, 0.08f), a = new Color(0.95f, 0.72f, 0.1f),
            mass = 130f, health = 175f, driveSpeed = 6.6f, driveAccel = 18f, turnSpeed = 180f, damage = 17f, spin = 3800f, torque = 1050f,
            bodyW = 1.18f, bodyH = 0.46f, bodyL = 1.46f, barLen = 0f, wMass = 24f, attack = 0.35f, ret = 0.6f, guard = Guard.Fender,
            build = "Short and tall on dirt bike wheels" });

        l.Add(new RobotSpec { name = "Tombstone", weaponName = "Horizontal Bar", type = WeaponType.HorizontalBar,
            p = new Color(0.05f, 0.05f, 0.06f), s = new Color(0.62f, 0.08f, 0.08f), a = new Color(0.95f, 0.9f, 0.85f),
            mass = 155f, health = 185f, driveSpeed = 5.6f, driveAccel = 15f, turnSpeed = 95f, damage = 22f, spin = 3200f, torque = 1300f,
            bodyW = 1.1f, bodyH = 0.4f, bodyL = 1.8f, barLen = 1.6f, wMass = 38f, attack = 0.35f, ret = 0.6f, wheels = 2,
            build = "Two wheels, no frills and the hardest hit of all" });

        foreach (RobotSpec s in l) { s.wheel = Wheels(s.name); s.wheelR = s.wheel.r; s.driveSpeed *= s.wheel.speed; }
        return l;
    }
}
#endif

using UnityEngine;

/// <summary>How a blow lands. It decides what the damage does to the target.</summary>
public enum HitKind { Blunt, Cut, Stab, Fire }

/// <summary>Anything a weapon can damage: competitor robots and house robots.</summary>
public interface IHittable
{
    Transform transform { get; }
    bool IsDead { get; }
    Rigidbody Body { get; }
    void TakeDamage(float amount, Vector3 point, Vector3 dir, HitKind kind, RobotHealth attacker);
}

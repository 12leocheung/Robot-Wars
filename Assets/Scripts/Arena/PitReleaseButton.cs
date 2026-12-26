using UnityEngine;

/// <summary>The Arena Tyre and the Dial of Doom. Ramming the tyre swings the dial to one side: the pit opens, or a house robot goes rogue for ten seconds.</summary>
public class PitReleaseButton : MonoBehaviour
{
    public ArenaHazards hazards;
    public Transform tyre;
    public Transform dial;
    public float pressDepth = 0.16f;
    public float rogueSeconds = 10f;
    public float resetTime = 22f;

    private static readonly Collider[] buf = new Collider[16];
    private Vector3 rest;
    private float push, locked, dialAngle, dialTarget;

    void Start() { if (tyre != null) rest = tyre.localPosition; }

    bool Touched()
    {
        int n = Physics.OverlapBoxNonAlloc(tyre.position, new Vector3(0.6f, 0.55f, 0.3f), buf, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            RobotHealth r = buf[i].GetComponentInParent<RobotHealth>();
            if (r != null && !r.IsDead) return true;
        }
        return false;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        locked -= dt;
        bool touched = Touched();
        push = Mathf.MoveTowards(push, touched ? 1f : 0f, dt * (touched ? 9f : 2f));
        tyre.localPosition = rest + Vector3.forward * pressDepth * push;
        dialAngle = Mathf.MoveTowards(dialAngle, dialTarget, 240f * dt);
        if (dial != null) dial.localRotation = Quaternion.Euler(0f, 0f, dialAngle);
        if (locked <= 0f && dialTarget != 0f) dialTarget = 0f;
        if (touched && push > 0.6f && locked <= 0f) Press();
    }

    void Press()
    {
        // Locked for the first part of the match, so a fight is never over in seconds.
        ArenaGame game = ArenaGame.Instance;
        if (game != null && (!game.Fighting || !game.PitArmed)) return;
        locked = resetTime;
        HouseRobot rogue = ArenaHazards.PitOpen || Random.value < 0.5f ? HouseRobot.PickRogue(tyre.position) : null;
        if (rogue == null && ArenaHazards.PitOpen) return;
        dialTarget = rogue == null ? 62f : -62f;
        GameAudio.Play("rubber", tyre.position, 1f, 0.8f);
        GameAudio.Play("clunk", tyre.position, 0.9f, 0.8f);
        if (ArenaFX.Instance != null) ArenaFX.Instance.Sparks(tyre.position, Vector3.back, 0.8f);
        if (rogue == null) { hazards.OpenPit(); return; }
        rogue.GoRogue(rogueSeconds);
        if (game != null) game.Announce("ROGUE HOUSE ROBOT: " + rogue.DisplayName + "!");
    }
}

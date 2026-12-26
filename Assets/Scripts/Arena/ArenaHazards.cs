using UnityEngine;

/// <summary>The Pit: two trapdoors that swing down when the Arena Tyre is hit. Below them is a shaft deep enough for three robots on top of
/// each other. A robot that drops in is switched off at once; one thrown over the wall is out as well.</summary>
public class ArenaHazards : MonoBehaviour
{
    public static ArenaHazards Instance { get; private set; }

    public static readonly Vector3 PitCenter = new Vector3(0f, 0f, 7.2f);
    public static bool PitOpen { get { return Instance != null && Instance.pitOpen; } }

    /// <summary>Top of the pit floor.</summary>
    public const float PitDepth = -3.6f;

    [Tooltip("Left and right trapdoor, each turning about its outer edge.")]
    public Transform[] doors = new Transform[0];
    public float openTime = 0.55f;
    public Light glow;

    private const float DropY = -0.35f, Half = 1.45f;
    private bool pitOpen;
    private float openT;

    void Awake() { Instance = this; if (glow != null) glow.enabled = false; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public bool IsPitOpen { get { return pitOpen; } }

    public void OpenPit()
    {
        if (pitOpen) return;
        pitOpen = true;
        openT = 0f;
        GameAudio.Play("pit", PitCenter, 1f);
        if (glow != null) glow.enabled = true;
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null)
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; fx.SmokePuff(PitCenter + new Vector3(Mathf.Cos(a) * 1.25f, 0.1f, Mathf.Sin(a) * 1.25f)); }
    }

    void FixedUpdate()
    {
        if (pitOpen && openT < 1f)
        {
            openT = Mathf.Clamp01(openT + Time.fixedDeltaTime / openTime);
            // They fall open and bounce once against the shaft.
            float a = 90f * openT * openT - (openT > 0.7f ? 7f * Mathf.Sin((openT - 0.7f) / 0.3f * Mathf.PI) : 0f);
            for (int i = 0; i < doors.Length; i++)
                doors[i].GetComponent<Rigidbody>().MoveRotation(Quaternion.Euler(0f, 0f, i == 0 ? -a : a));
        }

        // Over the wall and into the trench: out of the match.
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y > 1.6f || (Mathf.Abs(p.x) < 13.5f && Mathf.Abs(p.z) < 13.5f && Mathf.Abs(p.x) + Mathf.Abs(p.z) < 24.2f)) continue;
            if (ArenaGame.Instance != null) ArenaGame.Instance.Announce("OUT OF THE ARENA!");
            rh.TakeDamage(9999f, p, Vector3.down, HitKind.Blunt, rh.LastAttacker);
        }

        if (!pitOpen) return;
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y > DropY || Mathf.Abs(p.x - PitCenter.x) > Half || Mathf.Abs(p.z - PitCenter.z) > Half) continue;
            // Power off the moment it drops in.
            rh.Eliminate();
            GameAudio.Play("smash", p, 0.6f, 0.8f);
            ArenaFX fx = ArenaFX.Instance;
            if (fx != null) for (int k = 0; k < 8; k++) fx.SmokePuff(PitCenter + new Vector3(Random.Range(-1f, 1f), -0.4f, Random.Range(-1f, 1f)));
        }
    }
}

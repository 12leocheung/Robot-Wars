using UnityEngine;

/// <summary>The Pit: a covered floor hole opened by a wall button. Robots that fall in are eliminated.</summary>
public class ArenaHazards : MonoBehaviour
{
    public static ArenaHazards Instance { get; private set; }

    public static readonly Vector3 PitCenter = new Vector3(0f, 0f, 9.8f);
    public static bool PitOpen { get { return Instance != null && Instance.pitOpen; } }

    public Transform pitCover;
    public Vector3 coverOpenOffset = new Vector3(2.95f, 0f, 0f);
    public float openTime = 0.9f;
    public float pitKillY = -1.05f;
    public float pitHalf = 1.7f;

    private bool pitOpen;
    private float openT;
    private Vector3 coverStart;
    private Rigidbody coverBody;

    void Awake()
    {
        Instance = this;
        if (pitCover != null)
        {
            coverStart = pitCover.position;
            coverBody = pitCover.GetComponent<Rigidbody>();
            // The painted stripe belongs to the cover and slides away with it.
            GameObject stripe = GameObject.Find("PitCoverStripe");
            if (stripe != null) stripe.transform.SetParent(pitCover, true);
        }
    }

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
        ArenaFX fx = ArenaFX.Instance;
        if (fx != null) fx.Sparks(PitCenter + Vector3.up * 0.3f, Vector3.up, 1.2f);
    }

    void FixedUpdate()
    {
        if (pitOpen && pitCover != null && openT < 1f)
        {
            openT = Mathf.Clamp01(openT + Time.fixedDeltaTime / Mathf.Max(0.1f, openTime));
            float e = Mathf.SmoothStep(0f, 1f, openT);
            Vector3 target = coverStart + coverOpenOffset * e;
            if (coverBody != null && coverBody.isKinematic) coverBody.MovePosition(target);
            else pitCover.position = target;
        }

        if (!pitOpen) return;
        for (int i = RobotHealth.All.Count - 1; i >= 0; i--)
        {
            RobotHealth rh = RobotHealth.All[i];
            if (rh == null || rh.IsDead) continue;
            Vector3 p = rh.transform.position;
            if (p.y > pitKillY) continue;
            if (Mathf.Abs(p.x - PitCenter.x) > pitHalf || Mathf.Abs(p.z - PitCenter.z) > pitHalf) continue;
            ArenaFX fx = ArenaFX.Instance;
            if (fx != null)
            {
                fx.SmokePuff(p + Vector3.up * 0.5f);
            }
            rh.TakeDamage(9999f, p, Vector3.down, HitKind.Fire, null);
        }
    }
}

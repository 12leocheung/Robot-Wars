using UnityEngine;

/// <summary>Game camera: chases the player's robot, rides on it, or watches the whole fight like a TV camera. Shakes on heavy impacts.</summary>
public class ArenaCamera : MonoBehaviour
{
    public Transform player;
    /// <summary>Slowly circles this point instead (start menu).</summary>
    public Transform orbit;
    /// <summary>Start menu: swings gently in front of the robot, which stands in the middle of the space beside the menu.</summary>
    public bool showcase;

    private Vector3 smoothPos, smoothLook, heading = Vector3.forward;
    private Quaternion smoothRot;
    private bool init;
    private CameraView lastView;
    private Camera cam;
    private float arenaFov, lens, orbitAngle = 200f;
    private RobotConfig config;
    private static float trauma;

    /// <summary>Adds camera shake. 0.1 is a knock, 0.5 is an explosion.</summary>
    public static void Shake(float amount) { trauma = Mathf.Clamp(trauma + amount, 0f, 0.6f); }

    void Awake()
    {
        cam = GetComponent<Camera>();
        arenaFov = cam != null ? cam.fieldOfView : 46f;
    }

    public void Follow(Transform robot)
    {
        player = robot;
        orbit = null;
        config = robot != null ? robot.GetComponent<RobotConfig>() : null;
        init = false;
        trauma = 0f;
    }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        if (orbit != null) { Orbit(dt); return; }
        if (player == null) return;
        CameraView view = MatchSettings.View;
        if (view != lastView) { init = false; lastView = view; }
        if (view == CameraView.FirstPerson) FirstPerson(dt);
        else if (view == CameraView.ThirdPerson) Chase(dt);
        else Arena(dt);
        init = true;

        trauma = Mathf.MoveTowards(trauma, 0f, dt * 0.9f);
        float s = trauma * trauma, t = Time.unscaledTime * 22f;
        Vector3 shake = new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, 0f) * s;
        if (view == CameraView.Arena) shake *= 1.6f;
        transform.SetPositionAndRotation(smoothPos + smoothRot * shake * 0.4f, smoothRot * Quaternion.Euler(shake.y * 5f, shake.x * 5f, (Mathf.PerlinNoise(t, t) - 0.5f) * s * 6f));
    }

    void Lens(float fov, float near)
    {
        if (cam == null) return;
        cam.fieldOfView = fov;
        cam.nearClipPlane = near;
    }

    void Orbit(float dt)
    {
        if (showcase)
        {
            // The same width of floor on every shape of screen.
            float half = 0.612f, shape = cam != null ? cam.aspect : 1.78f;
            Lens(2f * Mathf.Rad2Deg * Mathf.Atan(half / shape), 0.1f);
            orbitAngle += dt;
            Vector3 spot = orbit.position + Vector3.up * 0.1f;
            transform.position = spot + Quaternion.Euler(20f, 214f + Mathf.Sin(orbitAngle * 0.4f) * 16f, 0f) * Vector3.back * 6.4f;
            transform.rotation = Quaternion.LookRotation(spot - transform.position) * Quaternion.Euler(0f, -14.5f, 0f);
            return;
        }
        Lens(38f, 0.1f);
        orbitAngle += dt * 9f;
        Vector3 look = orbit.position + Vector3.up * 0.15f;
        transform.position = look + Quaternion.Euler(14f, orbitAngle, 0f) * Vector3.back * 5.2f;
        // The robot sits to the right of the menu.
        transform.rotation = Quaternion.LookRotation(look - transform.position) * Quaternion.Euler(0f, -11f, 0f);
    }

    /// <summary>Direction the robot faces on the floor. Holds steady while the robot tumbles.</summary>
    Vector3 FlatForward()
    {
        Vector3 f = player.forward;
        if (Mathf.Abs(f.y) > 0.75f) return heading;
        f.y = 0f;
        return f.normalized;
    }

    void Chase(float dt)
    {
        Lens(58f, 0.12f);
        heading = init ? Vector3.Slerp(heading, FlatForward(), 1f - Mathf.Exp(-5f * dt)) : FlatForward();
        heading.y = 0f;
        heading.Normalize();
        Vector3 at = player.position;
        at.y = Mathf.Clamp(at.y, 0f, 2.5f);
        Vector3 focus = at + Vector3.up * 0.5f;
        Vector3 want = at - heading * 4.7f + Vector3.up * 2.7f;
        want.x = Mathf.Clamp(want.x, -12.5f, 12.5f);
        want.z = Mathf.Clamp(want.z, -12.5f, 12.5f);
        // Stay on this side of gantries and posts.
        Vector3 line = want - focus;
        RaycastHit hit;
        if (Physics.SphereCast(focus, 0.2f, line.normalized, out hit, line.magnitude, RobotController.SolidMask, QueryTriggerInteraction.Ignore))
            want = focus + line.normalized * Mathf.Max(1.2f, hit.distance);
        // Backed into a wall: rise to look down on the robot instead of sitting inside it.
        float flat = new Vector2(want.x - at.x, want.z - at.z).magnitude;
        want.y += Mathf.Clamp01((3.4f - flat) / 3f) * 1.3f;
        smoothPos = init ? Vector3.Lerp(smoothPos, want, 1f - Mathf.Exp(-9f * dt)) : want;
        Vector3 look = at + heading * 1.6f + Vector3.up * 0.25f;
        smoothLook = init ? Vector3.Lerp(smoothLook, look, 1f - Mathf.Exp(-12f * dt)) : look;
        smoothRot = Quaternion.LookRotation(smoothLook - smoothPos);
    }

    void FirstPerson(float dt)
    {
        Lens(72f, 0.04f);
        heading = FlatForward();
        bool upright = player.up.y > 0.3f;
        // Camera mast on the robot, beside any arm that sits in the middle of the deck.
        Vector3 mount = new Vector3(0f, 0.56f, -0.1f);
        if (config != null)
        {
            if (config.weaponType == WeaponType.Hammer || config.weaponType == WeaponType.Crusher) mount = new Vector3(0.38f, 0.62f, 0.2f);
            else if (config.weaponType == WeaponType.VerticalDisc) mount = new Vector3(0f, 0.95f, -0.35f);
        }
        // Rides with the robot, but stays the right way up when the robot does not.
        smoothPos = upright ? player.TransformPoint(mount) : player.position + Vector3.up * 0.7f;
        Vector3 fwd = upright ? player.forward : heading;
        Quaternion want = Quaternion.LookRotation(fwd, upright ? Vector3.Slerp(Vector3.up, player.up, 0.5f) : Vector3.up) * Quaternion.Euler(9f, 0f, 0f);
        smoothRot = init ? Quaternion.Slerp(smoothRot, want, 1f - Mathf.Exp(-16f * dt)) : want;
    }

    void Arena(float dt)
    {
        // Frame every robot still in the fight.
        Bounds b = new Bounds(player.position, Vector3.zero);
        foreach (RobotHealth h in RobotHealth.All) if (!h.IsDead && h.transform.position.y > -1f) b.Encapsulate(h.transform.position);
        Vector3 mid = b.center;
        mid.y = Mathf.Clamp(mid.y, 0f, 1.5f);
        float sep = new Vector2(b.size.x, b.size.z).magnitude;
        float dist = Mathf.Clamp(7.6f + sep * 0.75f, 7.6f, 17f);
        float high = 3.7f + sep * 0.30f, full = Mathf.Sqrt(dist * dist + high * high);
        Vector3 want = mid + new Vector3(0f, high, -dist);
        // Never look through the fence. Where there is no room to stand back, the camera goes up and looks down over it,
        // and below the lighting rig a wider lens makes up for what is still missing.
        want.x = Mathf.Clamp(want.x, -12f, 12f);
        want.z = Mathf.Max(want.z, Mathf.Min(-12.6f, mid.z - 1.6f));
        float back = mid.z - want.z;
        want.y = Mathf.Clamp(mid.y + Mathf.Sqrt(Mathf.Max(0f, full * full - back * back)), mid.y + high, 9.4f);
        float wide = Mathf.Min(62f, 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(arenaFov * 0.5f * Mathf.Deg2Rad) * Mathf.Max(1f, full / (want - mid).magnitude)));
        lens = init ? Mathf.Lerp(lens, wide, 1f - Mathf.Exp(-3f * dt)) : wide;
        Lens(lens, 0.3f);
        smoothPos = init ? Vector3.Lerp(smoothPos, want, 1f - Mathf.Exp(-3f * dt)) : want;
        smoothLook = init ? Vector3.Lerp(smoothLook, mid + Vector3.up * 0.25f, 1f - Mathf.Exp(-6f * dt)) : mid;
        smoothRot = Quaternion.LookRotation(smoothLook - smoothPos);
    }
}

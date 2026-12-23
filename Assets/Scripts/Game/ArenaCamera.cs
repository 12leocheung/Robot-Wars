using UnityEngine;

/// <summary>Broadcast style camera: a long lens that keeps both robots in view and shakes on heavy impacts.</summary>
public class ArenaCamera : MonoBehaviour
{
    public Transform a;
    public Transform b;

    private Vector3 smoothPos;
    private Vector3 smoothLook;
    private bool init;
    private static float trauma;

    /// <summary>Adds camera shake. 0.1 is a knock, 0.5 is an explosion.</summary>
    public static void Shake(float amount) { trauma = Mathf.Clamp(trauma + amount, 0f, 0.8f); }

    public void SetTargets(Transform player, Transform enemy)
    {
        a = player;
        b = enemy;
        init = false;
        trauma = 0f;
    }

    void LateUpdate()
    {
        if (a == null || b == null) return;

        Vector3 mid = (a.position + b.position) * 0.5f;
        mid.y = Mathf.Clamp(mid.y, 0f, 1.5f);
        float sep = Vector3.Distance(a.position, b.position);
        float dist = Mathf.Clamp(7.6f + sep * 0.75f, 7.6f, 17f);
        Vector3 desired = mid + new Vector3(0f, 3.7f + sep * 0.30f, -dist);

        if (!init)
        {
            smoothPos = desired;
            smoothLook = mid;
            init = true;
        }
        float dt = Time.unscaledDeltaTime;
        smoothPos = Vector3.Lerp(smoothPos, desired, 1f - Mathf.Exp(-3f * dt));
        smoothLook = Vector3.Lerp(smoothLook, mid + Vector3.up * 0.25f, 1f - Mathf.Exp(-6f * dt));

        trauma = Mathf.MoveTowards(trauma, 0f, dt * 0.9f);
        float s = trauma * trauma, t = Time.unscaledTime * 22f;
        Vector3 shake = new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, 0f) * s;
        transform.position = smoothPos + shake * 0.8f;
        Vector3 look = smoothLook - smoothPos;
        if (look.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(look, Vector3.up) * Quaternion.Euler(shake.y * 6f, shake.x * 6f, (Mathf.PerlinNoise(t, t) - 0.5f) * s * 8f);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Skips drawing what nobody can see: the parts inside a robot cast no shadow of their own, and from across the arena
/// they are not drawn at all. A part that is torn off is drawn normally again.</summary>
public class RobotDetail : MonoBehaviour
{
    class Part { public MeshRenderer r; public float range; public bool hidden; }

    /// <summary>Small parts deep inside the hull.</summary>
    public static readonly string[] Deep = { "Radio", "PowerSwitch", "RemovableLink", "DriveTrain", "WeaponPower" };
    static readonly string[] Shown = { "Battery", "Engine", "Motherboard" };

    private readonly List<Part> parts = new List<Part>();
    private float next;

    void Start()
    {
        foreach (Transform t in transform)
        {
            bool deep = System.Array.IndexOf(Deep, t.name) >= 0;
            if (!deep && System.Array.IndexOf(Shown, t.name) < 0) continue;
            foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                parts.Add(new Part { r = r, range = deep ? 6.5f : 11f });
            }
        }
        next = Time.unscaledTime + Random.value * 0.2f;
    }

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.2f;
        Camera cam = Camera.main;
        if (cam == null) return;
        // A long lens brings the robot closer.
        float far = Vector3.Distance(cam.transform.position, transform.position) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 0.554f;
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            Part p = parts[i];
            bool loose = p.r == null || !p.r.transform.IsChildOf(transform);
            bool hide = !loose && far > p.range + (p.hidden ? -0.5f : 0.5f);
            if (p.r != null && hide != p.hidden) p.r.forceRenderingOff = p.hidden = hide;
            if (!loose) continue;
            if (p.r != null) p.r.shadowCastingMode = ShadowCastingMode.On;
            parts.RemoveAt(i);
        }
    }
}

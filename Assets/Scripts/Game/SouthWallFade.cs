using UnityEngine;

/// <summary>Hides the south polycarbonate screens while the camera looks through them, so the robots stay visible.</summary>
public class SouthWallFade : MonoBehaviour
{
    private Renderer[] renderers = new Renderer[0];
    private bool shown = true;

    public static void Ensure()
    {
        if (ArenaGame.Instance == null) return;
        if (ArenaGame.Instance.GetComponent<SouthWallFade>() == null)
            ArenaGame.Instance.gameObject.AddComponent<SouthWallFade>();
    }

    void Awake()
    {
        GameObject go = GameObject.Find("Screen_S");
        if (go != null) renderers = go.GetComponentsInChildren<Renderer>();
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        bool show = cam.transform.position.z > -11.5f;
        if (show == shown) return;
        shown = show;
        foreach (Renderer r in renderers) if (r != null) r.enabled = show;
    }
}

using UnityEngine;

/// <summary>Wall button that opens the pit when a robot hits it.</summary>
public class PitReleaseButton : MonoBehaviour
{
    public ArenaHazards hazards;
    public Transform buttonVisual;
    public Renderer buttonRenderer;
    public float pressDepth = 0.12f;

    private bool pressed;
    private Vector3 buttonStart;
    private float timer;

    void Start()
    {
        if (buttonVisual != null) buttonStart = buttonVisual.localPosition;
    }

    void OnTriggerEnter(Collider other)
    {
        if (pressed) return;
        RobotHealth rh = other.GetComponentInParent<RobotHealth>();
        if (rh == null || rh.IsDead) return;
        Press();
    }

    void Press()
    {
        // The release is locked for the first part of the match, so a fight is never over in seconds.
        if (pressed || (ArenaGame.Instance != null && !ArenaGame.Instance.PitArmed)) return;
        pressed = true;
        timer = 0f;
        if (hazards != null) hazards.OpenPit();
        if (buttonRenderer != null)
        {
            Color green = new Color(0.15f, 0.9f, 0.28f, 1f);
            buttonRenderer.material.SetColor("_BaseColor", green);
            buttonRenderer.material.SetColor("_EmissionColor", green * 2.5f);
        }
    }

    void Update()
    {
        if (!pressed)
        {
            // Also check by distance so a slow or sleeping robot still sets the button off.
            for (int i = 0; i < RobotHealth.All.Count; i++)
            {
                RobotHealth rh = RobotHealth.All[i];
                if (rh == null || rh.IsDead) continue;
                Vector3 p = rh.transform.position;
                float dx = p.x - transform.position.x;
                float dz = p.z - transform.position.z;
                if (Mathf.Abs(dx) < 1.25f && Mathf.Abs(dz) < 1.35f && p.y > -0.5f)
                {
                    Press();
                    break;
                }
            }
        }
        if (!pressed || buttonVisual == null) return;
        if (timer < 1f)
        {
            timer = Mathf.Clamp01(timer + Time.deltaTime * 6f);
            buttonVisual.localPosition = Vector3.Lerp(buttonStart, buttonStart + new Vector3(0f, 0f, -pressDepth), timer);
        }
    }
}

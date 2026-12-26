using UnityEngine;

/// <summary>Makes a caterpillar track run: the belt is stored in a few positions between two pads, and the one that fits the
/// turning of its sprocket is shown.</summary>
public class TrackBelt : MonoBehaviour
{
    public Mesh[] steps;
    public Transform wheel;         // the sprocket that drives it
    public float pitch = 0.07f;     // distance between two pads
    public float radius = 0.2f;

    private RobotController robot;
    private MeshFilter mf;
    private float run;
    private int shown = -1;

    void Start() { robot = GetComponentInParent<RobotController>(); mf = GetComponent<MeshFilter>(); }

    void LateUpdate()
    {
        if (robot == null || wheel == null || steps == null || steps.Length == 0) return;
        run = Mathf.Repeat(run + robot.WheelOmega(wheel) * radius * Time.deltaTime, pitch);
        int k = Mathf.Min((int)(run / pitch * steps.Length), steps.Length - 1);
        if (k == shown) return;
        shown = k;
        mf.sharedMesh = steps[k];
    }
}

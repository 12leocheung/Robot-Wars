using UnityEngine;

/// <summary>A hydraulic ram that really pushes the arm: the cylinder swings on its foot and the rod slides out to the arm.</summary>
public class RamLink : MonoBehaviour
{
    public Transform arm;       // what the rod pushes
    public Vector3 lug;         // where on the arm
    public Transform rod;
    public float rodLength = 0.3f;

    void LateUpdate() { Pose(); }

    public void Pose()
    {
        if (arm == null || rod == null || arm.parent != transform.parent) return;
        Vector3 to = arm.TransformPoint(lug) - transform.position;
        if (to.sqrMagnitude < 1e-4f) return;
        transform.rotation = Quaternion.LookRotation(to, transform.parent.up);
        rod.localPosition = new Vector3(0f, 0f, to.magnitude - rodLength);
    }
}

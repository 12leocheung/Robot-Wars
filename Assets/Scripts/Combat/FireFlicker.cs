using UnityEngine;

/// <summary>Unsteady light from a burning robot.</summary>
public class FireFlicker : MonoBehaviour
{
    public float power = 5f;
    private Light l;
    private float seed;

    void Awake() { l = GetComponent<Light>(); seed = Random.value * 50f; }

    void Update()
    {
        if (l != null) l.intensity = power * (0.55f + 0.9f * Mathf.PerlinNoise(seed, Time.time * 9f));
    }
}

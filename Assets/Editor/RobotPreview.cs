#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Temporary helper: stages all robot prefabs in the running scene for screenshot review.</summary>
public static class RobotPreview
{
    static GameObject stage;

    public static void Stage(int from, int to, string view)
    {
        if (stage != null) Object.Destroy(stage);
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root != null) root.SetActive(false);
        }

        stage = new GameObject("PreviewStage");
        GameObject camGo = new GameObject("PreviewCam");
        camGo.transform.SetParent(stage.transform, false);
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 100f;
        camGo.AddComponent<AudioListener>();
        if (view == "top")
        {
            camGo.transform.position = new Vector3(0f, 12f, 0.2f);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.orthographic = true;
            cam.orthographicSize = 3.6f;
        }
        else if (view == "side")
        {
            cam.fieldOfView = 30f;
            camGo.transform.position = new Vector3(17f, 2.2f, 0f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.4f, 0f) - camGo.transform.position);
        }
        else
        {
            cam.fieldOfView = 34f;
            camGo.transform.position = new Vector3(0f, 3.0f, 10.5f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.5f, 0.2f) - camGo.transform.position);
        }

        GameObject lightGo = new GameObject("PreviewLight");
        lightGo.transform.SetParent(stage.transform, false);
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.4f;
        light.color = Color.white;
        lightGo.transform.rotation = Quaternion.Euler(48f, 205f, 0f);
        light.shadows = LightShadows.Soft;

        GameObject fillGo = new GameObject("PreviewFill");
        fillGo.transform.SetParent(stage.transform, false);
        Light fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.55f;
        fill.color = new Color(0.75f, 0.82f, 1f);
        fillGo.transform.rotation = Quaternion.Euler(35f, 20f, 0f);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.SetParent(stage.transform, false);
        floor.transform.position = new Vector3(0f, -0.01f, 0f);
        floor.transform.localScale = new Vector3(5f, 1f, 5f);

        GameObject[] prefabs = Resources.LoadAll<GameObject>("Robots");
        List<GameObject> pool = new List<GameObject>();
        foreach (GameObject p in prefabs) if (p != null) pool.Add(p);
        pool.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        for (int i = from; i < Mathf.Min(to, pool.Count); i++)
        {
            int k = i - from;
            float x, z;
            if (view == "side")
            {
                x = 0f;
                z = (k - 2f) * 3.1f;
            }
            else
            {
                x = (k - 2f) * 2.7f;
                z = 0f;
            }
            GameObject go = Object.Instantiate(pool[i], new Vector3(x, 0.30f, z), Quaternion.identity);
            go.transform.SetParent(stage.transform, true);
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            foreach (RobotController rc in go.GetComponentsInChildren<RobotController>(true)) rc.enabled = false;
            foreach (HingeJoint hj in go.GetComponentsInChildren<HingeJoint>(true)) hj.useMotor = false;
        }
    }
}
#endif

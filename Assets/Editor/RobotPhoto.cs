#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Takes a studio photo of robot prefabs inside the open arena without changing the scene.</summary>
public static class RobotPhoto
{
    public static string Shoot(string[] names, float spacing, float yaw, Vector3 cam, Vector3 look, float fov, string file, int w = 1280, int h = 720)
    {
        GameObject stage = new GameObject("PhotoStage") { hideFlags = HideFlags.DontSave };
        RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Camera c = Camera.main;
        Vector3 p0 = c.transform.position; Quaternion r0 = c.transform.rotation; float f0 = c.fieldOfView;
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(RobotBuilder.RobotDir + "/" + names[i] + ".prefab");
                GameObject go = Object.Instantiate(pf, new Vector3((i - (names.Length - 1) * 0.5f) * spacing, 0.295f, 0f), Quaternion.Euler(0f, yaw, 0f), stage.transform);
                foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.hideFlags = HideFlags.DontSave;
            }
            foreach (ReflectionProbe rp in Object.FindObjectsByType<ReflectionProbe>()) rp.RenderProbe();
            c.transform.position = cam;
            c.transform.LookAt(look);
            c.fieldOfView = fov;
            c.targetTexture = rt;
            c.Render(); c.Render();
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            RenderTexture.active = null;
            c.targetTexture = null;
            c.transform.SetPositionAndRotation(p0, r0);
            c.fieldOfView = f0;
            Object.DestroyImmediate(stage);
            Object.DestroyImmediate(rt);
        }
        return Path.GetFullPath(file);
    }
}
#endif

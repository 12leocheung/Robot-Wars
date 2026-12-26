#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>Draws the Game view at exactly the size of its window. With a fixed size such as "4K UHD" on a smaller screen most of
/// the work goes into pixels that are thrown away, and the shrunken picture looks jagged.</summary>
[InitializeOnLoad]
public static class GameViewSize
{
    static GameViewSize() { EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredPlayMode) Fit(); }; }

    public static void Fit()
    {
        try
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type t = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            PropertyInfo index = t.GetProperty("selectedSizeIndex", f), low = t.GetProperty("lowResolutionForAspectRatios", f), target = t.GetProperty("targetSize", f), sync = t.GetProperty("vSyncEnabled", f);
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll(t))
            {
                Vector2 size = (Vector2)target.GetValue(w, null), room = w.position.size * EditorGUIUtility.pixelsPerPoint;
                if (size.x > room.x * 1.05f || size.y > room.y * 1.05f)
                {
                    Debug.Log("Game view was drawing " + size.x + " x " + size.y + " in a window of " + Mathf.RoundToInt(room.x) + " x " + Mathf.RoundToInt(room.y) + ". Switched to Free Aspect.");
                    index.SetValue(w, 0, null); // Free Aspect
                }
                // On a scaled display this option draws at reduced size and stretches the picture.
                if ((int)index.GetValue(w, null) == 0 && (bool)low.GetValue(w, null)) low.SetValue(w, false, null);
                // In step with the screen every picture is shown for the same time.
                if (sync != null && !(bool)sync.GetValue(w, null)) sync.SetValue(w, true, null);
                w.Repaint();
            }
        }
        catch (Exception e) { Debug.LogWarning("GameViewSize: " + e.Message); }
    }
}
#endif

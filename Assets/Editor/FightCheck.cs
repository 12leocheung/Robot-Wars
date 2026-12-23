#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Play-mode check: two AI drivers fight, hits and the frame rate go to Library/fight.log.</summary>
public static class FightCheck
{
    const string Log = "Library/fight.log";

    public static string Run(float maxSeconds, float shotEvery)
    {
        if (!Application.isPlaying) return "needs play mode";
        RobotController p = null, e = null;
        foreach (RobotController r in Object.FindObjectsByType<RobotController>())
        {
            if (r.name.StartsWith("Player_")) p = r;
            if (r.name.StartsWith("Enemy_")) e = r;
        }
        Object.Destroy(p.GetComponent<RobotPlayerInput>());
        RobotBrain b = p.gameObject.AddComponent<RobotBrain>();
        b.controller = p; b.target = e.transform;
        RobotHealth ph = p.GetComponent<RobotHealth>(), eh = e.GetComponent<RobotHealth>();
        File.WriteAllText(Log, p.name + " vs " + e.name + " scale=" + ((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline).renderScale + " " + Screen.width + "x" + Screen.height + "\n");
        ph.OnDamaged += (h, a) => { if (a > 3f) Add("player -" + a.ToString("F1")); };
        eh.OnDamaged += (h, a) => { if (a > 3f) Add("enemy -" + a.ToString("F1")); };
        float t0 = Time.realtimeSinceStartup, next = 1f, over = -1f, worst = 0f, last = t0;
        int f0 = Time.frameCount, lastFrame = f0, shot = 0;
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            float now = Time.realtimeSinceStartup, t = now - t0;
            bool gone = !Application.isPlaying || p == null || e == null;
            if (!gone && Time.frameCount != lastFrame) { if (t > 1f) worst = Mathf.Max(worst, now - last); last = now; lastFrame = Time.frameCount; }
            if (!gone && over < 0f && !p.inputEnabled) { over = t; Add("ROUND OVER"); }
            if (gone || t > maxSeconds || (over >= 0f && t > over + 2f))
            {
                EditorApplication.update -= cb;
                Add("END t=" + t.ToString("F0") + " fps=" + ((Time.frameCount - f0) / t).ToString("F1") + " worst=" + (worst * 1000f).ToString("F0") + "ms");
                return;
            }
            if (t < next) return;
            next = t + shotEvery;
            ScreenCapture.CaptureScreenshot("Captures/f" + (++shot) + ".png");
            Add("P" + State(p, ph) + "  E" + State(e, eh));
        };
        EditorApplication.update += cb;
        return File.ReadAllText(Log);
    }

    static void Add(string s) { File.AppendAllText(Log, Time.time.ToString("F1") + " " + s + "\n"); }

    static string State(RobotController r, RobotHealth h)
    {
        return r.transform.position.ToString("F1") + " up" + r.transform.up.y.ToString("F1") + " hp" + h.currentHealth.ToString("F0") + "/" + h.config.maxHealth + " wpn" + r.WeaponSpeedDeg.ToString("F0") + (r.powerCut ? " NOPOWER" : "");
    }
}
#endif

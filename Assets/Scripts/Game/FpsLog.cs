using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Self-test for the finished game: "RobotWars.exe -fpslog out.txt" plays one fight on its own, writes the frame rate
/// every five seconds (options: -bots 6, -view 0 to 2, -seconds 40), saves a picture next to the file and quits. Does nothing without that option.</summary>
public class FpsLog : MonoBehaviour
{
    private string path;
    private readonly List<float> times = new List<float>();
    private string log = "";
    private float start = -1f, part;
    private bool shot;
    private double gpu, cpu;
    private int timed;
    private float seconds = 40f;
    private readonly FrameTiming[] ft = new FrameTiming[1];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        string[] a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, "-fpslog");
        if (Application.isEditor || i < 0 || i + 1 >= a.Length) return;
        GameObject go = new GameObject("FpsLog");
        DontDestroyOnLoad(go);
        FpsLog me = go.AddComponent<FpsLog>();
        me.path = Path.GetFullPath(a[i + 1]);
        me.seconds = Option(a, "-seconds", 40);
        MatchSettings.Bots = Mathf.Clamp(Option(a, "-bots", MatchSettings.Bots), MatchSettings.MinBots, MatchSettings.MaxBots);
        MatchSettings.View = (CameraView)Mathf.Clamp(Option(a, "-view", (int)MatchSettings.View), 0, 2);
        RobotDamageVisual.MarksOn = Option(a, "-marks", 1) != 0;
        ArenaFX.GrindOn = Option(a, "-grind", 1) != 0;
        MatchSettings.StatsAlwaysOn = true;
        ArenaGame.LoadFight();
    }

    static int Option(string[] a, string name, int normal)
    {
        int i = Array.IndexOf(a, name), v;
        return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out v) ? v : normal;
    }

    void Update()
    {
        ArenaGame g = ArenaGame.Instance;
        if (g != null) g.Ready(); // nobody is there to press the button
        if (g == null || (start < 0f && !g.Fighting)) return;
        float now = Time.realtimeSinceStartup;
        if (start < 0f)
        {
            start = part = now;
            GameObject me = g.fighters[0].go;
            RobotPlayerInput hands = me.GetComponent<RobotPlayerInput>();
            if (hands != null) hands.enabled = false;
            if (me.GetComponent<RobotBrain>() == null) me.AddComponent<RobotBrain>().controller = me.GetComponent<RobotController>();
            foreach (ArenaGame.Fighter f in g.fighters) f.health.config.maxHealth = f.health.currentHealth = 2000f;
            return;
        }
        times.Add(Time.unscaledDeltaTime * 1000f);
        if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { gpu += ft[0].gpuFrameTime; cpu += ft[0].cpuMainThreadFrameTime; timed++; }
        if (!shot && now - start > 12f) { shot = true; ScreenCapture.CaptureScreenshot(Path.ChangeExtension(path, ".png")); }
        if (now - part < 5f) return;
        times.Sort();
        float sum = 0f;
        int late = 0;
        foreach (float t in times) { sum += t; if (t > 22f) late++; }
        log += Mathf.RoundToInt(now - start) + "s fps " + (1000f * times.Count / sum).ToString("F1") + " median " + times[times.Count / 2].ToString("F1") + " p95 " + times[(int)(times.Count * 0.95f)].ToString("F1") + " max " + times[times.Count - 1].ToString("F0")
            + " gpu " + (gpu / Math.Max(1, timed)).ToString("F1") + " cpu " + (cpu / Math.Max(1, timed)).ToString("F1") + " late " + (100f * late / times.Count).ToString("F1") + "% lines " + ResolutionCap.Lines + "/" + Screen.height + " rays " + (2 - RayTracingFeature.Coarse) + "\n";
        times.Clear();
        gpu = cpu = 0; timed = 0;
        part = now;
        if (now - start < seconds) return;
        File.WriteAllText(path, log);
        Application.Quit();
    }
}

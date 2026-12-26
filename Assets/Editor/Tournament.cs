#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Play-mode balance check: AI fights with the camera off and time sped up (the physics step is unchanged). Results go to Library/tournament.log.</summary>
public static class Tournament
{
    const string Log = "Library/tournament.log";
    const float Limit = 180f;

    class Side { public int wheels; public GameObject go; public RobotController c; public RobotHealth h; public int hits; public float dealt, env, top, flipped; public string name; }

    static int Lost(Side s)
    {
        int left = 0;
        foreach (Transform t in s.go.transform) if (t.name.StartsWith("Wheel_")) left++;
        return s.wheels - left;
    }

    public static string Run(int offsets, float maxRealSeconds, int first = 0)
    {
        if (!Application.isPlaying) return "needs play mode";
        ArenaGame game = Object.FindAnyObjectByType<ArenaGame>();
        game.enabled = false;
        foreach (RobotController r in Object.FindObjectsByType<RobotController>()) Object.Destroy(r.gameObject);
        foreach (HouseRobot h in Object.FindObjectsByType<HouseRobot>()) h.gameObject.SetActive(MatchSettings.HouseRobots);
        Camera cam = Camera.main;
        cam.enabled = false;
        GameObject[] pf = Resources.LoadAll<GameObject>("Robots");
        List<int[]> pairs = new List<int[]>();
        for (int o = 1; o <= offsets; o++) for (int i = 0; i < pf.Length; i++) pairs.Add(new[] { i, (i + o * 3 - 2) % pf.Length });
        float[] win = new float[pf.Length], fights = new float[pf.Length], hits = new float[pf.Length], dealt = new float[pf.Length];
        File.WriteAllText(Log, "");
        float t0 = Time.realtimeSinceStartup, start = 0f, down0 = 0f, down1 = 0f;
        int n = first - 1;
        Side a = null, b = null;
        Time.timeScale = 8f;
        EditorApplication.CallbackFunction cb = null;
        int lastFrame = Time.frameCount;
        cb = () =>
        {
            if (!Application.isPlaying) { EditorApplication.update -= cb; return; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (a != null)
            {
                float t = Time.time - start;
                Track(a); Track(b);
                down0 = Down(a) ? down0 + Time.deltaTime : 0f;
                down1 = Down(b) ? down1 + Time.deltaTime : 0f;
                bool end = a.h.IsDead || b.h.IsDead || down0 > 10f || down1 > 10f || t > Limit;
                if (!end) return;
                int w = a.h.IsDead || down0 > 10f ? 1 : (b.h.IsDead || down1 > 10f ? 0 : -1);
                string how = a.h.IsDead || b.h.IsDead ? "KO" : (t > Limit ? "TIME" : "COUNT");
                int[] p = pairs[n];
                fights[p[0]]++; fights[p[1]]++;
                if (w >= 0) win[p[w]]++; else { win[p[0]] += 0.5f; win[p[1]] += 0.5f; }
                hits[p[0]] += a.hits; hits[p[1]] += b.hits; dealt[p[0]] += a.dealt; dealt[p[1]] += b.dealt;
                File.AppendAllText(Log, a.name + " v " + b.name + ": " + how + " " + (w < 0 ? "-" : (w == 0 ? a.name : b.name)) + " t=" + t.ToString("F0") + "s hits " + a.hits + "/" + b.hits + " dealt " + a.dealt.ToString("F0") + "/" + b.dealt.ToString("F0") + " arena/fire/falls " + a.env.ToString("F0") + "/" + b.env.ToString("F0") + " maxY " + a.top.ToString("F1") + "/" + b.top.ToString("F1") + " wheels lost (a wreck loses the rest) " + Lost(a) + "/" + Lost(b) + " flipped " + a.flipped.ToString("F0") + "/" + b.flipped.ToString("F0") + "s\n");
                Object.Destroy(a.go); Object.Destroy(b.go);
                foreach (Rigidbody rb in Object.FindObjectsByType<Rigidbody>())
                    if (rb.transform.parent == null && rb.GetComponent<RobotController>() == null && rb.mass < 60f && !rb.isKinematic) Object.Destroy(rb.gameObject);
                a = b = null;
                return;
            }
            n++;
            if (n >= pairs.Count || Time.realtimeSinceStartup - t0 > maxRealSeconds)
            {
                EditorApplication.update -= cb;
                Time.timeScale = 1f;
                cam.enabled = true;
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < pf.Length; i++) sb.AppendLine(pf[i].name.PadRight(12) + " wins " + win[i] + "/" + fights[i] + "  hits/fight " + (hits[i] / Mathf.Max(1f, fights[i])).ToString("F1") + "  dealt/fight " + (dealt[i] / Mathf.Max(1f, fights[i])).ToString("F0"));
                File.AppendAllText(Log, sb + "END fights=" + n + " real=" + (Time.realtimeSinceStartup - t0).ToString("F0") + "s\n");
                return;
            }
            start = Time.time; down0 = down1 = 0f;
            a = Make(pf[pairs[n][0]], -3f, 90f);
            b = Make(pf[pairs[n][1]], 3f, -90f);
            Link(a, b); Link(b, a);
        };
        EditorApplication.update += cb;
        return "started " + pairs.Count;
    }

    static Side Make(GameObject pf, float x, float yaw)
    {
        Side s = new Side { go = Object.Instantiate(pf, new Vector3(x, 0.33f, 0f), Quaternion.Euler(0f, yaw, 0f)), name = pf.name };
        s.c = s.go.GetComponent<RobotController>(); s.h = s.go.GetComponent<RobotHealth>();
        foreach (Transform t in s.go.transform) if (t.name.StartsWith("Wheel_")) s.wheels++;
        s.c.inputEnabled = true;
        return s;
    }

    static void Link(Side s, Side o)
    {
        RobotBrain br = s.go.AddComponent<RobotBrain>();
        br.controller = s.c; br.target = o.go.transform;
        o.h.OnDamaged += (h, amount) => { if (h.LastAttacker == s.h && h.LastAttackedAt == Time.time) s.dealt += amount; else s.env += amount; if (amount > 5f) s.hits++; };
    }

    static void Track(Side s)
    {
        s.top = Mathf.Max(s.top, s.go.transform.position.y);
        if (s.go.transform.up.y < 0.3f) s.flipped += Time.deltaTime;
    }

    static bool Down(Side s) { return s.c.powerCut || s.c.DriveLost || s.c.NeedsRighting || (s.c.GroundedWheels == 0 && s.c.body.linearVelocity.magnitude < 0.5f); }
}
#endif

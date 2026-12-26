#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Play-mode check of the nasty cases: robots missing the wheels of one side, spinner against spinner, house robots crushing robots in a corner,
/// and three robots in the pit.</summary>
public static class StressCheck
{
    /// <summary>Lowest point of the hull boxes above the floor.</summary>
    static float Low(GameObject go)
    {
        float low = 999f;
        foreach (BoxCollider b in go.GetComponentsInChildren<BoxCollider>())
        {
            if (!b.enabled || b.attachedRigidbody != go.GetComponent<Rigidbody>()) continue;
            for (int i = 0; i < 8; i++)
                low = Mathf.Min(low, b.transform.TransformPoint(b.center + Vector3.Scale(b.size * 0.5f, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))).y);
        }
        return low;
    }

    /// <summary>All ten robots: wheels of the left side off, then drives and turns for six seconds. Then every wheel off.</summary>
    public static string Sides()
    {
        MethodInfo fu = typeof(RobotController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        SimulationMode old = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 99.5f, 0f); floor.transform.localScale = new Vector3(200f, 1f, 200f);
        StringBuilder sb = new StringBuilder();
        try
        {
            List<RobotController> rs = new List<RobotController>();
            GameObject[] pf = Resources.LoadAll<GameObject>("Robots");
            for (int i = 0; i < pf.Length; i++) rs.Add(Object.Instantiate(pf[i], new Vector3((i - 4.5f) * 9f, 100.33f, 0f), Quaternion.identity).GetComponent<RobotController>());
            float[] low = new float[rs.Count], first = new float[rs.Count];
            System.Action<float> run = sec =>
            {
                for (int n = 0; n < sec * 100f; n++)
                {
                    foreach (RobotController r in rs) fu.Invoke(r, null);
                    Physics.Simulate(0.01f);
                    for (int i = 0; i < rs.Count; i++) low[i] = Mathf.Min(low[i], Low(rs[i].gameObject) - 100f);
                }
            };
            for (int i = 0; i < rs.Count; i++) low[i] = 999f;
            run(1f);
            low.CopyTo(first, 0);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < rs.Count; i++)
                {
                    low[i] = 999f;
                    RobotDamageVisual v = rs[i].GetComponent<RobotDamageVisual>();
                    foreach (string w in pass == 0 ? new[] { "Wheel_FL", "Wheel_ML", "Wheel_RL" } : new[] { "Wheel_FR", "Wheel_MR", "Wheel_RR" })
                    {
                        if (!v.HasWheel(w)) continue;
                        if (!rs[i].config.tracked) { v.LoseWheel(rs[i].transform.Find(w), rs[i].transform.right * (pass == 0 ? -1f : 1f), 3f, null); continue; }
                        // Tracks are thrown by hurting them.
                        RobotHealth h = rs[i].GetComponent<RobotHealth>(); h.config.maxHealth = h.currentHealth = 9000f;
                        for (int k = 0; k < 40 && h.WheelFraction(w) > 0f; k++) h.TakeDamage(12f, rs[i].transform.Find(w).position + rs[i].transform.right * (pass == 0 ? -0.2f : 0.2f), rs[i].transform.right * (pass == 0 ? 1f : -1f), HitKind.Cut, null);
                    }
                    rs[i].throttle = 1f;
                }
                run(2f); foreach (RobotController r in rs) r.steer = 1f;
                run(1.5f); foreach (RobotController r in rs) { r.steer = -1f; r.throttle = -1f; }
                run(1.5f);
                for (int i = 0; i < rs.Count; i++)
                {
                    if (pass == 0) sb.Append(rs[i].name.Replace("(Clone)", "").PadRight(12) + "hull low at start " + (first[i] * 100f).ToString("F1"));
                    else sb.Append("");
                    first[i] = low[i];
                    sb.Append(" cm, pass " + pass + " low " + (low[i] * 100f).ToString("F1") + " working " + rs[i].WorkingWheels + " lost " + rs[i].DriveLost + " tilt " + Vector3.Angle(rs[i].transform.up, Vector3.up).ToString("F0") + "\n");
                    rs[i].steer = 0f;
                }
            }
            foreach (RobotController r in rs) Object.DestroyImmediate(r.gameObject);
        }
        finally { foreach (Debris d in Object.FindObjectsByType<Debris>()) Object.DestroyImmediate(d.gameObject); Object.DestroyImmediate(floor); Physics.simulationMode = old; }
        return sb.ToString();
    }

    /// <summary>Runs in real time (about 25 seconds); results in Library/stress.log.</summary>
    public static string Arena()
    {
        if (!Application.isPlaying) return "needs play mode";
        const string log = "Library/stress.log";
        if (File.Exists(log)) File.Delete(log);
        Object.FindAnyObjectByType<ArenaGame>().enabled = false;
        foreach (RobotController r in Object.FindObjectsByType<RobotController>()) Object.Destroy(r.gameObject);
        StringBuilder sb = new StringBuilder();
        HouseRobot[] hs = Object.FindObjectsByType<HouseRobot>();
        List<GameObject> bots = new List<GameObject>();
        string[] names = { "Panic", "Firestorm", "Tombstone", "Ripsaw" };
        float[] low = { 9f, 9f, 9f, 9f }, hurt = new float[4], shove = new float[4];
        Vector3[] start = new Vector3[4];
        for (int i = 0; i < hs.Length; i++)
        {
            Vector3 c = new Vector3(Mathf.Sign(hs[i].transform.position.x), 0f, Mathf.Sign(hs[i].transform.position.z));
            hs[i].Body.position = hs[i].transform.position = c * 8.4f; hs[i].Body.rotation = hs[i].transform.rotation = Quaternion.LookRotation(c);
            GameObject go = Object.Instantiate(Resources.Load<GameObject>("Robots/" + names[i]), c * 10.7f + Vector3.up * 0.33f, Quaternion.LookRotation(Quaternion.Euler(0f, 60f, 0f) * c));
            bots.Add(go);
            RobotHealth h = go.GetComponent<RobotHealth>(); h.config.maxHealth = h.currentHealth = 4000f;
            hs[i].maxHealth = 260f;
            start[i] = hs[i].transform.position;
        }
        List<GameObject> pit = new List<GameObject>();
        float t0 = Time.time, next = 0f; int stage = 0; float[] outAt = new float[3], inAt = new float[3];
        Time.timeScale = 2f;
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!Application.isPlaying) { EditorApplication.update -= cb; return; }
            float t = Time.time - t0;
            if (stage == 0 && t > 0.6f) { for (int i = 0; i < 4; i++) hs[i].TakeDamage(12f, hs[i].transform.position + Vector3.up, Vector3.forward, HitKind.Blunt, bots[i].GetComponent<RobotHealth>()); stage = 1; ArenaHazards.Instance.OpenPit(); next = t + 1.5f; }
            for (int i = 0; i < 4; i++) { low[i] = Mathf.Min(low[i], Low(bots[i])); if (hs[i].Angry) shove[i] = Mathf.Max(shove[i], hs[i].Anger); }
            if (stage >= 1 && stage < 4 && t > next)
            {
                GameObject g = Object.Instantiate(Resources.Load<GameObject>("Robots/" + new[] { "Slammer", "Ripsaw", "Dreadnought" }[stage - 1]), ArenaHazards.PitCenter + Vector3.up * 0.6f, Quaternion.Euler(0f, stage * 35f, 0f));
                pit.Add(g); int k = stage - 1; inAt[k] = t; g.GetComponent<RobotHealth>().OnDied += h => outAt[k] = Time.time - t0;
                next = t + 3f; stage++;
            }
            if (t < 20f) return;
            EditorApplication.update -= cb;
            Time.timeScale = 1f;
            for (int i = 0; i < 4; i++) sb.AppendLine(hs[i].DisplayName.PadRight(13) + " vs " + names[i].PadRight(10) + " lowest hull " + (low[i] * 100f).ToString("F1") + " cm, damage dealt " + (4000f - bots[i].GetComponent<RobotHealth>().currentHealth).ToString("F0") + ", anger " + shove[i].ToString("F2") + ", house at " + hs[i].transform.position.ToString("F1") + " bot at " + bots[i].transform.position.ToString("F1") + " in arena " + (bots[i].transform.position.y > -0.2f));
            for (int i = 0; i < pit.Count; i++) sb.AppendLine("pit " + i + " " + pit[i].name + " dropped " + inAt[i].ToString("F1") + " switched off " + outAt[i].ToString("F1") + " lowest point y " + Low(pit[i]).ToString("F2") + " speed " + pit[i].GetComponent<Rigidbody>().linearVelocity.magnitude.ToString("F2"));
            File.WriteAllText(log, sb + "END");
        };
        EditorApplication.update += cb;
        return "started";
    }

    /// <summary>Two robots with their weapons at full speed drive into each other (real time, about 6 seconds); results in Library/clash.log.</summary>
    public static string Clash(string a, string b)
    {
        const string log = "Library/clash.log";
        if (File.Exists(log)) File.Delete(log);
        Object.FindAnyObjectByType<ArenaGame>().enabled = false;
        foreach (RobotController r in Object.FindObjectsByType<RobotController>()) Object.Destroy(r.gameObject);
        RobotController[] c = new RobotController[2];
        float[] top = new float[2], full = new float[2]; string hits = "";
        for (int i = 0; i < 2; i++)
        {
            c[i] = Object.Instantiate(Resources.Load<GameObject>("Robots/" + (i == 0 ? a : b)), new Vector3(0f, 0.33f, i == 0 ? -5f : 3f), Quaternion.Euler(0f, i * 180f, 0f)).GetComponent<RobotController>();
            c[i].inputEnabled = true; int k = i;
            RobotHealth h = c[i].GetComponent<RobotHealth>(); full[i] = h.currentHealth;
            h.OnDamaged += (x, amount) => hits += (k == 0 ? a : b) + " -" + amount.ToString("F0") + "  ";
        }
        float t0 = Time.time;
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!Application.isPlaying) { EditorApplication.update -= cb; return; }
            float t = Time.time - t0;
            for (int i = 0; i < 2; i++) { c[i].weaponHeld = true; c[i].throttle = t > 4f && hits == "" ? 1f : 0f; if (hits != "") top[i] = Mathf.Max(top[i], c[i].body.linearVelocity.magnitude); }
            if (t < 8f) return;
            EditorApplication.update -= cb;
            File.WriteAllText(log, hits + "\nspeeds after " + top[0].ToString("F1") + " / " + top[1].ToString("F1") + " health " + (c[0].GetComponent<RobotHealth>().currentHealth / full[0]).ToString("P0") + " / " + (c[1].GetComponent<RobotHealth>().currentHealth / full[1]).ToString("P0") + " at " + c[0].transform.position + c[1].transform.position + "\nEND");
        };
        EditorApplication.update += cb;
        return "started";
    }
}
#endif

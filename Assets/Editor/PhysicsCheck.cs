#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

/// <summary>Play-mode check of the drive and weapon physics. Steps the simulation directly, so ten seconds of driving take about one.</summary>
public static class PhysicsCheck
{
    static MethodInfo fixedUpdate;

    static void Step(List<RobotController> rs, float seconds, System.Action each = null)
    {
        int n = Mathf.RoundToInt(seconds / Time.fixedDeltaTime);
        for (int i = 0; i < n; i++)
        {
            foreach (RobotController r in rs) fixedUpdate.Invoke(r, null);
            Physics.Simulate(Time.fixedDeltaTime);
            if (each != null) each();
        }
    }

    public static string Run()
    {
        if (!Application.isPlaying) return "needs play mode";
        fixedUpdate = typeof(RobotController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        SimulationMode old = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        GameObject root = new GameObject("PhysicsCheck");
        StringBuilder sb = new StringBuilder("dt=" + Time.fixedDeltaTime + "\n");
        try
        {
            // A private test floor far above the arena.
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(0f, 99.5f, 0f);
            floor.transform.localScale = new Vector3(200f, 1f, 200f);
            List<RobotController> rs = new List<RobotController>();
            List<Vector3> home = new List<Vector3>();
            GameObject[] pf = Resources.LoadAll<GameObject>("Robots");
            for (int i = 0; i < pf.Length; i++)
            {
                Vector3 p = new Vector3((i - 4.5f) * 9f, 100.33f, 0f);
                home.Add(p);
                rs.Add(Object.Instantiate(pf[i], p, Quaternion.identity, root.transform).GetComponent<RobotController>());
            }
            int c = rs.Count;
            string[] line = new string[c];
            Step(rs, 1f);
            for (int i = 0; i < c; i++) line[i] = rs[i].name.Replace("(Clone)", "").PadRight(12) + " y=" + (rs[i].transform.position.y - 100f).ToString("F3") + " wheels=" + rs[i].GroundedWheels + " pitch=" + Vector3.Angle(rs[i].transform.up, Vector3.up).ToString("F1");

            float[] tTop = new float[c], tilt = new float[c]; float t = 0f;
            foreach (RobotController r in rs) r.throttle = 1f;
            Step(rs, 2.5f, () => { t += Time.fixedDeltaTime; for (int i = 0; i < c; i++) { if (tTop[i] == 0f && rs[i].body.linearVelocity.z > rs[i].config.driveSpeed * 0.85f) tTop[i] = t; tilt[i] = Mathf.Max(tilt[i], Vector3.Angle(rs[i].transform.up, Vector3.up)); } });
            float[] z = new float[c];
            for (int i = 0; i < c; i++) { line[i] += " | v=" + rs[i].body.linearVelocity.z.ToString("F1") + "/" + rs[i].config.driveSpeed + " t85=" + tTop[i].ToString("F2") + " tilt=" + tilt[i].ToString("F0"); z[i] = rs[i].transform.position.z; rs[i].throttle = 0f; }
            Step(rs, 1.5f);
            for (int i = 0; i < c; i++) line[i] += " stop=" + (rs[i].transform.position.z - z[i]).ToString("F1") + "m";

            foreach (RobotController r in rs) r.steer = 1f;
            Step(rs, 1.5f);
            for (int i = 0; i < c; i++) { line[i] += " | yaw=" + (rs[i].body.angularVelocity.y * Mathf.Rad2Deg).ToString("F0") + "/" + rs[i].config.turnSpeed; rs[i].steer = 0f; tilt[i] = 0f; }
            Step(rs, 0.8f);

            foreach (RobotController r in rs) r.weaponHeld = true;
            float[] peak = new float[c], t80 = new float[c]; t = 0f;
            Step(rs, 5f, () => { t += Time.fixedDeltaTime; for (int i = 0; i < c; i++) { peak[i] = Mathf.Max(peak[i], rs[i].WeaponSpeedDeg); if (t80[i] == 0f && rs[i].WeaponSpeedDeg > 0.8f * Mathf.Abs(rs[i].config.weaponSpinSpeed)) t80[i] = t; tilt[i] = Mathf.Max(tilt[i], Vector3.Angle(rs[i].transform.up, Vector3.up)); } });
            for (int i = 0; i < c; i++) { line[i] += " | wpn=" + peak[i].ToString("F0") + "/" + rs[i].config.weaponSpinSpeed + " t80=" + t80[i].ToString("F2") + " tilt=" + tilt[i].ToString("F0"); tilt[i] = 0f; rs[i].steer = 1f; rs[i].throttle = 0.6f; }
            Step(rs, 2f, () => { for (int i = 0; i < c; i++) tilt[i] = Mathf.Max(tilt[i], Vector3.Angle(rs[i].transform.up, Vector3.up)); });
            for (int i = 0; i < c; i++)
            {
                line[i] += " gyroTilt=" + tilt[i].ToString("F0");
                rs[i].steer = rs[i].throttle = 0f; rs[i].weaponHeld = false;
            }
            Step(rs, 2f);
            // Drop everything upside down.
            for (int i = 0; i < c; i++)
            {
                Transform w = rs[i].transform.Find("Weapon");
                rs[i].transform.SetPositionAndRotation(home[i] + Vector3.up * 0.5f, Quaternion.Euler(0f, 0f, 176f));
                rs[i].body.linearVelocity = rs[i].body.angularVelocity = Vector3.zero;
                Rigidbody wb = w.GetComponent<Rigidbody>(); wb.linearVelocity = wb.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            float[] up = new float[c]; t = 0f;
            Step(rs, 9f, () => { t += Time.fixedDeltaTime; for (int i = 0; i < c; i++) { if (rs[i].transform.up.y > 0.9f) { if (up[i] == 0f) up[i] = t; } else up[i] = 0f; } });
            for (int i = 0; i < c; i++) sb.AppendLine(line[i] + " | righted=" + (up[i] > 0f ? up[i].ToString("F1") + "s" : "NO") + " y=" + (rs[i].transform.position.y - 100f).ToString("F2"));
        }
        finally
        {
            Object.Destroy(root);
            Physics.simulationMode = old;
        }
        return sb.ToString();
    }
}
#endif

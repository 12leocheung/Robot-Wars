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

    /// <summary>Drives every robot into a wall and an angled corner wall with the weapon running. Reports how far any part of the weapon gets into them.</summary>
    public static string Solid()
    {
        if (!Application.isPlaying) return "needs play mode";
        fixedUpdate = typeof(RobotController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        SimulationMode old = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        StringBuilder sb = new StringBuilder();
        try
        {
            foreach (GameObject pf in Resources.LoadAll<GameObject>("Robots"))
            {
                sb.Append(pf.name.PadRight(12));
                for (int k = 0; k < 2; k++)
                {
                    Vector3 pos = k == 0 ? new Vector3(3f, 0.31f, 8f) : new Vector3(8.2f, 0.31f, 8.2f);
                    Quaternion rot = Quaternion.Euler(0f, k * 45f, 0f);
                    GameObject go = Object.Instantiate(pf, pos, rot);
                    List<RobotController> rs = new List<RobotController> { go.GetComponent<RobotController>() };
                    Transform w = go.transform.Find("Weapon");
                    rs[0].weaponHeld = true;
                    Step(rs, 1.5f);
                    float top = rs[0].WeaponSpeedDeg, deep = 0f;
                    rs[0].throttle = 1f;
                    Step(rs, 2.5f, () =>
                    {
                        foreach (Collider c in w.GetComponentsInChildren<Collider>())
                        {
                            if (!c.enabled) continue;
                            foreach (Collider o in Physics.OverlapBox(c.bounds.center, c.bounds.extents, Quaternion.identity, RobotController.SolidMask, QueryTriggerInteraction.Ignore))
                            {
                                Vector3 d; float depth;
                                if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out d, out depth)) deep = Mathf.Max(deep, depth);
                            }
                        }
                    });
                    sb.Append(k == 0 ? " | wall" : " | corner").Append(" depth=" + (deep * 100f).ToString("F1") + "cm wpn " + top.ToString("F0") + "->" + rs[0].WeaponSpeedDeg.ToString("F0") + " z=" + go.transform.position.z.ToString("F2"));
                    Object.DestroyImmediate(go);
                }
                sb.AppendLine();
            }
        }
        finally { Physics.simulationMode = old; }
        return sb.ToString();
    }

    static GameObject Hall(out SimulationMode old)
    {
        fixedUpdate = typeof(RobotController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        old = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        GameObject root = new GameObject("PhysicsCheck");
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.SetParent(root.transform);
        floor.transform.position = new Vector3(0f, 99.5f, 0f);
        floor.transform.localScale = new Vector3(200f, 1f, 200f);
        return root;
    }

    /// <summary>The claw robot drives up to a victim, holds the button and then drags it backwards.</summary>
    public static string Claw()
    {
        if (!Application.isPlaying) return "needs play mode";
        SimulationMode old;
        GameObject root = Hall(out old);
        GameObject claw = Resources.Load<GameObject>("Robots/The Ripper");
        StringBuilder sb = new StringBuilder();
        try
        {
            foreach (string victim in new[] { "Panic", "Tombstone", "Chaos" })
                for (int k = 0; k < 4; k++)
                {
                    bool fights = k == 3;
                    GameObject a = Object.Instantiate(claw, new Vector3(0f, 100.31f, 0f), Quaternion.identity, root.transform);
                    GameObject b = Object.Instantiate(Resources.Load<GameObject>("Robots/" + victim), new Vector3(0f, 100.31f, 2.9f), Quaternion.Euler(0f, k == 0 ? 90f : k == 1 ? 0f : 180f, 0f), root.transform);
                    RobotController ra = a.GetComponent<RobotController>(), rb = b.GetComponent<RobotController>();
                    b.GetComponent<RobotHealth>().currentHealth = b.GetComponent<RobotHealth>().config.maxHealth = 2000f;
                    List<RobotController> rs = new List<RobotController> { ra, rb };
                    HingeJoint arm = a.transform.Find("Weapon").GetComponent<HingeJoint>();
                    float t = 0f, stuck = 0f, bitAt = -1f, freeAt = -1f, drift = 0f, fast = 0f, sink = 0f, a0 = 0f, closing = 0f; Vector3 rel = Vector3.zero, from = Vector3.zero;
                    float hp = 2000f;
                    Step(rs, 0.6f);
                    Step(rs, 7f, () =>
                    {
                        t += Time.fixedDeltaTime;
                        float sum = ra.body.linearVelocity.magnitude + rb.body.linearVelocity.magnitude + ra.body.angularVelocity.magnitude + rb.body.angularVelocity.magnitude;
                        if (float.IsNaN(sum) || float.IsInfinity(sum) || ra.body.linearVelocity.magnitude > 15f || rb.body.linearVelocity.magnitude > 15f)
                            throw new System.Exception(victim + k + " blew up at " + t + " bit " + bitAt + " free " + freeAt + " v " + ra.body.linearVelocity + rb.body.linearVelocity + " w " + ra.body.angularVelocity + rb.body.angularVelocity + " drift " + drift + " so far:\n" + sb);
                        if (freeAt > 0f) { ra.weaponHeld = false; ra.throttle = rb.throttle = 0f; return; }
                        float dist = b.transform.position.z - a.transform.position.z;
                        if (bitAt < 0f)
                        {
                            // Up against the victim, then squeeze.
                            stuck = t > 0.6f && dist < 2.6f && Mathf.Abs(ra.body.linearVelocity.z - rb.body.linearVelocity.z) < 0.25f ? stuck + Time.fixedDeltaTime : 0f;
                            if (stuck > 0.15f) ra.weaponHeld = true;
                            ra.throttle = ra.weaponHeld ? 0.1f : 0.35f;
                            if (ra.weaponHeld) closing += Time.fixedDeltaTime;
                            if (ra.Gripping) { bitAt = t; rel = a.transform.InverseTransformPoint(b.transform.position); from = b.transform.position; a0 = arm.angle; }
                            return;
                        }
                        if (!ra.Gripping) { freeAt = t; return; }
                        ra.throttle = -0.8f;
                        if (fights) rb.throttle = -1f; // facing the claw: pulls away
                        drift = Mathf.Max(drift, (a.transform.InverseTransformPoint(b.transform.position) - rel).magnitude);
                        fast = Mathf.Max(fast, rb.body.linearVelocity.magnitude);
                        if (!float.IsNaN(arm.angle)) sink = Mathf.Max(sink, arm.angle - a0);
                    });
                    sb.Append(victim.PadRight(10) + (k == 0 ? "side " : k == 1 ? "rear " : fights ? "fights" : "front") + (bitAt < 0f ? " MISSED held " + closing.ToString("F1") + " dist " + (b.transform.position.z - a.transform.position.z).ToString("F2") + " arm " + arm.angle.ToString("F0") : " bit after " + closing.ToString("F2") + "s arm " + a0.ToString("F0") + " at " + (a.transform.InverseTransformPoint(from).z).ToString("F2") + "m held " + ((freeAt > 0f ? freeAt : t) - bitAt).ToString("F1") + "s dragged " + (b.transform.position - from).magnitude.ToString("F1") + "m drift " + (drift * 100f).ToString("F0") + "cm sank " + sink.ToString("F0") + "deg top speed " + fast.ToString("F1") + " dmg " + (hp - b.GetComponent<RobotHealth>().currentHealth).ToString("F1")) + "\n");
                    Object.DestroyImmediate(a); Object.DestroyImmediate(b);
                }
        }
        finally { Object.Destroy(root); Physics.simulationMode = old; }
        return sb.ToString();
    }

    /// <summary>What the different wheels do: pulling away, sideways slide in a full-speed corner, coasting to a stop, hits to lose one.</summary>
    public static string Tyres()
    {
        if (!Application.isPlaying) return "needs play mode";
        SimulationMode old;
        GameObject root = Hall(out old);
        StringBuilder sb = new StringBuilder();
        try
        {
            foreach (GameObject pf in Resources.LoadAll<GameObject>("Robots"))
            {
                RobotConfig cfg = pf.GetComponent<RobotConfig>();
                sb.Append(pf.name.PadRight(12) + cfg.wheelName.PadRight(20));
                GameObject a = Object.Instantiate(pf, new Vector3(0f, 100.3f, -40f), Quaternion.identity, root.transform);
                RobotController r = a.GetComponent<RobotController>();
                List<RobotController> rs = new List<RobotController> { r };
                Step(rs, 0.5f);
                r.throttle = 1f;
                float t = 0f, t3 = 0f, drift = 0f, top = 0f, tilt = 0f;
                Step(rs, 2.5f, () => { t += 0.01f; float v = r.body.linearVelocity.z; top = Mathf.Max(top, v); if (t3 == 0f && v > 4f) t3 = t; });
                r.steer = 1f;
                Step(rs, 1f, () => { Vector3 v = Vector3.ProjectOnPlane(r.body.linearVelocity, Vector3.up); if (v.magnitude > 1f) drift = Mathf.Max(drift, Vector3.Angle(v, r.transform.forward)); tilt = Mathf.Max(tilt, Vector3.Angle(r.transform.up, Vector3.up)); });
                sb.Append(" top " + top.ToString("F1") + " 0-4 " + t3.ToString("F2") + "s drift " + drift.ToString("F0") + "deg tilt " + tilt.ToString("F0"));
                Object.DestroyImmediate(a);
                foreach (HitKind kind in new[] { HitKind.Cut, HitKind.Blunt })
                {
                    a = Object.Instantiate(pf, new Vector3(0f, 100.3f, 0f), Quaternion.identity, root.transform);
                    RobotHealth h = a.GetComponent<RobotHealth>();
                    h.currentHealth = h.config.maxHealth = 5000f;
                    Transform w = a.transform.Find("Wheel_RR");
                    int hits = 0;
                    while (w.parent == a.transform && hits < 30) { hits++; h.TakeDamage(5f, w.position + Vector3.right * 0.12f, Vector3.left, kind, null); }
                    sb.Append(" | " + kind + " " + hits);
                    Object.DestroyImmediate(a); if (w != null) Object.DestroyImmediate(w.gameObject);
                }
                sb.AppendLine();
            }
        }
        finally { Object.Destroy(root); Physics.simulationMode = old; }
        return sb.ToString();
    }

    /// <summary>Hits one wheel of a moving robot until it comes off and follows the wheel.</summary>
    public static string Wheels()
    {
        if (!Application.isPlaying) return "needs play mode";
        SimulationMode old;
        GameObject root = Hall(out old);
        StringBuilder sb = new StringBuilder();
        try
        {
            for (int k = 0; k < 4; k++)
            {
                GameObject a = Object.Instantiate(Resources.Load<GameObject>("Robots/Panic"), new Vector3(0f, 100.3f, 0f), Quaternion.identity, root.transform);
                RobotController r = a.GetComponent<RobotController>();
                RobotHealth h = a.GetComponent<RobotHealth>();
                h.currentHealth = h.config.maxHealth = 2000f;
                List<RobotController> rs = new List<RobotController> { r };
                Transform w = a.transform.Find(k % 2 == 0 ? "Wheel_FR" : "Wheel_RL");
                r.throttle = k < 2 ? 1f : 0f;
                Step(rs, 1.5f);
                int hits = 0;
                float side = Mathf.Sign(w.localPosition.x), amount = 4f + k;
                while (w.parent == a.transform && hits < 40) { hits++; h.TakeDamage(amount, w.position + a.transform.right * side * 0.12f + Vector3.up * 0.2f, -a.transform.right * side, k == 3 ? HitKind.Blunt : HitKind.Cut, null); Step(rs, 0.25f); }
                float high = 0f, y0 = w.position.y; Vector3 p0 = w.position; float v0 = w.GetComponent<Rigidbody>() != null ? w.GetComponent<Rigidbody>().linearVelocity.magnitude : -1f;
                Step(rs, 3f, () => high = Mathf.Max(high, w.position.y - y0));
                sb.Append((k < 2 ? "driving " : "still   ") + "hits of " + amount + ": " + hits + " wheel speed " + v0.ToString("F1") + " robot " + r.body.linearVelocity.magnitude.ToString("F1") + " rose " + (high * 100f).ToString("F0") + "cm rolled " + (w.position - p0).magnitude.ToString("F1") + "m lies " + (Mathf.Abs(w.right.y) > 0.7f ? "flat" : "upright") + " robot wheels down " + r.GroundedWheels + " up " + r.transform.up.y.ToString("F2") + "\n");
                Object.DestroyImmediate(a); if (w != null) Object.DestroyImmediate(w.gameObject);
            }
        }
        finally { Object.Destroy(root); Physics.simulationMode = old; }
        return sb.ToString();
    }

    /// <summary>Flippers on their backs tapping the button, and spinners dropped upside down with the weapon at full speed.</summary>
    public static string Upside(int rounds)
    {
        if (!Application.isPlaying) return "needs play mode";
        fixedUpdate = typeof(RobotController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo kick = typeof(RobotController).GetField("nextFloorKick", BindingFlags.NonPublic | BindingFlags.Instance), wob = typeof(RobotController).GetField("nextWobble", BindingFlags.NonPublic | BindingFlags.Instance);
        SimulationMode old = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        GameObject root = new GameObject("PhysicsCheck");
        StringBuilder sb = new StringBuilder();
        try
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(0f, 99.5f, 0f);
            floor.transform.localScale = new Vector3(200f, 1f, 200f);
            foreach (GameObject pf in Resources.LoadAll<GameObject>("Robots"))
            {
                RobotConfig cfg = pf.GetComponent<RobotConfig>();
                bool flip = cfg.weaponType == WeaponType.Flipper;
                if (!flip && !cfg.IsSpinnerType()) continue;
                sb.Append(pf.name.PadRight(12));
                for (int k = 0; k < rounds; k++)
                {
                    GameObject go = Object.Instantiate(pf, new Vector3(0f, 100.6f, 0f), Quaternion.Euler(0f, 0f, 178f), root.transform);
                    RobotController r = go.GetComponent<RobotController>();
                    List<RobotController> rs = new List<RobotController> { r };
                    if (flip)
                    {
                        Step(rs, 1f);
                        int taps = 0; float t = 0f, done = 0f, high = 0f;
                        // A short tap every 1.2 s, as a player would.
                        Step(rs, 12f, () => { if (done > 0f) { r.weaponHeld = false; t += 0.01f; return; } float ph = t % 1.2f; bool press = ph < 0.1f && r.transform.up.y < 0.5f; if (press && !r.weaponHeld) taps++; r.weaponHeld = press; high = Mathf.Max(high, r.transform.position.y - 100f); t += 0.01f; if (r.transform.up.y > 0.95f && r.GroundedWheels >= 3 && r.body.linearVelocity.magnitude < 1f) done = t; });
                        sb.Append(" | " + (done > 0f ? taps + " taps " + done.ToString("F1") + "s" : "NOT UP " + taps) + " high " + high.ToString("F1"));
                    }
                    else
                    {
                        Rigidbody wb = go.transform.Find("Weapon").GetComponent<Rigidbody>();
                        HingeJoint j = wb.GetComponent<HingeJoint>();
                        r.weaponHeld = true;
                        wb.angularVelocity = wb.transform.TransformDirection(j.axis) * cfg.weaponSpinSpeed * Mathf.Deg2Rad * 0.95f;
                        int jumps = 0; float high = 0f, first = 0f, t = 0f, vy = 0f; bool upright = false;
                        Step(rs, 6f, () => { t += 0.01f; float v = r.body.linearVelocity.y; if (v - vy > 0.85f && t > 0.05f && Mathf.Abs(vy) < 6f && v > 0.8f) { jumps++; if (first == 0f) first = t; } vy = v; high = Mathf.Max(high, t > 0.3f ? r.transform.position.y - 100f : 0f); if (r.transform.up.y > 0.9f && r.GroundedWheels > 2) upright = true; kick.SetValue(r, Mathf.Max(0f, (float)kick.GetValue(r) - 0.01f)); wob.SetValue(r, (float)wob.GetValue(r) - 0.01f); });
                        sb.Append(" | jumps " + jumps + " first " + first.ToString("F1") + "s high " + high.ToString("F1") + (upright ? " UP" : ""));
                    }
                    Object.DestroyImmediate(go);
                }
                sb.AppendLine();
            }
        }
        finally { Object.Destroy(root); Physics.simulationMode = old; }
        return sb.ToString();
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
            Step(rs, 9f, () => { t += Time.fixedDeltaTime; for (int i = 0; i < c; i++) { bool work = rs[i].NeedsRighting || (rs[i].CanSelfRight && rs[i].transform.up.y < -0.5f); rs[i].weaponHeld = work && rs[i].CanSelfRight; rs[i].steer = work ? (Mathf.Sin(t * 2.5f) > 0f ? 1f : -1f) : 0f; } for (int i = 0; i < c; i++) { if (rs[i].transform.up.y > 0.9f) { if (up[i] == 0f) up[i] = t; } else up[i] = 0f; } });
            for (int i = 0; i < c; i++) sb.AppendLine(line[i] + " | righted=" + (up[i] > 0f ? up[i].ToString("F1") + "s" : "NO") + (rs[i].CanSelfRight ? "" : " (cannot, wheels " + rs[i].GroundedWheels + " up " + rs[i].transform.up.y.ToString("F2") + " stuck " + rs[i].NeedsRighting + ")") + " y=" + (rs[i].transform.position.y - 100f).ToString("F2"));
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

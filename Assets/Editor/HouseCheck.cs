#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>Play-mode check of the house robots: parks a robot at several spots round each one and measures, for every blow that does damage, how far the visible weapon is from the victim. Results go to Library/house.log.</summary>
public static class HouseCheck
{
    const string Log = "Library/house.log";

    static readonly FieldInfo State = typeof(HouseRobot).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo Blade = typeof(HouseRobot).GetField("bladeCooldown", BindingFlags.NonPublic | BindingFlags.Instance);

    class Post { public HouseRobot house; public GameObject go; public Vector3[] mesh; public Transform[] owner; public int hits, other; public Vector3 home; public Quaternion turn; public float worst, dealt, first = -1f, start; }

    public static string Run(float secondsPerSpot, string robot = "Panic")
    {
        if (!Application.isPlaying) return "needs play mode";
        if (File.Exists(Log)) File.Delete(Log);
        Object.FindAnyObjectByType<ArenaGame>().enabled = false;
        foreach (RobotController r in Object.FindObjectsByType<RobotController>()) Object.Destroy(r.gameObject);
        GameObject pf = Resources.Load<GameObject>("Robots/" + robot);
        List<Post> posts = new List<Post>();
        foreach (HouseRobot h in Object.FindObjectsByType<HouseRobot>()) posts.Add(Weapon(h));
        float[] bearing = { 0f, 50f, -50f, 180f };
        string text = "";
        int spot = -1;
        float next = 0f;
        Time.timeScale = 3f;
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!Application.isPlaying) { EditorApplication.update -= cb; return; }
            if (Time.time < next) return;
            if (spot >= 0)
                foreach (Post p in posts)
                {
                    text += p.house.DisplayName.PadRight(13) + " bearing " + bearing[spot].ToString("F0").PadLeft(4) + "  blows " + p.hits + "  first after " + p.first.ToString("F1") + "s  dealt " + p.dealt.ToString("F0") + "  worst gap " + (p.worst * 100f).ToString("F1") + " cm  (other knocks " + p.other + ")\n";
                    Object.Destroy(p.go);
                }
            spot++;
            if (spot >= bearing.Length)
            {
                EditorApplication.update -= cb;
                Time.timeScale = 1f;
                File.WriteAllText(Log, text + "END\n");
                return;
            }
            next = Time.time + secondsPerSpot;
            foreach (Post p in posts)
            {
                p.hits = p.other = 0; p.worst = p.dealt = 0f; p.first = -1f; p.start = Time.time;
                p.house.transform.SetPositionAndRotation(p.home, p.turn);
                p.house.Body.position = p.home; p.house.Body.rotation = p.turn;
                Vector3 inward = -p.home; inward.y = 0f;
                Vector3 at = p.home + Quaternion.Euler(0f, bearing[spot], 0f) * (bearing[spot] == 180f ? p.house.transform.forward * -2.5f : inward.normalized * 3.2f);
                at.x = Mathf.Clamp(at.x, -11.6f, 11.6f); at.z = Mathf.Clamp(at.z, -11.6f, 11.6f); at.y = 0.33f;
                p.go = Object.Instantiate(pf, at, Quaternion.Euler(0f, 70f, 0f));
                RobotHealth rh = p.go.GetComponent<RobotHealth>();
                Post me = p;
                GameObject victim = p.go;
                rh.OnDamaged += (h, amount) =>
                {
                    if (victim != me.go) return;
                    // Falls and knocks against walls are not the house robot's doing.
                    int state = (int)State.GetValue(me.house);
                    if (state != 2 && state != 3 && (float)Blade.GetValue(me.house) < 1.05f) { me.other++; return; }
                    me.hits++; me.dealt += amount;
                    if (me.first < 0f) me.first = Time.time - me.start;
                    me.worst = Mathf.Max(me.worst, Gap(me, victim));
                };
            }
        };
        EditorApplication.update += cb;
        return "started " + posts.Count;
    }

    /// <summary>Every corner of the visible weapon.</summary>
    static Post Weapon(HouseRobot h)
    {
        List<Vector3> v = new List<Vector3>(); List<Transform> o = new List<Transform>();
        List<MeshFilter> parts = new List<MeshFilter>(h.weaponPivot.GetComponentsInChildren<MeshFilter>());
        if (h.rearBlade != null) parts.AddRange(h.rearBlade.GetComponentsInChildren<MeshFilter>());
        foreach (MeshFilter mf in parts) foreach (Vector3 q in mf.sharedMesh.vertices) { v.Add(q); o.Add(mf.transform); }
        return new Post { house = h, home = h.transform.position, turn = h.transform.rotation, mesh = v.ToArray(), owner = o.ToArray() };
    }

    /// <summary>Smallest distance from the visible weapon to the victim's solid parts.</summary>
    static float Gap(Post p, GameObject victim)
    {
        float best = 99f;
        List<Collider> cs = new List<Collider>();
        foreach (Collider c in victim.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger && !(c is MeshCollider && !((MeshCollider)c).convex)) cs.Add(c);
        for (int i = 0; i < p.mesh.Length; i += 2)
        {
            Vector3 w = p.owner[i].TransformPoint(p.mesh[i]);
            foreach (Collider c in cs) best = Mathf.Min(best, Vector3.Distance(c.ClosestPoint(w), w));
        }
        return best;
    }
}
#endif

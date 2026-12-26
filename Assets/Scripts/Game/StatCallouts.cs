using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Start menu: lines run from the parts of the robot on show to plates with the figures of that part.</summary>
[RequireComponent(typeof(CanvasRenderer)), DefaultExecutionOrder(200)] // after the camera
public class StatCallouts : MaskableGraphic
{
    enum Aim { Centre, Hub, Lid, Rail }
    class Note { public Aim aim; public Transform on; public Transform part; public Vector3 local; public Vector2 box, tip; public bool left; public CanvasGroup fade; }

    const float BoxW = 268f, Left = 822f;
    private readonly List<Note> notes = new List<Note>();
    private Camera cam;
    private float age;

    public static StatCallouts Make(Transform page, Transform robot)
    {
        RectTransform rt = ArenaUI.Rect("Callouts", page, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.SetAsFirstSibling();
        StatCallouts c = rt.gameObject.AddComponent<StatCallouts>();
        c.raycastTarget = false;
        c.Build(robot);
        return c;
    }

    void Build(Transform robot)
    {
        cam = Camera.main;
        RobotConfig b = robot.GetComponent<RobotConfig>();
        Canvas.ForceUpdateCanvases();
        Rect area = rectTransform.rect;

        // The name of the machine below it.
        float mid = (Left + area.width - 24f) * 0.5f;
        Vector2 low = Vector2.zero, bottom = new Vector2(0.5f, 0f);
        Image plate = ArenaUI.Pic("NamePlate", transform, low, bottom, new Vector2(mid, 34f), new Vector2(620f, 104f), ArenaUI.Plate, ArenaUI.Steel);
        ArenaUI.Pic("Paint", plate.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(540f, 8f), ArenaUI.Slot, Color.Lerp(b.primaryColor, Color.white, 0.18f));
        ArenaUI.Label("Name", plate.transform, bottom, bottom, new Vector2(0f, 42f), new Vector2(600f, 46f), 40, TextAnchor.MiddleCenter, ArenaUI.Bone, b.robotName.ToUpperInvariant());
        ArenaUI.Label("Build", plate.transform, bottom, bottom, new Vector2(0f, 14f), new Vector2(600f, 26f), 19, TextAnchor.MiddleCenter, ArenaUI.Amber, b.build.ToUpperInvariant());

        Add(robot, b, "WEAPON", b.weaponName, Find(robot, "Weapon"), RobotStats.Hit, RobotStats.Ready);
        Add(robot, b, "WHEELS", b.wheelName.Replace(" wheels", "").Replace(" Wheels", ""), Find(robot, "Wheel_RL"), RobotStats.Grip, RobotStats.Wheels);
        Add(robot, b, "MOTORS", b.wheelCount, Find(robot, "Engine"), RobotStats.Speed, RobotStats.Power);
        Add(robot, b, "PLATES", "", Find(robot, "Panel_TopL"), RobotStats.Armour, -1);
        Add(robot, b, "CHASSIS", "", Find(robot, "Chassis"), RobotStats.Weight, -1);
        Arrange(area);
    }

    static Transform Find(Transform robot, string name) { return robot.Find(name); }

    Transform Nearest(Transform robot, string start)
    {
        Transform best = null;
        float d = float.MaxValue;
        foreach (Transform t in robot)
        {
            if (!t.name.StartsWith(start)) continue;
            float k = cam == null ? 0f : (Centre(t) - cam.transform.position).sqrMagnitude;
            if (k < d) { d = k; best = t; }
        }
        return best;
    }

    /// <summary>Picks a spot on the part that can be seen from here.</summary>
    void Settle(Note n)
    {
        if (cam == null || n.on == null || n.aim == Aim.Centre) return;
        if (n.aim == Aim.Hub) { n.local = n.part.InverseTransformPoint(Centre(Nearest(n.part, "Wheel_"))); return; }
        MeshFilter mf = n.part.Find("Chassis").GetComponent<MeshFilter>();
        Bounds hull = mf.sharedMesh.bounds;
        float side = n.part.InverseTransformPoint(cam.transform.position).x > 0f ? 1f : -1f;
        // Motors show through the clear lid; the weight belongs to the top rail of the hull on this side.
        if (n.aim == Aim.Lid) n.local = new Vector3(-side * hull.extents.x * 0.25f, hull.max.y * 0.6f, n.local.z);
        else n.local = new Vector3(side * hull.extents.x * 0.93f, hull.max.y * 0.9f, hull.min.z + hull.size.z * 0.3f);
    }

    static Vector3 Centre(Transform t)
    {
        Renderer r = t.GetComponentInChildren<MeshRenderer>();
        return r != null ? r.bounds.center : t.position;
    }

    void Add(Transform robot, RobotConfig b, string title, string sub, Transform part, int one, int two)
    {
        if (part == null) return;
        Vector3 at = Centre(part);
        Vector2 top = new Vector2(0f, 1f);
        float h = two < 0 ? 80f : 114f;
        Image box = ArenaUI.Pic("Note_" + title, transform, Vector2.zero, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(BoxW, h), ArenaUI.Slot, ArenaUI.DarkSteel);
        ArenaUI.Pic("Stripe", box.transform, top, top, new Vector2(6f, -7f), new Vector2(8f, h - 14f), ArenaUI.HazardStripe, Color.white);
        Text head = ArenaUI.Label("Title", box.transform, top, top, new Vector2(24f, -8f), new Vector2(BoxW - 36f, 26f), 21, TextAnchor.MiddleLeft, ArenaUI.Amber, title);
        Text small = ArenaUI.Label("Sub", box.transform, top, top, new Vector2(24f, -8f), new Vector2(BoxW - 36f, 26f), sub.Length > 16 ? 13 : 15, TextAnchor.MiddleRight, ArenaUI.Dim, sub.ToUpperInvariant());
        // Long names shrink instead of running into the heading.
        while (small.fontSize > 9 && head.preferredWidth + small.preferredWidth > BoxW - 46f) small.fontSize--;
        Stat(box.transform, b, one, -38f);
        if (two >= 0) Stat(box.transform, b, two, -72f);
        // The part is remembered in the robot's own space, so a turning weapon does not drag its line about.
        Aim aim = title == "WHEELS" ? Aim.Hub : (title == "MOTORS" ? Aim.Lid : (title == "CHASSIS" ? Aim.Rail : Aim.Centre));
        notes.Add(new Note { aim = aim, on = part, part = robot, local = robot.InverseTransformPoint(at), fade = box.gameObject.AddComponent<CanvasGroup>() });
    }

    static void Stat(Transform box, RobotConfig b, int stat, float y)
    {
        Vector2 top = new Vector2(0f, 1f);
        ArenaUI.Label("Stat", box, top, top, new Vector2(24f, y), new Vector2(BoxW - 36f, 16f), 14, TextAnchor.MiddleLeft, ArenaUI.Bone, RobotStats.Names[stat]);
        ArenaUI.Label("Figure", box, top, top, new Vector2(24f, y - 5f), new Vector2(BoxW - 36f, 24f), 20, TextAnchor.MiddleRight, Color.white, RobotStats.Figure(b, stat));
        ArenaGauge.Make(box, top, top, new Vector2(24f, y - 17f), new Vector2(BoxW - 112f, 14f), 14).Fixed(RobotStats.Share(b, stat), ArenaUI.Amber);
    }

    /// <summary>The two parts furthest left get plates on the left, the rest on the right, in the order of their height, so lines do not cross.</summary>
    void Arrange(Rect area)
    {
        foreach (Note n in notes) n.tip = Place(n, area);
        List<Note> sorted = new List<Note>(notes);
        sorted.Sort((a, b) => a.tip.x.CompareTo(b.tip.x));
        for (int s = 0; s < 2; s++)
        {
            List<Note> side = s == 0 ? sorted.GetRange(0, 2) : sorted.GetRange(2, sorted.Count - 2);
            side.Sort((a, b) => b.tip.y.CompareTo(a.tip.y));
            for (int i = 0; i < side.Count; i++)
            {
                Note n = side[i];
                float share = side.Count == 2 ? (i == 0 ? 0.74f : 0.34f) : 0.82f - i * 0.25f;
                n.left = s == 0;
                n.box = new Vector2(n.left ? Left : area.width - 24f - BoxW, area.height * share);
                ((RectTransform)n.fade.transform).anchoredPosition = n.box;
            }
        }
    }

    Vector2 Place(Note n, Rect area)
    {
        if (cam == null || n.part == null) return n.tip;
        Vector3 v = cam.WorldToViewportPoint(n.part.TransformPoint(n.local));
        return new Vector2(v.x * area.width, v.y * area.height);
    }

    void LateUpdate()
    {
        // The camera takes its place in the first frame.
        if (age == 0f) { foreach (Note n in notes) Settle(n); Arrange(rectTransform.rect); }
        age += Mathf.Min(0.05f, Time.unscaledDeltaTime);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect area = rectTransform.rect;
        for (int i = 0; i < notes.Count; i++)
        {
            Note n = notes[i];
            float grow = Mathf.Clamp01((age - 0.08f * i) / 0.3f);
            n.fade.alpha = grow;
            if (grow <= 0f) continue;
            n.tip = Place(n, area);
            Vector2 o = area.min, edge = o + n.box + new Vector2(n.left ? BoxW : 0f, 0f), knee = edge + new Vector2(n.left ? 34f : -34f, 0f), tip = o + n.tip;
            Vector2 end = Vector2.Lerp(knee, tip, grow), dir = (tip - knee).normalized;
            if (grow >= 1f) end = tip - dir * 9f;
            Color dark = new Color(0f, 0f, 0f, 0.75f);
            Draw.Line(vh, edge, knee, 6f, dark); Draw.Line(vh, knee, end, 6f, dark);
            Draw.Line(vh, edge, knee, 2.6f, ArenaUI.Amber); Draw.Line(vh, knee, end, 2.6f, ArenaUI.Amber);
            Draw.Disc(vh, knee, 3f, ArenaUI.Amber, ArenaUI.Amber, 12);
            if (grow < 1f) continue;
            // Ring round the part.
            const int k = 20;
            for (int j = 0; j < k; j++)
            {
                float a = j * Mathf.PI * 2f / k, b = (j + 1) * Mathf.PI * 2f / k;
                Vector2 p = tip + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 9f, q = tip + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 9f;
                Draw.Line(vh, p, q, 5f, dark);
            }
            for (int j = 0; j < k; j++)
            {
                float a = j * Mathf.PI * 2f / k, b = (j + 1) * Mathf.PI * 2f / k;
                Vector2 p = tip + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 9f, q = tip + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 9f;
                Draw.Line(vh, p, q, 2.4f, ArenaUI.Amber);
            }
            Draw.Disc(vh, tip, 3f, ArenaUI.Bone, ArenaUI.Bone, 12);
        }
    }
}

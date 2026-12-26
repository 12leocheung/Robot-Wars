using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Start menu, settings, pause menu and the results and tournament tables.</summary>
public class ArenaMenus : MonoBehaviour
{
    private Transform root;
    private GameObject page;
    private Action back;
    private int openedFrame; // the key press that opened a page must not close it again
    private List<string> robots;

    public Action OnStart, OnResume, OnQuitToMenu, OnRobotChanged;
    /// <summary>The robot on show behind the start menu.</summary>
    public Func<GameObject> Preview;
    public bool Open { get { return page != null; } }

    public void Init(List<string> robotNames)
    {
        robots = robotNames;
        ArenaUI.EnsureEvents(transform);
        root = ArenaUI.MakeCanvas("Menu Canvas", transform, 20).transform;
    }

    public void Close()
    {
        if (page != null) Destroy(page);
        page = null;
        back = null;
    }

    void Update()
    {
        if (page == null) return;
        if (back != null && Time.frameCount != openedFrame && RWInput.PausePressed) { Action b = back; b(); return; }
        // Clicking empty space must not leave keyboard and gamepad players without a selection.
        EventSystem es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject == null)
        {
            Selectable s = page.GetComponentInChildren<Selectable>();
            if (s != null) s.Select();
        }
    }

    /// <summary>A steel plate with a striped header.</summary>
    Transform Page(string title, Vector2 anchor, Vector2 pos, Vector2 size, bool dim)
    {
        Close();
        openedFrame = Time.frameCount;
        page = new GameObject("Page", typeof(RectTransform));
        RectTransform rt = page.GetComponent<RectTransform>();
        rt.SetParent(root, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        if (dim)
        {
            Image shade = page.AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, 0.6f);
        }
        Image plate = ArenaUI.Pic("Plate", rt, anchor, anchor, pos, size, ArenaUI.Plate, ArenaUI.Steel);
        ArenaUI.Pic("Stripe", plate.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(size.x - 60f, 14f), ArenaUI.HazardStripe, Color.white);
        ArenaUI.Label("Title", plate.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(size.x, 60f), 50, TextAnchor.MiddleCenter, ArenaUI.Bone, title);
        return plate.transform;
    }

    static string OnOff(bool b) { return b ? "ON" : "OFF"; }
    static int Cycle(int v, int by, int count) { return ((v + by) % count + count) % count; }
    static int Pick(int[] choices, int now, int by)
    {
        int i = Array.IndexOf(choices, now);
        return choices[Cycle(i < 0 ? 0 : i, by, choices.Length)];
    }

    public void ShowStart()
    {
        const float w = 660f, x = 32f;
        Transform p = Page("ROBOT WARS", new Vector2(0f, 0.5f), new Vector2(70f, 0f), new Vector2(w + 64f, 850f), false);
        float y = -118f;
        Vector2 row = new Vector2(w, 58f);
        Action<string, Func<string>, Action<int>> add = (label, read, change) =>
        {
            MenuRow.Setting(p, new Vector2(x, y), row, label, read, by => { change(by); MatchSettings.Save(); });
            y -= 66f;
        };
        add("YOUR ROBOT", () => MatchSettings.PlayerRobot == "" ? "RANDOM" : MatchSettings.PlayerRobot.ToUpperInvariant(), by =>
        {
            int i = Cycle(robots.IndexOf(MatchSettings.PlayerRobot) + 1, by, robots.Count + 1);
            MatchSettings.PlayerRobot = i == 0 ? "" : robots[i - 1];
            if (OnRobotChanged != null) OnRobotChanged();
            ShowCallouts();
        });
        add("ROBOTS IN THE FIGHT", () => MatchSettings.Bots.ToString(), by => MatchSettings.Bots = MatchSettings.MinBots + Cycle(MatchSettings.Bots - MatchSettings.MinBots, by, MatchSettings.MaxBots - MatchSettings.MinBots + 1));
        add("DIFFICULTY", () => MatchSettings.Level.ToString().ToUpperInvariant(), by => MatchSettings.Level = (Difficulty)Cycle((int)MatchSettings.Level, by, 3));
        add("HOUSE ROBOTS", () => OnOff(MatchSettings.HouseRobots), by => MatchSettings.HouseRobots = !MatchSettings.HouseRobots);
        add("OBSTACLES", () => OnOff(MatchSettings.Obstacles), by => MatchSettings.Obstacles = !MatchSettings.Obstacles);
        add("MATCH LENGTH", () => MatchSettings.Minutes + (MatchSettings.Minutes == 1 ? " MINUTE" : " MINUTES"), by => MatchSettings.Minutes = Pick(MatchSettings.MinuteChoices, MatchSettings.Minutes, by));
        add("ROUNDS", () => MatchSettings.Rounds == 1 ? "SINGLE BATTLE" : "TOURNAMENT OF " + MatchSettings.Rounds, by => MatchSettings.Rounds = Pick(MatchSettings.RoundChoices, MatchSettings.Rounds, by));
        y -= 10f;
        MenuRow go = MenuRow.Button(p, new Vector2(x, y), new Vector2(w, 84f), "ENTER THE ARENA", () => { if (OnStart != null) OnStart(); }, new Color(0.62f, 0.10f, 0.06f));
        y -= 94f;
        MenuRow.Button(p, new Vector2(x, y), new Vector2(w * 0.5f - 5f, 64f), "SETTINGS", () => ShowSettings(ShowStart), ArenaUI.DarkSteel);
        MenuRow.Button(p, new Vector2(x + w * 0.5f + 5f, y), new Vector2(w * 0.5f - 5f, 64f), "QUIT", Quit, ArenaUI.DarkSteel);
        ShowCallouts();
        ArenaUI.Label("Help", p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(w, 26f), 19, TextAnchor.MiddleCenter, ArenaUI.Dim, "UP / DOWN: CHOOSE     LEFT / RIGHT: CHANGE     ENTER: SELECT");
        go.Select();
    }

    private StatCallouts callouts;

    /// <summary>Lines from the parts of the chosen robot to their figures.</summary>
    void ShowCallouts()
    {
        if (callouts != null) { callouts.gameObject.SetActive(false); Destroy(callouts.gameObject); }
        GameObject robot = Preview != null ? Preview() : null;
        callouts = robot != null && page != null ? StatCallouts.Make(page.transform, robot.transform) : null;
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void ShowSettings(Action goBack)
    {
        const float w = 760f, x = 32f;
        Transform p = Page("SETTINGS", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w + 64f, 736f), true);
        Vector2 row = new Vector2(w, 62f);
        MenuRow first = MenuRow.Setting(p, new Vector2(x, -124f), row, "CAMERA VIEW", () => MatchSettings.ViewName(MatchSettings.View), by => { MatchSettings.View = (CameraView)Cycle((int)MatchSettings.View, by, 3); MatchSettings.Save(); });
        MenuRow.Setting(p, new Vector2(x, -196f), row, "ALWAYS SHOW BOT STATS", () => OnOff(MatchSettings.StatsAlwaysOn), by => { MatchSettings.StatsAlwaysOn = !MatchSettings.StatsAlwaysOn; MatchSettings.Save(); });
        MenuRow.Setting(p, new Vector2(x, -268f), row, "DRIVING ASSIST", () => OnOff(MatchSettings.DriveAssist), by => { MatchSettings.DriveAssist = !MatchSettings.DriveAssist; MatchSettings.Save(); });
        MenuRow.Setting(p, new Vector2(x, -340f), row, "RAY TRACING", () => RayTracingFeature.Supported ? OnOff(MatchSettings.RayTracing) : "NOT SUPPORTED", by => { MatchSettings.RayTracing = !MatchSettings.RayTracing; MatchSettings.Save(); });
        MenuRow.Setting(p, new Vector2(x, -412f), row, "SOUND VOLUME", () => MatchSettings.Volume == 0 ? "OFF" : MatchSettings.Volume.ToString(), by => { MatchSettings.Volume = Cycle(MatchSettings.Volume, by, 11); GameAudio.ApplyVolume(); MatchSettings.Save(); });
        MenuRow.Setting(p, new Vector2(x, -484f), row, "TORN-OFF PARTS", () => MatchSettings.KeepDebris ? "STAY" : "CLEARED (FASTER)", by => { MatchSettings.KeepDebris = !MatchSettings.KeepDebris; MatchSettings.Save(); });
        MenuRow.Button(p, new Vector2(x, -566f), new Vector2(w, 68f), "BACK", goBack, ArenaUI.DarkSteel);
        ArenaUI.Label("Help", p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(w, 26f), 19, TextAnchor.MiddleCenter, ArenaUI.Dim, "IN A FIGHT:  C CHANGES THE CAMERA,  TAB SHOWS OR HIDES THE STATS");
        back = goBack;
        first.Select();
    }

    public void ShowPause()
    {
        const float w = 480f, x = 32f;
        Transform p = Page("PAUSED", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w + 64f, 400f), true);
        Vector2 size = new Vector2(w, 72f);
        MenuRow first = MenuRow.Button(p, new Vector2(x, -120f), size, "RESUME", () => { if (OnResume != null) OnResume(); }, new Color(0.62f, 0.10f, 0.06f));
        MenuRow.Button(p, new Vector2(x, -204f), size, "SETTINGS", () => ShowSettings(ShowPause), ArenaUI.DarkSteel);
        MenuRow.Button(p, new Vector2(x, -288f), size, "LEAVE THE FIGHT", () => { if (OnQuitToMenu != null) OnQuitToMenu(); }, ArenaUI.DarkSteel);
        back = () => { if (OnResume != null) OnResume(); };
        first.Select();
    }

    /// <summary>Everyone in the coming fight side by side: one card for each robot with its picture, one row for each quality,
    /// and the best figure in every row lit up. Fits a 1920 x 1080 page with six robots.</summary>
    public void ShowLineUp(string title, List<RobotConfig> bots, Action ready)
    {
        int n = bots.Count;
        const float left = 190f, edge = 30f, rowTop = -404f, rowStep = 56f;
        float col = Mathf.Min(300f, (1840f - left - edge * 2f) / n), w = Mathf.Max(980f, left + col * n + edge * 2f), x0 = (w - left - col * n) * 0.5f;
        Transform p = Page(title, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, 1010f), true);
        Vector2 c0 = new Vector2(0f, 1f);
        string[] names = RobotStats.Names;
        for (int i = 0; i < n; i++)
        {
            RobotConfig b = bots[i];
            float x = x0 + left + col * i;
            bool me = i == 0;
            ArenaUI.Pic("Card", p, c0, c0, new Vector2(x + 4f, -108f), new Vector2(col - 8f, 748f), ArenaUI.Slot, me ? new Color(0.36f, 0.24f, 0.07f) : ArenaUI.DarkSteel);
            ArenaUI.Pic("Paint", p, c0, c0, new Vector2(x + 14f, -117f), new Vector2(col - 28f, 8f), ArenaUI.Slot, Color.Lerp(b.primaryColor, Color.white, 0.18f));
            RectTransform pic = ArenaUI.Rect("Picture", p, c0, new Vector2(0.5f, 1f), new Vector2(x + col * 0.5f, -130f), new Vector2(144f, 176f));
            pic.gameObject.AddComponent<RawImage>().raycastTarget = false;
            pic.gameObject.AddComponent<RobotDiagram>().Init(b.transform);
            ArenaUI.Label("Name", p, c0, c0, new Vector2(x + 8f, -306f), new Vector2(col - 16f, 36f), n > 4 ? 26 : 30, TextAnchor.MiddleCenter, me ? ArenaUI.Amber : ArenaUI.Bone, b.robotName.ToUpperInvariant());
            ArenaUI.Label("Weapon", p, c0, c0, new Vector2(x + 8f, -342f), new Vector2(col - 16f, 24f), 17, TextAnchor.MiddleCenter, ArenaUI.Bone, b.weaponName.ToUpperInvariant());
            ArenaUI.Label("Wheels", p, c0, c0, new Vector2(x + 8f, -365f), new Vector2(col - 16f, 22f), 15, TextAnchor.MiddleCenter, me ? ArenaUI.Amber : ArenaUI.Dim, (me ? "YOU  -  " : "") + b.wheelCount);
        }
        for (int r = 0; r < names.Length; r++)
        {
            float y = rowTop - r * rowStep;
            ArenaUI.Pic("Rule", p, c0, c0, new Vector2(x0 + 6f, y + 8f), new Vector2(left + col * n - 12f, 2f), null, new Color(1f, 1f, 1f, 0.10f));
            ArenaUI.Label("Quality", p, c0, c0, new Vector2(x0, y - 6f), new Vector2(left - 14f, 30f), 19, TextAnchor.MiddleRight, ArenaUI.Bone, names[r]);
            float best = 0f;
            for (int i = 0; i < n; i++) best = Mathf.Max(best, RobotStats.Share(bots[i], r));
            for (int i = 0; i < n; i++)
            {
                float x = x0 + left + col * i + 16f, len = col - 32f, v = RobotStats.Share(bots[i], r);
                bool top = v >= best - 0.001f;
                ArenaGauge.Make(p, c0, c0, new Vector2(x, y - 8f), new Vector2(len - 76f, 25f), 10).Fixed(v, top ? ArenaUI.Amber : new Color(0.52f, 0.60f, 0.68f));
                ArenaUI.Label("Figure", p, c0, c0, new Vector2(x, y - 6f), new Vector2(len, 30f), 18, TextAnchor.MiddleRight, top ? ArenaUI.Amber : Color.white, RobotStats.Figure(bots[i], r));
            }
        }
        ArenaUI.Label("Key", p, c0, c0, new Vector2(40f, -884f), new Vector2(240f, 60f), 17, TextAnchor.MiddleLeft, ArenaUI.Dim, "YELLOW: BEST\nIN THIS FIGHT");
        MenuRow go = MenuRow.Button(p, new Vector2(w * 0.5f - 190f, -876f), new Vector2(380f, 76f), "READY", ready, new Color(0.62f, 0.10f, 0.06f));
        MenuRow.Button(p, new Vector2(w - 250f, -884f), new Vector2(210f, 60f), "MENU", () => { if (OnQuitToMenu != null) OnQuitToMenu(); }, ArenaUI.DarkSteel);
        go.Select();
    }

    /// <summary>One line of a results table. The columns are place, name and up to three figures.</summary>
    public struct Line { public string name; public string[] cells; public bool player; }

    public void ShowResults(string title, Color titleColor, string sub, string[] heads, List<Line> lines, string nextLabel, Action next)
    {
        const float w = 1040f;
        float h = 330f + lines.Count * 46f;
        Transform p = Page(title, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(w, h), true);
        p.Find("Title").GetComponent<Text>().color = titleColor;
        ArenaUI.Label("Sub", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -106f), new Vector2(w, 34f), 26, TextAnchor.MiddleCenter, ArenaUI.Bone, sub);
        float y = -152f;
        Row(p, y, "", "ROBOT", heads, ArenaUI.Dim, 20);
        for (int i = 0; i < lines.Count; i++)
        {
            y -= i == 0 ? 34f : 46f;
            Color c = lines[i].player ? ArenaUI.Amber : ArenaUI.Bone;
            ArenaUI.Pic("Line", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(w - 70f, 42f), ArenaUI.Slot, lines[i].player ? new Color(0.36f, 0.24f, 0.07f) : ArenaUI.DarkSteel);
            Row(p, y, (i + 1).ToString(), lines[i].name.ToUpperInvariant(), lines[i].cells, c, 25);
        }
        y -= 66f;
        MenuRow first = MenuRow.Button(p, new Vector2(35f, y), new Vector2(w * 0.5f - 40f, 66f), nextLabel, next, new Color(0.62f, 0.10f, 0.06f));
        MenuRow.Button(p, new Vector2(w * 0.5f + 5f, y), new Vector2(w * 0.5f - 40f, 66f), "MAIN MENU", () => { if (OnQuitToMenu != null) OnQuitToMenu(); }, ArenaUI.DarkSteel);
        first.Select();
    }

    static void Row(Transform p, float y, string place, string name, string[] cells, Color c, int size)
    {
        ArenaUI.Label("Place", p, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(54f, y), new Vector2(50f, 40f), size, TextAnchor.MiddleLeft, c, place);
        ArenaUI.Label("Name", p, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(110f, y), new Vector2(360f, 40f), size, TextAnchor.MiddleLeft, c, name);
        for (int i = 0; i < cells.Length; i++)
            ArenaUI.Label("Cell", p, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(530f + i * 175f, y), new Vector2(170f, 40f), size, TextAnchor.MiddleCenter, c, cells[i]);
    }
}

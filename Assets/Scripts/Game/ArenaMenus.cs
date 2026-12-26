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
        Transform p = Page("ROBOT WARS", new Vector2(0f, 0.5f), new Vector2(70f, 0f), new Vector2(w + 64f, 900f), false);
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
            ShowWheels();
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
        Vector2 corner = new Vector2(0f, 1f);
        wheelTitle = ArenaUI.Label("WheelTitle", p, corner, corner, new Vector2(x, y - 74f), new Vector2(w, 26f), 21, TextAnchor.MiddleLeft, ArenaUI.Amber, "");
        wheelStats = ArenaUI.Label("WheelStats", p, corner, corner, new Vector2(x, y - 101f), new Vector2(w, 24f), 18, TextAnchor.MiddleLeft, ArenaUI.Bone, "");
        ShowWheels();
        ArenaUI.Label("Help", p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(w, 26f), 19, TextAnchor.MiddleCenter, ArenaUI.Dim, "UP / DOWN: CHOOSE     LEFT / RIGHT: CHANGE     ENTER: SELECT");
        go.Select();
    }

    private Text wheelTitle, wheelStats;

    /// <summary>What the chosen robot rolls on. Scores run from 1 to 10.</summary>
    void ShowWheels()
    {
        GameObject pf = MatchSettings.PlayerRobot == "" ? null : Resources.Load<GameObject>("Robots/" + MatchSettings.PlayerRobot);
        RobotConfig c = pf != null ? pf.GetComponent<RobotConfig>() : null;
        wheelTitle.text = c == null ? "" : c.build.ToUpperInvariant();
        wheelStats.text = c == null ? "" : c.wheelName.ToUpperInvariant() + "     GRIP " + Score(c.tyreGrip, 0.7f, 1.3f) + "     SPEED " + Score(c.driveSpeed, 4f, 8.6f)
            + "     TOUGHNESS " + Score(-(c.cutWear + c.bluntWear), -2.8f, -0.9f) + "     WEIGHT " + Score(c.wheelMass, 3f, 14f);
    }

    static int Score(float v, float low, float high) { return Mathf.RoundToInt(Mathf.Lerp(1f, 10f, Mathf.InverseLerp(low, high, v))); }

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

    /// <summary>Everyone in the coming fight side by side: one column for each robot, one row for each quality, and the best
    /// figure in every row lit up.</summary>
    public void ShowLineUp(string title, List<RobotConfig> bots, Action ready)
    {
        int n = bots.Count;
        const float left = 216f;
        float col = Mathf.Min(300f, 1560f / n), w = left + col * n + 80f;
        Transform p = Page(title, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, 850f), true);
        Vector2 c0 = new Vector2(0f, 1f), mid = new Vector2(0.5f, 1f);
        string[] names = { "SPEED", "POWER", "ARMOUR", "WEAPON HIT", "WEAPON SPEED", "GRIP", "WHEEL STRENGTH", "WEIGHT" };
        float[,] v = new float[names.Length, n];
        string[,] word = new string[names.Length, n];
        for (int i = 0; i < n; i++)
        {
            RobotConfig b = bots[i];
            bool spins = b.IsSpinnerType();
            float hit = b.WeaponPunch, wheel = b.cutWear + b.bluntWear;
            float quick = spins ? Mathf.InverseLerp(3f, 0.2f, 7.4f * b.weaponInertia * b.weaponSpinSpeed * Mathf.Deg2Rad / Mathf.Max(1f, b.weaponTorque)) : (b.weaponType == WeaponType.Crusher ? 0.25f : 0.85f);
            Set(v, word, 0, i, Mathf.InverseLerp(3.2f, 8.6f, b.driveSpeed), (b.driveSpeed * 2.237f).ToString("F0") + " MPH");
            Set(v, word, 1, i, Mathf.InverseLerp(1300f, 3200f, b.driveAccel * b.mass), "");
            Set(v, word, 2, i, Mathf.InverseLerp(110f, 250f, b.maxHealth), Mathf.RoundToInt(b.maxHealth).ToString());
            Set(v, word, 3, i, Mathf.InverseLerp(0f, 15f, hit), "");
            Set(v, word, 4, i, Mathf.Lerp(0.1f, 1f, quick), "");
            Set(v, word, 5, i, Mathf.InverseLerp(0.7f, 1.35f, b.tyreGrip), "");
            Set(v, word, 6, i, Mathf.InverseLerp(2.7f, 0.8f, wheel), "");
            Set(v, word, 7, i, Mathf.InverseLerp(70f, 195f, b.mass), Mathf.RoundToInt(b.mass) + " KG");
        }
        for (int i = 0; i < n; i++)
        {
            RobotConfig b = bots[i];
            float x = left + 40f + col * i;
            bool me = i == 0;
            ArenaUI.Pic("Column", p, c0, c0, new Vector2(x + 4f, -112f), new Vector2(col - 8f, 626f), ArenaUI.Slot, me ? new Color(0.36f, 0.24f, 0.07f) : ArenaUI.DarkSteel);
            ArenaUI.Pic("Paint", p, c0, c0, new Vector2(x + 14f, -122f), new Vector2(col - 28f, 10f), ArenaUI.Slot, Color.Lerp(b.primaryColor, Color.white, 0.18f));
            int size = n > 4 ? 25 : 30;
            ArenaUI.Label("Name", p, c0, c0, new Vector2(x + 8f, -136f), new Vector2(col - 16f, 40f), size, TextAnchor.MiddleCenter, me ? ArenaUI.Amber : ArenaUI.Bone, b.robotName.ToUpperInvariant());
            ArenaUI.Label("Who", p, c0, c0, new Vector2(x + 8f, -172f), new Vector2(col - 16f, 24f), 17, TextAnchor.MiddleCenter, me ? ArenaUI.Amber : ArenaUI.Dim, me ? "YOU" : "OPPONENT");
            ArenaUI.Label("Weapon", p, c0, c0, new Vector2(x + 8f, -198f), new Vector2(col - 16f, 26f), n > 4 ? 16 : 19, TextAnchor.MiddleCenter, ArenaUI.Bone, b.weaponName.ToUpperInvariant());
            ArenaUI.Label("Wheels", p, c0, c0, new Vector2(x + 8f, -224f), new Vector2(col - 16f, 24f), n > 4 ? 15 : 17, TextAnchor.MiddleCenter, ArenaUI.Dim, b.wheelCount);
        }
        for (int r = 0; r < names.Length; r++)
        {
            float y = -264f - r * 58f;
            ArenaUI.Label("Quality", p, c0, c0, new Vector2(40f, y), new Vector2(left - 16f, 34f), 21, TextAnchor.MiddleRight, ArenaUI.Bone, names[r]);
            float best = 0f;
            for (int i = 0; i < n; i++) best = Mathf.Max(best, v[r, i]);
            for (int i = 0; i < n; i++)
            {
                float x = left + 40f + col * i + 18f, len = col - 36f;
                bool top = v[r, i] >= best - 0.001f;
                ArenaUI.Pic("Bar", p, c0, c0, new Vector2(x, y - 4f), new Vector2(len - 66f, 26f), ArenaUI.Slot, new Color(0.08f, 0.08f, 0.09f));
                ArenaUI.Pic("Fill", p, c0, c0, new Vector2(x + 3f, y - 7f), new Vector2(Mathf.Max(8f, (len - 72f) * v[r, i]), 20f), null, top ? ArenaUI.Amber : new Color(0.45f, 0.5f, 0.56f));
                if (word[r, i] != "") ArenaUI.Label("Figure", p, c0, c0, new Vector2(x, y - 4f), new Vector2(len, 26f), 17, TextAnchor.MiddleRight, Color.white, word[r, i]);
            }
        }
        ArenaUI.Label("Key", p, c0, c0, new Vector2(40f, -748f), new Vector2(left + 90f, 70f), 17, TextAnchor.MiddleLeft, ArenaUI.Dim, "YELLOW BAR:\nBEST IN THIS FIGHT");
        MenuRow go = MenuRow.Button(p, new Vector2(w * 0.5f - 190f, -752f), new Vector2(380f, 72f), "READY", ready, new Color(0.62f, 0.10f, 0.06f));
        MenuRow.Button(p, new Vector2(w - 250f, -758f), new Vector2(210f, 60f), "MENU", () => { if (OnQuitToMenu != null) OnQuitToMenu(); }, ArenaUI.DarkSteel);
        go.Select();
    }

    static void Set(float[,] v, string[,] word, int r, int i, float share, string text) { v[r, i] = Mathf.Lerp(0.06f, 1f, share); word[r, i] = text; }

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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>In-fight display: a steel plate with a lamp gauge for every robot, the match clock, announcements, the verdict and the damage report.</summary>
public class ArenaHUD : MonoBehaviour
{
    class Badge
    {
        public ArenaGame.Fighter f; public ArenaGauge gauge; public Text condition; public Image plate, pip;
        public ArenaGauge[] parts; public List<string> wheels = new List<string>();
        public Vector2 home; public float last = 1f, hit;
    }

    private ArenaGame game;
    private RobotHealth playerHealth;
    private RobotDamageVisual playerVisual;
    private readonly List<Badge> badges = new List<Badge>();
    private Text clock, punch, news, count, countTip;
    private ArenaDial speedDial, weaponDial;
    private float charge = 1f;
    private ArenaGame.Fighter me;
    private GameObject hint, countPlate, newsPlate, verdict;
    private float punchAge = 9f, newsAge = 9f, verdictAge;

    // ---- Damage diagram ----
    private GameObject damagePanel;
    private bool damageShown;
    private RobotDiagram diagram;
    private Text[] tags;
    private static readonly string[] TagParts = { "Motherboard", "Battery", "Engine" };
    private Image[] rowSwatch;
    private Text[] rowText;
    private ArenaGauge[] rowGauge;
    private static readonly string[] PanelNames = { "Panel_SideL", "Panel_SideR", "Panel_Rear", "Panel_TopL", "Panel_TopR" };
    private static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_ML", "Wheel_MR", "Wheel_RL", "Wheel_RR" };
    private readonly List<string> wheelsFitted = new List<string>();
    private static readonly string[] RowNames = { "ARMOUR", "WEAPON", "WHEELS", "MOTOR", "BATTERY", "BOARD" };
    private const int StOk = 0, StMild = 1, StSerious = 2, StGone = 3;

    static readonly Vector2 TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f), Mid = new Vector2(0.5f, 0.5f);

    public void Init(ArenaGame owner, ArenaGame.Fighter player, List<ArenaGame.Fighter> fighters)
    {
        game = owner;
        me = player;
        playerHealth = player.health;
        playerVisual = player.go.GetComponent<RobotDamageVisual>();
        foreach (string w in WheelNames) if (playerVisual.HasWheel(w)) wheelsFitted.Add(w);
        canvas = ArenaUI.MakeCanvas("HUD Canvas", transform, 5);
        Transform root = canvas.transform;

        AddBadge(root, player, TopLeft, new Vector2(24f, -20f), true);
        bool duel = fighters.Count == 2;
        float y = -20f;
        foreach (ArenaGame.Fighter f in fighters)
        {
            if (f == player) continue;
            AddBadge(root, f, TopRight, new Vector2(-24f, y), duel);
            y -= duel ? 160f : 104f;
        }

        // Match clock, with a lamp in the paint of every robot that goes out when it does.
        Image box = ArenaUI.Pic("Clock", root, Top, Top, new Vector2(0f, -14f), new Vector2(270f, 128f), ArenaUI.Plate, ArenaUI.Steel);
        ArenaUI.Pic("Glass", box.transform, Top, Top, new Vector2(0f, -14f), new Vector2(196f, 66f), ArenaUI.Slot, new Color(0.07f, 0.07f, 0.08f));
        clock = ArenaUI.Label("Time", box.transform, Top, Top, new Vector2(0f, -12f), new Vector2(240f, 70f), 54, TextAnchor.MiddleCenter, ArenaUI.Bone, "");
        for (int i = 0; i < badges.Count; i++)
            badges[i].pip = ArenaUI.Pic("Pip", box.transform, Bottom, Mid, new Vector2((i - (badges.Count - 1) * 0.5f) * 30f, 30f), new Vector2(26f, 15f), ArenaUI.Slot, Color.white);

        // Dials: road speed, and what the weapon is doing.
        Image desk = ArenaUI.Pic("Dials", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 20f), new Vector2(330f, 176f), ArenaUI.Plate, ArenaUI.Steel);
        desk.gameObject.AddComponent<Canvas>(); // its own layer: a moving needle does not redraw everything else
        speedDial = ArenaDial.Make(desk.transform, new Vector2(0f, 0.5f), new Vector2(92f, 0f), 142f, "MPH", false);
        RobotConfig mine = player.health.config;
        weaponDial = ArenaDial.Make(desk.transform, new Vector2(1f, 0.5f), new Vector2(-92f, 0f), 142f, mine.IsSpinnerType() ? "WEAPON RPM" : (mine.weaponType == WeaponType.Crusher ? "CLAW FORCE" : "PRESSURE"), mine.IsSpinnerType());

        // Count-out board.
        Image cp = ArenaUI.Pic("CountPlate", root, Top, Top, new Vector2(0f, -178f), new Vector2(860f, 96f), ArenaUI.Plate, new Color(0.42f, 0.12f, 0.08f));
        countPlate = cp.gameObject;
        count = ArenaUI.Label("Count", cp.transform, Mid, Mid, new Vector2(0f, 14f), new Vector2(840f, 50f), 34, TextAnchor.MiddleCenter, ArenaUI.Bone, "");
        countTip = ArenaUI.Label("Tip", cp.transform, Mid, Mid, new Vector2(0f, -22f), new Vector2(840f, 30f), 22, TextAnchor.MiddleCenter, ArenaUI.Amber, "");
        countPlate.SetActive(false);

        Image np = ArenaUI.Pic("News", root, Bottom, Bottom, new Vector2(0f, 74f), new Vector2(760f, 58f), ArenaUI.Slot, ArenaUI.DarkSteel);
        newsPlate = np.gameObject;
        ArenaUI.Pic("StripeL", np.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(40f, 46f), ArenaUI.HazardStripe, Color.white);
        ArenaUI.Pic("StripeR", np.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(40f, 46f), ArenaUI.HazardStripe, Color.white);
        news = ArenaUI.Label("NewsText", np.transform, Mid, Mid, Vector2.zero, new Vector2(660f, 50f), 30, TextAnchor.MiddleCenter, ArenaUI.Bone, "");
        newsPlate.SetActive(false);

        punch = ArenaUI.Label("Punch", root, Mid, Mid, new Vector2(0f, 120f), new Vector2(1500f, 260f), 190, TextAnchor.MiddleCenter, ArenaUI.Bone, "");
        Outline edge = punch.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(0f, 0f, 0f, 0.9f);
        edge.effectDistance = new Vector2(5f, -5f);

        BuildKeys(root, mine.IsSpinnerType() ? "WEAPON ON / OFF" : "HOLD FOR WEAPON");
        BuildDamageDiagram(root, player.go.transform);
    }

    /// <summary>The controls as a row of key caps.</summary>
    void BuildKeys(Transform root, string fire)
    {
        RectTransform row = ArenaUI.Rect("Hint", root, Bottom, Bottom, new Vector2(0f, 22f), new Vector2(10f, 34f));
        hint = row.gameObject;
        string[] keys = { "WASD", "DRIVE", "E", fire, "C", "CAMERA", "TAB", "STATS", "ESC", "MENU" };
        Vector2 west = new Vector2(0f, 0.5f);
        float x = 0f;
        for (int i = 0; i < keys.Length; i += 2)
        {
            Image cap = ArenaUI.Pic("Key", row, west, west, new Vector2(x, 0f), new Vector2(30f, 30f), ArenaUI.Slot, ArenaUI.Steel);
            Text k = ArenaUI.Label("Letter", cap.transform, Mid, Mid, Vector2.zero, new Vector2(80f, 30f), 17, TextAnchor.MiddleCenter, ArenaUI.Amber, keys[i]);
            float wide = Mathf.Max(30f, k.preferredWidth + 18f);
            cap.rectTransform.sizeDelta = new Vector2(wide, 30f);
            Text t = ArenaUI.Label("Does", row, west, west, new Vector2(x + wide + 8f, 0f), new Vector2(200f, 30f), 18, TextAnchor.MiddleLeft, ArenaUI.Bone, keys[i + 1]);
            x += wide + 8f + t.preferredWidth + 26f;
        }
        row.sizeDelta = new Vector2(x - 26f, 34f);
    }

    private Canvas canvas;

    public void SetVisible(bool on) { canvas.enabled = on; }

    void AddBadge(Transform root, ArenaGame.Fighter f, Vector2 corner, Vector2 pos, bool big)
    {
        bool right = corner.x > 0.5f;
        Vector2 size = big ? new Vector2(580f, 148f) : new Vector2(410f, 98f);
        RobotConfig cfg = f.health.config;
        Image plate = ArenaUI.Pic("Badge_" + f.name, root, corner, corner, pos, size, ArenaUI.Plate, ArenaUI.Steel);
        float inset = big ? 30f : 26f, sx = right ? -1f : 1f, wide = size.x - inset * 2f;
        TextAnchor near = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, far = right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        Vector2 farCorner = new Vector2(1f - corner.x, 1f);
        // A swatch in the robot's own paint.
        ArenaUI.Pic("Paint", plate.transform, corner, corner, new Vector2(sx * inset, big ? -15f : -11f), new Vector2(12f, big ? 34f : 24f), ArenaUI.Slot, Color.Lerp(cfg.primaryColor, Color.white, 0.18f));
        ArenaUI.Label("Name", plate.transform, corner, corner, new Vector2(sx * (inset + 22f), big ? -12f : -8f), new Vector2(300f, big ? 40f : 30f), big ? 34 : 24, near, f.isPlayer ? ArenaUI.Amber : ArenaUI.Bone, f.name.ToUpperInvariant());
        plate.gameObject.AddComponent<Canvas>();
        Badge b = new Badge { f = f, plate = plate, home = pos };
        b.condition = ArenaUI.Label("Condition", plate.transform, farCorner, farCorner, new Vector2(-sx * inset, big ? -16f : -10f), new Vector2(220f, big ? 34f : 26f), big ? 21 : 16, far, ArenaUI.Bone, "");
        b.gauge = ArenaGauge.Make(plate.transform, corner, corner, new Vector2(sx * inset, big ? -54f : -37f), new Vector2(wide, big ? 42f : 30f), big ? 24 : 18, right);
        // What still works: weapon, drive and battery.
        string[] words = { "WEAPON", "DRIVE", "POWER" };
        b.parts = new ArenaGauge[words.Length];
        float step = wide / words.Length, word = big ? 66f : 50f;
        for (int i = 0; i < words.Length; i++)
        {
            float x = inset + step * i;
            Vector2 west = new Vector2(0f, 1f);
            ArenaUI.Label("Part", plate.transform, west, west, new Vector2(x, big ? -106f : -72f), new Vector2(word, 16f), big ? 15 : 11, TextAnchor.MiddleLeft, ArenaUI.Dim, words[i]);
            b.parts[i] = ArenaGauge.Make(plate.transform, west, west, new Vector2(x + word, big ? -106f : -73f), new Vector2(step - word - (i < words.Length - 1 ? 14f : 0f), big ? 16f : 13f), big ? 8 : 5);
        }
        RobotDamageVisual look = f.go.GetComponent<RobotDamageVisual>();
        foreach (string w in WheelNames) if (look.HasWheel(w)) b.wheels.Add(w);
        badges.Add(b);
    }

    static float DriveLeft(Badge b)
    {
        if (b.f.control.DriveLost || b.f.health.EngineRipped && b.f.health.BatteryLost) return 0f;
        float sum = 0f;
        RobotDamageVisual look = b.f.go.GetComponent<RobotDamageVisual>();
        foreach (string w in b.wheels) if (look.HasWheel(w)) sum += b.f.health.WheelFraction(w);
        return b.wheels.Count == 0 ? 1f : sum / b.wheels.Count * b.f.health.EngineFactor;
    }

    void UpdateDials(float dt)
    {
        RobotController c = me.control;
        if (c == null || c.body == null) return;
        RobotConfig cfg = me.health.config;
        float mph = Vector3.ProjectOnPlane(c.body.linearVelocity, Vector3.up).magnitude * 2.237f, topMph = cfg.driveSpeed * 2.237f;
        speedDial.Set(mph / (topMph * 1.1f), mph.ToString("F0"));
        if (me.health.WeaponLost) { weaponDial.Set(0f, "LOST"); return; }
        if (cfg.IsSpinnerType()) weaponDial.Set(c.WeaponSpeedDeg / Mathf.Max(1f, cfg.weaponSpinSpeed), (Mathf.Round(c.WeaponSpeedDeg / 60f) * 10f).ToString("F0"));
        else if (cfg.weaponType == WeaponType.Crusher) weaponDial.Set(c.ClawPressure, Mathf.RoundToInt(Mathf.Clamp01(c.ClawPressure) * 100f) + "%");
        else
        {
            // The gas tank empties with the blow and fills up again.
            charge = c.WeaponHot ? 0f : Mathf.MoveTowards(charge, 1f, Time.deltaTime / Mathf.Max(0.1f, cfg.returnTime));
            weaponDial.Set(charge, charge >= 1f ? "READY" : Mathf.RoundToInt(charge * 100f) + "%");
        }
    }

    /// <summary>A huge word that slams in and fades (countdown).</summary>
    public void Punch(string text, Color color)
    {
        punch.text = text;
        punch.color = color;
        punchAge = 0f;
    }

    /// <summary>A short line of news at the bottom of the screen.</summary>
    public void Announce(string text)
    {
        news.text = text;
        newsAge = 0f;
        newsPlate.SetActive(true);
    }

    public void SetCount(string text, string tip)
    {
        countPlate.SetActive(text != "");
        count.text = text;
        countTip.text = tip;
        count.rectTransform.anchoredPosition = new Vector2(0f, tip == "" ? 0f : 14f);
    }

    /// <summary>Two armoured doors slam shut over the arena with the verdict across them.</summary>
    public void ShowVerdict(bool won, string how)
    {
        hint.SetActive(false);
        newsPlate.SetActive(false);
        verdict = new GameObject("Verdict", typeof(RectTransform));
        RectTransform v = verdict.GetComponent<RectTransform>();
        v.SetParent(clock.transform.parent.parent, false);
        v.anchorMin = v.anchorMax = Mid;
        Color steel = won ? new Color(0.46f, 0.34f, 0.12f) : new Color(0.36f, 0.12f, 0.10f);
        for (int s = -1; s <= 1; s += 2)
        {
            Image door = ArenaUI.Pic(s < 0 ? "DoorL" : "DoorR", v, Mid, new Vector2(s < 0 ? 1f : 0f, 0.5f), Vector2.zero, new Vector2(1100f, 300f), ArenaUI.Plate, steel);
            for (int k = -1; k <= 1; k += 2) ArenaUI.Pic("Stripe", door.transform, Mid, Mid, new Vector2(0f, k * 122f), new Vector2(1030f, 20f), ArenaUI.HazardStripe, Color.white);
        }
        Text t = ArenaUI.Label("Word", v, Mid, Mid, new Vector2(0f, 24f), new Vector2(1500f, 170f), 150, TextAnchor.MiddleCenter, won ? ArenaUI.Amber : ArenaUI.Bone, won ? "YOU WIN!" : "YOU LOSE");
        Outline o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(4f, -4f);
        ArenaUI.Label("How", v, Mid, Mid, new Vector2(0f, -76f), new Vector2(1200f, 44f), 36, TextAnchor.MiddleCenter, ArenaUI.Bone, how);
        verdictAge = 0f;
        MoveVerdict();
    }

    public void HideVerdict() { if (verdict != null) Destroy(verdict); }

    void MoveVerdict()
    {
        float k = Mathf.Clamp01(verdictAge / 0.28f);
        float gap = (1f - k * k) * 1300f;
        if (k >= 1f) gap = Mathf.Abs(Mathf.Sin((verdictAge - 0.28f) * 22f)) * 26f * Mathf.Exp(-(verdictAge - 0.28f) * 9f);
        ((RectTransform)verdict.transform.Find("DoorL")).anchoredPosition = new Vector2(-gap, 0f);
        ((RectTransform)verdict.transform.Find("DoorR")).anchoredPosition = new Vector2(gap, 0f);
        float stamp = Mathf.Clamp01((verdictAge - 0.3f) / 0.16f);
        foreach (string n in new[] { "Word", "How" })
        {
            Transform w = verdict.transform.Find(n);
            w.gameObject.SetActive(stamp > 0f);
            w.localScale = Vector3.one * Mathf.Lerp(1.9f, 1f, stamp);
        }
    }

    // ------------------------------------------------------------------
    // Damage diagram
    // ------------------------------------------------------------------

    void BuildDamageDiagram(Transform root, Transform robot)
    {
        Sprite round = MakeRoundedSprite(10, 0);

        Image panelBg = ArenaUI.Pic("DamagePanel", root, TopLeft, TopLeft, new Vector2(24f, -178f), new Vector2(420f, 784f), ArenaUI.Plate, new Color(0.24f, 0.25f, 0.27f, 0.93f));
        panelBg.rectTransform.localScale = Vector3.one * 0.86f;
        damagePanel = panelBg.gameObject;
        Transform panel = panelBg.transform;

        Text title = MakeText("DamageTitle", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(40f, -10f), new Vector2(300f, 30f), 24, TextAnchor.MiddleLeft, Color.white);
        title.text = "ROBOT CONDITION";
        Text hold = MakeText("DamageHold", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -14f), new Vector2(150f, 22f), 15, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.55f));
        hold.text = "TAB";

        // Legend swatches.
        MakeLegendItem(panel, "MILD", new Vector2(40f, -44f), new Color(1f, 0.82f, 0.15f, 1f), round);
        MakeLegendItem(panel, "SERIOUS", new Vector2(130f, -44f), new Color(0.95f, 0.2f, 0.12f, 1f), round);
        MakeLegendItem(panel, "TORN OFF", new Vector2(246f, -44f), new Color(0.72f, 0.3f, 0.27f, 1f), round);

        // The robot itself, seen through its own shell; its nose points up.
        RectTransform pic = ArenaUI.Rect("RobotDiagram", panel, Top, Top, new Vector2(0f, -70f), new Vector2(396f, 505f));
        pic.gameObject.AddComponent<RawImage>().raycastTarget = false;
        diagram = pic.gameObject.AddComponent<RobotDiagram>();
        diagram.Init(robot);
        string[] words = { "BOARD", "BATTERY", "MOTOR" };
        tags = new Text[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            tags[i] = ArenaUI.Label("Tag_" + words[i], pic, Vector2.zero, Mid, Vector2.zero, new Vector2(90f, 18f), 13, TextAnchor.MiddleCenter, Color.white, words[i]);
            Outline edge = tags[i].gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0f, 0f, 0f, 0.85f);
        }

        // State rows under the diagram.
        rowSwatch = new Image[RowNames.Length];
        rowText = new Text[RowNames.Length];
        rowGauge = new ArenaGauge[RowNames.Length];
        for (int i = 0; i < RowNames.Length; i++)
        {
            float y = -582f - i * 28f;
            rowSwatch[i] = MakeImage("RowSwatch_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(42f, y), new Vector2(13f, 13f), DmgColor(StOk));
            rowSwatch[i].sprite = round;
            rowSwatch[i].type = Image.Type.Sliced;
            rowText[i] = MakeText("RowText_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(-36f, y + 4f), new Vector2(-40f, 22f), 17, TextAnchor.MiddleRight, Color.white);
            ArenaUI.Label("RowName", panel, TopLeft, TopLeft, new Vector2(64f, y + 4f), new Vector2(90f, 22f), 17, TextAnchor.MiddleLeft, ArenaUI.Bone, RowNames[i]);
            rowGauge[i] = ArenaGauge.Make(panel, TopLeft, TopLeft, new Vector2(156f, y + 1f), new Vector2(110f, 16f), 8);
        }

        damagePanel.SetActive(false);
    }

    void MakeLegendItem(Transform panel, string label, Vector2 pos, Color color, Sprite round)
    {
        Image sw = MakeImage("Legend_" + label, panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(pos.x, pos.y), new Vector2(13f, 13f), color);
        sw.sprite = round;
        sw.type = Image.Type.Sliced;
        MakeText("LegendText_" + label, panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(pos.x + 19f, pos.y + 2f), new Vector2(90f, 20f), 12, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.72f)).text = label;
    }

    static Color DmgColor(int state)
    {
        switch (state)
        {
            case StMild: return new Color(1f, 0.82f, 0.15f, 0.92f);
            case StSerious: return new Color(0.95f, 0.2f, 0.12f, 0.94f);
            case StGone: return new Color(0.72f, 0.3f, 0.27f, 0.65f);
            default: return new Color(0.72f, 0.82f, 0.9f, 0.42f);
        }
    }

    /// <summary>Colour washed over a part of the diagram. An undamaged part keeps its own paint.</summary>
    static Color Tint(int state)
    {
        if (state == StMild) return new Color(1f, 0.75f, 0.1f, 0.5f);
        if (state == StSerious) return new Color(1f, 0.1f, 0.05f, 0.62f + 0.18f * Mathf.Sin(Time.unscaledTime * 6f));
        return Color.clear;
    }

    static string StateWord(int state)
    {
        switch (state)
        {
            case StMild: return "MILD";
            case StSerious: return "SERIOUS";
            case StGone: return "TORN OFF";
            default: return "OK";
        }
    }

    static Color SwatchColor(int state)
    {
        Color c = DmgColor(state);
        c.a = 1f;
        return c;
    }

    void RefreshDamage()
    {
        if (playerHealth == null) return;
        float hp = playerHealth.HealthFraction;

        // Armour.
        int attached = playerVisual != null ? playerVisual.PanelsAttached : PanelNames.Length;
        int total = playerVisual != null && playerVisual.PanelsTotal > 0 ? playerVisual.PanelsTotal : PanelNames.Length;
        int armourState;
        if (attached <= 0) armourState = StGone;
        else if (attached == total && hp > 0.8f) armourState = StOk;
        else if (attached >= total - 1 && hp > 0.5f) armourState = StMild;
        else armourState = StSerious;

        for (int i = 0; i < PanelNames.Length; i++)
        {
            bool on = playerVisual == null || playerVisual.HasPanel(PanelNames[i]);
            int st;
            if (!on) st = StGone;
            else if (hp < 0.5f || attached <= total - 2) st = StSerious;
            else if (hp < 0.82f || attached < total) st = StMild;
            else st = StOk;
            diagram.SetDamage(PanelNames[i], Tint(st));
        }

        // Wheels.
        int wheelWorst = StOk;
        float wheelsLeft = 0f;
        bool tracked = playerHealth.config.tracked;
        for (int i = 0; i < wheelsFitted.Count; i++)
        {
            string wheel = wheelsFitted[i];
            float f = playerHealth.WheelFraction(wheel);
            bool on = playerVisual.HasWheel(wheel) && !(tracked && f <= 0f);
            if (on) wheelsLeft += f;
            int st;
            if (!on) st = StGone;
            else if (f < 0.35f) st = StSerious;
            else if (f < 0.7f) st = StMild;
            else st = StOk;
            if (st > wheelWorst) wheelWorst = st;
            diagram.SetDamage(wheel, Tint(st == StGone && tracked ? StSerious : st));
            if (tracked) diagram.SetDamage("Track_" + wheel[wheel.Length - 1], Tint(st));
        }

        // Weapon.
        int weaponState;
        if (playerHealth.WeaponLost) weaponState = StGone;
        else if (playerHealth.WeaponFraction < 0.4f) weaponState = StSerious;
        else if (playerHealth.WeaponFraction < 0.95f) weaponState = StMild;
        else weaponState = StOk;
        diagram.SetDamage("Weapon", Tint(weaponState == StGone ? StSerious : weaponState));

        // Motor (engine).
        int motorState;
        if (playerHealth.EngineRipped) motorState = StGone;
        else if (playerHealth.EngineDamaged || playerHealth.EngineFraction < 0.45f) motorState = StSerious;
        else if (playerHealth.EngineFraction < 0.75f) motorState = StMild;
        else motorState = StOk;
        diagram.SetDamage("Engine", Tint(motorState));

        // Battery.
        int battState;
        if (playerHealth.BatteryLost) battState = StGone;
        else if (playerHealth.BatteryFraction < 0.35f) battState = StSerious;
        else if (playerHealth.BatteryFraction < 0.7f) battState = StMild;
        else battState = StOk;
        diagram.SetDamage("Battery", Tint(battState));

        // Circuit board.
        int boardState;
        if (playerHealth.MotherboardRipped) boardState = StGone;
        else if (playerHealth.MotherboardDamaged || playerHealth.MotherboardFraction < 0.45f) boardState = StSerious;
        else if (playerHealth.MotherboardFraction < 0.8f) boardState = StMild;
        else boardState = StOk;
        diagram.SetDamage("Motherboard", Tint(boardState));

        // The names stay on their parts while the picture sways.
        int[] tagState = { boardState, battState, motorState };
        for (int i = 0; i < tags.Length; i++)
        {
            tags[i].rectTransform.anchoredPosition = Vector2.Scale(diagram.Place(TagParts[i]), ((RectTransform)diagram.transform).sizeDelta);
            tags[i].color = tagState[i] == StOk ? Color.white : SwatchColor(tagState[i] == StGone ? StSerious : tagState[i]);
        }

        int[] states = { armourState, weaponState, wheelWorst, motorState, battState, boardState };
        float[] left = { (float)attached / Mathf.Max(1, total), playerHealth.WeaponLost ? 0f : playerHealth.WeaponFraction, wheelsLeft / Mathf.Max(1, wheelsFitted.Count),
            motorState == StGone ? 0f : playerHealth.EngineFraction, battState == StGone ? 0f : playerHealth.BatteryFraction, boardState == StGone ? 0f : playerHealth.MotherboardFraction };
        for (int i = 0; i < states.Length; i++)
        {
            if (rowSwatch != null && rowSwatch[i] != null) rowSwatch[i].color = SwatchColor(states[i]);
            if (rowText != null && rowText[i] != null)
            {
                string word = StateWord(states[i]);
                rowGauge[i].Set(left[i]);
                if (i == 1) word = playerHealth.WeaponLost ? "DESTROYED" : (states[i] == StOk && hp <= RobotHealth.WeaponExposedAt ? "EXPOSED" : word);
                else if (i == 2 && wheelWorst == StOk && wheelsFitted.Exists(w => playerVisual.GuardFor(w) == null)) word = "GUARD LOST";
                else if (i == 2 && tracked && wheelWorst == StGone) word = "TRACK THROWN";
                rowText[i].text = word;
                rowText[i].color = states[i] == StOk ? new Color(1f, 1f, 1f, 0.85f) : SwatchColor(states[i]);
            }
        }
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        foreach (Badge b in badges)
        {
            float f = b.f.health.HealthFraction;
            bool gone = b.f.isOut || b.f.health.IsDead;
            b.gauge.Set(gone ? 0f : f);
            bool burning = b.f.health.IsBurning && !gone;
            b.condition.text = burning ? "ON FIRE" : (gone && b.f.outcome != "" ? b.f.outcome : ArenaUI.ConditionWord(f, gone));
            b.condition.color = gone ? ArenaUI.Dim : (burning ? ArenaUI.Red : ArenaUI.HealthColor(f));
            RobotHealth h = b.f.health;
            b.parts[0].Set(gone || h.WeaponLost ? 0f : h.WeaponFraction);
            b.parts[1].Set(gone ? 0f : DriveLeft(b));
            b.parts[2].Set(gone || h.BatteryLost ? 0f : h.BatteryFraction);
            // The plate takes the knock as well.
            if (f < b.last - 0.015f) b.hit = 1f;
            b.last = f;
            b.hit = Mathf.MoveTowards(b.hit, 0f, dt * 3.2f);
            b.plate.color = gone ? ArenaUI.DarkSteel : Color.Lerp(ArenaUI.Steel, new Color(0.75f, 0.2f, 0.12f), b.hit * 0.7f);
            b.plate.rectTransform.anchoredPosition = b.home + new Vector2(Mathf.Sin(Time.unscaledTime * 70f), Mathf.Cos(Time.unscaledTime * 57f)) * b.hit * b.hit * 5f;
            b.pip.color = gone ? new Color(0.09f, 0.09f, 0.1f) : Color.Lerp(h.config.primaryColor, Color.white, 0.08f) * 2f;
        }

        UpdateDials(dt);
        int left = Mathf.CeilToInt(game.TimeLeft);
        clock.text = left / 60 + ":" + (left % 60).ToString("00");
        clock.color = left <= 15 && game.Fighting && Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? ArenaUI.Red : ArenaUI.Bone;

        punchAge += dt;
        punch.enabled = punchAge < 0.95f;
        if (punch.enabled)
        {
            punch.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, Mathf.Clamp01(punchAge / 0.13f));
            Color c = punch.color;
            c.a = Mathf.Clamp01((0.95f - punchAge) / 0.3f);
            punch.color = c;
        }
        newsAge += dt;
        if (newsAge > 2.8f && newsPlate.activeSelf) newsPlate.SetActive(false);
        if (verdict != null) { verdictAge += dt; MoveVerdict(); }

        if (RWInput.DamageViewTogglePressed) damageShown = !damageShown;
        // Always on when chosen in the settings menu; otherwise Tab shows and hides it.
        bool show = MatchSettings.StatsAlwaysOn || damageShown;
        if (damagePanel.activeSelf != show) damagePanel.SetActive(show);
        if (show) RefreshDamage();
    }

    /// <summary>Procedural rounded rectangle sprite for 9-slicing. Thickness 0 = filled, above 0 = outline ring.</summary>
    Sprite MakeRoundedSprite(int radius, int thickness)
    {
        int size = radius * 2 + 8;
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Bilinear;
        t.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float pxn = x + 0.5f - half;
                float pyn = y + 0.5f - half;
                float qx = Mathf.Abs(pxn) - (half - radius - 1f);
                float qy = Mathf.Abs(pyn) - (half - radius - 1f);
                float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
                float dist = Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                float a = Mathf.Clamp01(0.5f - dist);
                if (thickness > 0) a *= Mathf.Clamp01(dist + thickness + 0.5f);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        t.SetPixels(px);
        t.Apply();
        Vector4 border = new Vector4(radius + 2, radius + 2, radius + 2, radius + 2);
        return Sprite.Create(t, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    Image MakeImage(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    Text MakeText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Text txt = go.AddComponent<Text>();
        txt.font = ArenaUI.Heavy;
        txt.fontSize = fontSize;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }
}

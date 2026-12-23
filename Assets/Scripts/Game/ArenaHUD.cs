using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>In-fight display: a steel plate with a lamp gauge for every robot, the match clock, announcements, the verdict and the damage report.</summary>
public class ArenaHUD : MonoBehaviour
{
    class Badge { public ArenaGame.Fighter f; public LampGauge gauge; public Text condition; public Image plate; }

    private ArenaGame game;
    private RobotHealth playerHealth;
    private RobotDamageVisual playerVisual;
    private readonly List<Badge> badges = new List<Badge>();
    private Text clock, punch, news, count, countTip, hint;
    private GameObject countPlate, newsPlate, verdict;
    private float punchAge = 9f, newsAge = 9f, verdictAge;

    // ---- Damage diagram ----
    private GameObject damagePanel;
    private bool damageShown;
    private Image batteryImg, engineImg, boardImg;
    private Image[] panelImgs;
    private Image[] wheelImgs;
    private Image[] rowSwatch;
    private Text[] rowText;
    private static readonly string[] PanelNames = { "Panel_SideL", "Panel_SideR", "Panel_Rear", "Panel_TopL", "Panel_TopR" };
    private static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
    private static readonly string[] RowNames = { "ARMOUR", "WHEELS", "MOTOR", "BATTERY", "BOARD" };
    private const int StOk = 0, StMild = 1, StSerious = 2, StGone = 3;

    static readonly Vector2 TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f), Mid = new Vector2(0.5f, 0.5f);

    public void Init(ArenaGame owner, ArenaGame.Fighter player, List<ArenaGame.Fighter> fighters)
    {
        game = owner;
        playerHealth = player.health;
        playerVisual = player.go.GetComponent<RobotDamageVisual>();
        Transform root = ArenaUI.MakeCanvas("HUD Canvas", transform, 5).transform;

        AddBadge(root, player, TopLeft, new Vector2(24f, -20f), true);
        bool duel = fighters.Count == 2;
        float y = -20f;
        foreach (ArenaGame.Fighter f in fighters)
        {
            if (f == player) continue;
            AddBadge(root, f, TopRight, new Vector2(-24f, y), duel);
            y -= 88f;
        }

        // Match clock.
        Image box = ArenaUI.Pic("Clock", root, Top, Top, new Vector2(0f, -14f), new Vector2(250f, 104f), ArenaUI.Plate, ArenaUI.Steel);
        ArenaUI.Pic("Stripe", box.transform, Bottom, Bottom, new Vector2(0f, 10f), new Vector2(170f, 9f), ArenaUI.HazardStripe, Color.white);
        clock = ArenaUI.Label("Time", box.transform, Mid, Mid, new Vector2(0f, 6f), new Vector2(240f, 70f), 56, TextAnchor.MiddleCenter, ArenaUI.Bone, "");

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

        string fire = player.health.config.IsSpinnerType() ? "E: WEAPON ON / OFF" : "HOLD E: WEAPON";
        hint = ArenaUI.Label("Hint", root, Bottom, Bottom, new Vector2(0f, 20f), new Vector2(1600f, 34f), 22, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f),
            "WASD: DRIVE     " + fire + "     C: CAMERA     TAB: STATS     ESC: MENU");

        BuildDamageDiagram(root, player.health.config);
    }

    void AddBadge(Transform root, ArenaGame.Fighter f, Vector2 corner, Vector2 pos, bool big)
    {
        bool right = corner.x > 0.5f;
        Vector2 size = big ? new Vector2(560f, 124f) : new Vector2(400f, 80f);
        RobotConfig cfg = f.health.config;
        Image plate = ArenaUI.Pic("Badge_" + f.name, root, corner, corner, pos, size, ArenaUI.Plate, ArenaUI.Steel);
        float inset = big ? 34f : 26f, sx = right ? -1f : 1f;
        TextAnchor near = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, far = right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        Vector2 farCorner = new Vector2(1f - corner.x, 1f);
        // A swatch in the robot's own paint.
        ArenaUI.Pic("Paint", plate.transform, corner, corner, new Vector2(sx * inset, big ? -17f : -12f), new Vector2(12f, big ? 34f : 24f), ArenaUI.Slot, Color.Lerp(cfg.primaryColor, Color.white, 0.18f));
        ArenaUI.Label("Name", plate.transform, corner, corner, new Vector2(sx * (inset + 22f), big ? -14f : -9f), new Vector2(300f, big ? 40f : 30f), big ? 34 : 25, near, f.isPlayer ? ArenaUI.Amber : ArenaUI.Bone, f.name.ToUpperInvariant());
        Badge b = new Badge { f = f, plate = plate };
        b.condition = ArenaUI.Label("Condition", plate.transform, farCorner, farCorner, new Vector2(-sx * inset, big ? -18f : -11f), new Vector2(220f, big ? 34f : 26f), big ? 22 : 17, far, ArenaUI.Bone, "");
        b.gauge = LampGauge.Make(plate.transform, corner, corner, new Vector2(sx * inset, big ? -56f : -41f), new Vector2(size.x - inset * 2f, big ? 34f : 26f), big ? 24 : 18, right);
        if (big) ArenaUI.Label("Weapon", plate.transform, corner, corner, new Vector2(sx * inset, -92f), new Vector2(400f, 22f), 17, near, ArenaUI.Dim, cfg.weaponName.ToUpperInvariant());
        badges.Add(b);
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
        hint.enabled = false;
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

    void BuildDamageDiagram(Transform root, RobotConfig cfg)
    {
        Sprite round = MakeRoundedSprite(10, 0);
        Sprite ring = MakeRoundedSprite(10, 3);

        float W = cfg != null && cfg.bodyWidth > 0.1f ? cfg.bodyWidth : 1.8f;
        float L = cfg != null && cfg.bodyLength > 0.1f ? cfg.bodyLength : 2.5f;
        Color tint = cfg != null ? cfg.primaryColor : new Color(0.4f, 0.6f, 0.9f);
        Color accent = cfg != null ? cfg.accentColor : new Color(0.95f, 0.75f, 0.2f);

        Image panelBg = ArenaUI.Pic("DamagePanel", root, TopLeft, TopLeft, new Vector2(24f, -152f), new Vector2(420f, 762f), ArenaUI.Plate, new Color(0.24f, 0.25f, 0.27f, 0.93f));
        panelBg.rectTransform.localScale = Vector3.one * 0.86f;
        damagePanel = panelBg.gameObject;
        Transform panel = panelBg.transform;

        Text title = MakeText("DamageTitle", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(40f, -10f), new Vector2(300f, 30f), 24, TextAnchor.MiddleLeft, Color.white);
        title.fontStyle = FontStyle.Bold;
        title.text = "ROBOT CONDITION";
        Text hold = MakeText("DamageHold", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -14f), new Vector2(150f, 22f), 15, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.55f));
        hold.text = "TAB";

        // Legend swatches.
        MakeLegendItem(panel, "MILD", new Vector2(40f, -44f), new Color(1f, 0.82f, 0.15f, 1f), round);
        MakeLegendItem(panel, "SERIOUS", new Vector2(130f, -44f), new Color(0.95f, 0.2f, 0.12f, 1f), round);
        MakeLegendItem(panel, "TORN OFF", new Vector2(246f, -44f), new Color(0.2f, 0.2f, 0.24f, 1f), round);

        // Diagram container, top-down view: robot nose points up.
        GameObject dgo = new GameObject("RobotDiagram", typeof(RectTransform));
        dgo.transform.SetParent(panel, false);
        RectTransform drt = dgo.GetComponent<RectTransform>();
        drt.anchorMin = new Vector2(0.5f, 1f);
        drt.anchorMax = new Vector2(0.5f, 1f);
        drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, -70f);
        drt.sizeDelta = new Vector2(400f, 500f);
        Transform d = dgo.transform;
        float s = 122f;

        // Translucent hull silhouette with an accent outline.
        Color hull = Color.Lerp(tint, Color.white, 0.3f);
        hull.a = 0.26f;
        Image hullRing = MakeBlock("HullRing", d, Vector2.zero, new Vector2(W * s + 12f, L * s + 12f), new Color(accent.r, accent.g, accent.b, 0.55f), ring);
        MakeBlock("Hull", d, Vector2.zero, new Vector2(W * s, L * s), hull, round);

        // Weapon at the front.
        Color wc = new Color(accent.r, accent.g, accent.b, 0.8f);
        if (cfg != null && cfg.IsSpinnerType())
            MakeBlock("Weapon", d, new Vector2(0f, (L * 0.5f + 0.11f) * s), new Vector2(W * 1.08f * s, 0.24f * s), wc, round);
        else
            MakeBlock("Weapon", d, new Vector2(0f, (L * 0.5f + 0.2f) * s), new Vector2(W * 0.62f * s, 0.42f * s), wc, round);

        // Armour panels (shaded by state).
        panelImgs = new Image[PanelNames.Length];
        Vector2[] pPos = {
            new Vector2(-(W * 0.5f + 0.02f), -L * 0.08f),
            new Vector2(W * 0.5f + 0.02f, -L * 0.08f),
            new Vector2(0f, -(L * 0.5f + 0.03f)),
            new Vector2(-W * 0.26f, L * 0.36f),
            new Vector2(W * 0.26f, L * 0.36f)
        };
        Vector2[] pSize = {
            new Vector2(0.11f, L * 0.5f),
            new Vector2(0.11f, L * 0.5f),
            new Vector2(W * 0.8f, 0.11f),
            new Vector2(W * 0.4f, L * 0.2f),
            new Vector2(W * 0.4f, L * 0.2f)
        };
        for (int i = 0; i < PanelNames.Length; i++)
        {
            panelImgs[i] = MakeBlock(PanelNames[i], d, pPos[i] * s, pSize[i] * s, DmgColor(StOk), round);
        }

        // Internal parts: motor (engine), battery, circuit board.
        engineImg = MakeBlock("Engine", d, new Vector2(0f, -L * 0.34f) * s, new Vector2(W * 0.5f, L * 0.24f) * s, DmgColor(StOk), round);
        AddBlockLabel(engineImg.transform, "MOTOR", 12);
        batteryImg = MakeBlock("Battery", d, new Vector2(0f, -L * 0.10f) * s, new Vector2(W * 0.55f, L * 0.24f) * s, DmgColor(StOk), round);
        AddBlockLabel(batteryImg.transform, "BATTERY", 12);
        boardImg = MakeBlock("Board", d, new Vector2(0f, L * 0.10f) * s, new Vector2(W * 0.4f, L * 0.17f) * s, DmgColor(StOk), round);
        AddBlockLabel(boardImg.transform, "BOARD", 11);

        // Wheels.
        wheelImgs = new Image[WheelNames.Length];
        Vector2[] wPos = {
            new Vector2(-(W * 0.5f + 0.13f), (L * 0.5f - 0.42f)),
            new Vector2(W * 0.5f + 0.13f, (L * 0.5f - 0.42f)),
            new Vector2(-(W * 0.5f + 0.13f), -(L * 0.5f - 0.42f)),
            new Vector2(W * 0.5f + 0.13f, -(L * 0.5f - 0.42f))
        };
        for (int i = 0; i < WheelNames.Length; i++)
        {
            wheelImgs[i] = MakeBlock(WheelNames[i], d, wPos[i] * s, new Vector2(0.25f, 0.8f) * s, DmgColor(StOk), round);
        }

        // State rows under the diagram.
        rowSwatch = new Image[RowNames.Length];
        rowText = new Text[RowNames.Length];
        for (int i = 0; i < RowNames.Length; i++)
        {
            float y = -588f - i * 29f;
            rowSwatch[i] = MakeImage("RowSwatch_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(42f, y), new Vector2(13f, 13f), DmgColor(StOk));
            rowSwatch[i].sprite = round;
            rowSwatch[i].type = Image.Type.Sliced;
            rowText[i] = MakeText("RowText_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(66f, y + 4f), new Vector2(330f, 22f), 19, TextAnchor.MiddleLeft, Color.white);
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

    void AddBlockLabel(Transform parent, string label, int size)
    {
        GameObject go = new GameObject("Label", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Text txt = go.AddComponent<Text>();
        txt.font = ArenaUI.Heavy;
        txt.fontSize = size;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(1f, 1f, 1f, 0.92f);
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.text = label;
    }

    static Color DmgColor(int state)
    {
        switch (state)
        {
            case StMild: return new Color(1f, 0.82f, 0.15f, 0.92f);
            case StSerious: return new Color(0.95f, 0.2f, 0.12f, 0.94f);
            case StGone: return new Color(0.1f, 0.1f, 0.13f, 0.65f);
            default: return new Color(0.72f, 0.82f, 0.9f, 0.42f);
        }
    }

    static string StateWord(int state)
    {
        switch (state)
        {
            case StMild: return "MILD DAMAGE";
            case StSerious: return "SERIOUS DAMAGE";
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

        for (int i = 0; i < panelImgs.Length; i++)
        {
            bool on = playerVisual == null || playerVisual.HasPanel(PanelNames[i]);
            int st;
            if (!on) st = StGone;
            else if (hp < 0.5f || attached <= total - 2) st = StSerious;
            else if (hp < 0.82f || attached < total) st = StMild;
            else st = StOk;
            if (panelImgs[i] != null) panelImgs[i].color = DmgColor(st);
        }

        // Wheels.
        int wheelWorst = StOk;
        for (int i = 0; i < wheelImgs.Length; i++)
        {
            bool on = playerVisual == null || playerVisual.HasWheel(WheelNames[i]);
            float f = playerHealth.WheelFraction(WheelNames[i]);
            int st;
            if (!on) st = StGone;
            else if (f < 0.35f) st = StSerious;
            else if (f < 0.7f) st = StMild;
            else st = StOk;
            if (st > wheelWorst) wheelWorst = st;
            if (wheelImgs[i] != null) wheelImgs[i].color = DmgColor(st);
        }

        // Motor (engine).
        int motorState;
        if (playerHealth.EngineRipped) motorState = StGone;
        else if (playerHealth.EngineDamaged || playerHealth.EngineFraction < 0.45f) motorState = StSerious;
        else if (playerHealth.EngineFraction < 0.75f) motorState = StMild;
        else motorState = StOk;
        if (engineImg != null) engineImg.color = DmgColor(motorState);

        // Battery.
        int battState;
        if (playerHealth.BatteryLost) battState = StGone;
        else if (playerHealth.BatteryFraction < 0.35f) battState = StSerious;
        else if (playerHealth.BatteryFraction < 0.7f) battState = StMild;
        else battState = StOk;
        if (batteryImg != null) batteryImg.color = DmgColor(battState);

        // Circuit board.
        int boardState;
        if (playerHealth.MotherboardRipped) boardState = StGone;
        else if (playerHealth.MotherboardDamaged || playerHealth.MotherboardFraction < 0.45f) boardState = StSerious;
        else if (playerHealth.MotherboardFraction < 0.8f) boardState = StMild;
        else boardState = StOk;
        if (boardImg != null) boardImg.color = DmgColor(boardState);

        int[] states = { armourState, wheelWorst, motorState, battState, boardState };
        for (int i = 0; i < states.Length; i++)
        {
            if (rowSwatch != null && rowSwatch[i] != null) rowSwatch[i].color = SwatchColor(states[i]);
            if (rowText != null && rowText[i] != null)
            {
                rowText[i].text = RowNames[i] + "     " + StateWord(states[i]);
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
            b.plate.color = gone ? ArenaUI.DarkSteel : ArenaUI.Steel;
        }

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

    Image MakeBlock(string name, Transform parent, Vector2 pos, Vector2 size, Color color, Sprite sprite)
    {
        Image img = MakeImage(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size, color);
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
        }
        return img;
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

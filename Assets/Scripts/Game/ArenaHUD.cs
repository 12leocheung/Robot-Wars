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
    private RobotDiagram diagram;
    private Text[] tags;
    private static readonly string[] TagParts = { "Motherboard", "Battery", "Engine" };
    private Image[] rowSwatch;
    private Text[] rowText;
    private static readonly string[] PanelNames = { "Panel_SideL", "Panel_SideR", "Panel_Rear", "Panel_TopL", "Panel_TopR" };
    private static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_ML", "Wheel_MR", "Wheel_RL", "Wheel_RR" };
    private readonly List<string> wheelsFitted = new List<string>();
    private static readonly string[] RowNames = { "ARMOUR", "WEAPON", "WHEELS", "MOTOR", "BATTERY", "BOARD" };
    private const int StOk = 0, StMild = 1, StSerious = 2, StGone = 3;

    static readonly Vector2 TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f), Mid = new Vector2(0.5f, 0.5f);

    public void Init(ArenaGame owner, ArenaGame.Fighter player, List<ArenaGame.Fighter> fighters)
    {
        game = owner;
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

        BuildDamageDiagram(root, player.go.transform);
    }

    private Canvas canvas;

    public void SetVisible(bool on) { canvas.enabled = on; }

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

    void BuildDamageDiagram(Transform root, Transform robot)
    {
        Sprite round = MakeRoundedSprite(10, 0);

        Image panelBg = ArenaUI.Pic("DamagePanel", root, TopLeft, TopLeft, new Vector2(24f, -152f), new Vector2(420f, 784f), ArenaUI.Plate, new Color(0.24f, 0.25f, 0.27f, 0.93f));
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
        for (int i = 0; i < RowNames.Length; i++)
        {
            float y = -582f - i * 28f;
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
        bool tracked = playerHealth.config.tracked;
        for (int i = 0; i < wheelsFitted.Count; i++)
        {
            string wheel = wheelsFitted[i];
            float f = playerHealth.WheelFraction(wheel);
            bool on = playerVisual.HasWheel(wheel) && !(tracked && f <= 0f);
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
        for (int i = 0; i < states.Length; i++)
        {
            if (rowSwatch != null && rowSwatch[i] != null) rowSwatch[i].color = SwatchColor(states[i]);
            if (rowText != null && rowText[i] != null)
            {
                string word = StateWord(states[i]);
                if (i == 1) word = playerHealth.WeaponLost ? "DESTROYED" : Mathf.CeilToInt(playerHealth.WeaponFraction * 100f) + "%  " + (states[i] == StOk && hp <= RobotHealth.WeaponExposedAt ? "EXPOSED" : word);
                else if (i == 2 && wheelWorst == StOk && wheelsFitted.Exists(w => playerVisual.GuardFor(w) == null)) word = "GUARD LOST";
                else if (i == 2 && tracked && wheelWorst == StGone) word = "TRACK THROWN";
                rowText[i].text = RowNames[i] + "     " + word;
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

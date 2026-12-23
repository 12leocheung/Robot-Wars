using UnityEngine;
using UnityEngine.UI;

/// <summary>Health bars, robot names, round banner and the hold-X damage diagram, built in code.</summary>
public class ArenaHUD : MonoBehaviour
{
    private RobotHealth playerHealth, enemyHealth;
    private RobotDamageVisual playerVisual;
    private Image playerFill, enemyFill;
    private Text playerName, enemyName, playerWeapon, enemyWeapon, banner, hint;
    private Sprite white;
    private Font font;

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

    public void Init(RobotHealth player, RobotHealth enemy, RobotConfig pCfg, RobotConfig eCfg)
    {
        playerHealth = player;
        enemyHealth = enemy;
        if (player != null) playerVisual = player.GetComponent<RobotDamageVisual>();
        Build(pCfg, eCfg);
    }

    public void SetBanner(string text, Color color)
    {
        if (banner == null) return;
        banner.text = text;
        banner.color = color;
    }

    public void ClearBanner()
    {
        if (banner != null) banner.text = "";
    }

    void Build(RobotConfig pCfg, RobotConfig eCfg)
    {
        white = MakeWhiteSprite();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 20);

        GameObject canvasGo = new GameObject("HUD Canvas");
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        Transform root = canvasGo.transform;

        // ---- Player panel (top left) ----
        MakeImage("PlayerPanelBg", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -24f), new Vector2(650f, 108f), new Color(0.03f, 0.03f, 0.04f, 0.72f));
        playerName = MakeText("PlayerName", root, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(48f, -32f), new Vector2(620f, 34f), 26, TextAnchor.MiddleLeft, Color.white);
        playerName.fontStyle = FontStyle.Bold;
        playerName.text = pCfg != null ? pCfg.robotName.ToUpperInvariant() : "PLAYER";
        Image pBg = MakeImage("PlayerBarBg", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -68f), new Vector2(600f, 26f), new Color(0.12f, 0.12f, 0.13f, 0.95f));
        playerFill = MakeImage("PlayerBarFill", pBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, -4f), new Color(0.25f, 0.85f, 0.35f, 1f));
        playerFill.type = Image.Type.Filled;
        playerFill.fillMethod = Image.FillMethod.Horizontal;
        playerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        playerWeapon = MakeText("PlayerWeapon", root, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(48f, -96f), new Vector2(620f, 26f), 18, TextAnchor.MiddleLeft, new Color(0.9f, 0.85f, 0.7f, 1f));
        playerWeapon.text = "WEAPON: " + (pCfg != null ? pCfg.weaponName.ToUpperInvariant() : "") + "   [E / A]";

        // ---- Enemy panel (top right) ----
        MakeImage("EnemyPanelBg", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -24f), new Vector2(650f, 108f), new Color(0.03f, 0.03f, 0.04f, 0.72f));
        enemyName = MakeText("EnemyName", root, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -32f), new Vector2(620f, 34f), 26, TextAnchor.MiddleRight, Color.white);
        enemyName.fontStyle = FontStyle.Bold;
        enemyName.text = eCfg != null ? eCfg.robotName.ToUpperInvariant() : "ENEMY";
        Image eBg = MakeImage("EnemyBarBg", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -68f), new Vector2(600f, 26f), new Color(0.12f, 0.12f, 0.13f, 0.95f));
        enemyFill = MakeImage("EnemyBarFill", eBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, -4f), new Color(0.25f, 0.85f, 0.35f, 1f));
        enemyFill.type = Image.Type.Filled;
        enemyFill.fillMethod = Image.FillMethod.Horizontal;
        enemyFill.fillOrigin = (int)Image.OriginHorizontal.Right;
        enemyWeapon = MakeText("EnemyWeapon", root, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -96f), new Vector2(620f, 26f), 18, TextAnchor.MiddleRight, new Color(0.9f, 0.85f, 0.7f, 1f));
        enemyWeapon.text = "WEAPON: " + (eCfg != null ? eCfg.weaponName.ToUpperInvariant() : "");

        // ---- Banner ----
        banner = MakeText("Banner", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 130f), new Vector2(1500f, 150f), 84, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.2f, 1f));
        banner.fontStyle = FontStyle.Bold;
        banner.text = "";

        // ---- Hint ----
        hint = MakeText("Hint", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(1600f, 40f), 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.8f));
        hint.text = "WASD / Left Stick: Drive & Steer      E / Space / A: Weapon      Tab / X: Toggle Damage Diagram      R: New Fight";

        // ---- Damage diagram (hidden until X / Tab is held) ----
        BuildDamageDiagram(root, pCfg);

        // ---- Enemy panel text etc. ----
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

        Image panelBg = MakeImage("DamagePanel", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -142f), new Vector2(420f, 800f), new Color(0.03f, 0.03f, 0.04f, 0.78f));
        panelBg.sprite = round;
        panelBg.type = Image.Type.Sliced;
        damagePanel = panelBg.gameObject;
        Transform panel = panelBg.transform;

        Text title = MakeText("DamageTitle", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(18f, -8f), new Vector2(300f, 26f), 18, TextAnchor.MiddleLeft, Color.white);
        title.fontStyle = FontStyle.Bold;
        title.text = "DAMAGE REPORT";
        Text hold = MakeText("DamageHold", panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -10f), new Vector2(150f, 22f), 13, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.55f));
        hold.text = "[X] TOGGLE";

        // Legend swatches.
        MakeLegendItem(panel, "MILD", new Vector2(18f, -38f), new Color(1f, 0.82f, 0.15f, 1f), round);
        MakeLegendItem(panel, "SERIOUS", new Vector2(100f, -38f), new Color(0.95f, 0.2f, 0.12f, 1f), round);
        MakeLegendItem(panel, "TORN OFF", new Vector2(206f, -38f), new Color(0.2f, 0.2f, 0.24f, 1f), round);

        // Diagram container, top-down view: robot nose points up.
        GameObject dgo = new GameObject("RobotDiagram", typeof(RectTransform));
        dgo.transform.SetParent(panel, false);
        RectTransform drt = dgo.GetComponent<RectTransform>();
        drt.anchorMin = new Vector2(0.5f, 1f);
        drt.anchorMax = new Vector2(0.5f, 1f);
        drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, -60f);
        drt.sizeDelta = new Vector2(400f, 540f);
        Transform d = dgo.transform;
        float s = 140f;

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
            float y = -608f - i * 27f;
            rowSwatch[i] = MakeImage("RowSwatch_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, y), new Vector2(13f, 13f), DmgColor(StOk));
            rowSwatch[i].sprite = round;
            rowSwatch[i].type = Image.Type.Sliced;
            rowText[i] = MakeText("RowText_" + RowNames[i], panel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(44f, y + 2f), new Vector2(360f, 22f), 15, TextAnchor.MiddleLeft, Color.white);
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
        txt.font = font;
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
        if (playerHealth != null && playerFill != null)
        {
            float f = playerHealth.HealthFraction;
            playerFill.fillAmount = f;
            playerFill.color = Color.Lerp(new Color(0.95f, 0.2f, 0.12f, 1f), new Color(0.25f, 0.85f, 0.35f, 1f), f);
            if (playerName != null)
                playerName.text = (playerHealth.config != null ? playerHealth.config.robotName.ToUpperInvariant() : "PLAYER") + (playerHealth.IsBurning ? "   - BURNING!" : "");
        }
        if (enemyHealth != null && enemyFill != null)
        {
            float f = enemyHealth.HealthFraction;
            enemyFill.fillAmount = f;
            enemyFill.color = Color.Lerp(new Color(0.95f, 0.2f, 0.12f, 1f), new Color(0.25f, 0.85f, 0.35f, 1f), f);
            if (enemyName != null)
                enemyName.text = (enemyHealth.config != null ? enemyHealth.config.robotName.ToUpperInvariant() : "ENEMY") + (enemyHealth.IsBurning ? "   - BURNING!" : "");
        }

        if (damagePanel != null)
        {
            if (RWInput.DamageViewTogglePressed) damageShown = !damageShown;
            if (damagePanel.activeSelf != damageShown) damagePanel.SetActive(damageShown);
            if (damageShown) RefreshDamage();
        }
    }

    Sprite MakeWhiteSprite()
    {
        Texture2D t = new Texture2D(4, 4);
        Color[] px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        t.SetPixels(px);
        t.Apply();
        return Sprite.Create(t, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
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
        img.sprite = white;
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
        txt.font = font;
        txt.fontSize = fontSize;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>Shared look of the menus and the HUD: riveted steel plates, hazard stripes, stencil lettering and lamp gauges, all drawn in code.</summary>
public static class ArenaUI
{
    public static readonly Color Steel = new Color(0.30f, 0.315f, 0.34f), DarkSteel = new Color(0.13f, 0.135f, 0.15f);
    public static readonly Color Amber = new Color(1f, 0.70f, 0.10f), Red = new Color(0.93f, 0.16f, 0.09f), Green = new Color(0.36f, 0.85f, 0.28f), Bone = new Color(0.93f, 0.91f, 0.85f), Dim = new Color(0.62f, 0.62f, 0.62f);

    static Sprite plate, slot, lamp, hazard;
    static Font heavy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { plate = slot = lamp = hazard = null; heavy = null; }

    /// <summary>Heavy condensed lettering like the numbers on the robots.</summary>
    public static Font Heavy
    {
        get
        {
            if (heavy == null) heavy = Font.CreateDynamicFontFromOSFont(new[] { "Impact", "Haettenschweiler", "Arial Black", "Arial" }, 40);
            return heavy;
        }
    }

    // ---------- procedural sprites ----------
    static Sprite Make(int w, int h, float border, TextureWrapMode wrap, System.Func<int, int, Color> paint)
    {
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = wrap, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = paint(x, y);
        t.SetPixels(px);
        t.Apply();
        Sprite s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
        s.hideFlags = HideFlags.DontSave;
        return s;
    }

    static Color Grey(float v, float a) { return new Color(v, v, v, a); }

    /// <summary>Distance inside a rectangle with cut-off corners.</summary>
    static float Inside(float x, float y, float size, float cut)
    {
        float dx = Mathf.Min(x, size - x), dy = Mathf.Min(y, size - y);
        return Mathf.Min(Mathf.Min(dx, dy), (dx + dy - cut) * 0.7071f);
    }

    /// <summary>Steel plate with chamfered corners, a bevelled rim and a rivet in each corner.</summary>
    public static Sprite Plate
    {
        get
        {
            if (plate != null) return plate;
            const int n = 96;
            return plate = Make(n, n, 34f, TextureWrapMode.Clamp, (x, y) =>
            {
                float d = Inside(x + 0.5f, y + 0.5f, n, 13f);
                float a = Mathf.Clamp01(d);
                float v = 0.80f + 0.05f * Mathf.PerlinNoise(x * 0.9f, y * 0.06f);
                if (d < 4f) v = y > n / 2 ? 1f : 0.42f;                      // lit from above
                else if (d < 5.5f) v = 0.35f;
                float rx = Mathf.Min(x + 0.5f, n - x - 0.5f) - 17f, ry = Mathf.Min(y + 0.5f, n - y - 0.5f) - 17f, r = Mathf.Sqrt(rx * rx + ry * ry);
                float up = y > n / 2 ? -ry : ry;
                if (r < 5f) v = 0.72f + up * 0.06f;
                else if (r < 6.5f) v = 0.3f;
                return Grey(v, a);
            });
        }
    }

    /// <summary>Recessed slot that holds gauges and read-outs.</summary>
    public static Sprite Slot
    {
        get
        {
            if (slot != null) return slot;
            const int n = 32;
            return slot = Make(n, n, 10f, TextureWrapMode.Clamp, (x, y) =>
            {
                float d = Inside(x + 0.5f, y + 0.5f, n, 6f);
                return Grey(d < 2f ? (y > n / 2 ? 0.25f : 1f) : 0.55f, Mathf.Clamp01(d));
            });
        }
    }

    /// <summary>One lamp of a gauge: a slanted glass block with a highlight.</summary>
    public static Sprite Lamp
    {
        get
        {
            if (lamp != null) return lamp;
            return lamp = Make(32, 32, 0f, TextureWrapMode.Clamp, (x, y) =>
            {
                float sx = x - y * 0.22f;
                float a = Mathf.Clamp01(sx - 0.5f) * Mathf.Clamp01(24.5f - sx) * Mathf.Clamp01(y) * Mathf.Clamp01(31f - y);
                return Grey(y > 20 ? 1f : 0.74f + 0.1f * (y / 20f), a);
            });
        }
    }

    public static Sprite HazardStripe
    {
        get
        {
            if (hazard != null) return hazard;
            return hazard = Make(48, 48, 0f, TextureWrapMode.Repeat, (x, y) =>
            {
                float s = Mathf.Repeat(x + y, 48f);
                float e = Mathf.Clamp01(Mathf.Min(s, 24f - s) + 0.5f);
                float worn = Mathf.PerlinNoise(x * 0.21f + 7f, y * 0.21f) > 0.76f ? 0.72f : 1f;
                return Color.Lerp(new Color(0.045f, 0.045f, 0.05f), new Color(0.98f, 0.68f, 0.06f) * worn, s < 24f ? e : 0f) + new Color(0f, 0f, 0f, 1f);
            });
        }
    }

    // ---------- building blocks ----------
    public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        RectTransform rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static Image Pic(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Sprite sprite, Color color)
    {
        Image img = Rect(name, parent, anchor, pivot, pos, size).gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        if (sprite != null && sprite.border.sqrMagnitude > 0f) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.6f; }
        if (sprite != null && sprite == hazard) { img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 2f; }
        return img;
    }

    public static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, Color color, string text)
    {
        Text t = Rect(name, parent, anchor, pivot, pos, size).gameObject.AddComponent<Text>();
        t.font = Heavy;
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        Shadow s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.85f);
        s.effectDistance = new Vector2(1.5f, -2f);
        return t;
    }

    public static Canvas MakeCanvas(string name, Transform parent, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        Canvas c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        CanvasScaler s = go.AddComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920f, 1080f);
        s.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        return c;
    }

    /// <summary>Menus need an event system for mouse, keyboard and gamepad.</summary>
    public static void EnsureEvents(Transform parent)
    {
        if (EventSystem.current != null) return;
        GameObject go = new GameObject("EventSystem");
        go.transform.SetParent(parent, false);
        go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
    }

    public static Color HealthColor(float f)
    {
        return f > 0.5f ? Color.Lerp(Amber, Green, (f - 0.5f) * 2.5f) : Color.Lerp(Red, Amber, (f - 0.12f) * 3f);
    }

    public static string ConditionWord(float f, bool dead)
    {
        if (dead) return "KNOCKED OUT";
        return f > 0.85f ? "BATTLE READY" : (f > 0.6f ? "SCARRED" : (f > 0.35f ? "BADLY DAMAGED" : (f > 0.15f ? "CRITICAL" : "NEARLY SCRAP")));
    }
}

/// <summary>Row of lamps that shows a robot's condition. Lamps flash white as they are knocked out.</summary>
public class LampGauge : MonoBehaviour
{
    private Image[] lamps;
    private float[] flash;
    private float shown = 1f;
    private bool mirrored;

    public static LampGauge Make(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int count, bool mirrored)
    {
        Image back = ArenaUI.Pic("Gauge", parent, anchor, pivot, pos, size, ArenaUI.Slot, new Color(0.10f, 0.10f, 0.115f));
        LampGauge g = back.gameObject.AddComponent<LampGauge>();
        g.lamps = new Image[count];
        g.flash = new float[count];
        g.mirrored = mirrored;
        float w = (size.x - 14f) / count;
        for (int i = 0; i < count; i++)
        {
            float x = 7f + w * (mirrored ? count - 1 - i : i) + w * 0.5f;
            g.lamps[i] = ArenaUI.Pic("Lamp", back.transform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(w * 1.12f, size.y - 11f), ArenaUI.Lamp, Color.white);
            if (mirrored) g.lamps[i].rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        }
        return g;
    }

    public void Set(float f)
    {
        if (lamps == null) return;
        int n = lamps.Length, on = Mathf.CeilToInt(f * n - 0.001f), was = Mathf.CeilToInt(shown * n - 0.001f);
        for (int i = on; i < was; i++) if (i >= 0) flash[i] = 1f;
        shown = f;
        Color lit = ArenaUI.HealthColor(f);
        if (f < 0.25f) lit *= 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 9f);
        lit.a = 1f;
        for (int i = 0; i < n; i++)
        {
            flash[i] = Mathf.MoveTowards(flash[i], 0f, Time.unscaledDeltaTime * 1.6f);
            lamps[i].color = i < on ? lit : Color.Lerp(new Color(0.17f, 0.17f, 0.18f), Color.white, flash[i]);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws smooth-edged shapes straight into a UI mesh.</summary>
static class Draw
{
    static readonly Vector2[] q = new Vector2[4];

    /// <summary>A convex shape shaded from bottom to top, with a one pixel soft edge.</summary>
    public static void Poly(VertexHelper vh, Vector2[] p, int n, Color low, Color high, float soft = 1f)
    {
        float y0 = p[0].y, y1 = p[0].y, area = 0f;
        for (int i = 0; i < n; i++)
        {
            y0 = Mathf.Min(y0, p[i].y); y1 = Mathf.Max(y1, p[i].y);
            Vector2 b = p[(i + 1) % n];
            area += p[i].x * b.y - b.x * p[i].y;
        }
        float turn = area > 0f ? 1f : -1f;
        int at = vh.currentVertCount;
        for (int i = 0; i < n; i++)
        {
            Vector2 e = (p[i] - p[(i + n - 1) % n]).normalized, f = (p[(i + 1) % n] - p[i]).normalized;
            Vector2 a = new Vector2(e.y, -e.x) * turn, b = new Vector2(f.y, -f.x) * turn, o = (a + b) / Mathf.Max(0.35f, 1f + Vector2.Dot(a, b));
            Color c = Color.Lerp(low, high, y1 > y0 ? (p[i].y - y0) / (y1 - y0) : 0f);
            vh.AddVert(p[i] - o * soft * 0.5f, c, Vector2.zero);
            c.a = 0f;
            vh.AddVert(p[i] + o * soft * 0.5f, c, Vector2.zero);
        }
        for (int i = 1; i < n - 1; i++) vh.AddTriangle(at, at + i * 2, at + i * 2 + 2);
        for (int i = 0; i < n; i++)
        {
            int a = at + i * 2, b = at + (i + 1) % n * 2;
            vh.AddTriangle(a, a + 1, b + 1);
            vh.AddTriangle(a, b + 1, b);
        }
    }

    public static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color low, Color high)
    {
        q[0] = a; q[1] = b; q[2] = c; q[3] = d;
        Poly(vh, q, 4, low, high);
    }

    public static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color c)
    {
        Vector2 d = b - a;
        if (d.sqrMagnitude < 0.01f) return;
        Vector2 s = new Vector2(-d.y, d.x).normalized * width * 0.5f;
        Quad(vh, a - s, b - s, b + s, a + s, c, c);
    }

    static readonly Vector2[] round = new Vector2[40];
    public static void Disc(VertexHelper vh, Vector2 at, float r, Color low, Color high, int sides = 40, float turn = 0f)
    {
        for (int i = 0; i < sides; i++)
        {
            float a = turn + i * Mathf.PI * 2f / sides;
            round[i] = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        Poly(vh, round, sides, low, high);
    }

    static readonly Vector2[] cut = new Vector2[8];
    /// <summary>Box with cut-off corners.</summary>
    public static void Plate(VertexHelper vh, float x0, float y0, float x1, float y1, float c, Color low, Color high)
    {
        cut[0] = new Vector2(x0 + c, y0); cut[1] = new Vector2(x1 - c, y0); cut[2] = new Vector2(x1, y0 + c); cut[3] = new Vector2(x1, y1 - c);
        cut[4] = new Vector2(x1 - c, y1); cut[5] = new Vector2(x0 + c, y1); cut[6] = new Vector2(x0, y1 - c); cut[7] = new Vector2(x0, y0 + c);
        Poly(vh, cut, 8, low, high);
    }

    public static Color Grey(float v, float a = 1f) { return new Color(v, v, v, a); }
}

/// <summary>An armoured gauge: bolted end caps, a steel rim with quarter marks and a trough of glass cells. What has just been
/// lost stays white-hot for a moment, and warning stripes show in the empty part when little is left.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public class ArenaGauge : MaskableGraphic
{
    private int cells = 10;
    private bool mirrored, small, plain;
    private Color tint;
    private float value = 1f, trail = 1f, hold, flash;

    public static ArenaGauge Make(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int cells, bool mirrored = false)
    {
        ArenaGauge g = ArenaUI.Rect("Gauge", parent, anchor, pivot, pos, size).gameObject.AddComponent<ArenaGauge>();
        g.cells = cells;
        g.mirrored = mirrored;
        g.small = size.y < 22f;
        g.raycastTarget = false;
        return g;
    }

    /// <summary>A steady bar in one colour, for comparing figures.</summary>
    public ArenaGauge Fixed(float f, Color c)
    {
        plain = true; tint = c; value = trail = Mathf.Clamp01(f);
        SetVerticesDirty();
        return this;
    }

    public void Set(float f)
    {
        f = Mathf.Clamp01(f);
        if (Mathf.Abs(f - value) > 0.0005f)
        {
            if (f < value - 0.004f) { hold = 0.45f; flash = 1f; }
            value = f;
            if (trail < value) trail = value;
            SetVerticesDirty();
        }
    }

    void Update()
    {
        if (plain) return;
        float dt = Time.unscaledDeltaTime;
        if (flash > 0f) { flash = Mathf.MoveTowards(flash, 0f, dt * 3f); SetVerticesDirty(); }
        if (hold > 0f) hold -= dt;
        else if (trail > value) { trail = Mathf.MoveTowards(trail, value, dt * 0.55f); SetVerticesDirty(); }
        if (value > 0f && value < 0.25f) SetVerticesDirty(); // the warning pulses
    }

    Vector2 At(float x, float y)
    {
        Rect r = rectTransform.rect;
        return new Vector2(mirrored ? r.xMax - x : r.xMin + x, r.yMin + y);
    }

    void Cell(VertexHelper vh, float a, float b, float y0, float y1, float slant, Color low, Color high)
    {
        float h = y1 - y0;
        Draw.Quad(vh, At(a, y0), At(b, y0), At(b + slant, y0 + h), At(a + slant, y0 + h), low, high);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float w = r.width, h = r.height, rim = small ? 2f : 4f, cap = small ? 5f : h * 0.62f, cut = small ? 3f : 6f;
        // Steel body with a lit upper edge, then the recessed trough.
        Draw.Plate(vh, r.xMin, r.yMin, r.xMax, r.yMax, cut, Draw.Grey(0.10f), Draw.Grey(0.62f));
        Draw.Plate(vh, r.xMin + 1.5f, r.yMin + 1.5f, r.xMax - 1.5f, r.yMax - 1.5f, cut, Draw.Grey(0.30f), Draw.Grey(0.40f));
        Vector2 a0 = At(cap, rim), a1 = At(w - cap, h - rim);
        Draw.Quad(vh, a0, new Vector2(a1.x, a0.y), a1, new Vector2(a0.x, a1.y), Draw.Grey(0.085f), Draw.Grey(0.025f));
        if (!small)
            for (int s = 0; s < 2; s++)
            {
                Vector2 c = At(s == 0 ? cap * 0.5f : w - cap * 0.5f, h * 0.5f);
                Draw.Disc(vh, c, h * 0.19f, Draw.Grey(0.08f), Draw.Grey(0.14f), 16);
                Draw.Disc(vh, c + Vector2.up * 0.5f, h * 0.15f, Draw.Grey(0.34f), Draw.Grey(0.74f), 6, 0.35f);
            }

        float y0 = rim + 1.5f, y1 = h - rim - 1.5f, slant = (y1 - y0) * 0.32f, x0 = cap + 2f, len = w - cap * 2f - 4f - slant, step = len / cells, gap = small ? 1.5f : 2.5f;
        Color lit = plain ? tint : ArenaUI.HealthColor(value);
        bool critical = !plain && value > 0f && value < 0.25f;
        float beat = critical ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f) : 0f;
        lit = Color.Lerp(lit, Color.white, flash * 0.35f + beat * 0.15f);
        lit.a = 1f;
        for (int i = 0; i < cells; i++)
        {
            float a = x0 + i * step, b = a + step - gap, from = (float)i / cells, part = Mathf.Clamp01((value - from) * cells), old = Mathf.Clamp01((trail - from) * cells);
            Color dead = critical && i % 2 == 0 ? Color.Lerp(new Color(0.16f, 0.10f, 0.02f), new Color(0.55f, 0.30f, 0.03f), beat) : Draw.Grey(0.135f);
            Cell(vh, a, b, y0, y1, slant, dead * new Color(0.7f, 0.7f, 0.7f, 1f), dead);
            if (old > part + 0.01f)
            {
                float k = Mathf.Clamp01(hold / 0.45f);
                Color hot = Color.Lerp(new Color(0.85f, 0.22f, 0.05f), new Color(1f, 0.95f, 0.85f), k);
                Cell(vh, Mathf.Lerp(a, b, part), Mathf.Lerp(a, b, old), y0, y1, slant, hot * new Color(0.75f, 0.6f, 0.5f, 1f), hot);
            }
            if (part <= 0.02f) continue;
            float e = Mathf.Lerp(a, b, part);
            Cell(vh, a, e, y0, y1, slant, lit * new Color(0.42f, 0.42f, 0.42f, 1f), lit);
            // Light on the glass.
            float m = Mathf.Lerp(y0, y1, 0.62f), sm = slant * 0.62f;
            Draw.Quad(vh, At(a + sm + 1f, m), At(e + sm - 1f, m), At(e + slant - 1.5f, y1 - 1f), At(a + slant + 0.5f, y1 - 1f), new Color(1f, 1f, 1f, 0.10f), new Color(1f, 1f, 1f, 0.42f));
        }
        if (small) return;
        // Quarter marks stamped into the rim.
        for (int i = 1; i < 4; i++)
        {
            float x = x0 + len * i * 0.25f - gap * 0.5f;
            Draw.Line(vh, At(x, 0.5f), At(x + 1f, rim + 1f), 2.4f, i == 1 ? ArenaUI.Red : ArenaUI.Bone);
            Draw.Line(vh, At(x + slant, h - rim - 1f), At(x + slant + 1f, h - 0.5f), 2.4f, i == 1 ? ArenaUI.Red : ArenaUI.Bone);
        }
    }
}

/// <summary>Round workshop dial with a needle, a glowing arc and a red zone.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public class ArenaDial : MaskableGraphic
{
    public Text figure;
    private float value, needle, shownNeedle = -1f;
    private bool redZone;
    const float From = 220f, Sweep = 260f;

    public static ArenaDial Make(Transform parent, Vector2 anchor, Vector2 pos, float size, string caption, bool redZone)
    {
        Vector2 mid = new Vector2(0.5f, 0.5f);
        ArenaDial d = ArenaUI.Rect("Dial_" + caption, parent, anchor, mid, pos, Vector2.one * size).gameObject.AddComponent<ArenaDial>();
        d.raycastTarget = false;
        d.redZone = redZone;
        d.figure = ArenaUI.Label("Figure", d.transform, mid, mid, new Vector2(0f, -size * 0.25f), new Vector2(size, 30f), 19, TextAnchor.MiddleCenter, ArenaUI.Bone, "");
        ArenaUI.Label("Caption", d.transform, mid, mid, new Vector2(0f, -size * 0.385f), new Vector2(size, 20f), 13, TextAnchor.MiddleCenter, ArenaUI.Dim, caption);
        return d;
    }

    public void Set(float f, string text) { value = Mathf.Clamp01(f); if (figure.text != text) figure.text = text; }

    void Update()
    {
        needle = Mathf.Lerp(needle, value, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        if (Mathf.Abs(needle - shownNeedle) > 0.002f) { shownNeedle = needle; SetVerticesDirty(); }
    }

    static Vector2 Dir(float share) { float a = (From - Sweep * share) * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Vector2 c = rectTransform.rect.center;
        float R = rectTransform.rect.width * 0.5f;
        Draw.Disc(vh, c, R, Draw.Grey(0.12f), Draw.Grey(0.70f));
        Draw.Disc(vh, c, R * 0.95f, Draw.Grey(0.42f), Draw.Grey(0.26f));
        Draw.Disc(vh, c, R * 0.885f, Draw.Grey(0.075f), Draw.Grey(0.03f));
        const int n = 40;
        for (int i = 0; i < n; i++)
        {
            float a = (i + 0.08f) / n, b = (i + 0.92f) / n;
            bool red = redZone && a > 0.86f, on = a < needle;
            Color k = red ? ArenaUI.Red : ArenaUI.Amber;
            k = on ? k : new Color(k.r * 0.22f, k.g * 0.22f, k.b * 0.22f, 1f);
            Vector2 d = Dir(a), e = Dir(b);
            Draw.Quad(vh, c + d * R * 0.76f, c + e * R * 0.76f, c + e * R * 0.84f, c + d * R * 0.84f, k, k);
        }
        for (int i = 0; i <= 10; i++)
        {
            Vector2 d = Dir(i / 10f);
            bool big = i % 5 == 0;
            Draw.Line(vh, c + d * R * (big ? 0.56f : 0.64f), c + d * R * 0.72f, big ? 3f : 1.8f, redZone && i > 8 ? ArenaUI.Red : ArenaUI.Bone);
        }
        Vector2 at = Dir(needle), side = new Vector2(-at.y, at.x);
        Draw.Quad(vh, c - at * R * 0.16f - side * 4f, c - at * R * 0.16f + side * 4f, c + at * R * 0.74f + side * 0.8f, c + at * R * 0.74f - side * 0.8f, ArenaUI.Red, new Color(1f, 0.42f, 0.25f));
        Draw.Disc(vh, c, R * 0.12f, Draw.Grey(0.16f), Draw.Grey(0.6f), 24);
        Draw.Disc(vh, c, R * 0.065f, Draw.Grey(0.5f), Draw.Grey(0.22f), 6);
    }
}

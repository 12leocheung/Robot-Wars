#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Generates the tileable surface textures and creates WornMetal and particle materials.</summary>
public static class SurfaceLibrary
{
    const string Dir = "Assets/Textures";
    public const string MatDir = "Assets/Materials";
    static Texture2D surf, surfN, rough, roughN;

    // ---------- tileable noise ----------
    static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 974634777);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
        }
    }
    static float Noise(float u, float w, int f, int s)
    {
        float x = u * f, y = w * f;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float tx = x - x0, ty = y - y0;
        tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
        int X(int i) { return ((i % f) + f) % f; }
        return Mathf.Lerp(Mathf.Lerp(Hash(X(x0), X(y0), s), Hash(X(x0 + 1), X(y0), s), tx),
                          Mathf.Lerp(Hash(X(x0), X(y0 + 1), s), Hash(X(x0 + 1), X(y0 + 1), s), tx), ty);
    }
    static float Fbm(float u, float w, int f, int oct, int s)
    {
        float a = 0.5f, r = 0f, t = 0f;
        for (int i = 0; i < oct; i++) { r += Noise(u, w, f, s + i) * a; t += a; a *= 0.55f; f *= 2; }
        return r / t;
    }

    static Texture2D Save(string name, Color[] px, int size, bool normal, bool srgb)
    {
        string path = Dir + "/" + name + ".png";
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.SetPixels(px); t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = srgb && !normal;
        ti.alphaIsTransparency = srgb;
        ti.wrapMode = srgb ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        ti.anisoLevel = 8;
        ti.mipmapEnabled = true;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Color[] ToNormal(float[] h, int size, float strength)
    {
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = h[y * size + (x + 1) % size] - h[y * size + (x + size - 1) % size];
                float dy = h[((y + 1) % size) * size + x] - h[((y + size - 1) % size) * size + x];
                Vector3 nr = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                px[y * size + x] = new Color(nr.x * 0.5f + 0.5f, nr.y * 0.5f + 0.5f, nr.z * 0.5f + 0.5f, 1f);
            }
        return px;
    }

    static float[] Scratches(int size, int count, int s)
    {
        float[] a = new float[size * size];
        System.Random r = new System.Random(s);
        for (int i = 0; i < count; i++)
        {
            float x = (float)r.NextDouble() * size, y = (float)r.NextDouble() * size;
            float ang = (float)r.NextDouble() * Mathf.PI * 2f, len = Mathf.Lerp(15f, 170f, Mathf.Pow((float)r.NextDouble(), 2f));
            float bend = ((float)r.NextDouble() - 0.5f) * 0.006f, str = Mathf.Lerp(0.25f, 1f, (float)r.NextDouble());
            for (int k = 0; k < len; k++)
            {
                float fade = Mathf.Sin(Mathf.PI * k / len) * str;
                x += Mathf.Cos(ang); y += Mathf.Sin(ang); ang += bend;
                int ix = ((int)x % size + size) % size, iy = ((int)y % size + size) % size;
                a[iy * size + ix] = Mathf.Max(a[iy * size + ix], fade);
            }
        }
        return a;
    }

    public static void EnsureTextures()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "Textures");
        surf = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Surface.png");
        surfN = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Surface_N.png");
        roughN = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Rough_N.png");
        if (surf == null || surfN == null || roughN == null)
        {
            const int S = 1024;
            float[] scr = Scratches(S, 420, 7), h = new float[S * S], rg = new float[S * S];
            Color[] px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (float)x / S, w = (float)y / S;
                    int i = y * S + x;
                    float chips = Mathf.Clamp01((Fbm(u, w, 12, 5, 11) - 0.5f) * 1.9f + 0.45f);
                    float grime = Mathf.Clamp01((Fbm(u, w, 5, 6, 31) - 0.42f) * 2.6f);
                    float grain = Fbm(u, w, 128, 3, 51);
                    px[i] = new Color(chips, grime, scr[i], grain);
                    h[i] = Fbm(u, w, 9, 3, 71) * 1.2f + grain * 0.12f - scr[i] * 0.25f;
                    rg[i] = Fbm(u, w, 64, 4, 91);
                }
            surf = Save("Surface", px, S, false, false);
            surfN = Save("Surface_N", ToNormal(h, S, 3f), S, true, false);
            roughN = Save("Rough_N", ToNormal(rg, S, 5f), S, true, false);
        }
    }

    // ---------- materials ----------
    static Material Get(string path, Shader sh)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        else if (m.shader != sh) m.shader = sh;
        return m;
    }

    public class Look
    {
        public float metallic = 0f, smooth = 0.55f, edge = 0.6f, scratch = 0.35f, grime = 0.35f, bump = 0.35f, tiling = 1f, stripe = 0f, panel = 0f, emission = 0f;
        public bool rough;
        public Color bare = new Color(0.55f, 0.56f, 0.58f), stripeColor = new Color(0.02f, 0.02f, 0.02f);
    }

    public static Material Make(string name, Color c, Look k)
    {
        if (surf == null || surfN == null || roughN == null) EnsureTextures();
        Material m = Get(MatDir + "/" + name + ".mat", Shader.Find("RobotWars/WornMetal"));
        m.SetTexture("_SurfaceMap", surf);
        m.SetTexture("_BumpMap", k.rough ? roughN : surfN);
        m.SetColor("_BaseColor", c);
        m.SetColor("_BareColor", k.bare);
        m.SetColor("_StripeColor", k.stripeColor);
        m.SetColor("_EmissionColor", c * k.emission);
        m.SetFloat("_Metallic", k.metallic); m.SetFloat("_Smoothness", k.smooth);
        m.SetFloat("_EdgeWear", k.edge); m.SetFloat("_Scratches", k.scratch); m.SetFloat("_Grime", k.grime);
        m.SetFloat("_BumpScale", k.bump); m.SetFloat("_Tiling", k.tiling);
        m.SetFloat("_StripeWidth", k.stripe); m.SetFloat("_PanelSize", k.panel);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    public static Material Paint(string name, Color c) { return Make(name, c, new Look { smooth = 0.62f, edge = 0.72f, scratch = 0.5f, grime = 0.4f, bump = 0.25f }); }
    public static Material Steel(string name, float v, float smooth) { return Make(name, new Color(v, v * 1.01f, v * 1.03f), new Look { metallic = 1f, smooth = smooth, edge = 0.6f, scratch = 0.5f, grime = 0.45f, bump = 0.35f, bare = new Color(0.7f, 0.7f, 0.71f) }); }
    public static Material Rubber() { return Make("Rubber", new Color(0.022f, 0.022f, 0.024f), new Look { smooth = 0.28f, edge = 0f, scratch = 0f, grime = 0.25f, bump = 0.7f, rough = true, tiling = 3f }); }
    public static Material Plastic(string name, Color c, float smooth = 0.5f) { return Make(name, c, new Look { smooth = smooth, edge = 0f, scratch = 0f, grime = 0.2f, bump = 0.1f }); }
    public static Material Glow(string name, Color c, float e) { return Make(name, c, new Look { smooth = 0.8f, edge = 0f, scratch = 0f, grime = 0f, bump = 0f, emission = e }); }
    public static Material Hazard(string name, float width) { return Make(name, new Color(0.85f, 0.56f, 0.03f), new Look { smooth = 0.45f, edge = 0.75f, scratch = 0.7f, grime = 0.6f, stripe = width }); }

    /// <summary>Transparent polycarbonate (URP Lit).</summary>
    public static Material Glass(string name, Color c, float smooth)
    {
        Material m = Get(MatDir + "/" + name + ".mat", Shader.Find("Universal Render Pipeline/Lit"));
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f); m.SetFloat("_BlendModePreserveSpecular", 1f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = 3000;
        m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Printed boards, labels and name decals, all from one texture sheet.</summary>
    public static Material Printed()
    {
        const string path = Dir + "/Electronics.png";
        TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti != null && (ti.anisoLevel != 8 || !ti.alphaIsTransparency || ti.maxTextureSize != 2048))
        {
            ti.anisoLevel = 8; ti.alphaIsTransparency = true; ti.maxTextureSize = 2048; ti.mipMapsPreserveCoverage = true; ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
        Material m = Get(MatDir + "/Printed.mat", Shader.Find("Universal Render Pipeline/Lit"));
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        m.SetFloat("_Smoothness", 0.5f); m.SetFloat("_Metallic", 0f);
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = 2450;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------- particles ----------
    public static void BuildParticles()
    {
        const int S = 256;
        Color[] smoke = new Color[S * S], flame = new Color[S * S], dot = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, w = (y + 0.5f) / S;
                float d = new Vector2(u - 0.5f, w - 0.5f).magnitude * 2f;
                float nz = Fbm(u, w, 4, 6, 201);
                float body = Mathf.Clamp01(1f - d * (0.75f + nz * 0.7f));
                float a = Mathf.SmoothStep(0f, 1f, body * 1.7f) * Mathf.Clamp01(nz * 1.5f - 0.1f);
                float shade = 0.55f + 0.45f * Mathf.Clamp01(Fbm(u, w, 6, 5, 301) * 1.3f + (w - 0.5f) * 0.5f);
                smoke[y * S + x] = new Color(shade, shade, shade, a);
                float ridge = 1f - Mathf.Abs(Fbm(u, w, 5, 5, 401) * 2f - 1f);
                // Ragged wisps: noise eats into the edge so no round outline is left.
                float edge = Mathf.Clamp01((1f - d) * 1.5f - nz * 0.75f);
                float f = edge * Mathf.Pow(ridge, 3.5f) * 2.2f;
                flame[y * S + x] = new Color(1f, Mathf.Clamp01(0.62f + f * 0.5f), Mathf.Clamp01(0.1f + f * 0.6f), Mathf.Clamp01(f * 1.5f));
                dot[y * S + x] = new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f));
            }
        Particle("Smoke", Save("FX_Smoke", smoke, S, false, true), new Color(1f, 1f, 1f, 1f), false);
        Particle("Fire", Save("FX_Fire", flame, S, false, true), new Color(2.6f, 1.35f, 0.5f, 1f), true);
        Texture2D dt = Save("FX_Dot", dot, S, false, true);
        Particle("Spark", dt, new Color(14f, 6.5f, 2f, 1f), true);
        Particle("Arc", dt, new Color(4f, 8f, 16f, 1f), true);

        Material skid = Get("Assets/Resources/FX/Skid.mat", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        SetupTransparent(skid, false);
        skid.SetColor("_BaseColor", new Color(0.01f, 0.01f, 0.01f, 1f));
        skid.renderQueue = 2950;
        EditorUtility.SetDirty(skid);
    }

    static void SetupTransparent(Material m, bool additive)
    {
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
        m.renderQueue = 3000;
    }

    static void Particle(string name, Texture2D tex, Color c, bool additive)
    {
        Material m = Get("Assets/Resources/FX/" + name + ".mat", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        SetupTransparent(m, additive);
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
    }
}
#endif

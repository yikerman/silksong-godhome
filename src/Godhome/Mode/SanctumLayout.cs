using System.Collections;
using UnityEngine;

namespace Godhome;

/// <summary>
/// 圣所自建场景。各层的 y 坐标以脚下碰撞面为准，图集由 SanctumArt 管理。
/// z 越大越远（透视镜头，远处有视差、看起来更小）；负的 z 在大黄蜂前面（前景剪影）。
/// </summary>
internal static class SanctumLayout
{
    internal static int Placed { get; private set; }

    /// <summary>拉杆在雕像中心右边多远（拉杆受击框也按它放，拉杆的图没借到也一样能敲）。</summary>
    internal const float LeverOffset = 3.3f;

    // 色调
    internal static readonly Color Stone = new(0.74f, 0.78f, 0.89f);
    internal static readonly Color StoneDim = new(0.4f, 0.46f, 0.59f);
    internal static Color Gold(float a) => new(1f, 0.83f, 0.5f, a);
    internal static Color Silk(float a) => new(0.9f, 0.93f, 1f, a);

    // ───────────────────────────── 摆放工具 ─────────────────────────────

    /// <summary>放一个精灵，(x, y) 是它看得见部分的中心。找不到精灵返回 null（日志在 SanctumArt 里记一次）。</summary>
    internal static SpriteRenderer? Put(Transform parent, string atlas, string name, float x, float y, float z, float sx = 1f, float sy = 0f, Color? tint = null, bool flip = false, float rot = 0f)
    {
        Sprite? sp = SanctumArt.Get(atlas, name);
        if (sp == null)
        {
            return null;
        }
        if (sy == 0f)
        {
            sy = sx;
        }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localScale = new Vector3(flip ? -sx : sx, sy, 1f);
        go.transform.rotation = Quaternion.Euler(0f, 0f, rot);
        go.transform.position = new Vector3(x, y, z) - go.transform.TransformVector(sp.bounds.center);
        SpriteRenderer sr = Sanctum.Paint(go, sp, tint ?? Color.white);
        Placed++;
        return sr;
    }

    /// <summary>底边对齐到 bottom。</summary>
    internal static SpriteRenderer? PutBottom(Transform parent, string atlas, string name, float x, float bottom, float z, float sx = 1f, float sy = 0f, Color? tint = null, bool flip = false)
    {
        Sprite? sp = SanctumArt.Get(atlas, name);
        if (sp == null)
        {
            return null;
        }
        float h = sp.bounds.size.y * (sy == 0f ? sx : sy);
        return Put(parent, atlas, name, x, bottom + h / 2f, z, sx, sy, tint, flip);
    }

    /// <summary>顶边对齐到 top。</summary>
    internal static SpriteRenderer? PutTop(Transform parent, string atlas, string name, float x, float top, float z, float sx = 1f, float sy = 0f, Color? tint = null, bool flip = false)
    {
        Sprite? sp = SanctumArt.Get(atlas, name);
        if (sp == null)
        {
            return null;
        }
        float h = sp.bounds.size.y * (sy == 0f ? sx : sy);
        return Put(parent, atlas, name, x, top - h / 2f, z, sx, sy, tint, flip);
    }

    private static T? With<T>(SpriteRenderer? sr) where T : Component => sr != null ? sr.gameObject.AddComponent<T>() : null;

    internal static void Pulse(SpriteRenderer? sr, float period, float min = 0.6f, float max = 1f, float scaleAmp = 0f, float phase = 0f)
    {
        SanctumPulse? p = With<SanctumPulse>(sr);
        if (p != null)
        {
            p.Period = period;
            p.MinAlpha = min;
            p.MaxAlpha = max;
            p.ScaleAmp = scaleAmp;
            p.Phase = phase;
        }
    }

    internal static void Spin(SpriteRenderer? sr, float dps)
    {
        SanctumSpin? s = With<SanctumSpin>(sr);
        if (s != null)
        {
            s.DegreesPerSecond = dps;
        }
    }

    /// <summary>一块纯色（大面积的暗底，不算“画”的东西）。</summary>
    internal static void Plane(Transform parent, string name, float x0, float y0, float x1, float y1, float z, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, z);
        go.transform.localScale = new Vector3(x1 - x0, y1 - y0, 1f);
        Sanctum.Paint(go, Sanctum.White, c);
    }

    internal static void Motes(Transform parent, Rect area, float z, Color tint, int count, float min, float max, float speed)
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(parent, false);
        SanctumMotes m = go.AddComponent<SanctumMotes>();
        m.Area = area;
        m.Z = z;
        m.Sprite = SanctumArt.Get("core_glows", "lantern_glow_000");
        m.Tint = tint;
        m.Count = count;
        m.MinSize = min;
        m.MaxSize = max;
        m.Speed = speed;
        m.Material = Sanctum.RefMaterial;
        m.SortingLayer = Sanctum.RefLayer;
        m.SortingOrder = Sanctum.RefOrder;
    }

    // ───────────────────────────── 共用的背景 ─────────────────────────────

    // 远处的拱廊跨越楼层，近处的梁柱与脚下地板共用一套坐标。
    internal static void Gallery(Transform t, float left, float right, float f, Color light)
    {
        for (float x = left - 8f; x < right + 14f; x += 15f)
        {
            Glow(t, x, f + 8.1f, 13.2f, 33f, 27.5f, new Color(light.r, light.g, light.b, 0.55f));
            Put(t, "weave", "weaver_shrine_bg_spires", x, f + 5.1f, 10.8f, 2.34f, 2.92f, StoneDim);
            Put(t, "weave", "weaver_shrine_bg_pillar", x + 7.5f, f + 6.5f, 10.65f, 1.65f, 2.79f, StoneDim);
            Put(t, "core_glows", "Fog", x, f + 2f, 7.9f, 3.45f, 2.3f, new Color(light.r, light.g, light.b, 0.26f));
            Put(t, "core_glows", "town_layered_0027_10", x, f + 0.6f, 1.81f, 6.24f, 2.8f,
                new Color(0.53f, 0.71f, 0.75f, 0.22f));
        }
        Plane(t, "Floor shadow", left - 1f, f - 2.55f, right + 1f, f - 1f, 0.37f, new Color(0.016f, 0.017f, 0.043f));
        for (float x = left - 3f; x < right; x += 15f)
        {
            Put(t, "weave", "Weaver_shrine_0004_1_understrut_bg_clean", x + 7.5f, f - 1.55f, 0.34f, 0.96f, 1f, StoneDim);
            Put(t, "weave", "Crest_Shrine_0000_1_floor_wide", x + 7.5f, f - 0.49f, 0.25f, 0.98f, 1f, Stone);
        }
        foreach (float side in new[] { -1f, 1f })
        {
            float edge = side < 0 ? left : right;
            PutBottom(t, "weave", "Loom_wall_0000_4", edge + side * 0.4f, f - 0.4f, 0.19f, 1.04f, 2.21f, Stone, flip: side < 0);
            PutTop(t, "weave", "Weaver_shrine_0004_1", edge - side * 3.25f, f + 15f, 1.92f, 1.02f, 1.6f, StoneDim, flip: side > 0);
        }
        Edges(t, left, right, f);
        Motes(t, new Rect(left, f, right - left, 13.6f), 2f, Gold(0.61f), Mathf.RoundToInt((right - left) * 0.57f), 0.085f, 0.19f, 0.34f);
    }

    // 前景只掠过脚边和拱顶。负深度会放大视差，不能拿前景柱代替可走边界。
    private static void Edges(Transform t, float left, float right, float f)
    {
        Color ink = new(0.012f, 0.016f, 0.031f);
        Color dust = new(0.45f, 0.59f, 0.71f, 0.22f);
        var rng = new System.Random((int)(left * 7f + f * 19f));
        float Vary(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        for (float x = left + 2f; x < right; x += Vary(12f, 18f))
        {
            bool flip = rng.Next(2) == 0;
            float moss = x + Vary(1f, 3.4f);
            float canopy = Mathf.Abs(x - (left + right) / 2f) < 5f ? x + 6.4f : x;
            PutTop(t, "weave", "Loom_Room_0034_6_short", canopy, f + 14.55f, -2.4f, 1.34f, 0.95f, ink, flip);
            for (int i = 0; i < 3; i++)
            {
                PutTop(t, "weave", "weaver_rag", canopy - 1.2f + i * 1.25f, f + Vary(13.5f, 14.2f), -2.7f,
                    Vary(0.68f, 1.1f), Vary(0.58f, 1.06f), ink, flip: i % 2 == 0);
            }
            Put(t, "web", "deep_nest_webs_0001_Layer-2", canopy - 1.5f, f + 12.2f, 3.1f, 1.25f, -1.59f, StoneDim, flip);
            Put(t, "core_glows", "black_fader_moon", canopy, f + 14.9f, -2.1f, 7f, 4.1f, new Color(1f, 1f, 1f, 0.67f));
            Put(t, "core_glows", "town_layered_0027_10", x + 3f, f + 0.18f, -1.76f, 5.6f, 1.27f, dust, flip);
            Put(t, "core_glows", "black_fader_moon", x + 2f, f - 1.89f, -3.2f, 6.9f, 1.25f, new Color(1f, 1f, 1f, 0.75f));
            PutTop(t, "weave", "Crest_Shrine_0000_1_floor_wide_broken", x, f - 0.42f, -2.66f, Vary(1.1f, 1.72f), 1.26f, StoneDim, flip);
            if (flip)
            {
                PutTop(t, "weave", "weaver_lift_deatails_0003_1_short", moss - 1f, f + 1.85f, -4.8f, 0.66f, 0.68f, ink);
                PutTop(t, "aspid", "Moss_clump_depress_curvy0000", moss + 1.26f, f + 0.41f, -3.3f, 1.11f, 1.12f, ink);
            }
            else
            {
                PutTop(t, "weave", "_0001_loom_break1", x + 2.4f, f + 1.74f, -4.81f, 0.68f, 0.58f, ink);
                PutTop(t, "aspid", "grass_01_idle0000", moss - 1.12f, f + 1.31f, -3.2f, 0.88f, 1.06f, ink);
                PutTop(t, "aspid", "Moss_clump_depress_020000", moss + 0.95f, f + 0.45f, 0.48f, 0.72f, 0.7f, Stone);
            }
        }
    }

    private static void Downlight(Transform t, float x, float f, Color c)
    {
        Put(t, "weave", "weaver_shrine_light", x, f + 7.35f, 3.35f, 2.2f, -1.72f, c);
        Glow(t, x, f + 1.2f, 2.78f, 15f, 6f, c);
        Glow(t, x, f + 4.42f, 3.46f, 9f, 17f, c);
    }

    internal static void Pier(Transform t, float x, float f, bool lit)
    {
        PutBottom(t, "weave", "Loom_Room_0030_10", x, f - 0.51f, 2.65f, 1.02f, 1.53f, lit ? Stone : StoneDim);
        PutBottom(t, "weave", lit ? "loom_jars_pile1" : "loom_jars_pile2", x, f - 0.59f, 2.72f, 0.61f, 0.35f, StoneDim);
        if (lit)
        {
            float y = f + 8.8f;
            Glow(t, x, y, 2.57f, 7.4f, 8f, Gold(0.2f));
            Put(t, "weave", "loom_break_lamp", x, y, 2.48f, 0.71f, 0f, Stone);
            Pulse(Glow(t, x, y - 0.1f, 2.38f, 2.5f, 2.9f, Gold(0.86f)), 3.7f, 0.72f, 1f, phase: x * 0.05f);
        }
    }

    internal static void BuildHub(Transform art, float f)
    {
        Placed = 0;
        Transform t = new GameObject("Hub").transform;
        t.SetParent(art, false);
        float ax = Sanctum.AltarX;

        Plane(art, "Sky", -60f, f - 40f, Sanctum.AtriumRight + 60f, f + 80f, 45f, new Color(0.027f, 0.035f, 0.072f));
        Gallery(t, Sanctum.HubLeft, Sanctum.HubRight, f, new Color(0.37f, 0.5f, 0.71f));
        Glow(t, ax, f + 9.2f, 13f, 24f, 26f, Gold(0.35f));
        Downlight(t, ax, f, new Color(0.62f, 0.84f, 0.96f, 0.26f));
        foreach (float x in new[] { 3.8f, 19.5f, 42.5f, 60.1f })
        {
            Put(t, "aspid", "Moss_clump_set", x, f - 1.18f, 2.43f, 0.8f, 1.29f, Stone);
            PutTop(t, "aspid", "moss_stalac_long_hang_0001_1", x - 0.72f, f + 15.5f, 1.73f, 0.78f, 0.85f, Stone);
            Put(t, "aspid", "Moss_clump_set2", x, f + 13f, 1.63f, 1.24f, -1.45f, StoneDim);
            Glow(t, x, f + 2.5f, 4.2f, 11f, 15f, new Color(0.29f, 0.55f, 0.43f, 0.39f));
        }
        Put(t, "weave", "weaver_shrine_bg_spires", ax, f + 5.2f, 10f, 2.92f, 3.18f, StoneDim);

        foreach (float side in new[] { -1f, 1f })
        {
            bool flip = side > 0;
            float x = ax + side * 11.35f;
            Pier(t, x, f, false);
            PutTop(t, "cradle", "cradle_lore_sign_arch_large", x + side * 4.25f, f + 15.8f, 3.4f,
                1.02f, 1.02f, new Color(0.63f, 0.66f, 0.8f), flip: flip);
            PutBottom(t, "weave", "Weaver_shrine_0004_1_tall_pole_bg_basic", ax + side * 6.8f, f - 1f, 5.65f, 1.45f, 1.52f, Stone);
            Glow(t, x + side * 4.1f, f + 5.7f, 6.8f, 14f, 21f, Silk(0.22f));
            Archive(t, x + side * 4.05f, f, flip);

            float lx = ax + side * 6.85f;
            PutBottom(t, "weave", "junk__0015_weave_lamp", lx, f - 0.27f, 1.5f, 1f, 1f, Stone);
            float ly = f + 6.16f;
            Glow(t, lx, ly, 1.61f, 7f, 8.5f, Gold(0.31f));
            Pulse(Glow(t, lx, ly, 1.41f, 2.3f, 2.5f, Gold(0.94f)), 3.6f, 0.76f, 1f, phase: side * 0.26f);
            Put(t, "core_glows", "lantern_glow_000", lx, ly, 1.38f, 0.38f, 0f, Silk(0.93f));
            PutTop(t, "threads", "Thick_Silk_Vine_ambient", x, f + 16f, -1.5f, 1f, 0.58f, Silk(0.18f), flip: flip);
        }

        float cy = f + 9f;
        PutTop(t, "cradle", "Cradle__0011_web_hang", ax, f + 15f, 4.54f, 1.38f, 0.87f, Silk(0.55f));
        Glow(t, ax, cy, 6.6f, 16f, 21f, Gold(0.44f));
        Put(t, "weave", "power_rune", ax, cy + 0.22f, 5.6f, 1.52f, 1.35f, Gold(0.5f));
        Spin(Put(t, "core_glows", "light_effect_v02", ax, cy, 5.3f, 1.6f, 0f, Gold(0.38f)), 2f);
        for (int i = -2; i <= 2; i++)
        {
            PutTop(t, "cradle", "Cradle__0000_long_silk", ax + i * 1.01f, f + 15.7f, 4.75f,
                0.19f, 0.64f, Silk(0.54f), flip: i < 0);
        }
        Put(t, "cradle", "Cradle__0024_orb_backing", ax, cy, 4.45f, 0.238f, 0f, Gold(0.49f));
        Pulse(Put(t, "cradle", "Cradle__0022_orb_silk_mid", ax, cy, 4.3f, 0.253f, 0f, Gold(0.74f)), 5.6f, 0.43f);
        Put(t, "cradle", "Cradle__0021_orb_outer", ax, cy, 4.2f, 0.227f, 0f, Silk(0.91f));
        Pulse(Glow(t, ax, cy - 0.3f, 4.05f, 4.3f, 4.7f, Gold(0.46f)), 5.6f, 0.38f);
        PutBottom(t, "weave", "weaver_shrine_statues_0001_1", ax, f - 0.67f, 3.6f, 1.13f, 0f, Stone);
        Glow(t, ax, f + 0.63f, 1f, 12.5f, 4.2f, Gold(0.41f));
        Motes(t, new Rect(ax - 9f, f, 18f, 14f), 4f, Silk(0.6f), 31, 0.065f, 0.17f, 0.27f);
    }

    internal static void Archive(Transform t, float x, float f, bool flip)
    {
        PutBottom(t, "weave", "furniture__0029_loom_shelf", x, f - 0.67f, 3.6f, 1.03f, 1.1f, Stone, flip: flip);
        PutBottom(t, "weave", "weaver_scroll_pile_type_02", x, f - 0.65f, 3.25f, 0.73f, 0.75f, Stone, flip: flip);
        Pulse(Glow(t, x, f + 3.75f, 3.47f, 3.8f, 4.2f, Gold(0.23f)), 5f, phase: x * 0.08f);
    }

    internal static void BuildHall(Transform art, float f)
    {
        Transform t = new GameObject("Hall").transform;
        t.SetParent(art, false);
        float left = Sanctum.HallLeft, right = Sanctum.HallRight;
        for (int level = 0; level < 2; level++)
        {
            float floor = f + level * Sanctum.UpperRise;
            Color sky = level == 0 ? new Color(0.28f, 0.57f, 0.61f) : new Color(0.49f, 0.49f, 0.74f);
            Gallery(t, left, right, floor, sky);
            Pier(t, left + (Sanctum.BoardOffset + Sanctum.LiftOffset) * 0.5f, floor, false);
            Glow(t, left + (Sanctum.BoardOffset + Sanctum.BindingOffset) * 0.5f, floor + 5.8f, 6.6f, 21f, 19f, Gold(0.31f));
            Put(t, "weave", "weaver_shrine_bg_spires", left + (Sanctum.BoardOffset + Sanctum.BindingOffset) * 0.5f, floor + 5.7f,
                5.5f, 2.06f, 2.66f, StoneDim);
            if (level == 1)
            {
                Archive(t, left + Sanctum.BoardOffset, floor, false);
                Archive(t, left + Sanctum.BindingOffset, floor, true);
            }
        }

        for (int i = 0; i < StatueCatalog.All.Count; i++)
        {
            (float x, float floor, bool upper) = Sanctum.StatueSpot(i);
            float half = Sanctum.Spacing / 2f;
            int column = i % Sanctum.LowerCount;
            bool lit = column % 3 == 0;
            Pier(t, x - half, floor, lit);
            if (i + 1 == Sanctum.LowerCount || i + 1 == StatueCatalog.All.Count)
            {
                Pier(t, x + half, floor, true);
            }
            if (column % 3 == 1)
            {
                PutTop(t, "weave", "weaver_lift_deatails_0004_1", x, floor + 14.55f, 3.2f, 0.93f, 0.78f, Stone);
                Glow(t, x, floor + 8.6f, 5f, 12f, 18f, upper ? Gold(0.24f) : Silk(0.17f));
                Downlight(t, x, floor, new Color(0.54f, 0.76f, 0.88f, 0.22f));
            }
            else
            {
                PutTop(t, "weave", "weaver_arch_details_0000_1", x, floor + 14.65f, 3.12f, 0.9f, 0.96f, Stone);
                PutBottom(t, "weave", "mid_wall_tall_windowed", x, floor - 1.3f, 2.87f, 1.42f, 1.6f, StoneDim, flip: lit);
            }
        }
    }

    // ───────────────────────────── 门、升降 ─────────────────────────────

    internal static SpriteRenderer? Glow(Transform t, float x, float y, float z, float width, float height, Color color, float angle = 0f) =>
        Put(t, "core_glows", "white_light", x, y, z, width / 6.25f, height / 5.28f, color, rot: angle);

    internal static GameObject Threshold(Transform t, float x, float f, float width, Color light)
    {
        float scale = width / 4.95f;
        Put(t, "weave", "weaver_heat_lamp_0004_1_landing_pad", x, f - 0.35f, 0.18f, width / 7.41f, 0.79f, Stone);
        var lit = new GameObject("Threshold");
        lit.transform.SetParent(t, false);
        light.a = 0.55f;
        Glow(lit.transform, x, f + 0.13f, 0.14f, width * 1.6f, 1.28f, light);
        light.a = 0.91f;
        Put(lit.transform, "weave", "loom_floor_small_glow", x, f + 0.15f, 0.11f, scale, 0.84f, light);
        return lit;
    }

    // ───────────────────────────── 雕像 ─────────────────────────────

    private const float FigureHeight = 7.25f;
    private const float FigureWidth = Sanctum.Spacing - 1.25f;
    internal const float LeverWidth = 1.4f;

    /// <summary>换像时石像沉下去多深（沉到底座和地面后面，同时淡出）。</summary>
    private const float SinkDepth = 3f;

    private static readonly Color StatueAura = new(0.56f, 0.77f, 1f, 0.19f);
    private static readonly Color StoneTint = new(0.95f, 0.96f, 1f, 1f);

    internal static void DressStatue(Statue s, Transform t, float x, float fy)
    {
        PutBottom(t, "weave", "weaver_shrine_statues_0001_1", x, fy, 0.85f, 0.56f, 0f, new Color(0.56f, 0.55f, 0.61f));
        s.FigureBase = fy + 1.12f;
        // 石像身后一团很淡的银光（不再是转动的光轮：石像不发光，是被照亮的）。
        s.Aura = Put(t, "core_glows", "white_light", x, fy + 3.9f, 1.3f, 1.05f, 1.15f, StatueAura);
        Pulse(s.Aura, 6f, 0.8f, 1f, 0f, x * 0.013f);
        // 顶上斜照下来的一束光，照在石像上。
        s.Halo = Glow(t, x + 0.38f, fy + 7.6f, 1.35f, 5.8f, 16f, Gold(0.14f), -7f);
        var fig = new GameObject("Figure");
        fig.transform.SetParent(t, false);
        s.Figure = Sanctum.Paint(fig, null, Color.white);
        for (int i = 0; i < 3; i++)
        {
            s.Marks[i] = Put(t, "weave", "weaver_heat_lamp_core_anim0000", x - 0.75f + i * 0.75f, fy + 0.62f, 0.8f, 0.42f, 0f, Color.gray);
        }
        if (s.Def.Variants.Count > 1)
        {
            float lx = x + LeverOffset;
            s.Lever = PutLever(t, lx, fy);
            for (int i = 0; i < s.Def.Variants.Count; i++)
            {
                SpriteRenderer? pip = Put(t, "core_glows", "lantern_glow_000", lx - 0.28f * (s.Def.Variants.Count - 1) + 0.56f * i, fy + 3.55f, 0.65f, 0.16f, 0f, Gold(0.3f));
                if (pip != null)
                {
                    s.Pips.Add(pip);
                }
            }
        }
    }

    // ───────────────────────────── 拉杆 ─────────────────────────────

    // 游戏里最常见的骨柄拉杆（ant 图集的 ant_lever_animated0000..0012，同一张 399x291 的画布、轴心在画布中心）：
    // 0000 立着；0001..0006 往左倒下再弹回（从右边敲）；0007..0012 往右倒下再弹回（从左边敲）。
    private const string LeverAtlas = "ant";
    private const string LeverIdle = "ant_lever_animated0000";
    private const float LeverScale = 0.85f;
    private static readonly Color LeverTint = new(0.84f, 0.83f, 0.88f, 1f);

    /// <summary>放拉杆：底下的圆球落在地面上（所有帧共用一个轴心，之后只换图、不挪位置）。</summary>
    private static SpriteRenderer? PutLever(Transform t, float lx, float fy)
    {
        Sprite? sp = SanctumArt.Get(LeverAtlas, LeverIdle);
        if (sp == null)
        {
            return null;
        }
        var go = new GameObject("Lever");
        go.transform.SetParent(t, false);
        go.transform.localScale = new Vector3(LeverScale, LeverScale, 1f);
        // 立着那帧：圆球在轴心右下（画布 x≈205、离底边 12 像素）。按网格包围盒算，圆球底部稍微陷进地面一点。
        Bounds b = sp.bounds;
        go.transform.position = new Vector3(lx - b.center.x * LeverScale, fy - b.min.y * LeverScale - 0.04f, 0.7f);
        Placed++;
        return Sanctum.Paint(go, sp, LeverTint);
    }

    /// <summary>拉杆被敲：按敲的方向倒下再弹回（游戏 Lever 的 Hit Direction：从左边敲往右倒）。上一段动画没播完就先停掉（Codex 审查 v0.6.3 低 #3）。</summary>
    internal static void PlayLever(Statue s, bool towardRight)
    {
        StopLever(s);
        if (s.Lever != null)
        {
            s.LeverAnim = s.StartCoroutine(LeverFrames(s, s.Lever, towardRight));
        }
        // 游戏骨柄拉杆的受击音效（Lever.hitSound = bone_switch），在拉杆的位置播。
        SanctumAudio.PlayLever(new Vector3(s.X + LeverOffset, s.Floor + 1f, 0f));
    }

    /// <summary>停掉拉杆动画、立回去。</summary>
    internal static void StopLever(Statue s)
    {
        if (s.LeverAnim != null)
        {
            s.StopCoroutine(s.LeverAnim);
            s.LeverAnim = null;
        }
        Sprite? idle = s.Lever != null ? SanctumArt.Get(LeverAtlas, LeverIdle) : null;
        if (idle != null)
        {
            s.Lever!.sprite = idle;
        }
    }

    /// <summary>拉杆现在显示的那一帧（巡视核对用）。</summary>
    internal static string LeverFrame(Statue s) => s.Lever != null && s.Lever.sprite != null ? s.Lever.sprite.name : "";

    private static IEnumerator LeverFrames(Statue s, SpriteRenderer lever, bool towardRight)
    {
        int first = towardRight ? 7 : 1;
        // 按同一个起点采样。每帧单独 WaitForSeconds 会把六次帧取整误差都加到回弹时间里。
        float started = Time.time;
        float[] ends = { 0.04f, 0.09f, 0.18f, 0.26f, 0.32f, 0.37f };
        for (int i = 0; i < ends.Length; i++)
        {
            if (Time.time - started >= ends[i])
            {
                continue;
            }
            if (lever == null)
            {
                yield break;
            }
            Sprite? sp = SanctumArt.Get(LeverAtlas, $"ant_lever_animated{first + i:0000}");
            if (sp != null)
            {
                lever.sprite = sp;
            }
            while (Time.time - started < ends[i])
            {
                yield return null;
            }
        }
        if (lever != null)
        {
            Sprite? idle = SanctumArt.Get(LeverAtlas, LeverIdle);
            if (idle != null)
            {
                lever.sprite = idle;
            }
        }
        if (s != null)
        {
            s.LeverAnim = null;
        }
    }

    internal static void RefreshStatue(Statue s)
    {
        BossDef cur = s.Current;
        bool black = s.CurrentIsBlack;
        // 雕好的石像（StatueCarver，黑幕下已经雕完；同一个 Boss 的不同形态各有各的）；没雕成才去找图鉴立绘退回显示。
        Sprite? stone = Sanctum.CarvedStatue(cur) ?? Sanctum.CarvedStatue(s.Def.Variants[0]);
        Sprite? sprite = stone != null ? null : Sanctum.JournalSprite(cur) ?? Sanctum.JournalSprite(s.Def.Variants[0]);
        s.HasSprite = stone != null || sprite != null;
        s.IsStone = stone != null;
        if (s.Figure != null)
        {
            Transform ft = s.Figure.transform;
            s.Figure.sprite = stone ?? sprite ?? SanctumArt.Get("memory_weaver", "weaver_memory_silhouettes_0001_1");
            Sprite? shown = s.Figure.sprite;
            if (shown != null)
            {
                Bounds b = shown.bounds;
                float scale = StatueSizing.Scale(b.size.x, b.size.y, FigureWidth, FigureHeight);
                // 宽像给右侧拉杆的碰撞框让位。无拉杆和窄像都保持居中。
                float inset = s.Def.Variants.Count > 1
                    ? Mathf.Max(0f, b.extents.x * scale + LeverWidth / 2f - LeverOffset) : 0f;
                ft.localScale = new Vector3(scale, scale, 1f);
                ft.position = new Vector3(s.X - b.center.x * scale - inset, s.FigureBase - b.min.y * scale, 1f);
                float top = s.FigureBase + b.size.y * scale;
                s.Interact!.PromptMarker.position = new Vector3(s.X, Mathf.Max(s.Floor + 5.7f, top + 1.42f), 0f);
                if (s.Aura != null)
                {
                    s.Aura.transform.position = new Vector3(s.X - inset, (top + s.FigureBase) / 2f, 1.3f);
                }
            }
            // 石像本色是暖灰的石头；黑线版是暗紫的黑石。没雕成时退回：立绘褪成银白，没有立绘是暗色剪影。
            s.Figure.color = stone != null
                ? (black ? new Color(0.5f, 0.42f, 0.62f, 1f) : StoneTint)
                : black ? new Color(0.62f, 0.5f, 0.74f, 1f) : (sprite != null ? new Color(0.86f, 0.88f, 0.97f, 1f) : new Color(0.2f, 0.2f, 0.25f, 1f));
        }
        SetColor(s.Aura, black ? new Color(0.5f, 0.16f, 0.62f, 0.22f) : StatueAura);
        SetColor(s.Halo, black ? new Color(0.7f, 0.45f, 0.95f, 0.18f) : Gold(0.14f));
        GodhomeSaveData rec = GodhomePlugin.Instance.Records;
        BossRecord? br = rec.Bosses.TryGetValue(cur.Id, out BossRecord? r) ? r : null;
        Color[] lit = { new(1f, 1f, 0.95f, 1f), new(1f, 0.8f, 0.32f, 1f), new(1f, 0.3f, 0.24f, 1f) };
        for (int i = 0; i < 3; i++)
        {
            SetColor(s.Marks[i], br != null && br.ClearsAt(i) > 0 ? lit[i] : new Color(0.35f, 0.36f, 0.43f, 0.94f));
        }
        int idx = s.Def.Variants.IndexOf(cur);
        for (int i = 0; i < s.Pips.Count; i++)
        {
            SetColor(s.Pips[i], i == idx ? (black ? new Color(0.8f, 0.5f, 1f, 0.95f) : Gold(0.95f)) : new Color(0.5f, 0.5f, 0.55f, 0.25f));
        }
    }

    private static void SetColor(SpriteRenderer? sr, Color c)
    {
        if (sr == null)
        {
            return;
        }
        sr.color = c;
        sr.GetComponent<SanctumPulse>()?.Rebase();
    }

    /// <summary>
    /// 拉杆换像（照前作神居的 BossStatue：抖动 → 沉下 → 换 → 升起，带扬尘）。
    /// 石像在底座和地面的后面（z 更远），沉下去时被它们挡住，同时淡出；用游戏时间，暂停时停住。
    /// </summary>
    internal static IEnumerator SwapStatue(Statue s)
    {
        SpriteRenderer? fig = s.Figure;
        if (fig == null)
        {
            s.Refresh();
            s.EndSwap();
            yield break;
        }
        Transform ft = fig.transform;
        Vector3 home = ft.position;
        Color c0 = fig.color;
        // 1. 抖动、底座上扬起灰尘
        Dust(s, 7);
        for (float t = 0f; t < 0.6f; t += Time.deltaTime)
        {
            if (fig == null)
            {
                yield break;
            }
            float amp = 0.035f + 0.05f * (t / 0.6f);
            ft.position = home + new Vector3(Random.Range(-amp, amp), Random.Range(-amp, amp) * 0.4f, 0f);
            yield return null;
        }
        // 2. 沉进底座
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            if (fig == null)
            {
                yield break;
            }
            float k = t / 0.7f;
            float e = k * k;
            ft.position = home + new Vector3(Random.Range(-0.03f, 0.03f) * (1f - k), -SinkDepth * e, 0f);
            fig.color = new Color(c0.r, c0.g, c0.b, c0.a * (1f - e));
            yield return null;
        }
        // 3. 换成另一尊（位置、大小、颜色按新的版本算），从底下升上来
        s.Refresh();
        Vector3 home2 = ft.position;
        Color c1 = fig.color;
        fig.color = new Color(c1.r, c1.g, c1.b, 0f);
        Dust(s, 9);
        for (float t = 0f; t < 0.85f; t += Time.deltaTime)
        {
            if (fig == null)
            {
                yield break;
            }
            float k = t / 0.85f;
            float e = 1f - (1f - k) * (1f - k);
            ft.position = home2 + new Vector3(0f, -SinkDepth * (1f - e), 0f);
            fig.color = new Color(c1.r, c1.g, c1.b, c1.a * Mathf.Clamp01(e * 1.4f));
            yield return null;
        }
        ft.position = home2;
        fig.color = c1;
        s.EndSwap();
    }

    /// <summary>底座上扬起一阵灰尘（换像时）。</summary>
    private static void Dust(Statue s, int n)
    {
        Sprite? puff = SanctumArt.Get("core_glows", "white_light");
        if (puff == null)
        {
            return;
        }
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Statue Dust");
            go.transform.SetParent(s.transform, false);
            go.transform.position = new Vector3(s.X + Random.Range(-1.9f, 1.9f), s.FigureBase + Random.Range(-0.1f, 0.3f), 0.7f);
            SpriteRenderer sr = Sanctum.Paint(go, puff, new Color(0.62f, 0.6f, 0.57f, 0f), 1);
            go.AddComponent<SanctumDust>().Init(sr, Random.Range(0.22f, 0.42f), Random.Range(0.8f, 1.3f), new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(0.5f, 1.3f)));
        }
    }

}

/// <summary>换像时的一小团灰尘：慢慢飘起、变大、淡出，自己销毁（用游戏时间）。</summary>
internal sealed class SanctumDust : MonoBehaviour
{
    private SpriteRenderer? sr;
    private float size;
    private float life;
    private Vector2 vel;
    private float t;

    internal void Init(SpriteRenderer r, float startSize, float seconds, Vector2 velocity)
    {
        sr = r;
        size = startSize;
        life = seconds;
        vel = velocity;
        transform.localScale = Vector3.one * size;
    }

    private void Update()
    {
        t += Time.deltaTime;
        float k = t / Mathf.Max(0.01f, life);
        if (k >= 1f || sr == null)
        {
            Destroy(gameObject);
            return;
        }
        transform.position += (Vector3)(vel * Time.deltaTime);
        vel *= 1f - 1.5f * Time.deltaTime;
        transform.localScale = Vector3.one * size * (1f + 1.2f * k);
        Color c = sr.color;
        c.a = 0.55f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, k * 1.3f)) * (1f - k);
        sr.color = c;
    }
}

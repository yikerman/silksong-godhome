using UnityEngine;

namespace Godhome;

/// <summary>
/// 圣所自建场景。各层的 y 坐标以脚下碰撞面为准，图集由 SanctumArt 管理。
/// z 越大越远（透视镜头，远处有视差、看起来更小）；负的 z 在大黄蜂前面（前景剪影）。
/// </summary>
internal static class SanctumLayout
{
    internal static int Placed { get; private set; }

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

    internal static SanctumPulse? Pulse(SpriteRenderer? sr, float period, float min = 0.6f, float max = 1f, float scaleAmp = 0f, float phase = 0f)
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
        return p;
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

    internal static SanctumMotes Motes(Transform parent, Rect area, float z, Color tint, int count, float min, float max, float speed)
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(parent, false);
        SanctumMotes m = go.AddComponent<SanctumMotes>();
        m.Area = area;
        m.Z = z;
        m.Sprite = SanctumArt.Get("core_glows", "white_fader_soft");
        m.Tint = tint;
        m.Count = count;
        m.MinSize = min;
        m.MaxSize = max;
        m.Speed = speed;
        m.Material = Sanctum.RefMaterial;
        m.SortingLayer = Sanctum.RefLayer;
        m.SortingOrder = Sanctum.RefOrder;
        return m;
    }

    internal static void Shed(Transform parent, Vector2 point, float z, float fall, Color tint)
    {
        float spread = fall * 0.32f;
        var field = new Rect(point.x - spread, point.y - fall, spread * 2f, fall);
        Motes(parent, field, z, tint, 7, 0.045f, 0.095f, -0.52f).FromPoint = true;
    }

    // ───────────────────────────── 共用的背景 ─────────────────────────────

    // 远处的拱廊跨越楼层，近处的梁柱与脚下地板共用一套坐标。
    private static void Colonnade(Transform t, float left, float right, float f, Color light)
    {
        // 连续的石墙不留缝。墙后的光和贴地的雾各有自己的间距。
        for (float x = left - 8f; x < right + 14f; x += 15f)
        {
            Put(t, "weave", "weaver_shrine_bg_spires", x, f + 5.1f, 10.8f, 2.34f, 2.92f, StoneDim);
            Put(t, "weave", "weaver_shrine_bg_pillar", x + 7.5f, f + 6.5f, 10.65f, 1.65f, 2.79f, StoneDim);
        }
        for (float x = left + 3.2f; x < right + 9f; x += 19.3f)
        {
            float strength = Mathf.Lerp(0.28f, 0.46f, Mathf.PerlinNoise(x * 0.07f, f));
            light.a = strength;
            Glow(t, x, f + 7.6f, 13.2f, 35f, 27.5f, light);
        }
        for (float x = left + 7f; x < right + 12f; x += 22.5f)
        {
            light.a = 0.19f;
            Put(t, "core_glows", "Fog", x, f + 2f, 7.9f, 3.72f, 2.5f, light);
            Put(t, "core_glows", "town_layered_0027_10", x + 2f, f + 0.45f, 1.81f, 5.73f, 2.3f,
                new Color(0.53f, 0.71f, 0.75f, 0.14f));
        }
        Plane(t, "Floor shadow", left - 1f, f - 2.55f, right + 1f, f - 1f, 0.37f, new Color(0.016f, 0.017f, 0.043f));
        for (float x = left - 3f; x < right; x += 15f)
        {
            Put(t, "weave", "Weaver_shrine_0004_1_understrut_bg_clean", x + 7.5f, f - 1.55f, 0.34f, 0.96f, 1f, StoneDim);
            Put(t, "weave", "Crest_Shrine_0000_1_floor_wide", x + 7.5f, f - 0.49f, 0.25f, 0.98f, 1f, Stone);
        }
        SanctumMotes.Room(t, left, right, f, light);
    }

    internal static void Recess(Transform room, float x, float f, float z, float width)
    {
        var spires = Put(room, "weave", "weaver_shrine_bg_spires", x, f + 5.7f, z, width / 6.47f, 2.75f,
            new Color(0.34f, 0.41f, 0.53f, 0.67f));
        if (spires != null)
        {
            // 原片两边原本用来平铺。单独作壁龛时，两侧接上同景深的石柱。
            foreach (float edge in new[] { spires.bounds.min.x, spires.bounds.max.x })
            {
                Put(room, "weave", "weaver_shrine_bg_pillar", edge, f + 6.1f, z - 0.01f, 1.8f, 2.91f, StoneDim);
            }
        }
    }

    internal static void Gallery(Transform t, float left, float right, float f, float roof, Color light)
    {
        Colonnade(t, left, right, f, light);
        foreach (float side in new[] { -1f, 1f })
        {
            float edge = side < 0 ? left : right;
            PutBottom(t, "weave", "Loom_wall_0000_4", edge + side * 0.4f, f - 0.4f, 0.19f,
                1.04f, (roof - f + 2f) / 7.016f, Stone, flip: side < 0);
            PutBottom(t, "weave", "Crest_Shrine_walls_extra_0001_1_sides", edge + side * 0.88f, f - 0.32f,
                0.11f, 0.89f, 1.07f, StoneDim, flip: side < 0);
            PutTop(t, "weave", "Weaver_shrine_0004_1", edge - side * 3.25f, roof + 1.5f, 1.92f,
                1.02f, (roof - f + 1.7f) / 9.484f, StoneDim, flip: side > 0);
        }
        Edges(t, left, right, f, roof);
    }

    // 前景只掠过脚边和拱顶。负深度会放大视差，不能拿前景柱代替可走边界。
    private static void Edges(Transform t, float left, float right, float f, float roof)
    {
        Color ink = new(0.012f, 0.016f, 0.031f);
        Color dust = new(0.45f, 0.59f, 0.71f, 0.14f);
        var rng = new System.Random((int)(left * 7f + f * 19f));
        float Vary(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        for (float x = left + 2f; x < right; x += Vary(12f, 18f))
        {
            bool flip = rng.Next(2) == 0;
            float moss = x + Vary(1f, 3.4f);
            float canopy = Mathf.Abs(x - (left + right) / 2f) < 5f ? x + 6.4f : x;
            PutTop(t, "weave", "Loom_Room_0034_6_short", canopy, roof + 1.05f, -2.4f, 1.34f, 0.95f, ink, flip);
            // 檐影对齐实际顶面。若顶层也按楼板高度放，仰视时会在悬丝中段形成一道暗缝。
            Put(t, "core_glows", "black_fader_moon", canopy, roof, 0.59f,
                6.7f, 1.03f, new Color(1f, 1f, 1f, 0.73f));
            Put(t, "core_glows", "town_layered_0027_10", x + 3f, f + 0.18f, -1.76f, 5.6f, 1.27f, dust, flip);
            Put(t, "core_glows", "black_fader_moon", x + 2f, f - 1.89f, -3.2f, 6.9f, 1.25f, new Color(1f, 1f, 1f, 0.75f));
            PutTop(t, "weave", "Crest_Shrine_0000_1_floor_wide_broken", x, f - 0.42f, -2.66f, Vary(1.1f, 1.72f), 1.26f, StoneDim, flip);
            if (flip)
            {
                PutTop(t, "weave", "weaver_lift_deatails_0003_1_short", moss - 1f, f + 1.27f, -4.8f, 0.66f, 0.64f, ink);
                PutTop(t, "aspid", "Moss_clump_depress_curvy0000", moss + 1.26f, f + 0.41f, -3.3f, 1.11f, 1.12f, ink);
            }
            else
            {
                PutTop(t, "weave", "_0001_loom_break1", x + 2.4f, f + 1.22f, -4.81f, 0.68f, 0.58f, ink);
                PutTop(t, "aspid", "grass_01_idle0000", moss - 1.12f, f + 0.87f, -3.2f, 0.83f, 0.91f, ink);
                PutTop(t, "aspid", "Moss_clump_depress_020000", moss + 0.95f, f + 0.45f, 0.48f, 0.72f, 0.7f, Stone);
            }
        }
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

        Plane(art, "Sky", -60f, f - 40f, Sanctum.AtriumRight + 60f, f + 80f, 45f, new Color(0.027f, 0.035f, 0.072f));
        Colonnade(t, Sanctum.HubLeft, Sanctum.HubRight, f, new Color(0.37f, 0.5f, 0.71f));
        HubArchitecture.Build(t, f);
    }

    internal static void FloorLamp(Transform room, float x, float f)
    {
        PutBottom(room, "weave", "junk__0016_weave_lamp", x, f - 0.44f, 1.48f, tint: Stone);
        Glow(room, x, f + 5.3f, 1.59f, 5f, 7f, Gold(0.19f));
        Pulse(Glow(room, x, f + 5.3f, 1.42f, 1.69f, 1.94f, Gold(0.65f)), 4.3f, 0.7f, phase: x * 0.06f);
    }

    internal static void Archive(Transform t, float x, float f, bool flip)
    {
        PutBottom(t, "weave", "furniture__0029_loom_shelf", x, f - 0.67f, 3.6f, 1.03f, 1.1f, Stone, flip: flip);
        PutBottom(t, "weave", "weaver_scroll_pile_type_02", x, f - 0.65f, 3.25f, 0.73f, 0.75f, Stone, flip: flip);
        Pulse(Glow(t, x, f + 3.75f, 3.47f, 3.8f, 4.2f, Gold(0.23f)), 5f, phase: x * 0.08f);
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
}

using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class RoomDetails
{
    private static readonly Color Ink = new(0.016f, 0.018f, 0.032f);
    private static readonly Color Moss = new(0.49f, 0.74f, 0.74f);
    private static readonly Color Jade = new(0.34f, 0.84f, 0.65f, 0.39f);
    private static readonly Color Lilac = new(0.65f, 0.61f, 1f, 0.31f);

    internal static void Gallery(Transform parent, float floor, bool upper)
    {
        float west = Sanctum.HallLeft + (Sanctum.LiftOffset + Sanctum.BoardOffset) / 2f;
        float east = Sanctum.HallRight - (Sanctum.LiftOffset + Sanctum.HallGateOffset) / 2f;
        Glow(parent, Sanctum.HallLeft + Sanctum.LiftOffset, floor + 4.3f, 6.3f, 17f, 14f, upper ? Lilac : Jade);
        Glow(parent, Sanctum.HallRight - Sanctum.LiftOffset, floor + 5.2f, 6.3f, 15f, 18f, Silk(0.21f));
        if (upper)
        {
            Scrolls(parent, west, floor, true);
            Spinner(parent, east, floor, false);
        }
        else
        {
            Ferns(parent, west, floor, false);
            Canopy(parent, east, floor, true, false);
        }

        // 每三座雕像之间，只有中间一间通到远处。树丛和帷幔沿窗侧的柱子落下，留出像身。
        int count = upper ? StatueCatalog.All.Count - Sanctum.LowerCount : Sanctum.LowerCount;
        for (int column = 1; column < count; column += 3)
        {
            float x = Sanctum.StatueSpot(upper ? column + Sanctum.LowerCount : column).X;
            int bay = column / 3;
            bool flip = bay % 3 == (upper ? 0 : 1);
            float side = (flip ? 0.5f : -0.5f) * Sanctum.Spacing;
            float along = (column + 0.5f) / count;
            Color light = upper
                ? Color.Lerp(Lilac, new Color(0.32f, 0.73f, 0.89f, 0.3f), along)
                : Color.Lerp(Jade, new Color(0.94f, 0.7f, 0.38f, 0.34f), along);
            Window(parent, x, floor, light, flip, bay % 3 == 1);
            if (upper)
            {
                if (bay % 2 == 0)
                {
                    Spinner(parent, x + side, floor, flip);
                }
                else
                {
                    Scrolls(parent, x - side, floor, !flip);
                }
            }
            else
            {
                Canopy(parent, x + side, floor, flip, bay % 3 == 0);
                Ferns(parent, x + (bay % 2 == 0 ? side : -side), floor, flip);
            }
        }
    }

    internal static void Atrium(Transform parent, float floor, int level)
    {
        float center = Sanctum.AtriumLeft + Sanctum.AtriumDoorTop;
        Color light = level switch
        {
            0 => new Color(1f, 0.58f, 0.34f, 0.38f),
            1 => new Color(0.51f, 0.62f, 1f, 0.43f),
            _ => Gold(0.34f),
        };
        float distance = level == 2 ? 13.5f : 3.7f;
        Window(parent, center - distance, floor, light, false);
        Window(parent, center + distance, floor, light, true);
        if (level == 0)
        {
            Ferns(parent, center - 15.6f, floor, true);
            Canopy(parent, center - 15.6f, floor, false, false);
            Canopy(parent, center + 15.6f, floor, true, true);
            Ferns(parent, center + 18f, floor, false);
            PutBottom(parent, "weave", "Weaver_shrine_workbench_large_0001_1", center, floor - 0.62f,
                3.6f, 0.86f, 0.85f, Stone);
            Glow(parent, center, floor + 2.5f, 3.2f, 9.8f, 5.7f, Gold(0.23f));
        }
        else if (level == 1)
        {
            Spinner(parent, center - 15.6f, floor, false);
            Spinner(parent, center + 15.6f, floor, true);
            PutTop(parent, "cradle", "Cradle__0019_orb_web_hang_long2", center, floor + 14.5f,
                3.7f, 0.72f, 0.57f, Silk(0.36f));
            PutBottom(parent, "web", "Thread_Spool_spinner_cradle_webbed_0003_1", center - 0.8f,
                floor - 0.87f, 2.3f, 0.97f, tint: Stone);
        }
        else
        {
            Scrolls(parent, center - 15f, floor, false);
            Scrolls(parent, center + 15f, floor, true);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = center + sign * 7.5f;
                PutBottom(parent, "weave", "junk__0016_weave_lamp", x, floor - 0.44f, 2.19f, 1f, tint: Stone);
                Glow(parent, x, floor + 5.3f, 2.07f, 5.7f, 7.9f, Gold(0.34f));
                Motes(parent, new Rect(x - 1.45f, floor + 2f, 2.9f, 6.7f), 1.9f, Silk(0.68f), 4, 0.062f, 0.119f, 0.3f);
                Pulse(Glow(parent, x, floor + 5.3f, 2.01f, 2f, 2f, Gold(0.87f)), 4.3f, 0.74f, phase: sign * 0.18f);
                PutTop(parent, "weave", "weaver_arch_details_0003_1", x + sign * 1.1f, floor + 1.47f,
                    -7.1f, 0.91f, tint: Ink, flip: sign > 0);
            }
        }
    }

    private static void Window(Transform t, float x, float f, Color light, bool flip, bool open = false)
    {
        Glow(t, x, f + 4.8f, 8.1f, 14f, 19f, light);
        if (open)
        {
            PutBottom(t, "weave", "Weaver_shrine_0002_3_extra_bent_pillar", x + (flip ? 1.4f : -1.4f),
                f - 1.8f, 6.4f, 1.25f, 1.24f, StoneDim, flip);
        }
        else
        {
            PutBottom(t, "weave", "mid_wall_tall_windowed_sign", x, f - 2.2f, 5.4f, 1.47f, 1.68f, Stone, flip);
        }
        light.a *= 0.45f;
        Put(t, "weave", "weaver_shrine_light", x, f + 5.8f, 4.6f, 1.72f, 1.76f, light, flip, flip ? -12f : 12f);
    }

    private static void Canopy(Transform t, float x, float f, bool flip, bool trailing)
    {
        float side = flip ? -1f : 1f;
        PutTop(t, "weave", "Weaver_shrine_0004_1_moss", x + side * 1.9f, f + 14.5f, 2.54f, 0.78f, 0.91f, Stone, flip);
        if (trailing)
        {
            PutTop(t, "aspid", "moss__0021_stalacmoss", x + side * 0.7f, f + 13.4f, 2.39f, 1.16f, 1.04f, Moss, flip);
            PutTop(t, "aspid", "moss_stalac_long_hang_0002_1", x - side * 0.5f, f + 13.8f, 2.27f, 1.15f, 0.97f, Moss, flip);
        }
        else
        {
            PutTop(t, "aspid", "moss__0018_bmoss", x + side * 0.7f, f + 13.7f, 2.39f, 1.42f, 0.91f, Moss, flip);
        }
        PutTop(t, "aspid", "moss__0022_stalacmoss", x - side * 3.4f, f + 14f, -5.7f, 1.2f, 1.19f, Ink, !flip);
    }

    private static void Ferns(Transform t, float x, float f, bool flip)
    {
        float side = flip ? -1f : 1f;
        Glow(t, x + side, f + 1.9f, 2.41f, 10.6f, 7.1f, new Color(0.23f, 0.62f, 0.48f, 0.32f));
        PutBottom(t, "aspid", "grass_03_idle0000", x + side * 0.65f, f - 0.34f, 2.23f, 0.93f, tint: Moss, flip: flip);
        PutBottom(t, "aspid", "Moss_clump_set", x - side * 0.4f, f - 1.75f, 1.94f, 0.92f, 0.8f, Moss, !flip);
        PutTop(t, "aspid", "Moss_clump_set2", x, f + 0.87f, -5.8f, 1.22f, 1.3f, Ink, flip);
        PutTop(t, "aspid", flip ? "moss__0042_p3" : "moss__0043_p2", x + side * 1.34f, f + 1.49f,
            -7.2f, 0.69f, 0.7f, Ink, flip);
    }

    private static void Spinner(Transform t, float x, float f, bool flip)
    {
        float side = flip ? -1f : 1f;
        PutTop(t, "web", "Thread_Spool_spinner_cradle_webbed_0001_1", x + side * 1.1f, f + 14.25f, 2.5f,
            1.28f, 1.78f, new Color(0.68f, 0.73f, 0.92f, 0.66f), flip);
        PutTop(t, "cradle", "Cradle__0011_web_hang", x - side, f + 13.4f, 3.6f, 1.7f, 1.48f, Silk(0.4f), flip);
        PutTop(t, "web", "Spider_interior_set_0018_spider_web_FG_02", x - side * 2f, f + 14.2f,
            -5.7f, 1.8f, 1.17f, Ink, flip);
        PutTop(t, "cradle", "cradle_floor__0000_1_web_mound2", x + side, f + 0.28f, -3.8f, 0.76f, 0.88f, StoneDim, flip);
    }

    private static void Scrolls(Transform t, float x, float f, bool flip)
    {
        float side = flip ? -1f : 1f;
        PutBottom(t, "weave", "weaver_scroll_walls_back_0001_1_far_back", x - side * 1.75f, f - 1.2f, 4.16f,
            1.31f, 1.78f, Stone, flip);
        PutBottom(t, "weave", "weaver_scroll_walls_back_0002_1", x + side * 0.84f, f - 0.87f, 3.7f, 1.06f, 0.88f, StoneDim, flip);
        PutBottom(t, "weave", "weaver_scroll_single_pile_side", x + side, f - 0.47f, 2.2f, 0.69f, 0.59f, Stone, flip);
        // 近景卷轴的下端也要收在楼板内，以免从下层的拱顶探出来。
        PutTop(t, "weave", "weaver_scroll_single_pile_side", x - side * 1.9f, f + 1.53f, -7.6f, 0.77f, 0.6f, Ink, !flip);
    }
}

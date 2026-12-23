using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class AtriumArchitecture
{
    private static readonly Color Ink = new(0.016f, 0.018f, 0.032f);
    private static readonly Color Moss = new(0.49f, 0.74f, 0.74f);
    private static readonly Color Slate = new(0.33f, 0.37f, 0.5f);
    private static readonly Color Vellum = new(0.94f, 0.78f, 0.55f, 0.39f);
    private static readonly Color Twilight = new(0.51f, 0.65f, 0.93f, 0.37f);

    internal static void Build(Transform art, float f)
    {
        Transform hall = new GameObject("Atrium").transform;
        hall.SetParent(art, false);
        float left = Sanctum.AtriumLeft, right = Sanctum.AtriumRight;
        float center = left + Sanctum.AtriumDoorTop;
        LoomDetail.Sides(hall, left, right, f, Sanctum.AtriumTopFloor + Sanctum.AtriumTopHeight);
        for (int level = 0; level < 3; level++)
        {
            float y = f + level * Sanctum.AtriumRise;
            var sky = level switch
            {
                0 => new Color(0.51f, 0.41f, 0.36f),
                1 => new Color(0.4f, 0.43f, 0.67f),
                _ => new Color(0.48f, 0.52f, 0.68f)
            };
            float roof = y + (level == 2 ? Sanctum.AtriumTopHeight : Sanctum.UnderSlab);
            Gallery(hall, left, right, y, roof, sky);
            if (level == 2)
            {
                Crown(hall, center, y);
            }
            else
            {
                LoomDetail.SlabShadow(hall, left, right, y + Sanctum.AtriumRise);
                Pair(hall, center, y, level == 0);
            }
        }
        Archive(hall, right - 8.4f, f, true);
        Archive(hall, left + 15f, Sanctum.AtriumTopFloor, false);
    }

    private static void Pair(Transform t, float x, float f, bool lower)
    {
        float d = (Sanctum.AtriumDoorB - Sanctum.AtriumDoorA) * 0.5f;
        for (int side = -1; side <= 1; side += 2)
        {
            bool east = side > 0;
            float jamb = x + side * 15.6f;
            Vault.Rib(t, x + side * d, f - 0.3f, f + 7.48f, f + 12.41f, 1.89f, 11.91f, 0.56f, Slate);
            Window(t, x + side * 3.31f, f, 4.32f, lower ? Vellum : Twilight, east);
            Pier(t, jamb, f, false);
            if (lower)
            {
                Ferns(t, jamb, f, east);
            }
            else
            {
                PutBottom(t, "weave", "spool_weaver_small", jamb + side * 0.38f, f - 0.47f,
                    1.92f, 0.88f, tint: StoneDim, flip: east);
                PutTop(t, "cradle", "cradle_floor__0000_1_web_mound2", jamb + side * 1.14f, f + 0.24f,
                    -3.8f, 0.76f, 0.88f, StoneDim, east);
            }
        }
        Pier(t, x, f, true);
        if (lower)
        {
            PutBottom(t, "weave", "Weaver_shrine_workbench_large_0001_1", x, f - 0.6f, 2.22f, 0.8f, 0.83f, Stone);
            Glow(t, x, f + 2.62f, 2.16f, 9.8f, 5.7f, Gold(0.24f));
        }
        else
        {
            PutBottom(t, "web", "Thread_Spool_spinner_cradle_webbed_0003_1", x - 0.74f, f - 0.6f,
                2.21f, 0.94f, tint: Stone);
            PutBottom(t, "weave", "spool_weaver_small", x + 1.92f, f - 0.69f, 2.34f, 1.17f, tint: Stone);
        }
    }

    private static void Crown(Transform t, float x, float f)
    {
        Glow(t, x, f + 7.7f, 10f, 29f, 30f, Gold(0.37f));
        Recess(t, x, f, 7.6f, 21.8f);
        Vault.Rib(t, x, f - 0.36f, f + 8.2f, f + 13.83f, 1.97f, 19.95f, 0.68f, Slate);
        for (int side = -1; side <= 1; side += 2)
        {
            bool east = side > 0;
            float post = x + side * 10.3f;
            Window(t, x + side * 13.9f, f, 5.63f, Twilight, east);
            PutBottom(t, "weave", "Loom_Room_0030_10", post, f - 0.61f, 1.95f, 1.04f, 1.74f, Stone, east);
            PutBottom(t, "weave", "weaver_scroll_pile_type_02", post + side * 1.5f, f - 0.53f, 1.92f,
                0.77f, 0.7f, StoneDim, east);
            FloorLamp(t, x + side * 6.94f, f);
            PutTop(t, "weave", "weaver_arch_details_0003_1", post + side * 0.5f, f + 1.31f,
                -7.1f, 0.91f, tint: Ink, flip: east);
        }
    }

    private static void Window(Transform t, float x, float f, float width, Color light, bool east)
    {
        // 竖向窗片只占内侧净空。外缘直接收在同一平面的拱肋里，不依靠近柱遮挡。
        const float z = 5.4f;
        Glow(t, x, f + 5.36f, z + 1.6f, width * 2.75f, 19.2f, light);
        Put(t, "weave", "weaver_window_medium_0000_1", x, f + 5.24f, z, width / 6.05f, 0.77f,
            new Color(0.45f, 0.53f, 0.67f, 0.45f), east);
        Vault.Rib(t, x, f - 1.18f, f + 7.75f, f + 11.52f, z, width, 0.46f, Slate);
        light.a *= 0.4f;
        Put(t, "weave", "weaver_shrine_light", x, f + 5.83f, 4.6f, 1.43f, 1.68f, light, east, east ? -8f : 8f);
    }

    private static void Ferns(Transform t, float x, float f, bool east)
    {
        float sign = east ? 1f : -1f;
        Glow(t, x, f + 1.9f, 2.41f, 10.6f, 7.1f, new Color(0.23f, 0.62f, 0.48f, 0.32f));
        PutBottom(t, "aspid", "grass_03_idle0000", x + sign * 0.65f, f - 0.34f, 2.23f, 0.93f, tint: Moss, flip: east);
        PutBottom(t, "aspid", "Moss_clump_set", x - sign * 0.4f, f - 1.45f, 1.94f, 0.92f, 0.8f, Moss, !east);
        PutTop(t, "aspid", "Moss_clump_set2", x, f + 0.87f, -5.8f, 1.22f, 1.3f, Ink, east);
        PutTop(t, "aspid", "moss__0021_stalacmoss", x + sign * 0.62f, f + 13.98f,
            2.39f, 1.16f, 0.94f, Moss, east);
        PutTop(t, "weave", "Weaver_shrine_0004_1_moss", x - sign * 1.9f, f + 14.48f,
            2.54f, 0.78f, 0.91f, Stone, east);
    }
}

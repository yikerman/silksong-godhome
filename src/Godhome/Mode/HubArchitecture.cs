using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class HubArchitecture
{
    private static readonly Color Ink = new(0.018f, 0.022f, 0.041f);
    private static readonly Color Rim = new(0.44f, 0.48f, 0.59f);

    internal static void Build(Transform room, float floor)
    {
        float roof = floor + Sanctum.HubHeight;
        Wall(room, Sanctum.HubLeft, floor, 1f);
        Wall(room, Sanctum.HubRight, floor, -1f);
        Vault(room, roof);
        Wings(room, floor);
        Foreground(room, floor);
    }

    private static void Wall(Transform room, float face, float floor, float inward)
    {
        bool west = inward > 0f;
        float x = face - inward * 0.91f;
        float roof = floor + Sanctum.HubHeight;
        // 紧贴碰撞面的石砌边缘放在角色所在的深度，近处的枝蔓和檐角另有视差。
        for (int i = 0; i < 2; i++)
        {
            PutBottom(room, "weave", "Loom_wall_0000_4", x, floor - 0.3f + i * 6.67f,
                0.14f, 0.92f, 1f, Stone, west);
        }
        PutBottom(room, "weave", "Crest_Shrine_walls_extra_0001_1_sides", x, floor - 0.28f,
            0.1f, 0.82f, 1.06f, Rim, west);
        PutTop(room, "weave", "Crest_shrine_corner_plat_arch", face + inward * 1.06f,
            roof + 0.28f, 0.12f, 1.03f, 1.2f, Stone, west);
        PutTop(room, "aspid", "moss_wall_vine_growth", face + inward * 0.22f, roof - 1.05f,
            0.09f, 0.89f, west ? 1.24f : 0.86f, StoneDim, west);
        PutBottom(room, "weave", "Loom_Room_0033_7", face, floor - 1.3f, -2.95f, 0.76f, 1.6f, Ink, west);
        PutBottom(room, "weave", "loom_jars_pile1_moss", face + inward * 1.68f, floor - 1.24f,
            1.9f, 0.72f, 0.82f, StoneDim, west);
        Glow(room, face + inward * 1.7f, floor + 5.7f, 2.06f, 7.5f, 18f, new Color(0.3f, 0.57f, 0.64f, 0.42f));
    }

    private static void Vault(Transform room, float roof)
    {
        float center = Sanctum.AltarX;
        // 中央高拱，两翼低拱。嵌在同一条檐口下，支点落在灯柱与侧廊之间。
        PutTop(room, "cradle", "Cradle_Bell_Hub_0002_1_top", center, roof + 1.2f, 1.36f, 0.98f, 0.62f, Stone);
        for (int i = 0; i < 12; i++)
        {
            float x = Sanctum.HubLeft + (i + 0.5f) * 5f;
            PutTop(room, "weave", "loom_arch_tiny_flat", x, roof + 0.68f, 0.16f, 0.97f, 0.98f, Rim, i % 2 == 1);
        }
        foreach (float x in new[] { 2.7f, 12.7f, 19.6f, 25f, 37f, 42.5f, 51.2f, 61.3f })
        {
            bool flip = x > center;
            bool outer = x < 18f || x > 45f;
            float y = roof + (outer ? 0.32f : 0.81f);
            PutTop(room, "weave", "Loom_Room_0034_6_thin", x, y, 0.11f, 0.86f, outer ? 0.92f : 0.75f, Stone, flip);
            PutTop(room, "weave", "loom_arch_tiny_cap", x, roof + 0.64f, 0.08f, 0.82f, 1f, Stone, flip);
            if (outer)
            {
                PutTop(room, "aspid", "moss_stalac_long_hang_0001_1", x, roof + 0.9f, -2.9f, 0.65f, 0.8f, Ink, flip);
            }
        }
        for (int i = 0; i < 9; i++)
        {
            float x = Sanctum.HubLeft + i * 7.46f;
            float sag = (i == 4 ? 0f : i % 3 == 0 ? 0.68f : 0.32f);
            PutTop(room, "weave", "Loom_Room_0034_6_short", x, roof + 1.46f - sag, -3.8f, 1.07f, 0.93f, Ink, i % 2 == 1);
            Put(room, "core_glows", "black_fader_moon", x, roof + 1.19f, -3.84f, 5.6f, 2.42f, Silk(0.75f));
        }
    }

    private static void Wings(Transform room, float floor)
    {
        float roof = floor + Sanctum.HubHeight;
        foreach (float side in new[] { -1f, 1f })
        {
            bool east = side > 0f;
            float x = Sanctum.AltarX + side * 11.35f;
            float gate = east ? Sanctum.HubGateX : Sanctum.HubAtriumGateX;
            var sky = east ? new Color(0.48f, 0.87f, 0.94f, 0.53f) : new Color(0.93f, 0.61f, 0.37f, 0.55f);
            Glow(room, gate, floor + 7.2f, 8.2f, 19.8f, 20.8f, sky);
            PutBottom(room, "weave", "weaver_window_medium_0000_1", gate, floor - 1.56f, 7.86f, 1.55f, 1.13f, StoneDim, east);
            PutBottom(room, "weave", "mid_wall_tall_windowed_side", x + side * 6.6f, floor - 1.52f, 6.89f,
                1.47f, 2.04f, StoneDim, east);
            PutTop(room, "weave", "weaver_arch_details_0001_1", x + side * 4.6f, roof + 0.78f, 1.6f,
                1.05f, 0.92f, Stone, east);
            Put(room, "web", "deep_nest_webs_0001_Layer-2", x - side * 3.32f, roof - 2.6f,
                2.97f, 1.64f, -1.62f, new Color(0.64f, 0.73f, 0.82f, 0.49f), east);

            float lampX = x + side * 0.18f;
            PutTop(room, "weave", "loom_break_lamp", lampX, roof - 1.78f, 1.22f, 0.74f, 0.74f, Stone);
            Glow(room, lampX, roof - 3.2f, 1.18f, 6.3f, 6.5f, sky);
            Pulse(Glow(room, lampX, roof - 3.2f, 1.15f, 1.86f, 2.29f, Gold(0.9f)), 4.3f, 0.72f, phase: side * 0.28f);
            Motes(room, new Rect(lampX - 2.6f, floor + 0.8f, 5.2f, 10.4f), 2.2f, Silk(0.57f), 7, 0.053f, 0.099f, 0.32f);
        }

        PutBottom(room, "cradle", "cradle_harp_small", 15.19f, floor - 0.59f, 3.1f, 0.81f, 0.69f, Stone);
        Glow(room, 15.19f, floor + 4.1f, 3.28f, 7.2f, 10f, Gold(0.39f));
        PutBottom(room, "weave", "weaver_scroll_pile_type_02", 15.6f, floor - 0.43f, 2.15f, 0.69f, 0.73f, StoneDim);
        PutBottom(room, "weave", "spool_weaver_small", 17.94f, floor - 0.25f, 1.88f, 0.85f, 0f, Stone);
        PutBottom(room, "weave", "spool_weaver_small", 48.64f, floor - 0.38f, 2.06f, 0.84f, 0f, StoneDim, true);
        PutTop(room, "aspid", "moss_stalac_long_hang_0002_1", 47.68f, roof + 0.28f, 0.62f, 0.93f, 0.83f, Stone);
        PutTop(room, "threads", "Thick_Silk_Vine_ambient", 16.54f, roof + 0.2f, 0.55f, 0.93f, 0.57f, Silk(0.4f));
    }

    private static void Foreground(Transform room, float floor)
    {
        // 近景只露出器物上缘，给长椅、两扇门和落脚点留出轮廓。
        for (int i = 0; i < 9; i++)
        {
            float x = Sanctum.HubLeft + i * 7.5f;
            PutTop(room, "weave", "Loom_Room_0014_26_front-bit", x, floor - 0.4f, -1.1f,
                1.07f, 0.89f, Rim, i % 2 == 0);
            Put(room, "core_glows", "black_fader_moon", x, floor - 1.72f, -2.76f, 6.6f, 1.6f, Silk(0.72f));
        }
        foreach (float x in new[] { 6.1f, 14.7f, 22.9f, 39.8f, 47.5f, 58.1f })
        {
            bool east = x > Sanctum.AltarX;
            float z = east ? -6.1f : -4.9f;
            PutTop(room, "weave", east ? "weaver_scroll_single_pile_side" : "loom_jars_pile2",
                x, floor + 1.12f, z, 0.78f, 0.65f, Ink, east);
            PutTop(room, "aspid", "Moss_clump_depress_curvy0000", x + 1.7f, floor + 0.9f, z - 0.15f, 1.25f, 1.12f, Ink);
            PutTop(room, "aspid", east ? "grass_02_idle0000" : "grass_01_idle0000", x - 0.93f, floor + 1.28f, z - 0.21f, 0.74f, 0.7f, Ink, east);
        }
    }
}

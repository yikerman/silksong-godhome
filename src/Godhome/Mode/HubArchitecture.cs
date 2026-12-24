using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class HubArchitecture
{
    private static readonly Color Ink = new(0.018f, 0.022f, 0.041f);
    private static readonly Color Rim = new(0.44f, 0.48f, 0.59f);
    private static readonly Color Patina = new(0.32f, 0.37f, 0.49f);
    private static readonly Color Moon = new(0.46f, 0.73f, 0.85f, 0.29f);
    private static readonly Color Sunset = new(0.9f, 0.6f, 0.4f, 0.28f);

    internal static void Build(Transform room, float floor)
    {
        LoomDetail.Sides(room, Sanctum.HubLeft, Sanctum.HubRight, floor, floor + Sanctum.HubHeight);
        Wall(room, Sanctum.HubLeft, floor, 1f);
        Wall(room, Sanctum.HubRight, floor, -1f);
        Nave(room, floor);
        Wings(room, floor);
        Foreground(room, floor);
    }

    private static void Wall(Transform room, float face, float floor, float inward)
    {
        bool west = inward > 0f;
        float x = face - inward * 0.91f;
        float roof = floor + Sanctum.HubHeight;
        // 可见的石边与碰撞面共面，近处的枝蔓和檐角另有视差。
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
            0.09f, 0.89f, west ? 1.24f : 0.86f, Stone, west);
        PutBottom(room, "cradle", "Cradle_Bell_Hub_0001_1_pillar", face - inward * 0.97f,
            floor - 0.82f, -2.76f, 0.78f, 1.21f, Ink, west);
        PutBottom(room, "weave", "loom_jars_pile1_moss", face + inward * 1.68f, floor - 1.24f,
            1.9f, 0.72f, 0.82f, StoneDim, west);
    }

    private static void Nave(Transform room, float f)
    {
        float x = Sanctum.AltarX;
        float roof = f + Sanctum.HubHeight;
        Glow(room, x, f + 6.6f, 11f, 26f, 23f, new Color(0.42f, 0.58f, 0.76f, 0.49f));
        Recess(room, x, f, 8.9f, 19.2f);
        Vault.Rib(room, x, f - 0.6f, f + 7.11f, f + 12.16f, 1.7f, 22.04f, 0.64f, Patina);
        Put(room, "weave", "loom_arch_tiny_cap", x, roof - 0.54f, 1.68f, 1.23f, 0.79f, Stone);
        for (int side = -1; side <= 1; side += 2)
        {
            bool east = side > 0;
            float pillar = x + side * 11.35f;
            PutBottom(room, "weave", "Loom_Room_0030_10", pillar, f - 0.68f, 1.72f, 0.95f, 1.48f, Stone);
            PutBottom(room, "weave", "Weaver_shrine_0004_1_tall_pole_bg_basic", x + side * 8.93f, f - 1.2f,
                5.65f, 1.25f, 1.52f, StoneDim);
            Put(room, "core_glows", "black_fader_moon", pillar, f + 5.61f, 4.12f, 2.34f, 5.82f, Silk(0.62f));
            Glow(room, pillar, f + 1.9f, 2.4f, 8f, 6f, new Color(0.25f, 0.56f, 0.48f, 0.25f));
            PutBottom(room, "aspid", "Moss_clump_set", pillar - side * 0.46f, f - 1.21f, 1.49f,
                east ? 0.73f : 0.55f, east ? 0.76f : 0.58f, new Color(0.49f, 0.72f, 0.78f), east);
            PutBottom(room, "aspid", "grass_03_idle0000", pillar - side * 1.2f, f - 0.45f, 1.56f,
                1.05f, tint: StoneDim, flip: east);
            FloorLamp(room, x + side * 6.85f, f);
            PutTop(room, "weave", "Weaver_shrine_0004_1_moss", pillar - side * 2.4f, roof + 0.75f,
                1.76f, 0.8f, 0.75f, Rim, east);
            PutTop(room, "aspid", "moss__0021_stalacmoss", pillar - side * 1.25f, roof + 0.69f,
                1.53f, east ? 1.18f : 0.8f, east ? 0.79f : 0.55f, StoneDim, east);
            PutTop(room, "aspid", "moss__0022_stalacmoss", pillar + side * 0.28f, roof + 0.81f,
                -5.05f, 0.93f, east ? 1.17f : 0.88f, Ink, !east);
            PutTop(room, "weave", "weaver_arch_details_0003_1", pillar + side * 0.87f, f + (east ? 1.49f : 1.75f),
                -5.47f, 0.84f, 1.04f, Ink, east);
            PutTop(room, "aspid", "Moss_clump_set", pillar + side * 1.76f, f + 1.26f, -5.61f,
                0.88f, 0.9f, Ink, east);
            var eave = new Vector2(pillar - side * 2.19f, roof + 0.48f);
            LoomDrapery.Pennant(room, eave, 1.36f, side * 0.43f, east ? 5.2f : 6.4f, 1.59f, Rim);
            LoomDrapery.Pennant(room, eave, 1.35f, side * -0.64f, east ? 4.53f : 5.7f, 0.46f, Gold(0.59f));
            PutTop(room, "weave", "weaver_rag", pillar + side * 0.2f, roof + 0.73f,
                -3.84f, 1.24f, east ? 1.38f : 1.16f, Ink, !east);
        }
        Cocoon(room, x, f);
    }

    private static void Cocoon(Transform room, float x, float f)
    {
        const float z = 1.65f;
        float y = f + 8.3f;
        Glow(room, x, y, 5.6f, 13.5f, 17f, Gold(0.34f));
        Put(room, "cradle", "Cradle__0024_orb_backing", x, y + 0.22f, z + 0.03f, 0.16f, 0.19f,
            new Color(0.94f, 0.83f, 0.68f, 0.75f));
        Pulse(Put(room, "cradle", "Cradle__0022_orb_silk_mid", x, y + 0.22f, z + 0.01f,
            0.18f, 0.216f, Silk(0.67f)), 6.7f, 0.53f);
        PutTop(room, "cradle", "Cradle__0020_orb_web_hang_short", x, y - 0.36f, z + 0.05f,
            0.24f, 0.19f, Silk(0.61f));
        Put(room, "cradle", "Cradle__0021_orb_outer", x, y, z, 0.176f, 0.211f, Silk(0.95f));
        for (int side = -1; side <= 1; side += 2)
        {
            var pin = new Vector2(x + side * 0.69f, f + 12.14f);
            var shoulder = new Vector2(x + side * 1.28f, y + 1.47f);
            LoomDetail.Tie(room, pin, shoulder, z, 0.16f, side * -0.09f, Silk(0.91f));
            LoomDetail.Tie(room, pin, shoulder, z, 0.072f, side * 0.21f, Silk(0.65f));
            LoomDetail.Ring(room, pin.x, pin.y, z, 0.67f, new Color(0.94f, 0.79f, 0.54f));
        }
        Pulse(Glow(room, x, y - 0.25f, z - 0.03f, 4.3f, 6.3f, Gold(0.47f)), 6.7f, 0.71f);
        Pulse(Glow(room, x, y - 0.64f, z - 0.04f, 2.75f, 2.86f, Silk(0.47f)), 6.7f, 0.49f);
        Put(room, "weave", "weaver_shrine_light", x, f + 3.65f, 2.53f, 1.4f, -0.98f,
            new Color(1f, 0.9f, 0.76f, 0.25f));
        Glow(room, x, f + 3.16f, 2.6f, 6.2f, 12.4f, new Color(1f, 0.92f, 0.73f, 0.37f));
        Glow(room, x, f + 0.36f, 0.96f, 10.2f, 2.35f, Gold(0.46f));
        Shed(room, new Vector2(x, y - 1.86f), z, 5.79f, new Color(1f, 0.94f, 0.8f, 0.89f));
    }

    private static void Wings(Transform room, float f)
    {
        float roof = f + Sanctum.HubHeight;
        for (int side = -1; side <= 1; side += 2)
        {
            bool east = side > 0;
            float gate = east ? Sanctum.HubGateX : Sanctum.HubAtriumGateX;
            float bay = east ? 46.8f : 15.65f;
            Color sky = east ? Moon : Sunset;
            Vault.Rib(room, gate, f - 0.3f, f + 7.59f, f + 11.47f, 1.82f, east ? 9.1f : 7.87f, 0.47f, Patina);
            Vault.Rib(room, bay, f - 0.3f, f + 6.18f, f + (east ? 9.18f : 9.75f), 1.84f,
                east ? 7.54f : 6.48f, 0.4f, Patina);
            Glow(room, gate, f + 5.8f, 8.2f, 17f, 20.8f, sky);
            PutBottom(room, "weave", "weaver_window_medium_0000_1", gate, f - 1.56f, 7.86f, 1.55f, 1.13f, StoneDim, east);
            Glow(room, bay, f + 4.6f, 5.9f, 9.8f, 15.3f, sky);
            PutBottom(room, "weave", "weaver_window_medium_0000_1", bay, f - 0.89f, 5.64f, 1.12f, 0.89f,
                new Color(0.46f, 0.52f, 0.6f, 0.28f), !east);
            PutTop(room, "weave", "Loom_Room_0034_6_thin", bay, roof + 0.38f, 1.81f,
                0.88f, east ? 1.06f : 0.95f, Stone, east);
            PutTop(room, "weave", "loom_arch_tiny_flat", bay, roof + 0.33f, 0.14f, east ? 1.54f : 1.4f, 1.12f, Rim, east);
            Put(room, "weave", "weaver_shrine_light", bay, f + 5.2f, 4.41f, 1.58f, 1.09f,
                sky, east, east ? 13f : -12f);
            Motes(room, new Rect(bay - 2.2f, f + 1.2f, 4.4f, 6.8f), 2.19f, east ? Silk(0.57f) : Gold(0.71f),
                8, 0.054f, 0.116f, 0.23f);
        }

        PutBottom(room, "cradle", "cradle_harp_small", 15.19f, f - 0.59f, 3.1f, 0.81f, 0.69f, Stone);
        Glow(room, 15.19f, f + 4.1f, 3.28f, 7.2f, 10f, Gold(0.31f));
        PutBottom(room, "weave", "weaver_scroll_pile_type_02", 15.45f, f - 0.43f, 2.15f, 0.69f, 0.73f, StoneDim);
        PutBottom(room, "weave", "spool_weaver_small", 17.94f, f - 0.25f, 1.88f, 0.85f, tint: Stone);
        Archive(room, 46.65f, f, true);
        PutBottom(room, "weave", "spool_weaver_small", 49.34f, f - 0.38f, 2.06f, 0.84f, tint: StoneDim, flip: true);
        PutTop(room, "aspid", "moss_stalac_long_hang_0002_1", 49.88f, roof + 0.28f, 0.62f, 0.93f, 0.83f, Stone);
    }

    private static void Foreground(Transform room, float floor)
    {
        float roof = floor + Sanctum.HubHeight;
        for (int i = 0; i < 9; i++)
        {
            float x = Sanctum.HubLeft + i * 7.5f;
            PutTop(room, "weave", "Loom_Room_0014_26_front-bit", x, floor - 0.4f, -1.1f,
                1.07f, 0.89f, Rim, i % 2 == 0);
            Put(room, "core_glows", "black_fader_moon", x, floor - 1.72f, -2.76f, 6.6f, 1.6f, Silk(0.72f));
            Put(room, "core_glows", "black_fader_moon", x, roof + 0.64f, -1.96f, 6.8f, 1.47f, Silk(0.79f));
        }
        foreach (float x in new[] { 3.4f, 11.9f, 19.6f, 42.5f, 51.2f, 60.2f })
        {
            bool east = x > Sanctum.AltarX;
            PutTop(room, "weave", "Loom_Room_0034_6_short", x, roof + 0.99f, -3.8f, 1.1f, 0.93f, Ink, east);
            if (x < 5f || x > 41f)
            {
                PutTop(room, "aspid", "moss_stalac_long_hang_0002_1", x + 0.96f, roof + 0.95f, -3.1f,
                    0.88f, 0.65f, Ink, east);
            }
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

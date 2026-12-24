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
                PutTop(t, "aspid", "moss_stalac_long_hang_0002_1", x + side * 3.74f,
                    f + Sanctum.UnderSlab + 0.61f, 3.4f, 0.68f, east ? 0.61f : 0.91f, Moss, east);
            }
            else
            {
                PutBottom(t, "weave", "spool_weaver_small", jamb + side * 0.38f, f - 0.47f,
                    1.92f, 0.88f, tint: StoneDim, flip: east);
                PutTop(t, "cradle", "cradle_floor__0000_1_web_mound2", jamb + side * 1.14f, f + 0.24f,
                    -3.8f, 0.76f, 0.88f, StoneDim, east);
                var ring = new Vector2(x + side * 1.84f, f + (east ? 8.76f : 7.85f));
                var pin = new Vector2(x + side * 0.46f, f + Sanctum.UnderSlab + 0.44f);
                LoomDetail.Tie(t, pin, ring, 1.72f, 0.1f, -side * 0.23f, Silk(0.66f));
                LoomDetail.Tie(t, pin + Vector2.right * (side * 3.27f), ring, 1.72f, 0.07f, side * 0.31f, Silk(0.72f));
                LoomDetail.Ring(t, ring.x, ring.y, 1.71f, 0.61f, Gold(0.88f));
                LoomDrapery.Pennant(t, ring, 1.72f, side * -0.36f, 3.24f, 0.72f, Silk(0.76f));
                LoomDrapery.Pennant(t, ring, 1.72f, side * 0.27f, 3.69f, 0.21f, Silk(0.7f));
                Shed(t, ring, 1.72f, 6.3f, Silk(0.65f));
            }
        }
        Pier(t, x, f, lower);
        if (lower)
        {
            PutBottom(t, "weave", "Weaver_shrine_workbench_large_0001_1", x, f - 0.6f, 2.22f, 0.8f, 0.83f, Stone);
            Glow(t, x, f + 2.62f, 2.16f, 9.8f, 5.7f, Gold(0.24f));
            Shed(t, new Vector2(x, f + 8.5f), 2.3f, 5.8f, Gold(0.79f));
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
        float roof = f + Sanctum.AtriumTopHeight;
        // 最高一层的拱口延伸到画幅以上。远光落在幕布之后，门柱和门楣保留深色轮廓。
        // 远景的底沿向上收，避免从下一层的穹顶看到天光。
        Glow(t, x, f + 8.9f, 9.86f, 47f, 16.2f, new Color(0.59f, 0.76f, 1f, 0.87f));
        Glow(t, x, f + 11.8f, 9.77f, 28f, 22f, new Color(1f, 0.77f, 0.49f, 0.94f));
        Glow(t, x, f + 8.6f, 8.9f, 26f, 15.6f, new Color(1f, 0.94f, 0.83f, 0.68f));
        Put(t, "core_glows", "Fog", x, f + 5.3f, 8.6f, 3.3f, 1.87f,
            new Color(0.76f, 0.9f, 1f, 0.56f));
        Vault.Rib(t, x, f - 0.85f, f + 9.7f, roof + 4.68f, 5.9f, 24.8f, 0.88f, Slate);
        Vault.Rib(t, x, f - 0.58f, f + 8.4f, roof + 2.3f, 2.91f, 20.2f, 0.65f, Stone);
        for (int side = -1; side <= 1; side += 2)
        {
            bool east = side > 0;
            Vector3 clasp = Clasp(x, f, side);
            float post = clasp.x;
            var haze = new Color(0.35f, 0.42f, 0.59f, 0.46f);
            Vault.Spire(t, x + side * 7.06f, f + 0.5f, 8.26f, east ? 4.78f : 6.83f, 0.83f, haze);
            Vault.Spire(t, x + side * 9.74f, f + 0.5f, 8.24f, east ? 8.16f : 5.52f, 1.13f, haze);
            Glow(t, x + side * 6.73f, f + 6.44f, 7.4f, 13f, 11.98f, new Color(1f, 0.83f, 0.58f, 0.72f));
            Sunlight(t, new Vector2(x + side * 1.2f, roof + 0.65f),
                new Vector2(x + side * 9.26f, f - 0.32f), 6.93f, 5.7f, 0.31f);
            Sunlight(t, new Vector2(x + side * 2.86f, roof + 0.65f),
                new Vector2(x + side * 12.3f, f - 0.32f), 6.86f, 1.1f, 0.46f);
            Put(t, "core_glows", "town_layered_0027_10", x + side * 7.01f, f + (east ? 3.72f : 3.54f), 6.7f,
                2.94f, 1.11f, new Color(0.71f, 0.81f, 0.96f, 0.57f), east, -side * 3f);
            Glow(t, x + side * 7.5f, f + 2.6f, 5.52f, 11f, 4.9f, new Color(0.58f, 0.71f, 0.93f, 0.44f));
            Motes(t, new Rect(x + side * 6.4f - 2.6f, f + 1.1f, 5.2f, 12.9f), 4.7f,
                new Color(1f, 0.94f, 0.77f, 0.96f), 17, 0.062f, 0.16f, 0.42f);

            PutBottom(t, "weave", "Loom_Room_0030_10", post, f - 0.67f, 2.81f, 1.35f, 1.87f, Slate, east);
            PutBottom(t, "weave", "Crest_Shrine_walls_extra_0001_1_thin_pillar", post + side * 2.2f,
                f - 0.95f, 4.27f, 1.48f, 2.17f, StoneDim, east);
            Curtain(t, clasp, roof, side);

            PutTop(t, "weave", "weaver_arch_details_0003_1", x + side * 9.5f, f + 1.83f,
                -5.6f, 0.82f, 0.96f, Ink, east);
            PutTop(t, "weave", "weaver_rag", post + side * 1.2f,
                roof + 0.55f, -5.16f, 1.34f, east ? 1.16f : 1.42f, Ink, !east);
        }
        Glow(t, x, f + 1.2f, 2.63f, 28f, 4.1f, new Color(1f, 0.86f, 0.67f, 0.42f));
    }

    private static void Sunlight(Transform room, Vector2 from, Vector2 to, float z, float width, float intensity)
    {
        var ray = new LoomDetail.Strip(12, 5);
        var tint = new Color(1f, 0.96f, 0.79f, intensity);
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;
            var p = (to - from) * t;
            var radius = Vector2.right * (width * (0.24f + t * 0.71f));
            float strength = Mathf.Sin(t * Mathf.PI);
            ray.Vertex(p - radius, tint, 1f, 0f);
            ray.Vertex(p - radius * 0.57f, tint, 1f, strength * 0.81f);
            ray.Vertex(p, tint, 1f, strength);
            ray.Vertex(p + radius * 0.57f, tint, 1f, strength * 0.81f);
            ray.Vertex(p + radius, tint, 1f, 0f);
        }
        ray.Draw("Daylight", room, new Vector3(from.x, from.y, z));
    }

    internal static Vector3 Clasp(float x, float floor, float side) =>
        new(x + side * 10.42f, floor + 6.4f, 2.32f);

    private static void Curtain(Transform t, Vector3 pin, float roof, int side)
    {
        float z = pin.z + 0.01f;
        Vector2 clasp = pin;
        var silk = new Color(0.86f, 0.9f, 0.99f, 0.76f);
        var lining = new Color(0.5f, 0.55f, 0.78f, 0.84f);
        var crown = new Vector2(pin.x - side * 2.36f, roof + 1.1f);
        LoomDrapery.Veil(t, crown + Vector2.right * (side * 3.62f), clasp, z, 8.4f, lining);
        LoomDrapery.Veil(t, crown, clasp, z, 10.4f, silk);
        var cord = crown - Vector2.right * (side * 6.41f);
        LoomDetail.Tie(t, cord, clasp, z, 0.08f, -side * 1.15f, Silk(0.84f));
        LoomDetail.Tie(t, cord, clasp, z, 0.13f, -side * 1.43f, Gold(0.76f));
        LoomDetail.Tie(t, crown, clasp, z, 0.07f, -side * 0.52f, Silk(0.69f));
        LoomDrapery.Pennant(t, clasp, z, side * 1.6f, 5.96f, 3.42f, lining);
        LoomDrapery.Pennant(t, clasp, z, -side * 0.93f, 4.68f, 1.43f, silk);
        LoomDrapery.Pennant(t, clasp, z, -side * 1.6f, 5.21f, 0.21f, Gold(0.94f));
        LoomDetail.Ring(t, pin.x, pin.y, pin.z, 0.96f, Gold(1f));
        Glow(t, clasp.x, clasp.y, z - 0.02f, 2.47f, 2.47f, Gold(0.45f));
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

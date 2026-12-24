using UnityEngine;

namespace Godhome;

internal static class Vault
{
    private static readonly (float Height, float Radius)[] SpireProfile =
    {
        (1f, 0f), (0.968f, 0.095f), (0.951f, 0.2f), (0.94f, 0.14f),
        (0.91f, 0.2f), (0.865f, 0.37f), (0.837f, 0.53f), (0.821f, 0.8f),
        (0.81f, 0.8f), (0.802f, 0.64f), (0.75f, 0.55f), (0.73f, 0.57f),
        (0.693f, 0.68f), (0.69f, 1f), (0.68f, 1f), (0.67f, 0.91f),
        (0.58f, 0.6f), (0.47f, 0.56f), (0.19f, 0.71f), (0f, 0.94f)
    };

    internal static void Spire(Transform room, float x, float floor, float z, float height, float width, Color tint)
    {
        var tower = new LoomDetail.Strip(SpireProfile.Length - 1, 7);
        foreach (var (t, radius) in SpireProfile)
        {
            var p = new Vector2(0f, t * height);
            var span = Vector2.right * (width * radius);
            float fog = Mathf.SmoothStep(0f, 1f, 2f * t);
            float light = t is > 0.69f and < 0.803f ? 1.37f : 0.78f;
            tower.Vertex(p - span, tint, 0.73f, 0f);
            tower.Vertex(p - span * 0.85f, tint, 1f, fog);
            tower.Vertex(p - span * 0.53f, tint, 0.6f, fog);
            tower.Vertex(p, tint, light, fog);
            tower.Vertex(p + span * 0.51f, tint, 0.66f, fog);
            tower.Vertex(p + span * 0.86f, tint, 0.75f, fog);
            tower.Vertex(p + span, tint, 0.75f, 0f);
        }
        tower.Draw("Distant spire", room, new Vector3(x, floor, z));
    }

    // 垂尖、环箍和起拱处的宽度都向净空以外变化，保留拱下各形态共用的轮廓。
    private static readonly (float Y, float Width, float Light)[] Stem =
    {
        (0f, 0f, 0.87f), (0.074f, 0.6f, 0.91f), (0.104f, 0.81f, 1f),
        (0.124f, 0.62f, 0.68f), (0.14f, 0.73f, 0.96f), (0.16f, 0.63f, 0.4f),
        (0.22f, 0.48f, 0.83f), (0.46f, 0.39f, 0.81f), (0.72f, 0.49f, 0.69f),
        (0.835f, 0.68f, 0.71f), (0.858f, 0.91f, 1f), (0.883f, 0.7f, 0.42f),
        (0.902f, 0.88f, 0.89f), (0.941f, 0.73f, 0.68f), (1f, 0.78f, 0.82f)
    };

    internal static void Rib(Transform parent, float x, float bottom, float spring, float top,
        float z, float width, float thickness, Color tint, float crown = 0f)
    {
        const int bends = 32;
        int steps = Stem.Length - 1 + bends;
        float crownHeight = Mathf.Max(1.25f * thickness, crown);
        var strip = new LoomDetail.Strip(2 * steps, 9);
        for (int i = -steps; i <= steps; i++)
        {
            float side = i < 0 ? -1f : 1f;
            int j = steps - Mathf.Abs(i);
            float horizontal, height, rise, gauge, light;
            if (j < Stem.Length)
            {
                (float y, gauge, light) = Stem[j];
                horizontal = side;
                height = (spring - bottom) * y;
                rise = 0f;
            }
            else
            {
                // 两侧三次曲线在起拱处竖直，在拱冠共用一个横截面，故内外两条棱都密合。
                float t = 1f - (float)Mathf.Abs(i) / bends;
                horizontal = side * (1f - t * t * (2f - t));
                rise = t * (1.68f - t * (1.8f - 1.12f * t));
                height = spring - bottom + (top - spring) * rise;
                gauge = 0.78f + t * (0.41f - t * 0.21f);
                light = 0.79f + 0.11f * Mathf.Cos(11f * t) - 0.14f * horizontal;
            }
            Vector2 inside = new(horizontal * width * 0.5f, height);
            Vector2 outward = new(horizontal * thickness, rise * crownHeight);
            Vector2 a = inside + outward * ((1f - gauge) * 0.5f);
            Vector2 b = outward * gauge;
            strip.Vertex(a, tint, 0.03f, 0f);
            strip.Vertex(a + b * 0.09f, tint, 0.055f);
            strip.Vertex(a + b * 0.22f, tint, 0.84f * light);
            strip.Vertex(a + b * 0.33f, tint, 0.34f * light);
            strip.Vertex(a + b * 0.49f, tint, 0.068f);
            strip.Vertex(a + b * 0.7f, tint, 0.45f * light);
            strip.Vertex(a + b * 0.78f, tint, 0.23f * light);
            strip.Vertex(a + b * 0.91f, tint, 0.038f);
            strip.Vertex(a + b, tint, 0.028f, 0f);
        }
        strip.Draw("Vault rib", parent, new Vector3(x, bottom, z));
    }
}

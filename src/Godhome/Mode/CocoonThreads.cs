using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class CocoonThreads
{
    private static readonly Color[] Silks =
    {
        new(0.58f, 0.85f, 1f), new(1f, 0.76f, 0.30f), new(1f, 0.38f, 0.30f),
    };

    // 每档各织一圈。读旧档时把未分档的胜利计入素织，不补建未挑战过的记录。
    internal static void Dress(Transform room, GodhomeSaveData records)
    {
        var center = new Vector2(Sanctum.AltarX, Sanctum.FloorY + 8.3f);
        int[] counts = new int[Silks.Length];
        foreach (BossDef boss in BossCatalog.All)
        {
            if (records.Bosses.TryGetValue(boss.Id, out BossRecord? record))
            {
                for (int tier = 0; tier < counts.Length; tier++)
                {
                    if (record.ClearsAt(tier) > 0)
                    {
                        counts[tier]++;
                    }
                }
            }
        }
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] > 0)
            {
                Weave(room, center, i, (float)counts[i] / BossCatalog.All.Count);
            }
        }
        foreach (PantheonDef p in PantheonCatalog.All)
        {
            if (!records.PantheonDone(p.Id)) continue;
            if (p.Requires.Length == 0)
            {
                float side = p.Order % 2 == 0 ? -1f : 1f;
                var pin = center + new Vector2(side * 0.69f, 3.84f);
                var shoulder = center + new Vector2(side * 1.28f, 1.47f);
                float t = p.Order < 2 ? 0.36f : 0.71f;
                Vector2 knot = Vector2.Lerp(pin, shoulder, t)
                    + Vector2.Perpendicular(shoulder - pin).normalized * (4f * t * (1f - t) * side * -0.09f);
                Bead(room, knot, Gold(1f), 0.38f);
            }
            else
            {
                Put(room, "weave", "power_rune", center.x, center.y + 0.64f, 1.52f, 0.39f, 0.44f,
                    new Color(0.43f, 0.27f, 0.15f));
                Bead(room, center + Vector2.up * 0.58f, Gold(1f), 0.46f);
            }
        }
    }

    private static void Weave(Transform parent, Vector2 center, int tier, float amount)
    {
        Color hue = Silks[tier];
        float low = 0.50f + tier * 0.42f;
        int samples = Mathf.CeilToInt(40f * amount);
        for (int side = -1; side <= 1; side += 2)
        {
            var strip = new LoomDetail.Strip(samples, 5);
            Vector2 p = default;
            for (int i = 0; i <= samples; i++)
            {
                float t = amount * i / samples;
                float q = t * Mathf.PI * 0.5f;
                p = new Vector2(side * (1.57f - 0.08f * tier) * Mathf.Sin(q), -low * Mathf.Cos(q) + 0.14f * t);
                Vector2 across = new Vector2(-side * low * Mathf.Sin(q), 1.56f * Mathf.Cos(q)).normalized * 0.068f;
                strip.Vertex(p - across, hue, 0.34f, 0f);
                strip.Vertex(p - across * 0.72f, hue, 0.34f);
                strip.Vertex(p, hue, 1f);
                strip.Vertex(p + across * 0.32f, Color.white, 1f);
                strip.Vertex(p + across, hue, 0.57f, 0f);
            }
            strip.Draw("Memory silk", parent, new Vector3(center.x, center.y, 1.56f));
            if (amount > 0.09f)
            {
                Bead(parent, center + p, hue, 0.19f);
            }
        }
        Bead(parent, center + Vector2.down * low, hue, amount >= 1f ? 0.4f : 0.27f);
    }

    private static void Bead(Transform parent, Vector2 p, Color tint, float width)
    {
        LoomDetail.Ring(parent, p.x, p.y, 1.53f, width, tint);
        var bead = VictoryMarks.Spark(parent, new Vector3(p.x, p.y, 1.57f), tint, width * 1.9f);
        Pulse(bead, 3.8f, 0.56f, phase: p.y);
    }
}

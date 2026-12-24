using UnityEngine;
using UnityEngine.Rendering;

namespace Godhome;

/// <summary>横向褶子随经线一起收束。上缘固定，系在环上的帘子还要固定下缘。</summary>
internal sealed class LoomDrapery : MonoBehaviour
{
    private const int Rows = 22;
    private Mesh mesh = null!;
    private MeshRenderer surface = null!;
    private Vector3[] rest = null!, bent = null!;
    private int stride;
    private float phase, breeze, frequency;
    private bool tied;

    internal static void Veil(Transform room, Vector2 top, Vector2 clasp, float z, float span, Color tint)
    {
        Hang(room, top, clasp, z, span, 0.38f, tint, true);
    }

    internal static void Pennant(Transform room, Vector2 top, float z, float lean, float length, float width, Color tint)
    {
        Hang(room, top, top + new Vector2(lean, -length), z, 0.19f * width, width, tint, false);
    }

    private static void Hang(Transform room, Vector2 top, Vector2 hem, float z, float start, float end, Color tint, bool tied)
    {
        Vector2 axis = hem - top;
        int folds = tied ? 8 : Mathf.Min(3, Mathf.CeilToInt(end * 1.7f));
        int divisions = (tied ? 13 : 8) * folds;
        var strip = new LoomDetail.Strip(Rows, divisions + 1);
        float seed = top.x * 1.49f + top.y * 0.81f + z;
        for (int row = 0; row <= Rows; row++)
        {
            float t = (float)row / Rows;
            float blend = tied ? t * t * (0.44f + 0.56f * t) : t * (1.64f - 0.64f * t);
            float width = Mathf.Lerp(start, end, blend);
            for (int col = 0; col <= divisions; col++)
            {
                float u = (float)col / divisions;
                float across = u + 0.018f * Mathf.Sin(u * 4f * Mathf.PI) * Mathf.Sin(seed + 2f * t);
                float wave = across * folds * 2f * Mathf.PI + 1.18f * Mathf.Sin(seed + 11f * u);
                float fold = (0.5f + 0.5f * Mathf.Cos(wave)) * (0.77f + 0.23f * Mathf.Sin(wave * 0.5f));
                float dist = Mathf.Min(u, 1f - u);
                float rim = Mathf.Clamp01(2f - dist * divisions);
                float glint = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(wave - 0.63f)), 18f);
                float light = 0.22f + 0.53f * fold + 0.31f * rim + 0.28f * glint;
                float coverage = (0.48f + 0.38f * fold + 0.34f * rim) * Mathf.Clamp01(dist * divisions);
                float x = axis.x * blend + (across - 0.5f) * width;
                float y = axis.y * t;
                if (!tied)
                {
                    // 纵向错开的穗尖用透明度收边。网格横排保持水平，窄丝大幅侧摆时也不会翻面。
                    float tip = Mathf.Abs(2f * u - 1f);
                    float edge = 1f - tip * tip * 0.19f - 0.056f * fold;
                    coverage *= Mathf.Clamp01(13f * (edge - t));
                }
                strip.Vertex(new Vector2(x, y), tint, light, coverage);
            }
        }

        var filter = strip.Draw(tied ? "Silk veil" : "Silk fringe", room, new Vector3(top.x, top.y, z));
        var cloth = filter.gameObject.AddComponent<LoomDrapery>();
        cloth.mesh = filter.sharedMesh;
        cloth.surface = filter.GetComponent<MeshRenderer>();
        cloth.stride = divisions + 1;
        cloth.rest = cloth.mesh.vertices;
        cloth.bent = new Vector3[cloth.rest.Length];
        cloth.phase = seed;
        cloth.tied = tied;
        cloth.breeze = -axis.y * (tied ? 0.009f : 0.042f);
        cloth.frequency = Mathf.Sqrt(14f / -axis.y);
        var bounds = cloth.mesh.bounds;
        bounds.Expand(new Vector3(3f * cloth.breeze, 0f, 0f));
        cloth.mesh.bounds = bounds;
        cloth.mesh.MarkDynamic();
    }

    private void Update()
    {
        if (!surface.isVisible || Time.deltaTime <= 0f)
        {
            return;
        }
        float clock = Time.time;
        // 同一系环上的丝穗承受同一阵风，长穗回摆更慢。
        float gust = clock * frequency - phase * 0.63f;
        for (int row = 0; row <= Rows; row++)
        {
            float t = (float)row / Rows;
            float weight = tied ? 4f * t * (1f - t) : t * t;
            float wave = Mathf.Sin(clock * 1.14f + phase - 1.9f * t);
            float wind = breeze * weight * (0.78f * wave + 0.44f * Mathf.Sin(gust - 3.8f * t));
            for (int i = row * stride; i < (row + 1) * stride; i++)
            {
                bent[i] = rest[i];
                bent[i].x += wind;
            }
        }
        mesh.SetVertices(bent, 0, bent.Length, MeshUpdateFlags.DontRecalculateBounds);
    }
}

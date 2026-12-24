using UnityEngine;

namespace Godhome;

// 每个发射面的一次扬尘只占一个网格。由台面局部坐标和时间直接求位置，掉帧也能落在同一个轨迹上。
internal sealed class LiftDust : MonoBehaviour
{
    private struct Grain
    {
        internal float Delay, Lifetime, Radius, Side, Reach, Rise, Drift;
        internal bool Ground;
    }

    private Grain[] grains = null!;
    private Mesh mesh = null!;
    private Vector3[] vertices = null!;
    private Color32[] colors = null!;
    private TravelPhase phase;
    private bool front;

    internal static LiftDust? Create(Transform parent, TravelPhase phase, bool front)
    {
        if (SanctumArt.Get("core_glows", "white_fader_soft") is not Sprite sprite)
        {
            return null;
        }
        var go = new GameObject(front ? "Footfall" : "Updraft");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, front ? -0.34f : 0.32f);
        var dust = go.AddComponent<LiftDust>();
        dust.front = front;
        dust.phase = phase;
        dust.Setup(sprite);
        return dust;
    }

    private void Setup(Sprite sprite)
    {
        int count = phase switch
        {
            TravelPhase.Arrival => front ? 36 : 55,
            TravelPhase.Charge => 27,
            _ => 18,
        };
        grains = new Grain[count];
        vertices = new Vector3[count * 4];
        colors = new Color32[count * 4];
        var uv = new Vector2[count * 4];
        var indices = new int[count * 6];
        var random = new System.Random(count * 37);
        float Sample(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        Vector4 rect = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
        for (int i = 0; i < count; i++)
        {
            bool low = phase == TravelPhase.DoorArrival || (front && i % 3 == 0);
            grains[i] = new Grain
            {
                Ground = low,
                Delay = low ? Sample(0f, 0.07f) : Sample(0f, 0.19f),
                Lifetime = low ? Sample(0.20f, 0.44f) : Sample(0.56f, 1.09f),
                Radius = low ? Sample(0.10f, 0.28f) : front ? Sample(0.09f, 0.20f) : Sample(0.052f, 0.15f),
                Side = (i % 2 == 0 ? 1f : -1f) * Sample(0.16f, 1f),
                Reach = low ? Sample(0.58f, 1.5f) : Sample(1.26f, 3.94f),
                Rise = low ? Sample(0.16f, 0.68f) : Sample(1.35f, 6.25f),
                Drift = Sample(-0.29f, 0.29f),
            };
            int v = i * 4;
            uv[v] = new Vector2(rect.x, rect.y);
            uv[v + 1] = new Vector2(rect.x, rect.w);
            uv[v + 2] = new Vector2(rect.z, rect.w);
            uv[v + 3] = new Vector2(rect.z, rect.y);
            int j = i * 6;
            indices[j] = indices[j + 3] = v;
            indices[j + 1] = v + 1;
            indices[j + 2] = indices[j + 4] = v + 2;
            indices[j + 5] = v + 3;
        }
        mesh = new Mesh { name = "Silk motes" };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = indices;
        mesh.bounds = new Bounds(Vector3.up * 3.8f, new Vector3(13f, 9f, 1f));
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var batch = gameObject.AddComponent<MeshRenderer>();
        batch.sharedMaterial = Sanctum.ScreenLight != null ? Sanctum.ScreenLight : Sanctum.RefMaterial;
        batch.sortingLayerID = Sanctum.RefLayer;
        batch.sortingOrder = Sanctum.RefOrder;
        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", sprite.texture);
        batch.SetPropertyBlock(block);
    }

    internal void At(float elapsed)
    {
        bool gather = phase == TravelPhase.Charge;
        for (int i = 0; i < grains.Length; i++)
        {
            ref Grain g = ref grains[i];
            float t = gather ? (elapsed / SanctumLift.ChargeSeconds - g.Delay * 2.8f) : (elapsed - g.Delay) / g.Lifetime;
            t = Mathf.Clamp01(t);
            float u = t * (2f - t);
            float x = g.Side * (gather ? 3.7f - t * 2.9f : 1.46f + u * g.Reach);
            float y = g.Rise * (gather ? t * t : u - 0.18f * t * t);
            if (g.Ground)
            {
                x = Mathf.Sign(g.Side) * (1.78f + g.Side * 0.38f + u * g.Reach);
                y = g.Rise * 4f * t * (1f - t);
            }
            Vector3 p = new(x + g.Drift * Mathf.Sin(t * 5.4f), y + 0.12f);
            float streak = gather ? 1f + 2.46f * t : 1f;
            Vector3 a = Vector3.right * (g.Radius * (g.Ground ? 2.4f : 1f));
            Vector3 b = Vector3.up * (g.Radius * streak);
            int v = 4 * i;
            vertices[v] = p - a - b;
            vertices[v + 1] = p - a + b;
            vertices[v + 2] = p + a + b;
            vertices[v + 3] = p + a - b;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(7f * t, 2.35f * (1f - t)));
            Color tint = g.Ground ? new Color(0.78f, 0.74f, 0.67f, 0.45f * fade) : new Color(1f, 0.93f, 0.7f, fade);
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = tint;
        }
        mesh.SetVertices(vertices, 0, vertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetColors(colors);
    }

    private void OnDestroy() => Destroy(mesh);
}

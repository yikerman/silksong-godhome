using System.Collections;
using UnityEngine;

namespace Godhome;

/// <summary>一幅连续的丝帘。每根丝的两端固定，中段随风和交互张开，亮点沿丝线行进。</summary>
internal sealed class SilkCurtain : MonoBehaviour
{
    private const int Pairs = 5;
    private const int Steps = 48;
    private const int Columns = 7;
    private const int PerThread = (Steps + 1) * Columns;
    private static readonly float[] CrossSection = { -0.18f, -0.052f, -0.021f, 0f, 0.021f, 0.052f, 0.18f };
    private static readonly float[] Falloff = { 0f, 0.08f, 0.4f, 1f, 0.4f, 0.08f, 0f };

    private readonly Vector3[] vertices = new Vector3[2 * Pairs * PerThread];
    private readonly Color32[] colors = new Color32[2 * Pairs * PerThread];
    private Mesh mesh = null!;
    private MeshRenderer surface = null!;
    private SpriteRenderer? glow;
    private Color tint;
    private float height;
    private float direction;
    private float phase;
    private float focus;
    private bool nearby;
    private float plucked = float.NegativeInfinity;

    internal static SilkCurtain Hang(SilkGate gate, float height, Color color, SpriteRenderer? glow)
    {
        var go = new GameObject("Silk");
        go.transform.SetParent(gate.transform, false);
        go.transform.localPosition = new Vector3(0f, 0.18f, 0.91f);
        var silk = go.AddComponent<SilkCurtain>();
        silk.height = height;
        silk.direction = gate.Way switch { Passage.Ascend => 1f, Passage.Descend => -1f, _ => 0f };
        silk.phase = Mathf.Repeat(gate.transform.position.x, 7f);
        silk.tint = color;
        silk.glow = glow;
        silk.Init();
        return silk;
    }

    private static readonly int[] Indices = Triangulate();

    private static int[] Triangulate()
    {
        var tris = new int[2 * Pairs * Steps * (Columns - 1) * 6];
        int index = 0;
        for (int i = 0; i < 2 * Pairs; i++)
        {
            for (int j = 0; j < Steps; j++)
            {
                for (int k = 0; k < Columns - 1; k++)
                {
                    int a = i * PerThread + j * Columns + k;
                    tris[index++] = a;
                    tris[index++] = a + Columns;
                    tris[index++] = a + 1;
                    tris[index++] = a + 1;
                    tris[index++] = a + Columns;
                    tris[index++] = a + Columns + 1;
                }
            }
        }
        return tris;
    }

    private void Init()
    {
        mesh = new Mesh { name = "Silk" };
        mesh.MarkDynamic();
        Weave();
        mesh.triangles = Indices;
        mesh.bounds = new Bounds(Vector3.up * (height * 0.5f), new Vector3(6f, height, 0.1f));
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        surface = gameObject.AddComponent<MeshRenderer>();
        surface.sharedMaterial = Sanctum.RefMaterial;
        surface.sortingLayerID = Sanctum.RefLayer;
        surface.sortingOrder = Sanctum.RefOrder;
        var props = new MaterialPropertyBlock();
        props.SetTexture("_MainTex", Texture2D.whiteTexture);
        surface.SetPropertyBlock(props);
    }

    internal void Focus(bool value) => nearby = value;
    internal void Pluck() => plucked = Time.time;

    internal void Flash(Vector3 at, bool arriving) => StartCoroutine(Flare(at, arriving));

    private IEnumerator Flare(Vector3 at, bool arriving)
    {
        var burst = new GameObject("Travel light");
        burst.transform.SetParent(transform, false);
        burst.transform.position = at;
        SpriteRenderer? pool = SanctumLayout.Glow(burst.transform, at.x, at.y, -0.28f, 5f, 8f, tint);
        var strands = new SpriteRenderer?[5];
        for (int i = 0; i < strands.Length; i++)
        {
            strands[i] = SanctumLayout.Put(burst.transform, "weave", "weaver_lift_travel0000", at.x + (i - 2) * 0.48f,
                at.y + (i % 2) * 0.64f, -0.26f, 0.16f, 0.35f + (i % 3) * 0.06f, tint);
        }
        float sign = direction == 0f ? 1f : direction;
        float duration = arriving ? 0.64f : 0.45f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float progress = Mathf.SmoothStep(0f, 1f, t / duration);
            float strength = arriving ? 1f - progress : progress;
            burst.transform.position = at + Vector3.up * (sign * (progress - (arriving ? 1f : 0f)));
            burst.transform.localScale = new Vector3(1.17f - strength * 0.62f, 0.6f + strength, 1f);
            Color c = tint;
            if (pool != null)
            {
                c.a = 0.52f * strength;
                pool.color = c;
            }
            c.a = 0.78f * strength;
            foreach (var line in strands)
            {
                if (line != null)
                {
                    line.color = c;
                }
            }
            yield return null;
        }
        Destroy(burst);
    }

    private void Update()
    {
        if (Time.deltaTime > 0f && surface.isVisible)
        {
            Weave();
        }
    }

    private void Weave()
    {
        float time = Time.time;
        float t = time + phase;
        focus = Mathf.MoveTowards(focus, nearby ? 1f : 0f, Time.deltaTime * 2.5f);
        float pulse = Mathf.Clamp01((time - plucked) / 0.9f);
        float strike = Mathf.Sin(Mathf.PI * pulse);
        float open = Mathf.SmoothStep(0f, 1f, focus) + strike;
        bool lift = direction != 0f;
        if (glow != null)
        {
            Color c = tint;
            c.a = 0.25f + 0.05f * Mathf.Sin(t * 1.35f) + 0.13f * open;
            glow.color = c;
        }

        for (int i = 0; i < Pairs * 2; i++)
        {
            float side = (i % 2 == 0) ? 1f : -1f;
            float lane = (i / 2) / (Pairs - 1f);
            float wave = t * (1.2f + lane * 0.25f) + i * 1.4f;
            float travel = t * (lift ? direction * 1.9f : 1.1f) + i * 2.4f;
            for (int j = 0; j <= Steps; j++)
            {
                float u = (float)j / Steps;
                float bow = Mathf.Sin(Mathf.PI * u);
                float sway = Mathf.Sin(wave - 5f * u) * (0.12f + 0.07f * lane);
                float radius = lift
                    ? 0.3f + lane * 1.4f - bow * (0.3f - 0.14f * open)
                    : (0.45f + 1.4f * lane) * (1f - u) + 0.18f * u
                        + bow * (0.64f * lane + 0.26f * open - 0.67f * Mathf.Sin(2f * Mathf.PI * u + lane * 2.4f));
                float x = side * radius + bow * sway;
                float glint = Mathf.Max(0f, Mathf.Cos(2f * Mathf.PI * u - travel));
                glint *= glint;
                glint *= glint;
                glint *= glint;
                float width = 0.85f + lane * 0.31f + glint * 0.88f + 0.16f * open;
                float alpha = (0.22f + 0.12f * lane + glint * 0.45f + open * 0.18f) * (0.4f + 0.6f * bow);
                Color color = Color.Lerp(tint, Color.white, 0.24f + 0.72f * glint);
                int row = i * PerThread + j * Columns;
                for (int k = 0; k < Columns; k++)
                {
                    vertices[row + k] = new Vector3(x + CrossSection[k] * width, u * height, 0f);
                    color.a = alpha * Falloff[k];
                    colors[row + k] = color;
                }
            }
        }
        mesh.vertices = vertices;
        mesh.colors32 = colors;
    }

    private void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
        }
    }
}

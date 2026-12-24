using UnityEngine;

namespace Godhome;

/// <summary>系环与丝共用支点所在的平面。用带状网格画到支点，镜头平移时不会露出丝束的断面。</summary>
internal sealed class LoomDetail : MonoBehaviour
{
    private Mesh mesh = null!;

    // 从下层抬头能看到楼板以上两格。板底放在近景，投影随观察方向移开上层的门槛。
    // 升降中的丝束用更高的 sorting order，始终画在板底前面。
    internal static void SlabShadow(Transform room, float left, float right, float landing)
    {
        var ink = new Color(0.009f, 0.011f, 0.023f);
        var slab = new Strip(1, 5);
        foreach (float x in new[] { left, right })
        {
            slab.Vertex(new Vector2(x, -3.05f), ink, 1f, 0f);
            slab.Vertex(new Vector2(x, -2.76f), ink, 1f, 0.76f);
            slab.Vertex(new Vector2(x, -2.5f), ink, 1f);
            slab.Vertex(new Vector2(x, -0.37f), ink, 1f);
            slab.Vertex(new Vector2(x, 0f), ink, 1f, 0f);
        }
        slab.Draw("Slab shadow", room, new Vector3(0f, landing, -9.8f));
    }

    // 锁区按常规屏宽留边。超宽画面能看到地板、光晕和近景伸出墙外的部分。
    // 沿可走平面的墙线向外遮，楼层之间共用一条连续的暗边。
    internal static void Sides(Transform room, float left, float right, float floor, float ceiling)
    {
        var ink = new Color(0.008f, 0.01f, 0.021f);
        foreach (int side in new[] { -1, 1 })
        {
            var wall = new Strip(1, 5);
            foreach (float y in new[] { -12f, ceiling - floor + 12f })
            {
                wall.Vertex(new Vector2(0f, y), ink, 1f, 0f);
                wall.Vertex(new Vector2(side * 0.36f, y), ink, 1f, 0.17f);
                wall.Vertex(new Vector2(side * 0.94f, y), ink, 1f, 0.9f);
                wall.Vertex(new Vector2(side * 1.34f, y), ink, 1f);
                wall.Vertex(new Vector2(side * Sanctum.AtriumGap * 0.5f, y), ink, 1f);
            }
            wall.Draw("Outside wall", room, new Vector3(side < 0 ? left : right, floor, 0f), 1);
        }
    }

    internal static void Ring(Transform parent, float x, float y, float z, float diameter, Color tint, Material? material = null)
    {
        const int steps = 48;
        var strip = new Strip(steps, 7);
        for (int i = 0; i <= steps; i++)
        {
            float angle = i * (2f * Mathf.PI / steps);
            var n = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float bevel = 0.5f + (n.y - n.x) * 0.34f;
            float r = diameter * (0.475f + 0.025f * Mathf.Cos(4f * angle));
            strip.Vertex(n * (r * 0.50f), tint, 0.055f, 0f);
            strip.Vertex(n * (r * 0.56f), tint, 0.055f);
            strip.Vertex(n * (r * 0.67f), tint, 0.14f + (1f - bevel) * 0.51f);
            strip.Vertex(n * (r * 0.72f), tint, 0.10f);
            strip.Vertex(n * (r * 0.83f), tint, 0.25f + bevel * 0.72f);
            strip.Vertex(n * (r * 0.94f), tint, 0.06f);
            strip.Vertex(n * r, tint, 0.06f, 0f);
        }
        strip.Draw("Eyelet", parent, new Vector3(x, y, z), material: material);
    }

    internal static void Tie(Transform parent, Vector2 from, Vector2 to, float z, float width, float bow, Color tint, Material? material = null)
    {
        Vector2 axis = to - from;
        Vector2 normal = Vector2.Perpendicular(axis).normalized;
        int steps = Mathf.Clamp(Mathf.CeilToInt(axis.magnitude * 6f), 12, 72);
        var strip = new Strip(steps, 7);
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float arch = 4f * t * (1f - t);
            Vector2 center = axis * t + normal * (arch * bow);
            Vector2 tangent = axis + normal * (4f * (1f - 2f * t) * bow);
            Vector2 half = Vector2.Perpendicular(tangent).normalized * (width * (0.65f - arch * 0.15f));
            float twist = 0.32f * Mathf.Sin(t * 5f * Mathf.PI);
            strip.Vertex(center - half, tint, 0.43f, 0f);
            strip.Vertex(center - half * 0.79f, tint, 0.52f);
            strip.Vertex(center - half * (0.52f + twist), tint, 0.93f);
            strip.Vertex(center - half * (0.13f + twist), tint, 0.40f);
            strip.Vertex(center + half * (0.28f - twist), tint, 1f);
            strip.Vertex(center + half * 0.76f, tint, 0.60f);
            strip.Vertex(center + half, tint, 0.48f, 0f);
        }
        strip.Draw("Bound silk", parent, new Vector3(from.x, from.y, z), material: material);
    }

    internal sealed class Strip
    {
        private readonly Vector3[] vertices;
        private readonly Color32[] colors;
        private readonly int[] triangles;
        private int cursor;

        internal Strip(int steps, int stride)
        {
            vertices = new Vector3[(steps + 1) * stride];
            colors = new Color32[vertices.Length];
            triangles = new int[steps * (stride - 1) * 6];
            int j = 0;
            for (int i = 0; i < steps; i++)
            {
                for (int k = 0; k < stride - 1; k++)
                {
                    int p = i * stride + k;
                    triangles[j++] = p;
                    triangles[j++] = p + 1;
                    triangles[j++] = p + stride;
                    triangles[j++] = p + stride;
                    triangles[j++] = p + 1;
                    triangles[j++] = p + stride + 1;
                }
            }
        }

        internal void Vertex(Vector3 p, Color tint, float light, float coverage = 1f)
        {
            vertices[cursor] = p;
            colors[cursor++] = new Color(tint.r * light, tint.g * light, tint.b * light, tint.a * coverage);
        }

        internal MeshFilter Draw(string name, Transform parent, Vector3 origin, int order = 0, Material? material = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = origin;
            var surface = go.AddComponent<MeshRenderer>();
            surface.sharedMaterial = material ?? Sanctum.RefMaterial;
            surface.sortingLayerID = Sanctum.RefLayer;
            surface.sortingOrder = Sanctum.RefOrder + order;
            var props = new MaterialPropertyBlock();
            props.SetTexture("_MainTex", Texture2D.whiteTexture);
            surface.SetPropertyBlock(props);
            var piece = new Mesh { name = name, vertices = vertices, colors32 = colors, triangles = triangles };
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = piece;
            go.AddComponent<LoomDetail>().mesh = piece;
            return filter;
        }
    }

    private void OnDestroy() => Destroy(mesh);
}

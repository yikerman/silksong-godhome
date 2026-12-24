using System.Collections.Generic;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

// 一对站台共用同一口井。井壁的可见度只取决于穿行位置，反向、掉帧和暂停都不用另算时序。
internal sealed class LiftShaft : MonoBehaviour
{
    private SilkGate lower = null!;
    private SilkGate upper = null!;
    private GameObject up = null!;
    private GameObject down = null!;
    private readonly List<(SpriteRenderer Rim, float Alpha)> rims = new();
    private readonly List<(SpriteRenderer Light, float Y)> seams = new();
    private MeshRenderer overhead = null!;
    private MeshRenderer recess = null!;
    private Mesh arch = null!;
    private Color32[] patina = null!;
    private Mesh shade = null!;
    private Color32[] inks = null!;
    private float focus;
    private float depth;
    private float bottom;
    private float height;

    internal static void Connect(SilkGate bottom, SilkGate top, GameObject rising, GameObject falling)
    {
        var shaft = bottom.gameObject.AddComponent<LiftShaft>();
        shaft.lower = bottom;
        shaft.upper = top;
        shaft.up = rising;
        shaft.down = falling;
        shaft.bottom = bottom.transform.position.y;
        shaft.height = top.transform.position.y - shaft.bottom;
        shaft.Build(bottom.transform.position.x, top.transform.position.y - 1.65f);
        shaft.Paint(0f, 0f);
    }

    private void Build(float x, float y)
    {
        // 阴影的中空和边缘分开调节，踏上时保留台心和提示，化光后才掩住两个楼层的接缝。
        var curtain = new LoomDetail.Strip(9, 2);
        foreach (float offset in new[] { -32f, -10f, -6.1f, -4f, -2.7f, 2.7f, 4f, 6.1f, 10f, 32f })
        {
            var ink = Mathf.Abs(offset) < 4f ? new Color(0.041f, 0.066f, 0.11f) : new Color(0.004f, 0.007f, 0.02f);
            curtain.Vertex(new Vector2(offset, -28f), ink, 1f);
            curtain.Vertex(new Vector2(offset, 28f), ink, 1f);
        }
        var screen = curtain.Draw("Lift recess", transform, new Vector3(x, y, -0.08f), 1);
        recess = screen.GetComponent<MeshRenderer>();
        shade = screen.sharedMesh;
        inks = shade.colors32;

        for (int side = -1; side <= 1; side += 2)
        {
            bool right = side > 0;
            for (int j = -14; j <= 14; j++)
            {
                float sy = y + j * 1.31f;
                float sx = x + side * 2.81f;
                Add(Put(transform, "weave", "Crest_Shrine_walls_extra_0001_1_elev_shaft",
                    sx, sy, -0.1f, 1.07f, 1f, Stone, right), 2);
                if (j % 3 == 0)
                {
                    var seam = Glow(transform, sx - side * 0.13f, sy + 0.51f, -0.11f, 0.86f, 0.71f, Gold(0f));
                    if (seam != null)
                    {
                        seam.sortingOrder = Sanctum.RefOrder + 3;
                        seams.Add((seam, sy));
                    }
                }
            }
        }
        for (int j = -2; j <= 2; j++)
        {
            Add(Put(transform, "weaver_lift", "weaver_lift_glows_0001_1", x, y + 6.1f * j,
                -0.18f, 1.06f, 1.12f, new Color(0.96f, 0.85f, 0.63f, 0.33f), rot: j % 2 == 0 ? 0f : 180f), 2);
        }
        Add(Glow(transform, x, y, -0.2f, 7.7f, 34f, new Color(0.94f, 0.84f, 0.68f, 0.39f)), 2);
        // 近处横梁两端插进井壁，拱尖和细腰只在光束前留一条剪影。
        var lintel = new LoomDetail.Strip(64, 5);
        var stone = new Color(0.058f, 0.063f, 0.078f);
        for (int i = -32; i <= 32; i++)
        {
            float u = Mathf.Abs(i / 32f);
            float sx = i * 0.123f;
            float fold = Mathf.Exp(-Mathf.Abs(sx) * 4.6f);
            float edge = u * u * u;
            float baseY = 0.59f - 1.65f * edge - fold * 1.05f;
            float cap = 0.77f + 0.65f * edge + 0.57f * Mathf.Pow(1f - u, 5f) + fold * 0.15f;
            lintel.Vertex(new Vector2(sx, baseY), stone, 0.12f, 0f);
            lintel.Vertex(new Vector2(sx, baseY + 0.05f), stone, 0.16f);
            lintel.Vertex(new Vector2(sx, cap - 0.09f), stone, 0.08f);
            lintel.Vertex(new Vector2(sx, cap - 0.05f), stone, 1f);
            lintel.Vertex(new Vector2(sx, cap), stone, 0f, 0f);
        }
        var frame = lintel.Draw("Well arch", transform, new Vector3(x, y, -3.7f), 6);
        overhead = frame.GetComponent<MeshRenderer>();
        arch = frame.sharedMesh;
        patina = arch.colors32;
        Add(Put(transform, "weave", "loom_arch_tiny_cap", x, y + 1.12f,
            -3.71f, 0.48f, 0.64f, new Color(0.012f, 0.015f, 0.026f)), 6);
    }

    private void Add(SpriteRenderer? sr, int layer)
    {
        if (sr != null)
        {
            sr.sortingOrder = Sanctum.RefOrder + layer;
            rims.Add((sr, sr.color.a));
        }
    }

    private void LateUpdate()
    {
        bool travelling = up.activeInHierarchy || down.activeInHierarchy;
        float aim = travelling || lower.Light.Activated || upper.Light.Activated ? 1f : 0f;
        if (!travelling && aim == focus && depth == 0f)
        {
            return;
        }
        focus = Mathf.MoveTowards(focus, aim, Time.deltaTime * (aim > 0f ? 4.5f : 2.7f));
        float eye = GameCameras.instance.cameraController.transform.position.y;
        float p = (eye - Sanctum.CamAbove - bottom) / height;
        float mid = travelling ? Mathf.SmoothStep(0f, 1f, Mathf.Min(p, 1f - p) * 4.1f) : 0f;
        Paint(mid, eye);
    }

    private void Paint(float mid, float eye)
    {
        depth = mid;
        recess.enabled = focus > 0f || mid > 0f;
        overhead.enabled = mid > 0f;
        float edge = Mathf.SmoothStep(0f, 0.67f, focus);
        for (int i = 0; i < inks.Length; i++)
        {
            float border = (Mathf.Min(i, inks.Length - 1 - i) / 2) switch
            {
                0 => 1f, 1 => 0.95f, 2 => 0.74f, 3 => 0.16f, _ => 0f,
            };
            inks[i].a = (byte)(255f * Mathf.Lerp(edge * border, 1f, mid));
        }
        shade.colors32 = inks;
        for (int i = 0; i < patina.Length; i++)
        {
            patina[i].a = (byte)(i % 5 is 0 or 4 ? 0 : mid * 255f);
        }
        arch.colors32 = patina;
        foreach (var (rim, alpha) in rims)
        {
            rim.enabled = mid > 0f;
            if (rim.enabled)
            {
                Color c = rim.color;
                c.a = alpha * mid;
                rim.color = c;
            }
        }
        foreach (var (light, y) in seams)
        {
            float span = Mathf.Abs(eye - y) / 6f;
            light.color = Gold(Mathf.SmoothStep(0.71f * mid, 0f, span));
            light.enabled = mid > 0f && span < 1f;
        }
    }
}

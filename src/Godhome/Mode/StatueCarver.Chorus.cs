using System;
using UnityEngine;

namespace Godhome;

internal static partial class StatueCarver
{
    // 图鉴在三只手上留了直切边。用同一张图完整的右下腕作模板，先合回原画，再统一照明。
    // 对齐点用 300×308 的图鉴裁切稿标注，原点在左下，实际取样随网格、分辨率和透明留边缩放。
    private static void RestoreChorusHands(float[] r, float[] g, float[] b, float[] a, int w, int h)
    {
        const float ink = 0.32f;
        int left = w, right = 0, top = 0, bottom = h;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (a[y * w + x] < ink)
                {
                    continue;
                }
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                bottom = Math.Min(bottom, y);
                top = Math.Max(top, y);
            }
        }
        float unit = (top - bottom + 1) / 302f;
        if (unit <= 0f || Math.Abs((right - left + 1) / unit - 294f) > 4f)
        {
            return;
        }
        // 若原画换成了没有竖直切边的版本，沿用新图。
        int column = left + (int)Math.Round(2f * unit);
        int cut = 0;
        for (int y = bottom; y <= top; y++)
        {
            if (a[y * w + column] >= ink)
            {
                cut++;
            }
        }
        if (cut < 28f * unit)
        {
            return;
        }

        float ox = left - 3f * unit, oy = bottom - 3f * unit;
        int X(float x) => (int)Math.Round(ox + x * unit);
        int Y(float y) => (int)Math.Round(oy + y * unit);
        int sx = X(230), sy = Y(120), sw = X(292) - sx, sh = Y(191) - sy;
        var wrist = new Color32[sw * sh];
        for (int y = 0; y < sh; y++)
        {
            for (int x = 0; x < sw; x++)
            {
                int i = (sy + y) * w + sx + x;
                wrist[y * sw + x] = new Color(r[i], g[i], b[i], a[i]);
            }
        }

        Graft(16, 265, 17f, -0.90f, 25, 201);
        Graft(273, 266, -17f, 0.83f, 246, 196);
        Graft(39, 179, -6f, -1f, 67, 103);

        void Graft(int cx, int cy, float angle, float scale, int cutX, int cutY)
        {
            bool mirror = scale < 0f;
            float radians = angle * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians) / scale;
            float sin = Mathf.Sin(radians) / scale;
            int px = X(cx), py = Y(cy), boundary = X(cutX);
            int anchorX = X(261) - sx, anchorY = Y(187) - sy;
            int start = mirror ? 0 : sx;
            int end = mirror ? X(70) : w - 1;
            int low = Y(cutY);
            for (int y = low; y <= py; y++)
            {
                for (int x = start; x <= end; x++)
                {
                    int i = y * w + x;
                    // 右上指尖低于右下肘的顶端。沿两者之间的斜隙收口，保留完整肘部。
                    if (mirror ? x <= boundary : x >= boundary && y - low >= (right - x) * 0.6f)
                    {
                        a[i] = 0f;
                    }
                    float u = anchorX + (x - px) * cos + (y - py) * sin;
                    float v = anchorY + ((y - py) * cos - (x - px) * sin) * (mirror ? -1f : 1f);
                    if (u < 0f || v < 0f || u >= sw - 1 || v >= sh - 1)
                    {
                        continue;
                    }
                    Sample(wrist, sw, sh, u, v, false, out float cr, out float cg, out float cb, out float ca);
                    if (ca > a[i])
                    {
                        r[i] = cr;
                        g[i] = cg;
                        b[i] = cb;
                        a[i] = ca;
                    }
                }
            }
        }
    }
}

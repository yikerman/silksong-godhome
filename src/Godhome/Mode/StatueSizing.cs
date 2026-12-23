using System;

namespace Godhome;

internal static class StatueSizing
{
    // 小像接近原尺寸。随体型增大，同一轮廓的展示尺寸严格递增，渐近展位上限。
    // 直接按上限缩放会抹去同形敌人的大小差异。
    internal static float Scale(float width, float height, float maxWidth, float maxHeight)
    {
        float ratio = Math.Max(width / maxWidth, height / maxHeight);
        float square = ratio * ratio;
        return 1f / (float)Math.Sqrt(Math.Sqrt(1f + square * square));
    }
}

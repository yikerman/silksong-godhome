using System;
using System.Collections.Generic;

namespace Godhome;

internal readonly struct StatueSite
{
    internal readonly float X, Width, Deck, LeverOffset;

    // 相对挑战中心的左右伸出量和离地高度，取所有姿态并集，含换像时的摆幅。
    internal readonly float Left, Right, Top;

    internal StatueSite(float x, float width, float deck, float leverOffset, float left, float right, float top)
    {
        X = x;
        Width = width;
        Deck = deck;
        LeverOffset = leverOffset;
        Left = left;
        Right = right;
        Top = top;
    }
}

internal static class StatueSizing
{
    internal const float Shake = 0.07f;

    private readonly struct Pose
    {
        internal readonly float Width, Height, Offset, Bottom;

        internal Pose(float width, float height, float bottom, float offset = 0f)
        {
            Width = width;
            Height = height;
            Bottom = bottom;
            Offset = offset;
        }
    }

    private static readonly Dictionary<string, StatueSite> sites = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Pose> poses = new(StringComparer.Ordinal);

    internal static StatueSite Site(string statueId) => sites[statueId];

    // 地形和回程门先于图集创建。各姿态在自己的外框内等比对齐，图鉴回退、切换形态都不影响展位。
    internal static float Arrange(IReadOnlyList<StatueDef> statues, int lowerCount)
    {
        sites.Clear();
        poses.Clear();
        const float start = Sanctum.HallLeft + Sanctum.BindingOffset;
        float x = start, rightEdge = start + 2.2f, end = start;
        for (int i = 0; i < statues.Count; i++)
        {
            if (i == lowerCount)
            {
                x = start;
                rightEdge = x + 2.2f;
            }
            StatueDef statue = statues[i];
            var (step, width, deck) = Pedestal(statue.Id);
            float left = 0f, right = 0f, top = 0f;
            foreach (BossDef boss in statue.Variants)
            {
                Pose p = Portrait(boss.Id, deck);
                poses[boss.Id] = p;
                string single = Single(boss.Id);
                if (single != boss.Id)
                {
                    poses.TryAdd(single, Portrait(single, deck));
                }
                left = Math.Max(left, p.Width / 2f - p.Offset);
                right = Math.Max(right, p.Width / 2f + p.Offset);
                top = Math.Max(top, p.Bottom + p.Height);
            }

            float lever = 0f;
            if (statue.Variants.Count > 1)
            {
                left += Shake;
                right += Shake;
                // 短摆约向左伸 0.97、向右伸 1.10，另留视差余量。
                float arm = Math.Max(width / 2f, right);
                lever = arm <= 2.45f ? 3.65f : Math.Max(3.90f, arm + 1.20f);
            }
            float pitch = x == start ? step : Math.Max(step, 6.5f);
            x = Math.Max(x + pitch, rightEdge + Math.Max(width / 2f, left) + 0.24f);
            rightEdge = x + Math.Max(Math.Max(width / 2f, right), lever + 1.10f);
            sites.Add(statue.Id, new StatueSite(x, width, deck, lever, left, right, top));
            end = Math.Max(end, x);
        }
        return end;
    }

    internal static (float Scale, float Offset, float Bottom) Fit(string bossId, float sourceWidth, float sourceHeight)
    {
        Pose pose = poses[bossId];
        float scale = Math.Min(pose.Width / sourceWidth, pose.Height / sourceHeight);
        return (scale, pose.Offset, pose.Bottom);
    }

    internal static string Single(string bossId) => bossId switch
    {
        "moss_mother_duo" => "moss_mother",
        "great_conchflies" => "raging_conchfly",
        _ => bossId
    };

    // 1440×810 时，角色平面每格约 50 像素。双体在合成前按单体分辨率雕刻。
    internal static int Pixels(string bossId)
    {
        Pose p = poses[Single(bossId)];
        return (int)Math.Ceiling(50f * Math.Max(p.Width, p.Height));
    }

    internal static (int Step, int Rise) PairShift(string bossId, int width, int height)
    {
        string single = Single(bossId);
        if (single == bossId)
        {
            return (width / 2, height / 4);
        }
        Pose one = Portrait(single, 0f), both = Portrait(bossId, 0f);
        return ((int)Math.Round(width * (both.Width / one.Width - 1f)),
                (int)Math.Round(height * (both.Height / one.Height - 1f)));
    }

    // 每项的步距从上一座量起。两层共用四锁台的轴线作为起点。
    private static (float Step, float Width, float Deck) Pedestal(string id) => id switch
    {
        "moss_mother"        => (6.75f, 4.70f, 1.12f),
        "bell_beast"         => (8.75f, 7.35f, 0.78f),
        "lace"               => (7.50f, 3.75f, 2.35f),
        "fourth_chorus"      => (9.75f, 6.80f, 0.81f),
        "savage_beastfly"    => (7.75f, 4.50f, 1.12f),
        "sister_splinter"    => (8.25f, 5.80f, 1.04f),
        "skull_tyrant"       => (6.75f, 5.00f, 1.10f),
        "widow"              => (8.25f, 4.30f, 1.12f),
        "great_conchflies"   => (6.75f, 6.25f, 1.12f),
        "moorwing"           => (6.50f, 5.35f, 1.12f),
        "phantom"            => (6.50f, 4.20f, 1.96f),
        "last_judge"         => (6.50f, 5.45f, 1.03f),
        "forebrothers"       => (7.50f, 4.80f, 1.38f),
        "gurr"               => (6.75f, 5.90f, 1.18f),
        "craggler"           => (7.75f, 6.60f, 0.86f),
        "lugoli"             => (7.50f, 4.65f, 1.42f),
        "groal"              => (7.00f, 5.35f, 1.06f),
        "crawfather"         => (7.50f, 5.95f, 1.24f),
        "father_of_the_flame" => (8.50f, 6.20f, 0.82f),
        "voltvyrm"           => (8.00f, 4.90f, 1.51f),
        "raging_conchfly"    => (7.00f, 4.95f, 1.12f),
        "broodmother"        => (7.25f, 5.25f, 1.10f),
        "first_sinner"       => (7.75f, 3.65f, 1.65f),
        "cogwork_dancers"    => (7.50f, 4.90f, 1.32f),

        "trobbio"            => (6.00f, 4.20f, 1.42f),
        "the_unravelled"     => (9.00f, 7.20f, 0.85f),
        "second_sentinel"    => (7.50f, 4.50f, 1.56f),
        "grand_mother_silk"  => (8.00f, 5.90f, 0.84f),
        "garmond"            => (7.00f, 4.95f, 1.34f),
        // 给默认纹章留出挥针距离，站在击钹者正中向左挥针不应敲到加蒙德的杆。
        "cogwork_clapper"    => (8.25f, 4.75f, 1.32f),
        "shakra"             => (6.75f, 3.65f, 1.88f),
        "clover_dancers"     => (7.50f, 5.15f, 1.22f),
        "palestag"           => (6.50f, 4.40f, 1.47f),
        "nyleth"             => (8.50f, 5.80f, 0.95f),
        "crust_king_khann"   => (7.50f, 5.25f, 1.14f),
        "karmelita"          => (7.50f, 4.60f, 1.32f),
        "seth"               => (8.50f, 4.00f, 1.84f),
        "zango"              => (6.50f, 3.95f, 1.86f),
        "pinstress"          => (7.00f, 4.15f, 1.68f),
        "watcher_at_the_edge" => (6.50f, 4.40f, 1.52f),
        "bell_eater"         => (8.50f, 7.20f, 0.82f),
        "summoned_saviour"   => (8.25f, 4.75f, 1.28f),
        "huge_flea"          => (6.75f, 4.80f, 1.27f),
        "blueblood"          => (6.50f, 5.00f, 1.12f),
        "dreadclaw"          => (8.50f, 5.60f, 0.99f),
        "abersham"           => (7.00f, 5.50f, 1.26f),
        "plasmalax"          => (8.25f, 7.55f, 0.82f),
        "plasmidia"          => (7.75f, 4.95f, 1.12f),
        _ => (7.50f, 5.00f, 1.12f)
    };

    // 以同帧站立角色为尺，按头、胸甲或壳体定比例后记录各姿态可用的完整外框。
    // 横出的武器只影响占宽，偏移量把肩轴对回台座。圣咏团的长腿嵌入足座。
    private static Pose Portrait(string id, float deck) => id switch
    {
        "moss_mother"           => new(3.11f, 3.37f, deck),
        "moss_mother_duo"       => new(5.82f, 4.17f, deck, -0.53f),
        "bell_beast"            => new(7.50f, 5.22f, deck),
        "lace_1"                => new(2.49f, 2.46f, deck, 0.54f),
        "lace_2"                => new(1.34f, 2.82f, deck, -0.02f),
        "lost_lace"             => new(5.10f, 3.36f, deck, -0.20f),
        "fourth_chorus"         => new(9.50f, 9.75f, 0.05f),
        "savage_beastfly"       => new(3.81f, 4.63f, deck),
        "savage_beastfly_2"     => new(4.29f, 3.58f, deck),
        "sister_splinter"       => new(6.30f, 6.82f, deck),
        "skull_tyrant"          => new(5.56f, 4.62f, deck, -0.18f),
        "skull_tyrant_invasion" => new(5.39f, 5.56f, deck, -0.12f),
        "widow"                 => new(3.48f, 5.53f, deck),
        "great_conchflies"      => new(7.00f, 7.51f, deck, -0.35f),
        "moorwing"              => new(5.27f, 5.45f, deck),
        "phantom"               => new(4.35f, 3.58f, deck, 0.19f),
        "last_judge"            => new(5.20f, 7.23f, deck, 0.20f),
        "forebrothers"          => new(4.30f, 6.30f, deck),
        "gurr"                  => new(5.85f, 4.17f, deck, 0.14f),
        "craggler"              => new(6.70f, 6.70f, deck),
        "lugoli"                => new(4.30f, 3.61f, deck),
        "groal"                 => new(6.15f, 5.66f, deck),
        "crawfather"            => new(6.20f, 3.72f, deck),
        "father_of_the_flame"   => new(7.80f, 8.26f, deck),
        "voltvyrm"              => new(4.75f, 3.50f, deck),
        "raging_conchfly"       => new(5.09f, 5.11f, deck),
        "broodmother"           => new(4.80f, 6.99f, deck),
        "first_sinner"          => new(2.12f, 5.42f, deck),
        "cogwork_dancers"       => new(4.17f, 7.25f, deck),

        "trobbio"               => new(3.25f, 4.20f, deck),
        "tormented_trobbio"     => new(3.44f, 5.89f, deck),
        "the_unravelled"        => new(7.80f, 5.28f, deck),
        "second_sentinel"       => new(4.42f, 3.84f, deck),
        "grand_mother_silk"     => new(5.82f, 9.40f, deck),
        "garmond_zaza"          => new(4.40f, 4.98f, deck, 0.42f),
        "lost_garmond"          => new(2.52f, 3.36f, deck, -0.32f),
        "cogwork_clapper"       => new(4.60f, 3.87f, deck),
        "shakra"                => new(2.17f, 3.45f, deck),
        "clover_dancers"        => new(5.54f, 5.10f, deck),
        "palestag"              => new(4.10f, 4.16f, deck),
        "nyleth"                => new(6.00f, 7.90f, deck),
        "crust_king_khann"      => new(5.12f, 5.85f, deck),
        "karmelita"             => new(4.12f, 5.43f, deck, 0.19f),
        "seth"                  => new(3.19f, 3.55f, deck),
        "plasmified_zango"      => new(3.01f, 3.23f, deck),
        "pinstress"             => new(3.09f, 4.76f, deck, -0.19f),
        "watcher_at_the_edge"   => new(3.87f, 4.68f, deck),
        "bell_eater"            => new(7.80f, 7.88f, deck),
        "summoned_saviour"      => new(3.73f, 6.14f, deck),
        "huge_flea"             => new(4.74f, 5.21f, deck),
        "captain_blueblood"     => new(5.40f, 4.20f, deck, -0.12f),
        "captain_blueblood_2"   => new(4.85f, 5.33f, deck),
        "dreadclaw"             => new(5.43f, 6.79f, deck),
        "abersham"              => new(5.94f, 4.40f, deck),
        "plasmalax"             => new(8.00f, 4.69f, deck),
        "plasmidia"             => new(5.10f, 6.57f, deck),
        _ => new(4.50f, 5.50f, deck)
    };
}

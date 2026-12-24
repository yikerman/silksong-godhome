using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class GalleryArchitecture
{
    private static readonly Color Slate = new(0.63f, 0.71f, 0.84f);
    private static readonly Color Moss = new(0.43f, 0.72f, 0.68f);
    private static readonly Color Deep = new(0.15f, 0.21f, 0.32f);
    private static readonly Color Jade = new(0.37f, 0.66f, 0.63f, 0.23f);
    private static readonly Color Pearl = new(0.58f, 0.68f, 0.87f, 0.21f);
    private const float RibDepth = 1.1f;

    private static Transform Group(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    internal static void Build(Transform art, float f)
    {
        Transform room = Group(art, "Hall");
        LoomDetail.Sides(room, Sanctum.HallLeft, Sanctum.HallRight, f, f + Sanctum.UpperRise + Sanctum.UpperHallHeight);
        LoomDetail.SlabShadow(room, Sanctum.HallLeft, Sanctum.HallRight, f + Sanctum.UpperRise);
        int lower = Sanctum.LowerCount;
        Floor(room, f, 0, lower, false);
        Floor(room, f + Sanctum.UpperRise, lower, StatueCatalog.All.Count, true);
    }

    private static void Floor(Transform room, float f, int first, int end, bool upper)
    {
        float left = Sanctum.HallLeft, right = Sanctum.HallRight;
        float west = left + Sanctum.LiftOffset, east = right - Sanctum.LiftOffset;
        float board = left + Sanctum.BoardOffset, locks = left + Sanctum.BindingOffset;
        float roof = f + (upper ? Sanctum.UpperHallHeight : Sanctum.UnderSlab);
        Gallery(room, left, right, f, roof, upper ? new Color(0.39f, 0.45f, 0.69f) : new Color(0.25f, 0.47f, 0.54f));
        Glow(room, west, f + 4.3f, 6.3f, 17f, 14f, upper ? Pearl : Jade);
        Glow(room, east, f + 5.2f, 6.3f, 15f, 18f, Silk(0.16f));
        Pier(room, (west + board) * 0.5f, f, false);
        Glow(room, (board + locks) * 0.5f, f + 5.8f, 6.6f, 19f, 18f, Silk(0.15f));
        Block(room, "Weaver_shrine_pillars_0001_1", (board + locks) * 0.5f, f - 1.2f,
            5.5f, 12.3f, 15.2f, StoneDim);
        if (upper)
        {
            Archive(room, board, f, false);
            PutBottom(room, "weave", "furniture__0028_loom_shelf", locks + 0.22f, f - 0.56f,
                4.52f, 1.05f, 0.97f, StoneDim, flip: true);
            PutBottom(room, "weave", "spool_weaver_small", locks - 1.46f, f - 0.3f, 2.83f, 0.86f, tint: Slate);
            PutBottom(room, "weave", "loom_jars_pile1_moss", locks + 0.68f, f - 0.45f, 2.29f,
                0.58f, 0.64f, Stone);
            Pennants(room, (board + locks) * 0.5f, roof, false);
            Scrolls(room, east + Sanctum.LandingOffset, f, false);
        }
        else
        {
            Garden(room, (west + board) * 0.5f, f, false);
            Garden(room, east + Sanctum.LandingOffset, f, true);
        }

        for (int i = first; i < end; i++)
        {
            string id = StatueCatalog.All[i].Id;
            int last = i + 1 < end && Together(id, StatueCatalog.All[i + 1].Id) ? i + 1 : i;
            Opening bay = Arch(first, end, i, last, upper);
            if (i > first)
            {
                Divider(room, f, Site(i - 1), Site(i), upper);
            }
            Alcove(room, f, roof, bay, id, upper);
            i = last;
        }
    }

    // 共用拱顶的仍是两场独立挑战，灯、底座、光晕和交互均属于各自的雕像。
    private static bool Together(string a, string b) => (a, b) is
        ("sister_splinter", "skull_tyrant") or ("forebrothers", "gurr") or ("voltvyrm", "raging_conchfly") or
        ("cogwork_clapper", "shakra") or ("clover_dancers", "palestag") or
        ("seth", "zango") or ("pinstress", "watcher_at_the_edge");

    private readonly struct Opening
    {
        internal readonly float X, Width, Tip, Spring, Apex, Thickness;

        internal Opening(float x, float width, float tip, float spring, float apex, float thickness = 0.15f)
        {
            X = x;
            Width = width;
            Tip = tip;
            Spring = spring;
            Apex = apex;
            Thickness = thickness;
        }
    }

    private static StatueSite Site(int index) => StatueSizing.Site(StatueCatalog.All[index].Id);
    private static float West(StatueSite a) => a.X - Mathf.Max(a.Width * 0.5f, a.Left);
    private static float East(StatueSite a) => a.X + Mathf.Max(a.Width * 0.5f, a.Right);
    private static float Joint(StatueSite a, StatueSite b) => (East(a) + West(b)) * 0.5f;

    private static Opening Arch(int first, int end, int i, int j, bool upper)
    {
        StatueSite a = Site(i), b = Site(j);
        // 柱头和两侧的拱肋从同一个分界起算。无论两座相隔多远，拱脚都落回柱头。
        const float halfJoint = 0.31f;
        float left = i == first ? West(a) - 0.95f : Joint(Site(i - 1), a) + halfJoint;
        float right = j + 1 == end ? East(b) + 0.95f : Joint(b, Site(j + 1)) - halfJoint;
        // 最窄的几跨独立定拱。圣咏团两边的石肋提到兽蝇上方，给形态点和杆尖留空。
        switch (StatueCatalog.All[i].Id)
        {
            case "moss_mother": return new(a.X - 0.53f, 7.1f, 4.02f, 6.2f, 8.9f, 0.3f);
            case "bell_beast": return new(a.X - 0.10f, 8.2f, 4.02f, 6.4f, 9.3f);
            case "lace": return new(a.X, 6.3f, 4.02f, 6.4f, 7.9f);
            case "fourth_chorus": return new(a.X, 10.5f, 6.22f, 10.12f, 12.65f);
            case "savage_beastfly": return new(a.X + 0.35f, 5.1f, 6.22f, 7.1f, 9f);
            case "widow": return new(a.X, 4.2f, 4.02f, 7.1f, 9.5f);
            case "great_conchflies": return new(a.X - 0.475f, 7.65f, 4.02f, 9f, 11.3f);
            case "moorwing":
                left = a.X - 2.85f;
                return new((left + right) * 0.5f, right - left, 4.02f, 7.1f, 9f);
        }

        float spring = Mathf.Max(upper ? 7.2f : 6.4f, Mathf.Max(a.Top, b.Top) + 0.42f);
        float arch = Mathf.Min(upper ? 13.22f : 12.68f, spring + (upper ? 3.36f : 2.72f));
        return new Opening((left + right) * 0.5f, right - left, upper ? 5.08f : 4.12f, spring, arch,
            upper ? 0.24f : 0.3f);
    }

    private static void Divider(Transform room, float f, StatueSite a, StatueSite b, bool upper)
    {
        float gap = West(b) - East(a);
        if (a.LeverOffset > 0f || gap < 0.9f)
        {
            return;
        }
        float width = Mathf.Min(upper ? 1.26f : 1.64f, gap - 0.29f);
        Block(room, "Loom_Room_0030_10_short_pillar", Joint(a, b), f - 0.21f,
            RibDepth + 0.01f, width, upper ? 6.4f : 5.5f, StoneDim);
    }

    private static void Alcove(Transform room, float f, float roof, Opening bay, string id, bool upper)
    {
        float x = bay.X, w = bay.Width;
        bool lit = id is "bell_beast" or "fourth_chorus" or "sister_splinter" or "great_conchflies"
            or "phantom" or "forebrothers" or "craggler" or "crawfather" or "father_of_the_flame"
            or "first_sinner" or "the_unravelled" or "garmond" or "nyleth" or "crust_king_khann"
            or "karmelita" or "seth" or "bell_eater" or "huge_flea" or "dreadclaw" or "plasmalax";
        bool flip = id is "bell_beast" or "sister_splinter" or "forebrothers" or "crawfather"
            or "karmelita" or "garmond" or "huge_flea" or "plasmalax" or "seth" or "blueblood";
        if (lit)
        {
            Window(room, f, bay, upper, flip);
        }
        else
        {
            // 拼接式远墙只适合连续铺设，独立暗龛用四周都有自然收边的窗花。
            Block(room, "Weaver_shrine_pillars_0001_1", x, f - 0.87f, 4.1f,
                w * 1.02f, upper ? 14.6f : 13.7f, new Color(0.25f, 0.33f, 0.45f, 0.76f));
            Glow(room, x, f + 3.4f, 2.75f, w * 1.3f, 10.4f, new Color(0.28f, 0.49f, 0.67f, 0.16f));
            if (id is "clover_dancers" or "grand_mother_silk" or "plasmidia")
            {
                Put(room, "core_glows", "black_fader_moon", x, f + 4.8f, 1.93f, w * 0.31f, 3.14f, Silk(0.57f));
            }
            else if (id == "summoned_saviour")
            {
                Glow(room, x - 0.63f, f + 5.1f, 2.19f, w * 1.38f, 13f, Pearl);
            }
        }
        Transform frame = Group(room, "Arch " + id);
        var trim = upper ? new Color(0.38f, 0.45f, 0.61f) : new Color(0.32f, 0.39f, 0.51f);
        Vault.Rib(frame, x, f + bay.Tip, f + bay.Spring, f + bay.Apex, RibDepth, w,
            bay.Thickness, trim, upper ? 0.42f : 0.56f);
        float apex = f + bay.Apex;
        if (upper && w > 10f)
        {
            var knot = new Vector2(x, apex + 0.14f);
            for (int side = -1; side <= 1; side += 2)
            {
                var hanger = new Vector2(x + side * 1.95f, roof + 0.57f);
                LoomDetail.Tie(frame, knot, hanger, RibDepth, 0.084f, side * 0.21f, Silk(0.49f));
            }
            LoomDetail.Ring(frame, knot.x, knot.y, RibDepth, 0.54f, StoneDim);
        }
        else
        {
            Block(frame, "Weaver_shrine_0001_4", x, apex, RibDepth + 0.02f, 1.2f, roof - apex + 0.42f, StoneDim);
            if (lit)
            {
                Put(frame, "weave", "weaver_lift_deatails_0002_1_harp_arch_cut_short", x, apex + 0.48f,
                    RibDepth - 0.01f, Mathf.Min(0.65f, w / 13.5f), 0.43f, Slate);
            }
            else
            {
                Put(frame, "weave", "loom_break_lamp_dark", x, apex + 0.08f, RibDepth - 0.01f, 0.45f, tint: Slate);
            }
        }

        float shoulder = x - w * 0.5f;
        if (id is "moss_mother" or "sister_splinter" or "widow" or "last_judge" or "groal" or "voltvyrm" or "broodmother")
        {
            Garden(room, shoulder, f, flip);
        }
        if (id is "second_sentinel" or "clover_dancers" or "seth" or "summoned_saviour" or "blueblood")
        {
            Scrolls(room, shoulder, f, flip);
        }
        if (id is "second_sentinel" or "nyleth" or "karmelita" or "summoned_saviour" or "dreadclaw"
            or "phantom" or "crawfather" or "first_sinner")
        {
            Pennants(room, shoulder, roof, flip);
        }
    }

    private static void Pennants(Transform t, float x, float roof, bool flip)
    {
        float sign = flip ? -1f : 1f;
        var top = new Vector2(x, roof + 0.34f);
        LoomDrapery.Pennant(t, top, 1.36f, sign * 0.24f, 6.18f, 1.58f, StoneDim);
        LoomDrapery.Pennant(t, top, 1.35f, -sign * 0.58f, 5.35f, 0.37f, Gold(0.53f));
        PutTop(t, "weave", "weaver_rag", x + sign * 1.1f, roof + 0.76f, -4.12f,
            0.83f, 0.87f, new Color(0.01f, 0.013f, 0.027f), flip);
    }

    private static void Window(Transform t, float f, Opening bay, bool upper, bool flip)
    {
        float x = bay.X, w = bay.Width;
        Color light = upper ? Pearl : Jade;
        float center = f + (upper ? 6.75f : 5.35f);
        Glow(t, x, center, 7.3f, w * 1.86f, 18f, light);
        // 远窗只投柔光，轮廓与肋脚分离，横移时不会露出直切的图边。
        PutBottom(t, "weave", "weaver_window_medium_0000_1", x, f - 1.27f, 5.45f,
            w * 0.16f, 1.12f, new Color(0.51f, 0.61f, 0.72f, 0.53f), flip);
        float offset = (flip ? 1f : -1f) * w * 0.15f;
        Put(t, "weave", "weaver_shrine_light", x + offset, center + 1.75f, 4.64f, w * 0.33f, 1.78f, light,
            flip, flip ? -14f : 14f);
        Glow(t, x - offset, center - 1.42f, 3.61f, w * 1.13f, 13f, light);
        Motes(t, new Rect(x + offset - w * 0.24f, f + 2.3f, w * 0.48f, 7.9f), 3.1f,
            Silk(0.59f), 7, 0.052f, 0.111f, -0.19f);
    }

    private static void Garden(Transform t, float x, float f, bool flip)
    {
        float side = flip ? -1f : 1f;
        Glow(t, x, f + 1.78f, 2.51f, 9.6f, 7f, new Color(0.21f, 0.64f, 0.49f, 0.29f));
        PutBottom(t, "aspid", "grass_03_idle0000", x + side * 0.48f, f - 0.36f, 2.21f, 0.78f, tint: Moss, flip: flip);
        PutBottom(t, "aspid", "Moss_clump_set", x - side * 0.26f, f - 1.09f, 1.92f, 0.76f, 0.64f, Moss, !flip);
        PutTop(t, "aspid", "moss__0021_stalacmoss", x + side * 0.54f, f + 14.25f, 1.88f, 0.82f, 0.85f, Moss, flip);
        PutTop(t, "aspid", "moss_stalac_long_hang_0002_1", x, f + 14.39f, 1.82f, 0.83f, 0.89f, Moss, flip);
        PutTop(t, "aspid", "Moss_clump_set2", x, f + 0.86f, -5.72f, 0.97f, 0.88f, Deep, flip);
        Shed(t, new Vector2(x, f + 8.79f), 1.73f, 6.35f, new Color(0.71f, 0.94f, 0.8f, 0.52f));
    }

    private static void Scrolls(Transform t, float x, float f, bool flip)
    {
        float side = flip ? -1f : 1f;
        PutBottom(t, "weave", "spool_weaver_small", x, f - 0.3f, 2.95f, 0.72f, tint: Stone, flip: flip);
        PutBottom(t, "weave", "weaver_scroll_pile_type_02", x + side * 0.15f, f - 0.52f, 2.52f, 0.71f, 0.66f, Stone, !flip);
        PutTop(t, "weave", "weaver_scroll_single_pile_side", x - side * 1.08f, f + 1.34f,
            -7.3f, 0.68f, 0.51f, new Color(0.025f, 0.032f, 0.054f), flip);
    }

    private static void Block(Transform t, string name, float x, float bottom, float z, float width,
        float height, Color tint)
    {
        Sprite? sprite = SanctumArt.Get("weave", name);
        if (sprite != null)
        {
            Vector3 size = sprite.bounds.size;
            Put(t, "weave", name, x, bottom + height * 0.5f, z, width / size.x, height / size.y, tint);
        }
    }

    internal static void Plinth(Transform room, Statue s)
    {
        StatueSite a = s.Site;
        float x = s.X, f = s.Floor, width = a.Width;
        Transform stone = Group(room, "Plinth");
        if (a.Deck >= 1.4f)
        {
            Foot(stone, x, f, width, 0.72f);
            Stand(stone, x, f + 0.18f, width * 0.81f, a.Deck - 0.18f, 0.86f);
        }
        else if (a.Deck < 1f)
        {
            Foot(stone, x, f, width, a.Deck);
            Block(stone, "Crest_Shrine_0000_1_small_floor_plat_wide", x, f + a.Deck - 0.51f,
                0.89f, width, 0.68f, Slate);
        }
        else
        {
            // 两侧的角高于中央托面，托面在图高约 65.5% 处。
            Block(stone, "weaver_shrine_statues_0001_1", x, f - 0.04f, 0.86f,
                width, (a.Deck + 0.15f) / 0.655f, Slate);
        }
        if (s.Def.Id == "fourth_chorus")
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Block(stone, "weaver_heat_lamp_0005_1", x + side * 0.81f, f + 0.57f, 0.84f, 1.61f, 0.71f, Stone);
            }
        }
        if (s.Def.Id is "moss_mother" or "great_conchflies")
        {
            bool moth = s.Def.Id == "moss_mother";
            Transform rear = Group(room, "Rear Support");
            Stand(rear, x - (moth ? 1.47f : 1.30f), f + a.Deck - 0.3f, moth ? 1.6f : 1.2f,
                moth ? 1.35f : 2.79f, 1.05f);
            s.RearSupport = rear.gameObject;
            s.RearSupport.SetActive(false);
        }
        if (a.LeverOffset > 0f)
        {
            Transform foot = Group(room, "Lever Foot");
            float left = x + width * 0.31f, right = s.LeverX + 0.41f;
            Block(foot, "Crest_Shrine_0000_1_small_floor_plat_wide", (left + right) * 0.5f, f - 0.17f,
                0.92f, right - left, 0.49f, Slate);
        }
    }

    // 低座底边有整行实体像素。下埋量覆盖座、地板的深度差，抬头时两者仍相交。
    private static void Foot(Transform t, float x, float f, float width, float height) =>
        Block(t, "weaver_shrine_statues_0001_1_short", x, f - 0.16f, 0.85f, width, height + 0.18f, Slate);

    private static void Stand(Transform t, float x, float y, float width, float height, float z)
    {
        Block(t, "weaver_heat_lamp_0005_1_plinth", x, y - 0.19f, z, width, height + 0.13f, Slate);
        Block(t, "Crest_Shrine_0000_1_small_floor_plat", x, y + height - 0.6f, z - 0.02f, width, 0.79f, Slate);
    }
}

using System.Linq;
using UnityEngine;

namespace Godhome;

/// <summary>
/// 万神殿门上的徽记标识对应的连战。
/// 两侧四个束缚标记（完成过哪种束缚就亮哪个），徽记上方一枚纹章（完成过才有：全束缚金色，无伤身后一圈光）。
/// 要先完成别的万神殿的门（第五扇）被骨笼封着，没有交互。
/// </summary>
internal sealed class PantheonDoor : MonoBehaviour
{
    internal PantheonDef Def = null!;
    internal float Floor;
    internal int Level;
    internal float Size = 1f;
    internal PantheonDoorInteract? Interact;
    internal SpriteRenderer? Panel;
    internal SpriteRenderer? BackGlow;
    internal SanctumPulse? Pulse;
    internal SpriteRenderer? Emblem;
    internal SpriteRenderer? Plaque;
    internal SpriteRenderer? Core;
    internal SpriteRenderer? CoreGlow;
    internal SpriteRenderer? Cage;
    internal readonly SpriteRenderer?[] Marks = new SpriteRenderer?[4];

    internal float X => transform.position.x;
    internal float Opening => 5.4f * Size;
    internal float PromptHeight => EmblemY - Floor - 3f;
    internal float EmblemY => Floor + 9f + (Size - 1f) * 4f;
    internal GameObject Sill = null!;
    internal Color Light => Def.Id switch
    {
        "p1" => new Color(1f, 0.59f, 0.33f),
        "p2" => new Color(1f, 0.51f, 0.71f),
        "p3" => new Color(0.48f, 0.89f, 1f),
        "p4" => new Color(0.77f, 0.55f, 1f),
        _ => SanctumLayout.Gold(1f),
    };

    /// <summary>还被骨笼封着（要先完成的万神殿没有都完成）。</summary>
    internal bool Locked { get; private set; }

    internal void Refresh()
    {
        Locked = !ModeController.PantheonUnlocked(Def);
        if (Interact != null)
        {
            // 封着的门没有提示、不能交互（关掉交互组件，和藏起原房间的交互物体一样）。
            Interact.enabled = !Locked;
        }
        AtriumLayout.RefreshDoor(this);
    }
}

/// <summary>门的交互：“挑战”提示，按下后打开万神殿的挑战面板（选束缚）。</summary>
internal sealed class PantheonDoorInteract : InteractableBase
{
    internal PantheonDoor Door = null!;

    public override void CanInteract() => Focus(true);
    public override void CanNotInteract() => Focus(false);

    private void Focus(bool on)
    {
        if (Door.Pulse != null)
        {
            Door.Pulse.Focused = on && !Door.Locked;
        }
    }

    public override void Interact()
    {
        ModeController? mc = ModeController.Instance;
        if (mc == null || mc.State != LoomState.Lobby || LoomUI.Instance == null || Sanctum.InteractionBlocked || Door == null || Door.Locked)
        {
            return;
        }
        DisableInteraction();
        RecordControlVersion();
        LoomUI.Instance.OpenPantheon(Door);
    }

    /// <summary>面板关掉（取消或开始）时交还控制。</summary>
    internal void Release() => EnableInteraction();
}

/// <summary>
/// [Godhome] 万神殿前厅的画面（在忆像长廊右边，单独一间，三层）：和圣所、长廊同一套织者遗迹的画法（SanctumLayout 的工具）。
/// 下层：回圣所的丝门、第一、二扇门；中层：第三、四扇门；上层：第五扇门。各层西侧都可以回圣所。
/// </summary>
internal static class AtriumLayout
{
    private static readonly Color Bone = new(0.8f, 0.77f, 0.7f, 1f);
    private static readonly Color Dark = new(0.51f, 0.51f, 0.61f, 0.9f);
    private static readonly Color Silver = new(0.9f, 0.92f, 1f, 1f);

    private static Sprite? setting;

    internal static void ReleaseSetting()
    {
        if (setting != null)
        {
            Object.Destroy(setting.texture);
            Object.Destroy(setting);
            setting = null;
        }
    }

    // 内缘切圆，四枚尖瓣遮住方形徽记的角。不改动图集。
    private static Sprite Setting()
    {
        if (setting != null)
        {
            return setting;
        }

        const int size = 256;
        const float span = 3.6f;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = ((y + 0.5f) / size - 0.5f) * span;
            for (int x = 0; x < size; x++)
            {
                float u = ((x + 0.5f) / size - 0.5f) * span;
                float r = Mathf.Sqrt(u * u + v * v);
                if (r < 1.05f)
                {
                    continue;
                }
                float petal = 2f * u * v / (r * r);
                petal *= petal;
                float edge = 1.32f + 0.47f * petal * petal * petal * petal - r;
                if (edge < 0f)
                {
                    continue;
                }
                float light = (v - u) / r * 0.26f + 0.6f;
                float relief = r switch
                {
                    < 1.09f => 0f,
                    < 1.16f => (1f - light) * 0.68f,
                    < 1.23f => light,
                    < 1.27f => 0f,
                    _ => edge < 0.04f ? 0f : edge < 0.09f ? light * 0.81f : 0.13f * light,
                };
                pixels[y * size + x] = Color.Lerp(new Color(0.036f, 0.027f, 0.062f), new Color(0.94f, 0.79f, 0.54f), relief);
            }
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Signet rim", filterMode = FilterMode.Trilinear };
        tex.SetPixels32(pixels);
        tex.Apply(true, true);
        setting = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size / span, 0, SpriteMeshType.FullRect);
        return setting;
    }

    private static void SetStone(Transform parent, float x, float y, float z, float scale, Color tint)
    {
        var go = new GameObject("Signet");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, y, z);
        go.transform.localScale = new Vector3(scale, scale, 1f);
        Sanctum.Paint(go, Setting(), tint);
    }

    /// <summary>按目标高度放一个精灵（底边对齐 bottom）。</summary>
    private static SpriteRenderer? PutH(Transform t, string atlas, string name, float x, float y, float z, float height, Color tint, bool bottom = false)
    {
        Sprite? sp = SanctumArt.Get(atlas, name);
        if (sp == null)
        {
            return null;
        }
        float s = height / Mathf.Max(0.01f, sp.bounds.size.y);
        return bottom
            ? SanctumLayout.PutBottom(t, atlas, name, x, y, z, s, 0f, tint)
            : SanctumLayout.Put(t, atlas, name, x, y, z, s, 0f, tint);
    }

    internal static void BuildAtrium(Transform art, float f)
    {
        Transform t = new GameObject("Atrium").transform;
        t.SetParent(art, false);
        float l = Sanctum.AtriumLeft, r = Sanctum.AtriumRight;
        float center = l + Sanctum.AtriumDoorTop;
        for (int level = 0; level < 3; level++)
        {
            float y = f + level * Sanctum.AtriumRise;
            Color sky = level switch
            {
                0 => new Color(0.61f, 0.42f, 0.36f),
                1 => new Color(0.45f, 0.38f, 0.65f),
                _ => new Color(0.77f, 0.64f, 0.39f),
            };
            SanctumLayout.Gallery(t, l, r, y, sky);
            RoomDetails.Atrium(t, y, level);
            if (level < 2)
            {
                SanctumLayout.Pier(t, center, y, true);
                SanctumLayout.Pier(t, center - 15.6f, y, false);
                SanctumLayout.Pier(t, center + 15.6f, y, false);
            }
            else
            {
                SanctumLayout.Glow(t, center, y + 8.3f, 10f, 34f, 27f, SanctumLayout.Gold(0.54f));
                foreach (float side in new[] { -1f, 1f })
                {
                    SanctumLayout.Pier(t, center + side * 10.3f, y, true);
                    SanctumLayout.PutTop(t, "cradle", "cradle_lore_sign_arch_large", center + side * 4.76f,
                        y + 15.4f, 4.25f, 1f, 1.13f, SanctumLayout.Stone, flip: side < 0);
                    SanctumLayout.PutTop(t, "cradle", "Cradle__0000_long_silk_faded", center + side * 8.3f,
                        y + 16.5f, 3.7f, 0.62f, 0.72f, SanctumLayout.Silk(0.61f), flip: side < 0);
                }
            }
        }
        SanctumLayout.Archive(t, r - 8.4f, f, true);
        SanctumLayout.Archive(t, l + 15f, Sanctum.AtriumTopFloor, false);
    }

    internal static void DressDoor(PantheonDoor d, Transform t)
    {
        float x = d.X, f = d.Floor, s = d.Size;
        float ey = d.EmblemY;
        var stone = new Color(0.76f, 0.74f, 0.79f);
        SanctumLayout.Glow(t, x, f + 4.3f * s, 2.5f, 17f * s, 22f, new Color(0.018f, 0.02f, 0.05f, 0.98f));
        for (int side = -1; side <= 1; side += 2)
        {
            SanctumLayout.PutBottom(t, "weave_gate", "song_gate_0000_2_fg_front", x + side * 1.45f * s, f - 0.32f, 2f,
                0.71f * s, 1.02f * s, SanctumLayout.Stone, flip: side < 0);
            SanctumLayout.PutBottom(t, "weave", "Crest_Shrine_walls_extra_0001_1_thin_pillar", x + side * (d.Opening / 2f + 0.68f * s),
                f - 0.28f, 0.84f, 1.08f * s, (ey - f + 0.24f) / 9.17f, stone, flip: side > 0);
            SanctumLayout.PutTop(t, "weave", "Crest_shrine_corner_shorter_underhang", x + side * 2.46f * s,
                ey + 0.12f * s, 0.89f, 1.1f * s, 1.24f, stone, flip: side < 0);
        }
        d.BackGlow = SanctumLayout.Glow(t, x, f + 4.3f * s, 1.72f, 13f * s, 17.5f * s, d.Light);
        d.Pulse = SanctumLayout.Pulse(d.BackGlow, 5.9f, 0.8f, phase: x * 0.02f);
        d.Panel = PutH(t, "weave", "power_rune", x, f + 3.26f * s, 1.26f, 4.63f * s, d.Light);
        SanctumLayout.Pulse(d.Panel, 5.9f, 0.72f, phase: x * 0.02f);
        SanctumLayout.Put(t, "weave", "loom_arch_tiny_cap", x, ey + 1.04f * s, 0.94f, 1.29f * s, 0.84f, stone);
        SanctumLayout.Put(t, "weave", "weaver_arch_details_0001_1_rod", x, ey, 0.92f, 0.84f * s, 0.82f, stone);
        d.Sill = SanctumLayout.Threshold(t, x, f, d.Opening, d.Light);
        d.Plaque = PutH(t, "core_glows", "white_light_donut_strong", x, ey, 0.81f, 3.9f * s, d.Light);
        if (!string.IsNullOrEmpty(d.Def.Emblem))
        {
            d.Emblem = PutH(t, "achievement_icons_hornet", d.Def.Emblem, x, ey, 0.72f, 2.28f * s, Color.white);
            SetStone(t, x, ey, 0.675f, s, Color.white);
        }
        for (int i = 0; i < d.Marks.Length; i++)
        {
            float cx = x + MarkX[i] * s;
            SanctumLayout.Glow(t, cx, ey, 0.79f, 1.69f * s, 1.68f * s, new Color(0.025f, 0.022f, 0.057f));
            SetStone(t, cx, ey, 0.74f, 0.39f * s, Silver);
            d.Marks[i] = PutMark(t, d, i);
        }
        float top = ey + 1.87f * s;
        d.CoreGlow = PutH(t, "crest", "Crest__0014_hunter_lvl4_equip_glow", x, top, 0.8f, 1.87f * s, SanctumLayout.Gold(0.76f));
        SanctumLayout.Pulse(d.CoreGlow, 3.5f, 0.55f, 1f, 0.04f);
        d.Core = PutH(t, "crest", "Crest__0014_hunter_lvl4", x, top, 0.7f, 1.3f * s, Silver);
        if (d.Def.Requires.Length > 0)
        {
            // 骨笼图的下端有留白。让两边的尖足压在门槛上。
            d.Cage = PutH(t, "cage", "Bonechurch_middle_bits_0013_cage_back", x, f - 1.55f * s, 0.6f, 8.1f * s, Bone, bottom: true);
        }
    }

    /// <summary>束缚标记在徽记两侧的横向位置（乘门的大小）。</summary>
    private static readonly float[] MarkX = { -3.14f, -2f, 2f, 3.14f };

    private static SpriteRenderer? PutMark(Transform t, PantheonDoor d, int i)
    {
        float s = d.Size;
        var (atlas, name) = PantheonMenu.Icons[i];
        return PutH(t, atlas, name, d.X + MarkX[i] * s, d.EmblemY, 0.69f, 0.73f * s, Dark);
    }

    /// <summary>第三种束缚的图标跟着设置（工具包 / 纹章，0.14.0）：和现在的不一样就照原来的大小、位置重放一个。</summary>
    private static void UpdateMarkSprite(PantheonDoor d, int i)
    {
        SpriteRenderer? old = d.Marks[i];
        if (old == null || old.sprite == null || old.sprite.name == PantheonMenu.Icons[i].Sprite)
        {
            return;
        }
        SpriteRenderer? now = PutMark(old.transform.parent, d, i);
        if (now != null)
        {
            UnityEngine.Object.Destroy(old.gameObject);
            d.Marks[i] = now;
        }
    }

    internal static void RefreshDoor(PantheonDoor d)
    {
        for (int i = 0; i < 4; i++)
        {
            UpdateMarkSprite(d, i);
        }
        GodhomeSaveData rec = GodhomePlugin.Instance.Records;
        PantheonRecord? pr = rec.Pantheons.TryGetValue(d.Def.Id, out PantheonRecord? x) ? x : null;
        bool done = pr != null && pr.Completed;
        bool all = pr != null && pr.AllBindings;
        bool noHits = pr != null && pr.NoHits;
        Color light = d.Light;
        d.Sill.SetActive(!d.Locked);
        Set(d.Emblem, d.Locked ? new Color(0.48f, 0.47f, 0.53f) : done ? Color.white : new Color(0.75f, 0.74f, 0.82f));
        Set(d.Panel, d.Locked ? new Color(0.36f, 0.37f, 0.49f, 0.4f) : light);
        light.a = done ? 0.53f : 0.36f;
        Set(d.BackGlow, d.Locked ? new Color(0.48f, 0.53f, 0.82f, 0.3f) : light);
        Set(d.Plaque, d.Locked ? Dark : light);
        for (int i = 0; i < 4; i++)
        {
            bool on = pr != null && pr.Bound(PantheonMenu.Order[i]);
            Set(d.Marks[i], on ? (all ? new Color(1f, 0.84f, 0.5f, 1f) : Silver) : Dark);
        }
        if (d.Core != null)
        {
            d.Core.gameObject.SetActive(done);
            Set(d.Core, all ? new Color(1f, 0.84f, 0.5f, 1f) : Silver);
        }
        if (d.CoreGlow != null)
        {
            d.CoreGlow.gameObject.SetActive(done && noHits);
        }
        if (d.Cage != null)
        {
            d.Cage.gameObject.SetActive(d.Locked);
        }
    }

    private static void Set(SpriteRenderer? sr, Color c)
    {
        if (sr == null)
        {
            return;
        }
        sr.color = c;
        sr.GetComponent<SanctumPulse>()?.Rebase();
    }

    /// <summary>门的个数和位置：前四扇两两一层（下层、中层），其余在上层中间。</summary>
    internal static (float X, int Level) Spot(int i)
    {
        if (i < 4)
        {
            return (Sanctum.AtriumLeft + (i % 2 == 0 ? Sanctum.AtriumDoorA : Sanctum.AtriumDoorB), i / 2);
        }
        int extra = PantheonCatalog.All.Count - 4;
        float spread = 14f;
        float x0 = Sanctum.AtriumLeft + Sanctum.AtriumDoorTop - spread * (extra - 1) / 2f;
        return (x0 + spread * (i - 4), 2);
    }

    internal static PantheonDoor? Find(string id) => Sanctum.Doors.FirstOrDefault(d => d != null && d.Def.Id == id);
}

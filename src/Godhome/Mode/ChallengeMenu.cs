using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

internal static class ChallengeMenu
{
    private static readonly MenuClone clone = new("Challenge Screen");
    private static readonly Tier[] tiers = new Tier[3];
    private static readonly Color Dim = new(0.73f, 0.75f, 0.82f);
    private static readonly Color Lit = new(0.78f, 0.94f, 1f);
    private static readonly Color Gold = new(1f, 0.84f, 0.5f);
    private static readonly Color TitleBlack = new(0.82f, 0.72f, 0.96f);
    private static MenuButton? back;
    private static Text? recordHint;
    private static Text? bindingHint;
    internal static string BindingText => bindingHint != null ? bindingHint.text.TrimEnd('\n') : "";
    private static MenuMotion.Part? hintMotion;
    private static Action<int>? onChoose;
    private static Action? onCancel;

    internal static bool Open => clone.Open;
    internal static bool Busy => clone.Busy;
    internal static int Session => clone.Session;
    internal static string Note { get; private set; } = "";

    internal static int Selected
    {
        get
        {
            var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (sel == null)
            {
                return -1;
            }
            return back != null && sel == back.gameObject ? 3 : Array.FindIndex(tiers, t => t?.Button != null && sel == t.Button.gameObject);
        }
    }

    internal static string TitleText => clone.Title != null ? clone.Title.text.TrimEnd('\n') : "";

    internal static string TierText(int i) => i >= 0 && i < tiers.Length && tiers[i]?.Name != null ? tiers[i].Name.text.TrimEnd('\n') : "";

    internal static void Highlight(int i, int id)
    {
        if (clone.State == MenuClone.Phase.Open && id == Session && i >= 0 && i < 3 && tiers[i] != null)
        {
            UIManager.HighlightSelectableNoSound(tiers[i].Button);
        }
    }

    /// <summary>巡视用：照游戏的输入模块收到方向键那样，给当前选中的按钮发一次移动（走按钮自己的导航）。</summary>
    internal static bool MoveForTest(MoveDirection dir, int id)
    {
        EventSystem? es = EventSystem.current;
        GameObject? sel = es != null ? es.currentSelectedGameObject : null;
        if (clone.State != MenuClone.Phase.Open || id != Session || sel == null)
        {
            return false;
        }
        var data = new AxisEventData(es) { moveDir = dir };
        return ExecuteEvents.Execute(sel, data, ExecuteEvents.moveHandler);
    }

    /// <summary>巡视用：照游戏的输入模块收到“确认”（0..2 难度，3 返回）或“取消”键那样发给按钮。id 不是这次打开的就不发。</summary>
    internal static bool PressForTest(int i, int id, bool cancel = false)
    {
        MenuButton? b = i >= 0 && i < 3 ? tiers[i]?.Button : back;
        if (clone.State != MenuClone.Phase.Open || id != Session || b == null || EventSystem.current == null)
        {
            return false;
        }
        var data = new BaseEventData(EventSystem.current);
        return cancel
            ? ExecuteEvents.Execute(b.gameObject, data, ExecuteEvents.cancelHandler)
            : ExecuteEvents.Execute(b.gameObject, data, ExecuteEvents.submitHandler);
    }

    internal static int Show(MonoBehaviour runner, BossDef boss, bool black, string[] records, int initialTier, string bindings,
        Action<int> choose, Action cancel)
    {
        if (clone.Busy)
        {
            return 0;
        }
        if (!clone.Ensure(Build, out string note))
        {
            Note = note;
            return 0;
        }
        if (note.Length != 0)
        {
            Note = note;
        }
        try
        {
            onChoose = choose;
            onCancel = cancel;
            clone.Screen!.defaultHighlight = tiers[initialTier].Button;
            clone.Title!.text = boss.DisplayName;
            clone.Title.color = black ? TitleBlack : Color.white;
            recordHint!.text = "";
            bindingHint!.text = bindings;
            bindingHint.color = Gold;
            var glow = SanctumArt.Get("core_glows", "white_light");
            float width = 324f;
            for (int i = 0; i < tiers.Length; i++)
            {
                var emblem = SanctumArt.Get("inventory", i == 2 ? "silk_heart_inv_icon_empty" : "silk_heart_inv_icon");
                tiers[i].Bind(i, records[i], emblem, glow);
                width = Mathf.Max(width, tiers[i].TextWidth);
            }
            foreach (var tier in tiers)
                tier.Layout(width + 24f);
            int id = clone.Show(runner, input: true);
            if (id > 0)
            {
                return id;
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] Challenge menu setup failed: {e}");
            clone.ForceClose("open failed");
        }
        Unbind();
        return 0;
    }

    internal static bool Hide(Action? closed) => clone.Hide(closed);

    internal static void ForceClose(string why) => clone.ForceClose(why);

    internal static void Tick()
    {
        clone.Tick(clone.Screen != null ? clone.Screen.defaultHighlight : null);
        if (clone.Open)
        {
            foreach (Tier tier in tiers)
            {
                tier.Light();
            }
        }
    }

    private static void Choose(int index)
    {
        if (clone.Open)
        {
            tiers[index].Confirm();
            onChoose?.Invoke(index);
        }
    }

    private static void Cancel()
    {
        if (clone.Open)
        {
            onCancel?.Invoke();
        }
    }

    private static void Unbind()
    {
        onChoose = null;
        onCancel = null;
        foreach (Tier tier in tiers)
        {
            tier?.Clear();
        }
    }

    internal static void ReleaseArt(string why)
    {
        clone.ForceClose(why);
        Unbind();
    }

    internal static void Destroy(string why)
    {
        clone.Destroy(why);
        Array.Clear(tiers, 0, tiers.Length);
        back = null;
        recordHint = null;
        bindingHint = null;
        hintMotion = null;
    }

    private static bool Build(GameObject go, MenuScreen ms)
    {
        clone.OnFinish = Unbind;
        var content = go.transform.Find("Content");
        back = go.transform.Find("Controls/ApplyButton").GetComponent<MenuButton>();
        string[] buttons = { "NormalButton", "SteelButton", "GGButton" };
        for (int i = 0; i < tiers.Length; i++)
        {
            tiers[i] = new Tier(content.Find(buttons[i]), i);
        }
        content.gameObject.SetActive(false);
        for (int i = 0; i < tiers.Length; i++)
        {
            MenuClone.Link(tiers[i].Button, i == 0 ? back : tiers[i - 1].Button, i == tiers.Length - 1 ? back : tiers[i + 1].Button);
        }
        MenuClone.Hook(back, Cancel, Cancel);
        MenuClone.Link(back, tiers[2].Button, tiers[0].Button);
        ms.backButton = back;
        var title = go.transform.Find("Title").GetComponent<Text>();
        title.resizeTextForBestFit = true;
        title.resizeTextMinSize = 43;
        title.resizeTextMaxSize = title.fontSize;
        bindingHint = MenuClone.CloneText(tiers[0].Description, go.transform, "Workshop Bindings",
            new Vector2(0f, 351f), new Vector2(1740f, 76f), 40, TextAnchor.MiddleCenter);
        clone.Motion.Add(bindingHint.rectTransform, Vector2.up * 12f, initialAlpha: 0.7f);
        recordHint = MenuClone.CloneText(tiers[0].Description, go.transform, "Tier Record", new Vector2(0f, -449f),
            new Vector2(1600f, 81f), 40, TextAnchor.MiddleCenter);
        recordHint.color = Gold;
        hintMotion = clone.Motion.Add(recordHint.rectTransform, Vector2.down * 12f);
        return true;
    }

    private sealed class Tier
    {
        internal readonly MenuButton Button;
        internal readonly Text Name;
        internal readonly Text Description;
        private readonly Image lamp;
        private readonly Image halo;
        private readonly WeaveSeal threads;
        private readonly MenuMotion.Part lampMotion;
        private readonly MenuMotion.Part haloMotion;
        private readonly Color accent;
        private readonly RectTransform selector;
        private bool done;

        internal float TextWidth => Mathf.Max(Name.preferredWidth, Description.preferredWidth);

        internal Tier(Transform row, int index)
        {
            Button = row.GetComponent<MenuButton>();
            accent = TierRecordHint.Accent(index);
            row.gameObject.SetActive(true);
            Name = row.Find("Text").GetComponent<Text>();
            Description = row.Find("DescriptionText").GetComponent<Text>();
            MenuClone.Unlocalize(Name.transform);
            MenuClone.Unlocalize(Description.transform);
            foreach (Transform child in row)
            {
                if (child.name.StartsWith("Game Start Burst", StringComparison.Ordinal))
                {
                    child.gameObject.SetActive(false);
                }
            }
            MenuClone.Hook(Button, () => Choose(index), Cancel);

            var rect = (RectTransform)row;
            rect.SetParent(clone.Motion.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 177f - 222f * index);
            foreach (Graphic graphic in row.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            selector = (RectTransform)row.Find("Selector");
            selector.anchoredPosition = Vector2.zero;
            ((RectTransform)row.Find("CursorLeft")).anchoredPosition = new Vector2(65f, 0f);
            ((RectTransform)row.Find("CursorRight")).anchoredPosition = new Vector2(-65f, 0f);

            RectTransform name = Name.rectTransform;
            RectTransform detail = Description.rectTransform;
            name.anchorMin = name.anchorMax = detail.anchorMin = detail.anchorMax = new Vector2(0.5f, 0.5f);
            name.anchoredPosition = new Vector2(121f, 33f);
            detail.anchoredPosition = new Vector2(121f, -42f);
            Description.alignment = TextAnchor.MiddleLeft;
            Description.fontSize = 37;
            ((RectTransform)name.Find("FlashEffect")).anchoredPosition = new Vector2(-121f, 0f);

            lamp = row.Find("Image").GetComponent<Image>();
            lamp.preserveAspect = true;
            lamp.useSpriteMesh = true;
            var art = lamp.rectTransform;
            art.localScale = Vector3.one;
            art.sizeDelta = new Vector2(112f, 112f);
            halo = MenuClone.AddImage(row, "Tier Glow", art.anchoredPosition, new Vector2(258f, 258f), row.gameObject.layer);
            halo.transform.SetSiblingIndex(art.GetSiblingIndex());
            var seal = new GameObject("Threads", typeof(RectTransform), typeof(CanvasRenderer), typeof(WeaveSeal));
            seal.layer = row.gameObject.layer;
            seal.transform.SetParent(row, false);
            threads = seal.GetComponent<WeaveSeal>();
            threads.raycastTarget = false;
            threads.Tier = index;
            threads.rectTransform.sizeDelta = new Vector2(174f, 174f);

            float delay = 0.032f * index;
            var motion = clone.Motion;
            lampMotion = motion.Add(art, Vector2.left * 30f, delay, 0.78f, row.gameObject, 0.18f);
            haloMotion = motion.Add(halo.rectTransform, Vector2.left * 30f, delay, 0.78f, row.gameObject, 0.18f);
            motion.Add(threads.rectTransform, Vector2.left * 30f, delay, 0.78f, row.gameObject, 0.11f);
            motion.Add(name, Vector2.left * 22f, delay);
            motion.Add(Description.rectTransform, Vector2.left * 16f, delay + 0.02f);
        }

        // 以最长的本地化行定一对光标的位置。三行共用图标列和实际命中范围。
        internal void Layout(float width)
        {
            ((RectTransform)Button.transform).sizeDelta = new Vector2(width + 531f, 220f);
            selector.sizeDelta = new Vector2(width + 670f, 320f);
            Name.rectTransform.sizeDelta = new Vector2(width, 86f);
            Description.rectTransform.sizeDelta = new Vector2(width, 70f);
            threads.rectTransform.anchoredPosition = lamp.rectTransform.anchoredPosition = halo.rectTransform.anchoredPosition = new Vector2(-width / 2f - 8f, 0f);
        }

        internal void Bind(int index, string record, Sprite? icon, Sprite? glow)
        {
            done = record.Length > 0;
            Name.text = L.Get("TIER_" + index);
            Description.text = L.Get("TIER_DESC_" + index);
            TierRecordHint.Bind(Button, recordHint!, record, hintMotion!);
            lamp.sprite = icon;
            lamp.gameObject.SetActive(icon != null);
            halo.sprite = glow;
            halo.enabled = glow != null && icon != null;
            threads.color = lamp.color = done ? accent : Dim;
            halo.color = Color.clear;
        }

        internal void Light()
        {
            float focus = lampMotion.Focus;
            threads.color = lamp.color = Color.Lerp(done ? accent : Dim, done ? Color.white : Lit, focus);
            Color shine = done ? accent : Lit;
            shine.a = (done ? 0.12f : 0f) + 0.28f * focus;
            halo.color = shine;
        }

        internal void Confirm()
        {
            haloMotion.Pulse(0.72f);
            lampMotion.Pulse(0.25f);
        }

        internal void Clear()
        {
            if (lamp != null)
            {
                lamp.sprite = null;
                lamp.gameObject.SetActive(false);
            }
            if (halo != null)
            {
                halo.sprite = null;
                halo.enabled = false;
            }
        }
    }
}

// 只画丝心外侧的线。和原生图标共用 UI 网格与透明度，不创建纹理或缓存精灵。
internal sealed class WeaveSeal : MaskableGraphic
{
    internal int Tier;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 P(float x, float y) => new(side * x, side * y);
            if (Tier == 2)
            {
                Strand(mesh, P(-48f, -12f), P(-62f, 26f), P(-18f, 41f), P(0f, 82f), 10f);
                Strand(mesh, P(-1f, 76f), P(13f, 60f), P(21f, 40f), P(34f, 39f), 8f);
                Strand(mesh, P(-73f, -39f), P(-36f, -22f), P(-44f, 4f), P(-6f, 10f), 6f);
                Strand(mesh, P(-65f, 1f), P(-54f, 37f), P(-32f, 31f), P(-9f, 57f), 4f);
            }
            else
            {
                Strand(mesh, P(0f, 78f), P(66f, 23f), P(66f, -23f), P(0f, -78f), 9f);
                Strand(mesh, P(-63f, -11f), P(-52f, 27f), P(-32f, 29f), P(0f, 67f), 4f);
                if (Tier == 1)
                {
                    Strand(mesh, P(-78f, 31f), P(-24f, -50f), P(47f, -67f), P(78f, 21f), 7f);
                    Strand(mesh, P(-42f, 55f), P(-18f, 8f), P(31f, 72f), P(46f, 38f), 5f);
                }
            }
        }
    }

    private void Strand(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float thickness)
    {
        const int segments = 22;
        Color32 ink = color;
        Color32 clear = new(ink.r, ink.g, ink.b, 0);
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments, u = 1f - t;
            Vector2 point = a * (u * u * u) + 3f * t * u * (b * u + c * t) + d * (t * t * t);
            Vector2 tangent = u * u * (b - a) + 2f * t * u * (c - b) + t * t * (d - c);
            Vector2 normal = Vector2.Perpendicular(tangent).normalized;
            float half = thickness * 2f * t * u;
            // 每侧一条细的透明边，避免小分辨率的 UI 在线条转弯处出现锯齿。
            int start = mesh.currentVertCount;
            mesh.AddVert(point - normal * (half + 2f), clear, Vector2.zero);
            mesh.AddVert(point - normal * half, ink, Vector2.zero);
            mesh.AddVert(point + normal * half, ink, Vector2.zero);
            mesh.AddVert(point + normal * (half + 2f), clear, Vector2.zero);
            if (i == 0)
                continue;
            for (int k = start; k < start + 3; k++)
            {
                mesh.AddTriangle(k - 4, k - 3, k);
                mesh.AddTriangle(k - 3, k + 1, k);
            }
        }
    }
}

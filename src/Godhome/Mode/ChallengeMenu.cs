using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

internal static class ChallengeMenu
{
    private static readonly MenuClone clone = new("Challenge Screen");
    private static readonly Tier[] tiers = new Tier[3];
    private static readonly Color Dim = new(0.59f, 0.6f, 0.68f);
    private static readonly Color Lit = new(0.78f, 0.94f, 1f);
    private static readonly Color Gold = new(1f, 0.84f, 0.5f);
    private static readonly Color TitleBlack = new(0.82f, 0.72f, 0.96f);
    private static MenuButton? back;
    private static Text? recordHint;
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

    internal static int Show(MonoBehaviour runner, BossDef boss, bool black, string[] records, int initialTier,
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
            var lamp = SanctumArt.Get("weave", "weaver_heat_lamp_core_anim0000");
            var glow = SanctumArt.Get("core_glows", "white_light");
            for (int i = 0; i < tiers.Length; i++)
            {
                tiers[i].Bind(i, records[i], lamp, glow);
            }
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
        for (int i = 0; i < tiers.Length; i++)
        {
            MenuClone.Link(tiers[i].Button, i == 0 ? back : tiers[i - 1].Button, i == tiers.Length - 1 ? back : tiers[i + 1].Button);
        }
        MenuClone.Hook(back, Cancel, Cancel);
        MenuClone.Link(back, tiers[2].Button, tiers[0].Button);
        ms.backButton = back;
        recordHint = MenuClone.CloneText(tiers[0].Description, go.transform, "Tier Record", new Vector2(0f, -440f),
            new Vector2(1600f, 70f), 35, TextAnchor.MiddleCenter);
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
        private readonly MenuMotion.Part lampMotion;
        private readonly MenuMotion.Part haloMotion;
        private bool done;

        internal Tier(Transform row, int index)
        {
            Button = row.GetComponent<MenuButton>();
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

            lamp = row.Find("Image").GetComponent<Image>();
            lamp.preserveAspect = true;
            lamp.useSpriteMesh = true;
            var art = lamp.rectTransform;
            art.localScale = Vector3.one;
            art.sizeDelta = new Vector2(110f, 110f);
            var name = Name.rectTransform;
            float width = ((RectTransform)row).sizeDelta.x * (name.anchorMax.x - name.anchorMin.x) + name.sizeDelta.x;
            float y = (name.anchoredPosition.y + Description.rectTransform.anchoredPosition.y) / 2f;
            art.anchoredPosition = new Vector2(name.anchoredPosition.x - width / 2f - 80f, y);
            halo = MenuClone.AddImage(row, "Tier Glow", art.anchoredPosition, new Vector2(185f, 185f), row.gameObject.layer);
            halo.rectTransform.anchorMin = art.anchorMin;
            halo.rectTransform.anchorMax = art.anchorMax;
            halo.rectTransform.anchoredPosition = art.anchoredPosition;
            halo.transform.SetSiblingIndex(art.GetSiblingIndex());

            float delay = 0.032f * index;
            var motion = clone.Motion;
            lampMotion = motion.Add(art, Vector2.left * 30f, delay, 0.78f, row.gameObject, 0.18f);
            haloMotion = motion.Add(halo.rectTransform, Vector2.left * 30f, delay, 0.78f, row.gameObject, 0.18f);
            motion.Add(name, Vector2.left * 22f, delay);
            motion.Add(Description.rectTransform, Vector2.left * 16f, delay + 0.02f);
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
            lamp.color = done ? Gold : Dim;
            halo.color = Color.clear;
        }

        internal void Light()
        {
            float focus = lampMotion.Focus;
            lamp.color = Color.Lerp(done ? Gold : Dim, done ? Color.white : Lit, focus);
            Color shine = done ? Gold : Lit;
            shine.a = (done ? 0.16f : 0f) + 0.44f * focus;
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

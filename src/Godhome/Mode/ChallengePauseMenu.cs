using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Godhome;

// 原版每次打开暂停菜单（包括从设置返回）都要重连导航。只在连好后插入本次挑战的按钮。
[HarmonyPatch(typeof(MenuButtonList), nameof(MenuButtonList.SetupActive))]
internal static class ChallengePausePatch
{
    private static void Postfix(MenuButtonList __instance)
    {
        if (ModeController.Instance is not { State: LoomState.Fight or LoomState.Rest } mode
            || !__instance.isActiveAndEnabled || UIManager.instance?.pauseMenuScreen is not { } screen
            || screen.gameObject != __instance.gameObject)
        {
            return;
        }
        try
        {
            if (!screen.TryGetComponent(out ChallengePauseMenu menu))
            {
                menu = screen.gameObject.AddComponent<ChallengePauseMenu>();
            }
            menu.Refresh(mode);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 暂停菜单 / pause menu: {e}");
        }
    }
}

internal sealed class ChallengePauseMenu : MonoBehaviour
{
    private Transform controls = null!;
    private PauseMenuButton resume = null!;
    private PauseMenuButton options = null!;
    private MenuButton retry = null!;
    private MenuButton abandon = null!;
    private GameObject prompt = null!;
    private Text question = null!;
    private Text consequence = null!;
    private Text progress = null!;
    private MenuButton cancel = null!;
    private MenuButton confirm = null!;
    private PauseChoice choice;

    private void Build()
    {
        controls = transform.Find("Container/Controls");
        resume = controls.Find("ContinueButton").GetComponent<PauseMenuButton>();
        options = controls.Find("OptionsButton").GetComponent<PauseMenuButton>();
        // 使用通用按钮，不复制会直接继续游戏或退出到标题的 PauseMenuButton。
        Transform playMode = UIManager.instance.playModeMenuScreen.transform;
        MenuButton template = playMode.Find("Controls/ApplyButton").GetComponent<MenuButton>();
        Text description = playMode.Find("Content/NormalButton/DescriptionText").GetComponent<Text>();
        progress = MenuClone.CloneText(description, transform, "Run Progress", new Vector2(0f, 510f),
            new Vector2(2100f, 85f), 40, TextAnchor.MiddleCenter);
        progress.gameObject.SetActive(false);

        MenuButton Button(string name, Transform parent, Action submit, Action back)
        {
            MenuButton button = Instantiate(template, parent, false);
            button.name = name;
            MenuClone.Unlocalize(button.transform);
            MenuClone.Hook(button, submit, back);
            button.gameObject.SetActive(false);
            return button;
        }
        retry = Button("Godhome Retry", controls, () => Ask(PauseChoice.Retry), Resume);
        abandon = Button("Godhome Abandon", controls, () => Ask(PauseChoice.Abandon), Resume);
        foreach (var row in new[] { retry, abandon })
        {
            var label = row.GetComponentInChildren<Text>(true);
            row.gameObject.AddComponent<MenuMotion>().Add(label.rectTransform, Vector2.down * 12f,
                button: row.gameObject, emphasis: 0.06f, initialAlpha: 0.8f);
        }
        retry.transform.SetSiblingIndex(resume.transform.GetSiblingIndex() + 1);
        abandon.transform.SetSiblingIndex(options.transform.GetSiblingIndex() + 1);
        var size = ((RectTransform)resume.transform).sizeDelta;
        ((RectTransform)retry.transform).sizeDelta = ((RectTransform)abandon.transform).sizeDelta = size;

        prompt = new GameObject("Godhome Confirmation", typeof(RectTransform), typeof(LayoutElement));
        prompt.layer = gameObject.layer;
        prompt.SetActive(false);
        var area = (RectTransform)prompt.transform;
        area.SetParent(controls.parent, false);
        area.SetSiblingIndex(controls.GetSiblingIndex() + 1);
        area.sizeDelta = new Vector2(1000f, 360f);
        prompt.GetComponent<LayoutElement>().preferredHeight = area.sizeDelta.y;
        // 按钮模板的 FixVerticalAlign 会把行距改成负数。确认提示沿用允许多行的模式说明。
        question = MenuClone.CloneText(description, area, "Question", new Vector2(0f, 65f),
            new Vector2(1680f, 100f), 44, TextAnchor.MiddleCenter);
        consequence = MenuClone.CloneText(description, area, "Consequence", new Vector2(0f, 15f),
            new Vector2(1720f, 74f), 36, TextAnchor.MiddleCenter);
        consequence.color = new Color(1f, 0.86f, 0.58f);
        cancel = Button("Godhome Cancel", area, Back, Back);
        confirm = Button("Godhome Confirm", area, Confirm, Back);
        ((RectTransform)cancel.transform).anchoredPosition = new Vector2(-255f, -85f);
        ((RectTransform)confirm.transform).anchoredPosition = new Vector2(255f, -85f);
        MenuClone.Link(cancel, confirm, confirm, confirm, confirm);
        MenuClone.Link(confirm, cancel, cancel, cancel, cancel);
        cancel.gameObject.SetActive(true);
        confirm.gameObject.SetActive(true);
        var motion = prompt.AddComponent<MenuMotion>();
        // 确认框不等待淡入，操作与后果从第一帧起就要能看清。
        motion.Add(question.rectTransform, Vector2.up * 16f, initialAlpha: 0.78f);
        motion.Add(consequence.rectTransform, Vector2.up * 10f, initialAlpha: 0.78f);
        motion.Add(cancel.GetComponentInChildren<Text>(true).rectTransform, Vector2.right * 16f, button: cancel.gameObject, emphasis: 0.06f, initialAlpha: 1f);
        motion.Add(confirm.GetComponentInChildren<Text>(true).rectTransform, Vector2.left * 16f, button: confirm.gameObject, emphasis: 0.06f, initialAlpha: 1f);
    }

    internal void Refresh(ModeController mode)
    {
        if (!mode.CanInterrupt)
        {
            ResetMenu();
            return;
        }
        if (prompt == null)
        {
            Build();
        }
        var run = mode.Run;
        progress.gameObject.SetActive(run != null);
        if (run != null)
        {
            string stage = mode.State == LoomState.Rest
                ? L.F("PAN_REST", run.Index, run.Def.Bosses.Count)
                : L.F("PAN_BATTLE", run.Index + 1, run.Def.Bosses.Count);
            progress.text = run.Def.DisplayName + "   ·   " + stage + (run.Practice ? "   ·   " + L.Get("PAN_PRACTICE") : "");
            progress.color = run.Practice ? new Color(1f, 0.86f, 0.58f) : new Color(0.82f, 0.85f, 0.91f);
        }
        if (mode.CanRetry)
        {
            SetLabel(retry, mode.Run == null ? "PAUSE_RETRY" : "PAUSE_RETRY_BATTLE");
            InsertAfter(resume, retry);
        }
        SetLabel(abandon, mode.Run switch
        {
            null => "PAUSE_ABANDON",
            { Practice: true } => "PAUSE_END_PRACTICE",
            _ => "PAUSE_ABANDON_RUN",
        });
        InsertAfter(options, abandon);
    }

    private static void SetLabel(MenuButton button, string key)
    {
        Text label = button.GetComponentInChildren<Text>(true);
        string text = L.Get(key);
        if (label.text.TrimEnd('\n') != text)
        {
            label.text = text;
        }
    }

    private static void InsertAfter(Selectable anchor, MenuButton button)
    {
        Selectable next = anchor.navigation.selectOnDown;
        if (next == button)
        {
            return;
        }
        button.gameObject.SetActive(true);
        MenuClone.Link(button, anchor, next);
        Navigation nav = anchor.navigation;
        nav.selectOnDown = button;
        anchor.navigation = nav;
        nav = next.navigation;
        nav.selectOnUp = button;
        next.navigation = nav;
    }

    private static void Remove(MenuButton button)
    {
        if (button == null || !button.gameObject.activeSelf)
        {
            return;
        }
        button.gameObject.SetActive(false);
        Selectable up = button.navigation.selectOnUp;
        Selectable down = button.navigation.selectOnDown;
        if (up != null && up.navigation.selectOnDown == button)
        {
            Navigation nav = up.navigation;
            nav.selectOnDown = down;
            up.navigation = nav;
        }
        if (down != null && down.navigation.selectOnUp == button)
        {
            Navigation nav = down.navigation;
            nav.selectOnUp = up;
            down.navigation = nav;
        }
    }

    private void OnDisable() => ResetMenu();

    private void ResetMenu()
    {
        if (progress != null)
            progress.gameObject.SetActive(false);
        if (prompt != null && prompt.activeSelf)
        {
            prompt.SetActive(false);
            controls.gameObject.SetActive(true);
        }
        Remove(retry);
        Remove(abandon);
    }

    private static void Resume()
    {
        if (InputHandler.Instance.PauseAllowed && GameManager.instance.IsGamePaused())
        {
            UIManager.instance.TogglePauseGame();
        }
    }

    private void Ask(PauseChoice action)
    {
        if (ModeController.Instance is not { CanInterrupt: true } mode || !GameManager.instance.IsGamePaused()
            || (action == PauseChoice.Retry && !mode.CanRetry))
        {
            return;
        }
        choice = action;
        bool run = mode.Run != null;
        bool practice = mode.Run is { Practice: true };
        bool showNote = run && !practice && action == PauseChoice.Retry;
        question.text = action == PauseChoice.Retry
            ? L.F("PAUSE_RETRY_ASK", mode.CurrentBoss!.DisplayName)
            : L.Get(practice ? "PAUSE_END_PRACTICE_ASK" : run ? "PAUSE_ABANDON_RUN_ASK" : "PAUSE_ABANDON_ASK");
        question.rectTransform.anchoredPosition = new Vector2(0f, showNote ? 92f : 65f);
        consequence.text = showNote ? L.Get("PAUSE_PRACTICE_NOTE") : "";
        SetLabel(cancel, "CH_CANCEL");
        SetLabel(confirm, action == PauseChoice.Retry ? "PAUSE_CONFIRM_RETRY"
            : practice ? "PAUSE_END_PRACTICE" : "PAUSE_CONFIRM_ABANDON");
        controls.gameObject.SetActive(false);
        prompt.SetActive(true);
        UIManager.HighlightSelectableNoSound(cancel);
    }

    private void Back()
    {
        prompt.SetActive(false);
        controls.gameObject.SetActive(true);
        UIManager.HighlightSelectableNoSound(choice == PauseChoice.Retry ? retry : abandon);
    }

    private void Confirm()
    {
        if (prompt.activeSelf)
        {
            ModeController.Instance?.ConfirmPauseChoice(choice);
        }
    }
}

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Godhome;

/// <summary>单次通关的结算。中央显示最后一战的纹章，四种束缚按门顶的样式环绕上方。</summary>
internal static class PantheonResultScreen
{
    // 前作 GG_End_Sequence 的纹章出现后，计时延迟、淡入和停留各为 1、2、1 秒。
    // 本作将亮锁动画放在这段时间内，锁的数量和减少动态效果设置都不缩短展示。
    internal const float DisplaySeconds = 4f;

    private static readonly Vector2 Center = new(0f, 0f);

    // 从左到右始终与门楣和选择面板共用 PantheonMenu.Order。
    private static readonly Vector2[] SlotPositions =
    {
        new(-488f, 112f), new(-238f, 249f), new(238f, 249f), new(488f, 112f),
    };
    private static readonly Color Gold = new(1f, 0.84f, 0.5f, 1f);
    private static readonly Color Silver = new(0.92f, 0.93f, 1f, 1f);
    private static readonly Color Dim = new(0.60f, 0.62f, 0.69f, 0.7f);

    private static readonly MenuClone clone = new("Pantheon Result Screen");
    private static readonly Slot[] slots = new Slot[PantheonMenu.Order.Length];
    private static Image? core;
    private static Image? coreGlow;
    private static Image? radiance;
    private static MenuMotion.Part? crestMotion;
    private static MenuMotion.Part? glowMotion;
    private static MenuMotion.Part? summaryMotion;
    private static MenuMotion.Part? timerMotion;
    private static MenuMotion.Part? hitlessMotion;
    private static MenuMotion.Part? keyMotion;
    private static Text? crestFallback;
    private static Text? summary;
    private static Text? timer;
    private static Text? hitless;
    private static Text? keyHint;
    private static Coroutine? sequence;
    private static Action? onDone;
    private static bool legacyInputOk = true;

    internal static bool Busy
    {
        get
        {
            if (clone.Busy && clone.Root == null)
            {
                // 复制品被别的东西销毁了：放结算的协程碰到它会抛异常停掉，状态却还停在“开着”，
                // LoomUI 会一直锁着操控和暂停（Codex 审查 0.8.0）。直接收尾，LoomUI 看到不忙了就会还原。
                clone.ForceClose("clone destroyed / 复制品没了");
            }
            return clone.Busy;
        }
    }

    /// <summary>序列放完、正在等按键（巡视用）。</summary>
    internal static bool Waiting { get; private set; }

    internal static string Note { get; private set; } = "";

    internal static string TimerText => timer != null ? timer.text.TrimEnd('\n') : "";

    /// <summary>巡视用：在等按键时当作按了一下。</summary>
    internal static bool ContinueForTest { get; set; }

    /// <summary>打开结算，放完、按键关掉后调 done。打不开返回 false（调用方退回简易结算）。</summary>
    internal static bool Show(MonoBehaviour runner, PantheonResult r, Action done, out string crestLabel)
    {
        crestLabel = r.CrestId ?? "";
        if (clone.Busy || runner == null)
        {
            return false;
        }
        try
        {
            ToolCrest? crest = string.IsNullOrEmpty(r.CrestId) ? null : ToolItemManager.GetCrestByName(r.CrestId);
            if (crest != null && crest.DisplayName.Exists)
            {
                crestLabel = crest.DisplayName.ToString();
            }
            if (!clone.Ensure(Build, out string note))
            {
                Note = note;
                return false;
            }
            Note = note;
            clone.Title!.text = r.Def.DisplayName;
            Sprite? emblem = crest != null ? crest.CrestSprite : null;
            if (emblem == null && crest != null)
            {
                emblem = crest.CrestSilhouette;
            }
            bool all = r.Bindings == Binding.All;
            Bind(core!, emblem, all ? Gold : Color.white);
            Bind(coreGlow!, crest != null ? crest.CrestGlow : null, all ? Gold : WithAlpha(Silver, 0.65f));
            CenterCrest(core!, Center);
            CenterCrest(coreGlow!, Center);
            Bind(radiance!, !r.Damaged && emblem != null ? SanctumArt.Get("core_glows", "white_light") : null, Color.clear);
            crestFallback!.text = emblem == null ? crestLabel : "";
            crestFallback.color = all ? Gold : Silver;

            var icons = PantheonMenu.IconsFor(r.ThirdMode);
            Sprite? silk = SanctumArt.Get(PantheonMenu.IconAtlas, PantheonMenu.SealSprite);
            Sprite? glow = SanctumArt.Get(PantheonMenu.IconAtlas, PantheonMenu.GlowSprite);
            for (int i = 0; i < slots.Length; i++)
            {
                Binding b = PantheonMenu.Order[i];
                var (atlas, sprite) = icons[i];
                // 纹章束缚用物品栏分类图标，避免在中央之外重复展示玩家的纹章。
                Sprite? icon = b == Binding.Charm && r.ThirdMode == ThirdBindingMode.Crest
                    ? SanctumArt.Get(PantheonMenu.IconAtlas, "Hornet_Inv_pane_icons_0001_crest")
                    : SanctumArt.Get(atlas, sprite);
                slots[i].Set(r, b, icon, silk, glow);
            }
            summary!.text = Summary(r);
            summary.color = Color.clear;
            int s = Mathf.RoundToInt(r.Seconds);
            timer!.text = $"{s / 60:00}:{s % 60:00}";
            timer.color = Color.clear;
            hitless!.text = r.Damaged ? "" : L.Get("PAN_RESULT_HITLESS");
            hitless.color = Color.clear;
            keyHint!.text = L.Get("PAN_RESULT_KEY");
            keyHint.color = Color.clear;
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 结算填内容出错 / result screen setup failed: {e}");
            Unbind();
            return false;
        }
        int id = clone.Show(runner, input: false);
        if (id == 0)
        {
            Unbind();
            return false;
        }
        onDone = done;
        Waiting = false;
        sequence = runner.StartCoroutine(GuardedSequence(r, id));
        return true;
    }

    /// <summary>自检读取面板实际显示的图和丝封，防止数据正确但界面仍用固定图标。</summary>
    internal static Sprite? ShownCrest => core != null && core.enabled ? core.sprite : null;

    internal static bool ShownHitless => hitless != null && !string.IsNullOrWhiteSpace(hitless.text) && hitless.color.a > 0.99f;

    internal static Binding ShownBindings
    {
        get
        {
            Binding shown = Binding.None;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i]?.Sealed == true)
                {
                    shown |= PantheonMenu.Order[i];
                }
            }
            return shown;
        }
    }

    internal static string Summary(PantheonResult r)
    {
        string text = r.Bindings switch
        {
            Binding.None => L.Get("PAN_RESULT_NONE"),
            Binding.All => L.Get("PAN_RESULT_ALL"),
            _ => L.F("PAN_RESULT_COUNT", r.BindingCount, slots.Length),
        };
        if (r.Practice)
        {
            return text + "   ·   " + L.Get("PAN_PRACTICE");
        }
        return r.Assisted ? text + "   ·   " + L.Get("PAN_RESULT_ASSISTED") : text;
    }

    private static Color WithAlpha(Color c, float alpha) => new(c.r, c.g, c.b, alpha);

    private static void Bind(Image image, Sprite? sprite, Color tint)
    {
        image.sprite = sprite;
        image.enabled = sprite != null;
        image.color = tint;
    }

    // 部分纹章（尤其猎手各阶段）下方有大块透明留白。跟 Image.useSpriteMesh 一样按网格坐标换算，
    // 始终从槽位中心计算，避免连续通关或换纹章时积累上一次的偏移。
    private static void CenterCrest(Image image, Vector2 center)
    {
        RectTransform rect = image.rectTransform;
        rect.anchoredPosition = center;
        Sprite? sprite = image.sprite;
        if (sprite == null || sprite.vertices is not { Length: > 0 } vertices)
        {
            return;
        }
        Vector2 min = vertices[0], max = vertices[0];
        foreach (Vector2 v in vertices)
        {
            min = Vector2.Min(min, v);
            max = Vector2.Max(max, v);
        }
        Vector2 size = sprite.rect.size;
        Vector2 bounds = sprite.bounds.size;
        if (bounds.x > 0f && bounds.y > 0f && size.x > 0f && size.y > 0f)
        {
            float scale = Mathf.Min(rect.sizeDelta.x / size.x, rect.sizeDelta.y / size.y);
            rect.anchoredPosition = center - (min + max) * 0.5f / bounds * size * scale;
        }
    }

    /// <summary>只有本次套上的锁才亮起并织上丝封。</summary>
    private sealed class Slot
    {
        private readonly Image icon;
        private readonly Image seal;
        private readonly Image glow;
        private readonly MenuMotion.Part iconMotion;
        private readonly MenuMotion.Part sealMotion;

        internal Slot(Transform root, int layer, int i)
        {
            Vector2 pos = SlotPositions[i];
            string name = PantheonMenu.Order[i].ToString();
            glow = MenuClone.AddImage(root, name + " Glow", pos, new Vector2(306f, 306f), layer);
            icon = MenuClone.AddImage(root, name, pos, new Vector2(174f, 174f), layer);
            seal = MenuClone.AddImage(root, name + " Seal", pos, new Vector2(204f, 220f), layer);
            Vector2 offset = -pos.normalized * 46f;
            float delay = 0.05f + i * 0.032f;
            iconMotion = clone.Motion.Add(icon.rectTransform, offset, delay, 0.74f);
            sealMotion = clone.Motion.Add(seal.rectTransform, offset, delay);
            clone.Motion.Add(glow.rectTransform, offset, delay);
        }

        internal void Set(PantheonResult r, Binding b, Sprite? sprite, Sprite? silk, Sprite? light)
        {
            bool on = (r.Bindings & b) != 0;
            Bind(icon, sprite, Dim);
            Bind(seal, on ? silk : null, Color.clear);
            Bind(glow, on ? light : null, Color.clear);
        }

        internal bool Sealed => seal != null && seal.enabled && seal.color.a > 0.99f;

        internal void Strike()
        {
            iconMotion.Pulse(-0.13f);
            sealMotion.Pulse(0.48f);
        }

        internal void Reveal(float progress)
        {
            icon.color = Color.Lerp(Dim, Color.white, progress);
            seal.color = WithAlpha(Gold, progress);
            glow.color = WithAlpha(Gold, 0.8f * progress);
        }

        internal void Clear()
        {
            Unbind(icon);
            Unbind(seal);
            Unbind(glow);
        }
    }

    private static bool Alive(int id) => clone.Session == id && clone.Open;

    /// <summary>安全包裹结算协程：任何一步抛异常或意外终止时都确保关闭面板并触发回调，绝不让 disablePause / 控制占用永久死锁。</summary>
    private static IEnumerator GuardedSequence(PantheonResult r, int id)
    {
        IEnumerator inner = Sequence(r, id);
        bool faulted = false;
        while (true)
        {
            object? current;
            try
            {
                if (!inner.MoveNext())
                {
                    break;
                }
                current = inner.Current;
            }
            catch (Exception e)
            {
                faulted = true;
                GodhomePlugin.Log.LogError($"[Godhome] 万神殿结算协程异常，立即收尾 / pantheon result sequence failed, closing: {e}");
                break;
            }
            yield return current;
        }
        if (faulted || (clone.Session == id && clone.Open))
        {
            sequence = null;
            Waiting = false;
            Action? done = onDone;
            onDone = null;
            clone.ForceClose(faulted ? "sequence fault / 结算协程异常" : "sequence exited while open");
            done?.Invoke();
        }
    }

    private static IEnumerator Sequence(PantheonResult r, int id)
    {
        // 纹章随原生面板淡入。只让本局选中的锁逐个显色，空位不占时间，不移动图标或震动镜头。
        const float lead = 0.35f, interval = 0.26f, fade = 0.22f;
        bool reduced = clone.Motion.Reduced;
        float finish = lead + r.BindingCount * interval;
        float previous = -1f;
        float elapsed = 0f;
        for (; Alive(id); elapsed += Time.unscaledDeltaTime)
        {
            float t = reduced ? finish + fade : elapsed;
            float start = lead;
            for (int i = 0; i < slots.Length; i++)
            {
                if ((r.Bindings & PantheonMenu.Order[i]) == 0)
                {
                    continue;
                }
                if (t >= start)
                {
                    if (!reduced && previous < start)
                    {
                        slots[i].Strike();
                        MenuClone.Sound(0);
                    }
                    slots[i].Reveal(Fade((t - start) / fade));
                }
                start += interval;
            }
            if (t >= finish)
            {
                // 关了系统动画的也放这一声，不然整个结算都没有声音。
                if (previous < finish)
                {
                    MenuClone.Sound(1);
                    crestMotion!.Pulse(0.16f);
                    glowMotion!.Pulse(0.65f);
                    summaryMotion!.Enter();
                    timerMotion!.Enter(0.045f);
                    hitlessMotion!.Enter(0.11f);
                    if (!reduced && !r.Assisted && !r.Practice && (!r.Damaged || r.Bindings == Binding.All))
                    {
                        CameraFeedback.Shake(global::GlobalSettings.Camera.TinyShake, clone.Root!);
                    }
                }
                float alpha = t >= finish + fade ? 1f : Fade((t - finish) / fade);
                summary!.color = WithAlpha(r.Bindings == Binding.None ? Silver : Gold, alpha);
                timer!.color = WithAlpha(Color.white, alpha);
                if (!r.Damaged)
                {
                    hitless!.color = WithAlpha(Gold, alpha);
                    radiance!.color = WithAlpha(Gold, 0.78f * alpha);
                }
                if (alpha >= 1f)
                {
                    break;
                }
            }
            previous = t;
            yield return null;
        }

        // 亮锁和停留都不读输入。提示出现后再等一帧，只接收之后新按下的键。
        for (; Alive(id) && elapsed < DisplaySeconds; elapsed += Time.unscaledDeltaTime)
        {
            yield return null;
        }
        if (!Alive(id))
        {
            yield break;
        }
        keyHint!.color = WithAlpha(Silver, 0.62f);
        keyMotion!.Enter();
        Waiting = true;
        yield return null;
        while (Alive(id) && !ContinuePressed())
        {
            yield return null;
        }
        Waiting = false;
        if (!Alive(id))
        {
            yield break;
        }
        sequence = null;
        Action? done = onDone;
        onDone = null;
        if (!clone.Hide(() => done?.Invoke()))
        {
            done?.Invoke();
        }
    }

    private static float Fade(float progress)
    {
        float remaining = 1f - Mathf.Clamp01(progress);
        return 1f - remaining * remaining;
    }

    /// <summary>任意键（照前作：手柄任意键或者键盘任意键；旧输入系统不可用时看游戏的确认、取消、跳、攻击）。</summary>
    internal static bool ContinuePressed()
    {
        if (ContinueForTest)
        {
            ContinueForTest = false;
            return true;
        }
        InputHandler? ih = InputHandler.Instance;
        if (ih != null)
        {
            try
            {
                if (ih.gameController != null && ih.gameController.AnyButtonWasPressed)
                {
                    return true;
                }
            }
            catch
            {
                // 没有手柄。
            }
            HeroActions? a = ih.inputActions;
            if (a != null && (a.MenuSubmit.WasPressed || a.MenuCancel.WasPressed || a.Jump.WasPressed || a.Attack.WasPressed))
            {
                return true;
            }
        }
        if (legacyInputOk)
        {
            try
            {
                return Input.anyKeyDown;
            }
            catch (InvalidOperationException)
            {
                legacyInputOk = false;
            }
        }
        return false;
    }

    /// <summary>马上撤掉（不调 done）。</summary>
    internal static void ForceClose(string why)
    {
        onDone = null;
        Waiting = false;
        StopSequence();
        clone.ForceClose(why);
    }

    private static void StopSequence()
    {
        try
        {
            if (sequence != null && clone.Host != null)
            {
                clone.Host.StopCoroutine(sequence);
            }
        }
        catch
        {
            // 协程宿主已经没了。
        }
        sequence = null;
    }

    private static void Unbind(Image? image)
    {
        if (image != null)
        {
            image.enabled = false;
            image.sprite = null;
        }
    }

    private static void Unbind()
    {
        Unbind(core);
        Unbind(coreGlow);
        Unbind(radiance);
        foreach (Slot? slot in slots)
        {
            slot?.Clear();
        }
    }

    internal static void ReleaseArt(string why)
    {
        ForceClose(why);
        Unbind();
    }

    internal static void Destroy(string why)
    {
        ForceClose(why);
        Unbind();
        clone.Destroy(why);
        Array.Clear(slots, 0, slots.Length);
        core = coreGlow = radiance = null;
        crestMotion = glowMotion = summaryMotion = timerMotion = hitlessMotion = keyMotion = null;
        crestFallback = summary = timer = hitless = keyHint = null;
    }

    private static bool Build(GameObject go, MenuScreen ms)
    {
        clone.OnFinish = Unbind;
        Transform? content = go.transform.Find("Content");
        Transform? controls = go.transform.Find("Controls");
        Text? title = go.transform.Find("Title") is Transform tt ? tt.GetComponent<Text>() : null;
        Transform? normal = content != null ? content.Find("NormalButton") : null;
        Text? descTpl = normal != null && normal.Find("DescriptionText") is Transform dt ? dt.GetComponent<Text>() : null;
        if (content == null || title == null || descTpl == null)
        {
            throw new InvalidOperationException($"界面结构和预期不一样 / unexpected layout: content={content != null} title={title != null} desc={descTpl != null}");
        }
        int layer = go.layer;
        Transform root = go.transform;
        radiance = MenuClone.AddImage(root, "Core Radiance", Center, new Vector2(720f, 720f), layer);
        coreGlow = MenuClone.AddImage(root, "Core Glow", Center, new Vector2(410f, 410f), layer);
        core = MenuClone.AddImage(root, "Core", Center, new Vector2(320f, 320f), layer);
        crestFallback = MenuClone.CloneText(descTpl, root, "Crest Fallback", Center, new Vector2(420f, 110f), 38, TextAnchor.MiddleCenter);
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = new Slot(root, layer, i);
        }
        summary = MenuClone.CloneText(descTpl, root, "Bindings", new Vector2(0f, -213f), new Vector2(1400f, 72f), 42, TextAnchor.MiddleCenter);
        timer = MenuClone.CloneText(title, root, "Timer", new Vector2(0f, -308f), new Vector2(900f, 128f), 84, TextAnchor.MiddleCenter);
        hitless = MenuClone.CloneText(title, root, "Hitless", new Vector2(0f, -415f), new Vector2(900f, 110f), 76, TextAnchor.MiddleCenter);
        keyHint = MenuClone.CloneText(descTpl, root, "Key Hint", new Vector2(0f, -515f), new Vector2(1400f, 70f), 32, TextAnchor.MiddleCenter);
        var motion = clone.Motion;
        crestMotion = motion.Add(core.rectTransform, Vector2.zero, scale: 1.36f);
        glowMotion = motion.Add(coreGlow.rectTransform, Vector2.zero, scale: 0.65f);
        motion.Add(crestFallback.rectTransform, Vector2.up * 14f);
        summaryMotion = motion.Add(summary.rectTransform, Vector2.down * 14f);
        timerMotion = motion.Add(timer.rectTransform, Vector2.down * 18f, scale: 1.08f);
        hitlessMotion = motion.Add(hitless.rectTransform, Vector2.zero, scale: 1.34f);
        keyMotion = motion.Add(keyHint.rectTransform, Vector2.down * 15f);
        content.gameObject.SetActive(false);
        if (controls != null)
        {
            controls.gameObject.SetActive(false);
        }
        ms.defaultHighlight = null;
        ms.backButton = null;
        return true;
    }
}

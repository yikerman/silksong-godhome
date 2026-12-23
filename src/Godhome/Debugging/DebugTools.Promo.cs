using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>
/// [Godhome] 调试：宣传片导演（Debug.Promo，默认关）。按配置的段落顺序替玩家走一遍，同时用 PromoRecorder 录像：
/// - menu：从空槽新建织忆圣所存档。
/// - tools：打开物品栏的工具页（一开始就有全部工具和纹章）；
/// - atrium：在前厅走过几扇门，打开一扇门的挑战界面、套两个束缚、关上；
/// - hall：巡视长廊下层、预览拉杆和难度选择。
/// - fights：Debug.PromoBosses 里的 Boss 依次从各自的雕像开战；
/// - pantheon：走到门前，跑万神殿自检（Debug.SelfTestPantheon 等配置），每场让大黄蜂真打一会儿；
/// - roof：前厅上层的第五扇门。
/// 每场战斗先由 PromoBot 替玩家真打 Debug.PromoBotSeconds 秒，之后照自检的办法用调试伤害收尾。跑完退出游戏。
/// 只在 Debug.Enabled、存档槽在 Safety.EnabledSlots 里时动手（menu 段只用空槽，绝不覆盖已有存档）。
/// </summary>
internal sealed partial class DebugTools
{
    internal static bool PromoRunning { get; private set; }

    private bool promoStarted;
    private float promoSince = -1f;
    private bool promoSlotChecking;
    private bool? promoSlotExists;
    private float promoSlotAskedAt;
    private float promoLogAt;

    /// <summary>Brawl 在这个时刻之前不用调试伤害（宣传片：让大黄蜂先真打一会儿）。</summary>
    private float promoHoldUntil;

    private static readonly List<string> NoPromoSteps = new();

    private static readonly HashSet<string> AllowedPromoSteps = new(StringComparer.Ordinal)
    {
        "menu", "tools", "atrium", "hall", "fights", "pantheon", "roof",
    };

    /// <summary>配置的段落（仅放行白名单段落名，防止配置注入到录像文件名或命令行参数）。</summary>
    private static List<string> PromoSteps()
    {
        string v = GodhomeConfig.DebugPromo.Value ?? "";
        if (string.IsNullOrWhiteSpace(v))
        {
            return NoPromoSteps;
        }
        return v.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim().ToLowerInvariant())
            .Where(AllowedPromoSteps.Contains)
            .ToList();
    }

    /// <summary>menu 段用的槽：Safety.EnabledSlots 里的第一个（写 all 不算）。</summary>
    private static int PromoSlot()
    {
        foreach (string s in (GodhomeConfig.EnabledSlots.Value ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(s, out int n) && GodhomeConfig.IsSlotEnabled(n))
            {
                return n;
            }
        }
        return 0;
    }

    private void TickPromo(GameManager gm)
    {
        if (promoStarted)
        {
            return;
        }
        List<string> steps = PromoSteps();
        if (steps.Count == 0)
        {
            return;
        }
        if (steps[0] == "menu")
        {
            int slot = PromoSlot();
            if (slot <= 0)
            {
                promoStarted = true;
                GodhomePlugin.Log.LogWarning("[Godhome] 宣传片：Safety.EnabledSlots 里没有可用的槽，不录 / promo: no enabled slot, not recording");
                return;
            }
            UIManager? ui = UIManager.instance;
            bool title = gm.IsMenuScene() && ui != null && ui.menuState == MainMenuState.MAIN_MENU;
            if (Time.unscaledTime >= promoLogAt)
            {
                promoLogAt = Time.unscaledTime + 5f;
                GodhomePlugin.Log.LogInfo($"[Godhome] 宣传片等标题画面 / promo waiting for the title: menuScene={gm.IsMenuScene()} menuState={(ui != null ? ui.menuState.ToString() : "-")} gameState={gm.GameState}");
            }
            if (!title)
            {
                promoSince = -1f;
                return;
            }
            if (promoSince < 0f)
            {
                promoSince = Time.unscaledTime;
            }
            if (Time.unscaledTime - promoSince < 6f)
            {
                return;
            }
            if (promoSlotExists == null)
            {
                if (!promoSlotChecking)
                {
                    promoSlotChecking = true;
                    gm.HasSaveFile(slot, exists => promoSlotExists = exists);
                }
                return;
            }
            if (promoSlotExists == true)
            {
                // 槽不是空的：在标题画面再等一会儿（录制脚本可能正在把这个槽的存档挪走），每 3 秒再问一次；3 分钟还不空就不录。
                if (Time.unscaledTime - promoSince < 180f)
                {
                    if (Time.unscaledTime - promoSlotAskedAt > 3f)
                    {
                        GodhomePlugin.Log.LogInfo($"[Godhome] 宣传片：槽 {slot} 还不是空的，等 / promo: slot {slot} not empty yet, waiting");
                        promoSlotAskedAt = Time.unscaledTime;
                        promoSlotExists = null;
                        promoSlotChecking = false;
                    }
                    return;
                }
                promoStarted = true;
                GodhomePlugin.Log.LogWarning($"[Godhome] 宣传片：槽 {slot} 不是空的，menu 段不新建存档，不录 / promo: slot {slot} is not empty; refusing the menu segment");
                return;
            }
            promoStarted = true;
            StartPromo(steps, slot);
            return;
        }
        bool playing = !gm.IsMenuScene() && HeroController.SilentInstance != null && gm.GameState == GameState.PLAYING;
        if (autoLoadedSlot > 0 && gm.profileID == autoLoadedSlot && playing && Allowed() && ModeController.Instance != null && ModeController.Instance.InMode)
        {
            if (promoSince < 0f)
            {
                promoSince = Time.unscaledTime;
            }
            if (Time.unscaledTime - promoSince > 4f)
            {
                promoStarted = true;
                StartPromo(steps, gm.profileID);
            }
        }
        else
        {
            promoSince = -1f;
        }
    }

    /// <summary>导演协程的句柄、这次录制的编号和槽（停止、换档、关调试时作废它，Codex 审计 0.10.3 D03）。</summary>
    private Coroutine? promoRoutine;
    private int promoSession;
    private int promoRunSlot;

    /// <summary>导演已经进了游戏（menu 段之后）：从这时起每一帧都要满足 PromoOk。</summary>
    private bool promoInGame;

    private void StartPromo(List<string> steps, int slot)
    {
        promoSession++;
        promoRunSlot = slot;
        promoInGame = false;
        promoRoutine = StartCoroutine(PromoRun(steps, slot, promoSession));
    }

    /// <summary>
    /// 停掉宣传片：导演协程、自动走路和按键（Puppet / PromoBot）、自检标记，录像收尾。不退出游戏。
    /// 调试关了、槽不允许了、换了档、组件被禁用都走这里（以前导演协程不在 StopSelfTest 的管辖里，关调试后照样走路、操作，最后还退出游戏）。
    /// </summary>
    private void StopPromo(string why)
    {
        if (!PromoRunning && promoRoutine == null)
        {
            return;
        }
        GodhomePlugin.Log.LogWarning($"[Godhome] 宣传片停止 / promo stopped: {why}");
        Mark("abort", why);
        if (promoRoutine != null)
        {
            StopCoroutine(promoRoutine);
            promoRoutine = null;
        }
        promoSession++;
        PromoRunning = false;
        promoInGame = false;
        PromoBot.On = false;
        Puppet.Clear();
        Puppet.Active = false;
        SelfTestRunning = false;
        if (PromoRecorder.Instance != null && PromoRecorder.Recording && isActiveAndEnabled)
        {
            StartCoroutine(PromoRecorder.Instance.End());
        }
    }

    /// <summary>每帧（调试关着时也跑）：宣传片在跑，条件却不满足了就停。</summary>
    private void PromoGuard()
    {
        if (!PromoRunning)
        {
            return;
        }
        if (!DebugOn || !GodhomeConfig.IsSlotEnabled(promoRunSlot))
        {
            StopPromo("debug off or slot not allowed / 调试关了或槽不允许");
        }
        else if (promoInGame && !PromoOk(promoRunSlot))
        {
            StopPromo($"slot/debug/mode not ok (profile {GameManager.UnsafeInstance?.profileID}, inMode {ModeController.Instance?.InMode})");
        }
    }

    /// <summary>导演的协程停了（异常）：别一直录下去。</summary>
    private void PromoWatchdog()
    {
        if (PromoRunning && Time.frameCount - selfTestBeatFrame > 3600)
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 宣传片导演 3600 帧没有心跳，停止录像 / promo director stopped beating, ending the recording");
            int session = ++promoSession;
            promoRoutine = null;
            PromoRunning = false;
            PromoBot.On = false;
            Puppet.Clear();
            Puppet.Active = false;
            SelfTestRunning = false;
            if (PromoRecorder.Instance != null)
            {
                StartCoroutine(PromoQuitAfter(PromoRecorder.Instance.End(), session));
            }
        }
    }

    private IEnumerator PromoQuitAfter(IEnumerator end, int session)
    {
        yield return end;
        yield return PromoQuit(session, "watchdog / 看门狗");
    }

    /// <summary>录完退出游戏：等编码器收尾（不堵主线程，最多 3 分钟），再停 3 秒；等完了还是这一次、调试还开着才退出。</summary>
    private IEnumerator PromoQuit(int session, string why)
    {
        float until = Time.unscaledTime + 180f;
        while (PromoRecorder.Instance != null && PromoRecorder.Instance.Closing && Time.unscaledTime < until)
        {
            yield return null;
        }
        yield return new WaitForSecondsRealtime(3f);
        if (session != promoSession || !DebugOn || !GodhomeConfig.IsSlotEnabled(promoRunSlot))
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 宣传片：条件变了，不退出游戏 / promo: conditions changed, not quitting（{why}）");
            yield break;
        }
        Application.Quit();
    }

    private bool PromoOk(int slot) => DebugOn && GameManager.instance != null && GameManager.instance.profileID == slot && GodhomeConfig.IsSlotEnabled(slot)
        && ModeController.Instance != null && ModeController.Instance.InMode;

    private static string PScene() => GameManager.instance != null ? GameManager.instance.GetSceneNameString() : "";

    private static bool PHubReady()
    {
        ModeController? mc = ModeController.Instance;
        HeroController? h = HeroController.SilentInstance;
        return mc != null && mc.State == LoomState.Lobby && Lobby.Ready && LoomUI.Instance != null && LoomUI.Instance.CoverAlpha < 0.02f
            && h != null && h.acceptingInput && !h.controlReqlinquished && GameManager.instance != null && !GameManager.instance.IsInSceneTransition;
    }

    private static void Mark(string ev, string detail = "") => PromoRecorder.Mark(ev, detail);

    private IEnumerator PromoRun(List<string> steps, int slot, int session)
    {
        PromoRunning = true;
        Beat();
        PromoRecorder rec = PromoRecorder.Ensure(gameObject);
        if (gameObject.GetComponent<PromoBot>() == null)
        {
            gameObject.AddComponent<PromoBot>();
        }
        string name = string.Join("-", steps);
        if (!rec.Begin(name, out string err))
        {
            GodhomePlugin.Log.LogError($"[Godhome] 宣传片：录像开不了，不跑 / promo: recording could not start: {err}");
            PromoRunning = false;
            promoRoutine = null;
            yield break;
        }
        Puppet.Active = true;
        bool aborted = false;
        foreach (string step in steps)
        {
            Beat();
            if (step != "menu" && !PromoOk(slot))
            {
                Mark("abort", $"slot/debug not ok before {step} (profile {GameManager.instance?.profileID}, inMode {ModeController.Instance?.InMode})");
                aborted = true;
                break;
            }
            if (step != "menu")
            {
                SelfTestRunning = true;
                // 从这一段起每帧核对槽、存档对象、调试开关（PromoGuard），不满足马上停。
                promoInGame = true;
            }
            Mark("step", step);
            switch (step)
            {
                case "menu":
                    yield return PromoMenu(slot);
                    break;
                case "tools":
                    yield return PromoTools();
                    break;
                case "atrium":
                    yield return PromoAtrium();
                    break;
                case "hall":
                    yield return PromoHall();
                    break;
                case "fights":
                    yield return PromoFights();
                    break;
                case "pantheon":
                    yield return PromoPantheon();
                    break;
                case "roof":
                    yield return PromoRoof();
                    break;
                default:
                    Mark("unknown-step", step);
                    break;
            }
            Puppet.Clear();
            Mark("step-done", step);
        }
        PromoBot.On = false;
        Puppet.Clear();
        Puppet.Active = false;
        SelfTestRunning = false;
        Beat();
        yield return rec.End();
        PromoRunning = false;
        promoInGame = false;
        promoRoutine = null;
        if (aborted)
        {
            // 条件不满足提前结束的：只收尾，不替人退出游戏。
            GodhomePlugin.Log.LogInfo($"[Godhome] 宣传片提前结束，不退出游戏 / promo aborted, not quitting: {rec.BaseName}");
            yield break;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 宣传片录完，退出游戏 / promo finished, quitting: {rec.BaseName}");
        yield return PromoQuit(session, "finished / 录完");
    }

    // ───────────────────────────── 走路 ─────────────────────────────

    /// <summary>按住左右走到 x（卡住了跳一下，跳三次还卡就放弃）。</summary>
    private IEnumerator PromoWalkTo(float x, float timeout, float tol = 0.35f)
    {
        HeroActions? a = Puppet.Actions;
        HeroController? h = HeroController.SilentInstance;
        if (a == null || h == null)
        {
            yield break;
        }
        float end = Time.unscaledTime + timeout;
        float lastX = h.transform.position.x;
        float startY = h.transform.position.y;
        string scene = PScene();
        float moved = Time.unscaledTime;
        int jumps = 0;
        while (Time.unscaledTime < end && h != null)
        {
            Beat();
            if (PScene() != scene || h.transform.position.y < startY - 6f)
            {
                Mark("walk-left-area", $"scene={PScene()} y={h.transform.position.y:0.0} (start {startY:0.0})");
                break;
            }
            if (!h.acceptingInput || h.controlReqlinquished)
            {
                moved = Time.unscaledTime;
                yield return null;
                continue;
            }
            float dx = x - h.transform.position.x;
            if (Mathf.Abs(dx) < tol)
            {
                break;
            }
            Puppet.Hold(a.Right, dx > 0f);
            Puppet.Hold(a.Left, dx < 0f);
            if (Mathf.Abs(h.transform.position.x - lastX) > 0.05f)
            {
                lastX = h.transform.position.x;
                moved = Time.unscaledTime;
            }
            else if (Time.unscaledTime - moved > 0.8f)
            {
                if (++jumps > 3)
                {
                    Mark("walk-stuck", $"x={h.transform.position.x:0.0} target={x:0.0}");
                    break;
                }
                Puppet.Tap(a.Jump, 14);
                moved = Time.unscaledTime;
            }
            yield return null;
        }
        Puppet.Hold(a.Right, false);
        Puppet.Hold(a.Left, false);
        yield return null;
    }

    /// <summary>直接站到 x 处的地面上（往下找地面；剪辑时这里是切镜头）。</summary>
    private IEnumerator PromoStand(float x, float yHint, bool faceRight = true)
    {
        HeroController? h = HeroController.SilentInstance;
        if (h == null)
        {
            yield break;
        }
        RaycastHit2D hit = Physics2D.Raycast(new Vector2(x, yHint + 3f), Vector2.down, 25f, 1 << 8);
        float floor = hit.collider != null ? hit.point.y : yHint;
        Sanctum.StandAt(h, x, floor);
        if (faceRight)
        {
            h.FaceRight();
        }
        else
        {
            h.FaceLeft();
        }
        Mark("stand", $"x={x:0.0} floor={floor:0.0}{(hit.collider != null ? "" : " (no ground hit)")}");
        yield return Wait(0.8f);
    }

    /// <summary>朝一个方向走 seconds 秒（卡住了跳一下）。</summary>
    private IEnumerator PromoWalkFor(int dir, float seconds)
    {
        HeroController? h = HeroController.SilentInstance;
        if (h == null)
        {
            yield break;
        }
        yield return PromoWalkTo(h.transform.position.x + dir * 400f, seconds, 0.1f);
    }

    /// <summary>在门、雕像前照玩家按上（npc_control 进了 In Range 才按）；没打开就按 FSM 发 UP PRESSED 兜底。</summary>
    private IEnumerator PromoPressUp(GameObject? inspect, Func<bool> opened)
    {
        HeroActions? a = Puppet.Actions;
        PlayMakerFSM? fsm = inspect != null ? inspect.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "npc_control") : null;
        if (fsm != null)
        {
            yield return WaitFor(() => fsm.ActiveStateName == "In Range", 3f);
        }
        yield return Wait(0.5f);
        Puppet.Tap(a?.Up, 4);
        yield return WaitFor(opened, 2.5f);
        if (!opened() && fsm != null)
        {
            Mark("press-up-fallback", fsm.ActiveStateName);
            fsm.SendEvent("UP PRESSED");
            yield return WaitFor(opened, 4f);
        }
    }

    // ───────────────────────────── 段落 ─────────────────────────────

    private IEnumerator PromoMenu(int slot)
    {
        UIManager ui = UIManager.instance;
        GameManager gm = GameManager.instance;
        ModeController mc = ModeController.Instance!;
        Mark("menu-title");
        yield return Wait(4f);
        ui.UIGoToProfileMenu();
        Mark("menu-profiles");
        yield return Wait(3.5f);
        UnityEngine.UI.SaveSlotButton? button = slot switch
        {
            1 => ui.slotOne,
            2 => ui.slotTwo,
            3 => ui.slotThree,
            4 => ui.slotFour,
            _ => null,
        };
        if (button == null)
        {
            Mark("menu-abort", "no slot button");
            yield break;
        }
        // 提交前再问一次这个槽是不是空的（绝不覆盖已有存档）。
        bool? exists = null;
        gm.HasSaveFile(slot, e => exists = e);
        yield return WaitFor(() => exists != null, 10f);
        if (exists != false)
        {
            Mark("menu-abort", $"slot {slot} exists={exists}");
            yield break;
        }
        EventSystem.current.SetSelectedGameObject(button.gameObject);
        Mark("menu-slot-selected", slot.ToString());
        yield return Wait(1.5f);
        ExecuteEvents.Execute(button.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
        Mark("menu-slot-submit", slot.ToString());
        yield return WaitFor(() => ui.menuState == MainMenuState.PLAY_MODE_MENU, 10f);
        yield return Wait(1.8f);
        if (gm.profileID != slot || ui.menuState != MainMenuState.PLAY_MODE_MENU)
        {
            Mark("menu-abort", $"profile {gm.profileID}, menu {ui.menuState}");
            yield break;
        }
        Mark("menu-playmode");
        Transform? gg = ui.playModeMenuScreen != null ? ui.playModeMenuScreen.transform.Find("Content/GGButton") : null;
        if (gg == null && ui.playModeMenuScreen != null)
        {
            gg = ui.playModeMenuScreen.GetComponentsInChildren<StartGameEventTrigger>(true)
                .FirstOrDefault(t => Traverse.Create(t).Field("bossRush").GetValue<bool>())?.transform;
        }
        if (gg == null)
        {
            Mark("menu-abort", "no GGButton");
            yield break;
        }
        EventSystem.current.SetSelectedGameObject(gg.gameObject);
        Mark("menu-gg-selected");
        yield return Wait(3.5f);
        ExecuteEvents.Execute(gg.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
        Mark("menu-gg-submit");
        yield return WaitFor(() => !gm.IsMenuScene() && HeroController.SilentInstance != null && gm.GameState == GameState.PLAYING && gm.profileID == slot, 180f);
        Mark("menu-in-game", PScene());
        SelfTestRunning = Allowed();
        yield return WaitFor(PHubReady, 120f);
        Mark("lobby-ready", $"{PScene()} state={mc.State}");
        yield return Wait(2.5f);
    }

    private IEnumerator PromoTools()
    {
        yield return WaitFor(PHubReady, 60f);
        HeroActions? a = Puppet.Actions;
        if (a == null)
        {
            yield break;
        }
        Mark("tools-open");
        Puppet.Tap(a.OpenInventoryTools, 4);
        yield return Wait(5.5f);
        Mark("tools-close");
        Puppet.Tap(a.OpenInventoryTools, 4);
        yield return Wait(2f);
        if (!PHubReady())
        {
            Puppet.Tap(a.MenuCancel, 4);
            yield return Wait(2f);
        }
        if (!PHubReady())
        {
            Puppet.Tap(a.OpenInventory, 4);
            yield return Wait(2f);
        }
        yield return WaitFor(PHubReady, 10f);
        Mark("tools-done", PHubReady() ? "ready" : "not ready");
    }

    private IEnumerator PromoAtrium()
    {
        yield return WaitFor(PHubReady, 60f);
        var door = Sanctum.Doors.FirstOrDefault(d => !d.Locked);
        if (door == null)
        {
            yield break;
        }
        yield return PromoStand(door.X - 8f, door.Floor);
        yield return PromoWalkTo(door.X, 6f);
        yield return Wait(0.8f);
        door.Interact!.Interact();
        yield return Wait(1.4f);
        if (LoomUI.Instance?.DoorChallenge == door)
        {
            int session = PantheonMenu.Session;
            foreach (int i in new[] { 0, 3 })
            {
                PantheonMenu.PressForTest(i, session);
                yield return Wait(0.9f);
            }
            LoomUI.Instance.CloseChallenge(false);
        }
        yield return WaitFor(PHubReady, 10f);
    }

    private IEnumerator PromoHall()
    {
        yield return WaitFor(PHubReady, 60f);
        var statue = Sanctum.Statues.FirstOrDefault(s => s.Def.Variants.Count > 1);
        if (statue == null)
        {
            yield break;
        }
        yield return PromoStand(Sanctum.HallLeft + Sanctum.LiftOffset, Sanctum.FloorY);
        yield return PromoWalkTo(statue.X, 8f);
        yield return Wait(0.6f);
        statue.Cycle(save: false);
        yield return WaitFor(() => !statue.Swapping, 5f);
        statue.Interact!.Interact();
        yield return Wait(1.4f);
        if (LoomUI.Instance?.Challenge == statue)
        {
            for (int tier = 0; tier < 3; tier++)
            {
                ChallengeMenu.Highlight(tier, ChallengeMenu.Session);
                yield return Wait(0.85f);
            }
            LoomUI.Instance.CloseChallenge(false);
        }
        yield return WaitFor(PHubReady, 10f);
    }

    private IEnumerator PromoFights()
    {
        ModeController mc = ModeController.Instance!;
        List<BossDef> list = (GodhomeConfig.DebugPromoBosses.Value ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => BossCatalog.Find(s.Trim())).Where(b => b != null && b.ArenaReady).Cast<BossDef>().ToList();
        Mark("fights", string.Join(",", list.Select(b => b.Id)));
        int i = 0;
        foreach (BossDef b in list)
        {
            Beat();
            if (!Allowed())
            {
                break;
            }
            yield return WaitFor(PHubReady, 90f);
            yield return WaitFor(() => !SaveGuard.SaveQueueBusy(), 15f);
            string? statue = StatueCatalog.Of(b)?.Id;
            if (statue != null && Sanctum.Find(statue) is Statue slot)
            {
                slot.SetCurrent(b, save: false);
                yield return PromoStand(slot.X - 1.8f, slot.Floor);
            }
            int tier = i % 3;
            Mark("fight-begin", $"{b.Id} tier {tier} statue {statue ?? "-"}");
            mc.StartFight(b, tier, statue);
            yield return PromoFightBody(b);
            i++;
        }
    }

    /// <summary>一场：等进场、开战（挑战位先发挑战），让大黄蜂真打，再收尾，等回到大厅。</summary>
    private IEnumerator PromoFightBody(BossDef b)
    {
        ModeController mc = ModeController.Instance!;
        yield return WaitFor(() => mc.State == LoomState.Fight || (mc.State == LoomState.Lobby && !mc.FightLoading && PHubReady()), 90f);
        yield return WaitFor(() => mc.State == LoomState.Fight, 60f);
        if (mc.State != LoomState.Fight || mc.CurrentBoss != b)
        {
            Mark("fight-missing", $"{b.Id} state={mc.State} boss={mc.CurrentBoss?.Id}");
            yield break;
        }
        int fightNo = mc.FightSerial;
        List<string> scenes = ModeController.ScenesOf(b);
        ResetPeaks();
        Mark("fight", $"{b.Id} {PScene()}");
        if (b.Arena.Challenge)
        {
            yield return WaitFor(() => mc.State != LoomState.Fight || !Allowed() || Arena.StartedIn(fightNo, out _), 3f);
            if (!Arena.StartedIn(fightNo, out _))
            {
                var ch = new float[3];
                yield return SendChallenge(mc, b, scenes, fightNo, ch);
            }
        }
        else
        {
            yield return WaitFor(() => mc.State != LoomState.Fight || !Allowed() || Arena.StartedIn(fightNo, out _), StartTimeout);
        }
        Mark("wake", $"{b.Id} started={Arena.StartedIn(fightNo, out _)}");
        PromoBot.On = true;
        var row = new Row { Boss = b };
        yield return Brawl(mc, b, scenes, row, 90f);
        PromoBot.On = false;
        Puppet.Clear();
        Mark(mc.LastResult == FightResult.Won ? "won" : "no-win", $"{b.Id} {row.Note}");
        if (mc.State == LoomState.Fight && Allowed())
        {
            mc.ReturnToLobby("promo timeout / 宣传片超时");
        }
        yield return WaitFor(() => mc.State == LoomState.Lobby, 90f);
        yield return WaitFor(PHubReady, 30f);
        Mark("back", $"{b.Id} {PScene()}");
        yield return Wait(2f);
    }

    private IEnumerator PromoPantheon()
    {
        yield return WaitFor(PHubReady, 60f);
        string pid = GodhomeConfig.SelfTestPantheon.Value?.Trim() ?? "";
        PantheonDef? p = PantheonCatalog.Find(pid.Length > 0 ? pid : "p1");
        if (p == null)
        {
            Mark("pantheon-missing", pid);
            yield break;
        }
        if (Sanctum.FindDoor(p.Id) is PantheonDoor door)
        {
            yield return PromoStand(door.X - 6f, door.Floor);
            yield return PromoWalkTo(door.X, 6f);
            yield return Wait(0.6f);
        }
        Mark("pantheon", p.Id);
        PromoBot.On = true;
        yield return PantheonSelfTest(p, ParseBindings(GodhomeConfig.SelfTestBindings.Value), Mathf.Max(0, GodhomeConfig.SelfTestPantheonAbortAt.Value), ++selfTestRun);
        PromoBot.On = false;
        SelfTestRunning = Allowed();
        Mark("pantheon-done", $"{p.Id} {SelfTestStatus}");
        yield return Wait(2f);
    }

    private IEnumerator PromoRoof()
    {
        yield return WaitFor(PHubReady, 60f);
        if (Sanctum.Doors.FirstOrDefault(d => d.Level == 2) is PantheonDoor door)
        {
            yield return PromoStand(door.X - 10f, door.Floor);
            yield return PromoWalkTo(door.X, 8f);
            yield return Wait(3f);
        }
    }
}

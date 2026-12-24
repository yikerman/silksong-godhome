using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Godhome;

internal enum LoomState
{
    Off,
    ToLobby,
    Lobby,
    ToFight,
    Fight,
    Won,

    /// <summary>万神殿连战：正在去休息点（真实的长椅房间）。</summary>
    ToRest,

    /// <summary>万神殿连战：在休息点（坐长椅回血，从任意出口离开就进下一场）。</summary>
    Rest,
}

/// <summary>战斗结果，自检程序用。</summary>
internal enum FightResult
{
    None,
    Won,
    Died,
    Abandoned,
}

/// <summary>
/// [Godhome] 织忆圣所状态机（第二版：神居存档）。
/// 只在神居存档（PlayerData.bossRushMode = true）里工作：读档后接管 → 大厅 → 选 Boss → 战斗 → 回大厅。没有“离开”。
/// 存档模型：大厅里照常存档（写实时数据，换装能保存）；开战前给大厅状态拍快照，战斗中存档写快照，
/// 回大厅时把快照拷回实时数据再丢掉。战斗里发生的一切都不会留在神居存档里。
/// 场景切换都用游戏自己的 BeginSceneTransition：进场以场地的 door_dreamEnter 为入口，回程以 door_dreamReturn 为入口
/// （见 Arena 和 docs/arena.md）。
/// </summary>
internal sealed partial class ModeController : MonoBehaviour
{
    /// <summary>
    /// 赢了以后由场地控制器（BossSceneController）等 Arena.BossesDeadWait 秒再回程（OnBossSceneComplete）。
    /// 人正在危险复活、转场时它会一直等；超过这么久还没回程就自己走（兜底）。
    /// </summary>
    internal const float WonTimeout = Arena.BossesDeadWait + 10f;
    private const float TransitionTimeout = 60f;

    internal static ModeController? Instance { get; private set; }

    internal LoomState State { get; private set; } = LoomState.Off;

    internal bool InMode => State != LoomState.Off;

    internal BossDef? CurrentBoss { get; private set; }

    /// <summary>这一场的难度：0 素织（原版）、1 重织（受到的伤害翻倍）、2 断丝（挨一下就断）。</summary>
    internal int CurrentTier { get; private set; }

    // 同一尊雕像可切换多位对手。只有实际接受的挑战会改变下次的预选项。
    private BossDef? lastStatueBoss;

    internal int InitialTier(BossDef boss) => lastStatueBoss == boss ? CurrentTier : 0;

    /// <summary>长廊束缚保留到离开长廊或退出存档。</summary>
    internal Binding WorkshopBindings { get; set; }

    /// <summary>从哪尊雕像（或哪扇万神殿的门，见 DoorSpot）开的战：回大厅时从它前面的回程门进来。名录、自检开的战没有。</summary>
    private string? returnStatue;

    /// <summary>本次战败的临时落点。只在当前回程使用，不写入长椅存档。</summary>
    private string? deathReturn;

    internal FightResult LastResult { get; private set; }

    /// <summary>上次胜利是怎么判定的："bosses"（场地控制器登记的 Boss 都死了）或 "end …"（表里的结束状态里的 EndGGBossScene）。</summary>
    internal string LastWinHow { get; private set; } = "";

    /// <summary>上一次赢了以后是兜底回程的（场地控制器 WonTimeout 秒没回程）。自检记下来。</summary>
    internal bool LastWonFallback { get; private set; }

    /// <summary>当前 Boss 的血量组件（只给自检、调试用，判胜不看它；用之前调 ScanBoss）。</summary>
    internal IReadOnlyList<HealthManager> BossHealth => bossHms;

    internal float FightElapsed => State switch
    {
        LoomState.Fight => Mathf.Max(0f, Time.unscaledTime - fightStart),
        LoomState.Won => Mathf.Max(0f, fightEnd - fightStart),
        _ => 0f,
    };

    /// <summary>最近一次由我们发起的存档（大厅存档、SaveNow）的结果：null = 还没回来。</summary>
    internal bool? LastSaveResult { get; private set; }

    /// <summary>这一场 Boss 倒下以后，游戏自己要切去别的场景（演出、记忆、结局）被改道回圣所的次数。</summary>
    internal int WinRedirects { get; private set; }

    /// <summary>由我们发起的存档次数（自检用来等“这一次”的结果）。</summary>
    internal int SaveCount { get; private set; }

    private readonly List<HealthManager> bossHms = new();
    private readonly HeroRecovery heroRecovery = new();
    private bool ourTransition;

    /// <summary>暂停中要发起的场景切换，继续游戏后再切。记下当时的状态和场次，变了就作废。</summary>
    private (string Scene, string Gate, bool Respawning, LoomState State, int Serial)? pendingTransition;

    /// <summary>暂停中请求的回大厅（原因），继续游戏后再执行。</summary>
    private string? pendingReturn;
    private bool pendingReturnFault;
    private float stateSince;
    private float fightStart;
    private float fightEnd;

    /// <summary>
    /// 正在进入或进行一场战斗（整场战斗期间，场景物体的 Start 读持久记录时都要看它，见 PersistencePatches）。
    /// </summary>
    internal bool FightLoading => (State is LoomState.ToFight or LoomState.Fight) && CurrentBoss != null;
    private bool retriedTransition;

    /// <summary>转场重试后还是没到（或者一直卡在转场里）：已经放弃过一次（作废连战、解开束缚），换状态时清掉。</summary>
    private bool transitionGaveUp;

    /// <summary>这场用了调试辅助（自检、秒杀键、调试无敌）：不记尝试、通关、最快时间（Codex 审查 #12）。</summary>
    private bool fightAssisted;
    private bool attemptCounted;
    private readonly HashSet<string> ignoredHms = new();

    /// <summary>每场战斗的编号。延后执行的场景调整步骤每次等待后都核对它，过期的不再执行（Codex 复审）。</summary>
    private int fightSerial;

    // 回大厅：快照拷回后，到达大厅之前不保存场景状态；拍快照时的运行时复活点到达后再恢复一次。
    private RespawnState? lobbyRespawn;
    private bool restoreFailed;
    private int lobbyAttempts;

    // 每次读进神居存档只补一次满配（按数据对象认）。
    private PlayerData? kitAppliedTo;

    /// <summary>正在进行的万神殿连战（没有就是 null）。</summary>
    internal PantheonRun? Run { get; private set; }

    /// <summary>最近一次完成的万神殿结算（自检核对用）。</summary>
    internal PantheonResult? LastPantheonResult { get; private set; }

    /// <summary>最近一次失败（死亡、放弃）的万神殿和原因（自检核对用）。</summary>
    internal string LastPantheonFail { get; private set; } = "";

    // 门前只回顾本次读档以来的实战死亡。休息时 Index 已指向下一战，不能归到那位对手。
    private readonly Dictionary<PantheonDef, int> lastDefeats = new();

    internal int? LastDefeat(PantheonDef door) => lastDefeats.TryGetValue(door, out int index) ? index : null;

    /// <summary>回到门前以后要弹出的结算。</summary>
    private PantheonResult? pendingResult;
    internal VictoryMarks Awards { get; } = new();

    /// <summary>连战期间不记单场战绩。</summary>
    private bool runFight;

    private void Awake()
    {
        Instance = this;
        SceneManager.sceneLoaded += OnUnitySceneLoaded;
        SceneManager.sceneUnloaded += OnUnitySceneUnloaded;
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(Instance, this))
        {
            // 织针束缚压着实时数据里的织针等级（Bindings）：控制器没了也要改回去，不留在内存里的存档数据上。
            Bindings.Clear("mode controller destroyed / 模式控制器销毁");
        }
        heroRecovery.Clear();
        UnhookRestUnloading();
        SceneManager.sceneLoaded -= OnUnitySceneLoaded;
        SceneManager.sceneUnloaded -= OnUnitySceneUnloaded;
    }

    /// <summary>这一场的编号（巡视用来确认还是同一场战斗）。</summary>
    internal int FightSerial => fightSerial;

    /// <summary>
    /// 大厅这个场景实例真的卸载了（按场景句柄认）：用到借来精灵的物体已经跟着销毁，这时才放图集（Codex 审查 v0.6.0 #10）。
    /// </summary>
    private void OnUnitySceneUnloaded(Scene scene)
    {
        if (scene.handle == outgoingScene)
        {
            outgoingScene = 0;
        }
        try
        {
            // 万神殿换场：旧场景卸掉以后，再有的回血、花丝都是新场景里的（进新场景时游戏可能回满血），不再记进带过去的数。
            if (Run != null && Run.CarryLate)
            {
                Run.CarryLate = false;
                GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿换场：旧场景卸载（{scene.name}），不再记换场黑屏里的回血和工具 / pantheon: old scene unloaded; late heals and crafts no longer counted");
            }
            if (Sanctum.LobbySceneRef.handle != 0 && scene.handle == Sanctum.LobbySceneRef.handle)
            {
                ReleaseSanctum("lobby unloaded / 大厅卸载");
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 大厅卸载时清理出错 / cleanup on lobby unload failed: {e}");
        }
    }

    /// <summary>大厅实例已经不在了（卸载了或者从没准备过）：可以放掉图集。</summary>
    private static bool LobbyGone => !Sanctum.LobbySceneRef.IsValid() || !Sanctum.LobbySceneRef.isLoaded;

    /// <summary>
    /// 场景刚加载完（物体 Awake 已跑、Start 没跑，大黄蜂还没放进来，画面是黑的）。只在神居存档里：
    /// - 战斗的场景（入口、宿主、附加的 Boss 场景）：改成神居场地（Arena.Prepare：入场门、场地控制器、堵出口、清场、补丁）。
    /// - 大厅：马上藏起原房间、搭好圣所的地形、镜头和回程门，黑幕盖住画面，等到达后借图集搭画面（Sanctum.BuildRoutine）再揭开。
    /// 普通存档进这些房间什么都不改。
    /// </summary>
    private void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
    {
        try
        {
            GameManager gm = GameManager.UnsafeInstance;
            if (gm == null || !GodhomeSave.IsGodhome(gm))
            {
                return;
            }
            if (FightLoading && ScenesOf(CurrentBoss!).Contains(scene.name))
            {
                Arena.Prepare(scene);
                FightAudio.Route(scene);
                return;
            }
            if (IsForeignAdditive(scene.name))
            {
                // 战斗中按原条件附加加载了这一场以外的场景（宿主场景还带着别的 Boss 场景时看得出来，例如沙克拉的 Greymoor_08_boss）。
                // 这里记真正加载了的（Codex 审查 0.9.0 第二轮 #11）；要不加载就在表里写 arena.noAdditive。
                // 措辞不说“附加”：进错主场景时也会到这里（第三轮 #12），括号里是加载方式。
                GodhomePlugin.Log.LogWarning($"[Godhome] 战斗中加载了这一场以外的场景 / a scene outside this fight was loaded during it: {scene.name} ({mode})");
            }
            // 休息点与大厅共用 Weave_07。休息时只接管长椅，不覆盖原地形和出口。
            bool rest = State is LoomState.ToRest or LoomState.Rest;
            if (scene.name != (rest ? PantheonCatalog.RestScene : Lobby.Scene))
            {
                return;
            }
            if (!rest)
            {
                Sanctum.Prepare(scene);
            }
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var pm in root.GetComponentsInChildren<PlayMakerFSM>(true))
                {
                    PantheonRestBench.Configure(pm);
                }
            }
            // 黑幕挡到画面搭好（搭建任务接手后由它管）；准备失败就不挡。
            if (!rest && Sanctum.Prepared)
            {
                LoomUI.Instance?.Cover(1f, () => Sanctum.Prepared && !Sanctum.Built && Sanctum.LobbySceneRef == scene);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 场景加载时准备出错 / prepare on scene load failed ({scene.name}): {e}");
        }
    }

    /// <summary>圣所的画面还要不要继续搭（离开大厅、模式重置了就停）。</summary>
    private bool LobbyAlive() => State == LoomState.Lobby && Sanctum.Prepared;

    /// <summary>离开大厅后（大厅场景已卸载）放掉圣所借的图集和静态引用。</summary>
    private static void ReleaseSanctum(string why)
    {
        Sanctum.Forget();
        // 挑战面板的图标用的是大厅的图集精灵：先解开（面板开着就撤掉），再还图集（Codex 审查 v0.7.0 #4）。
        // 万神殿的面板、结算也一样。
        LoomUI.Instance?.AbortResult(why);
        ChallengeMenu.ReleaseArt(why);
        PantheonMenu.ReleaseArt(why);
        PantheonResultScreen.ReleaseArt(why);
        SanctumArt.ReleaseAll(why);
        Tk2dArt.ReleaseAll(why);
        SanctumAudio.ReleaseAll(why);
    }

    /// <summary>标题画面每帧的清理（从 Update 挪出来，出错时整块兜底，不影响前面已经解除的存档拦截和模式重置）。</summary>
    private void TitleCleanup()
    {
        // 读档时新大厅可能已经加载、活动场景还是标题：大厅实例还在就不动它（它的黑幕、圣所归它自己）。
        if (LobbyGone)
        {
            if (SanctumArt.Holding || Tk2dArt.Holding || SanctumAudio.Holding || Sanctum.Prepared)
            {
                ReleaseSanctum("title / 标题画面");
            }
            // 首次接管前就回了标题（InMode 还是 false）也要撤掉大厅的黑幕（Codex 审查 v0.6.0 #7）。
            if (LoomUI.Instance != null && LoomUI.Instance.CoverAlpha > 0f)
            {
                LoomUI.Instance.ClearCover();
            }
            // 雕好的石像在两次进大厅之间留着缓存，回标题才销毁（这时没有雕像在用它们）。
            StatueCarver.ReleaseAll();
            // 标题画面不留复制的挑战面板（没有就什么都不做）。
            ChallengeMenu.Destroy("title / 标题画面");
            PantheonMenu.Destroy("title / 标题画面");
            PantheonResultScreen.Destroy("title / 标题画面");
        }
        kitAppliedTo = null;
        if (!GameManager.instance.IsInSceneTransition && LobbyGone && GodhomePlugin.Instance.LeavingToTitle)
        {
            GodhomePlugin.Instance.ClearSlotSaveData();
        }
    }

    private void Update()
    {
        GameManager gm = GameManager.UnsafeInstance;
        if (gm == null)
        {
            return;
        }
        if (gm.IsMenuScene())
        {
            // 先解除存档拦截、再清理：下面的清理万一抛异常（每帧都会再抛），拦截也不能带进接着读的普通存档（审查）。
            if (SaveGuard.BlockAll)
            {
                SaveGuard.BlockAll = false;
                GodhomePlugin.Log.LogInfo("[Godhome] 回到标题画面，解除存档拦截 / back at the title screen, saves unblocked");
            }
            if (InMode)
            {
                // 回到标题画面：战斗中存的档已经是快照，这里只需丢掉内存状态。ForceReset 每一步单独兜底，最后一定回到 Off。
                ForceReset("returned to title / 回到标题画面");
            }
            try
            {
                TitleCleanup();
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogError($"[Godhome] 标题画面清理出错 / title-screen cleanup failed: {e}");
            }
            return;
        }
        // 有快照，内存里却已经是别的存档数据（读了别的档）：快照作废，不能再按模式的规则处理别人的数据（Codex 复审）。
        if (SaveGuard.Active && SaveGuard.Stale(gm))
        {
            if (SaveGuard.Mixed(gm))
            {
                // 只换了一个：另一个可能还是战斗里改过的实时数据，回标题之前一律不存（Codex 审查 0.8.0）。
                GodhomePlugin.Log.LogError("[Godhome] 内存里的存档数据只换了一半，拦下所有存档直到回标题画面 / only one of playerData/sceneData was replaced; blocking saves until the title screen");
                SaveGuard.BlockAll = true;
                ShowNotice(L.Get("ERR_NEED_RELOAD"), 10f);
            }
            ForceReset("save data replaced / 内存里换成了别的存档数据");
            return;
        }
        if (InMode && !GodhomeSave.IsGodhome(gm))
        {
            ForceReset("not a godhome save any more / 已经不是神居存档");
            return;
        }
        // 战斗中快照没了（不该发生）：实时数据是战斗数据，不能写进神居存档。回标题重新读档之前拦下所有存档。
        if ((State is LoomState.ToFight or LoomState.Fight or LoomState.Won or LoomState.ToRest or LoomState.Rest) && !SaveGuard.Active)
        {
            GodhomePlugin.Log.LogError("[Godhome] 战斗中快照丢失，拦下所有存档直到回标题画面 / the fight snapshot is gone; blocking saves until the title screen");
            SaveGuard.BlockAll = true;
            ForceReset("fight snapshot lost / 战斗快照丢失");
            ShowNotice(L.Get("ERR_NEED_RELOAD"), 10f);
            return;
        }

        if (State == LoomState.Off)
        {
            TryAttach(gm);
            return;
        }
        GodhomeResources.Tick();
        // 普通运行下不挂载 DebugTools，外部作弊器开启无敌时由 ModeController 直接标记本场辅助不记战绩。
        if (DebugTools.Instance == null && State is LoomState.ToFight or LoomState.Fight
            && CheatManager.Invincibility != CheatManager.InvincibilityStates.Off)
        {
            MarkAssisted("CheatManager.Invincibility");
        }

        // 暂停菜单开着：时间停了（timeScale 0），游戏的转场协程在暂停中开始会一直卡在淡出计时上
        // （GameManager.BeginSceneTransitionRoutine 用 Time.deltaTime 数 0.34 秒）。暂停期间什么都不做，
        // 战斗计时、转场超时也不算这段时间；要切的场景等继续游戏后再切。
        if (gm.IsGamePaused())
        {
            // 用真实时间数的计时都往后推（Codex 审查 v0.5.0 #4）：战斗用时、胜利后的回程兜底、转场超时。
            // 这一帧的跳变已经被 CatchUpClockJump 推过的，只再推剩下的那一点。
            float paused = clockJumpFrame == Time.frameCount ? Mathf.Min(Time.unscaledDeltaTime, ClockJumpCap) : Time.unscaledDeltaTime;
            clockJumpFrame = Time.frameCount;
            PushTimers(paused);
            return;
        }
        // 时钟一帧跳了一大截（见 ClockJumpCap）：超出的那段不是“游戏在跑、事情却没发生”，同样往后推。
        CatchUpClockJump();
        if (pendingReturn is string why)
        {
            // 暂停时请求的回大厅：还原快照、清难度、切场景放在继续以后一起做（Codex 审查 v0.5.0 #1）。
            bool fault = pendingReturnFault;
            pendingReturn = null;
            pendingReturnFault = false;
            GodhomePlugin.Log.LogInfo($"[Godhome] 继续游戏，回大厅 / resumed, going back to the lobby ({why}{(fault ? "，场地出错 / arena fault" : "")})");
            ReturnToLobby(why, fault);
        }
        if (pendingTransition is (string pScene, string pGate, bool pRespawning, LoomState pState, int pSerial))
        {
            pendingTransition = null;
            if (pState != State || pSerial != fightSerial)
            {
                // 等待期间状态已经变了（死亡复活、游戏自己的转场接管）：这个请求作废（Codex 审查 v0.5.0 #6）。
                GodhomePlugin.Log.LogInfo($"[Godhome] 挂起的切场景已过期，丢弃 / dropping a stale pending transition to {pScene} (state {pState} → {State})");
            }
            else
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 继续游戏，开始切场景 / resumed, changing scene now → {pScene}@{pGate}");
                Transition(pScene, pGate, pRespawning);
            }
        }

        if (State == LoomState.Lobby)
        {
            heroRecovery.CheckLobby(gm, fightSerial);
        }

        if (GodhomeConfig.LoomKey.Value.IsDown())
        {
            OnLoomKey();
        }

        // 判胜后停表，缚丝和退场演出不影响连战纪录。
        // 时钟一帧跳一大截时只算 ClockJumpCap（0.10.9：以前整段都算进去，加载时切窗口一次就多出一两分钟，进了最佳纪录）。
        if (Run != null && State is LoomState.ToFight or LoomState.Fight)
        {
            Run.Advance(SteadyDelta);
        }

        // 场地：看开战判定；附加场景的控制器迟迟没建好就回大厅（不在没改过的原场景里打）。
        if (FightLoading && Arena.Watch() is string arenaError)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 场地出错，回大厅 / arena error, back to the lobby: {arenaError}");
            ShowNotice(L.Get("ERR_ARENA"), 8f);
            ReturnToLobby("arena error / 场地出错", arenaFault: true);
            return;
        }
        CheckFightHud();
        CheckSilkHud();
        CheckPearlHud(gm);

        switch (State)
        {
            case LoomState.Won:
                if (waitingForHazard)
                {
                    LeaveWon();
                    break;
                }
                // 正常由场地控制器的 OnBossSceneComplete 回程（OnArenaComplete）；它一直没来（人在危险复活、转场）就兜底。
                if (Time.unscaledTime - fightEnd > WonTimeout)
                {
                    GodhomePlugin.Log.LogWarning($"[Godhome] 场地控制器 {WonTimeout:0} 秒没回程，自己走 / the arena controller did not finish in {WonTimeout:0} s; leaving anyway");
                    LastWonFallback = true;
                    LeaveWon();
                }
                break;
            case LoomState.ToLobby:
            case LoomState.ToFight:
            case LoomState.ToRest:
                CheckTransitionTimeout();
                break;
        }
    }

    private bool waitingForHazard;

    // 判胜退场或从暂停菜单离场时记住旧场景。BeginBoss 会提前换掉 CurrentBoss 和场次号，
    // 同名的下一场也必须能正常进场、受伤，所以只认旧场景的句柄。
    private int outgoingScene;
    internal bool LeavingArena => outgoingScene != 0 && SceneManager.GetActiveScene().handle == outgoingScene;

    private float hazardStarted;
    private const float HazardWaitCap = 8f;

    private float pendingWinDuration;
    private bool singleWinCommitted;
    private Action? restUnloadingHook;

    private void UnhookRestUnloading()
    {
        if (restUnloadingHook != null)
        {
            if (GameManager.UnsafeInstance is { } gm)
            {
                gm.UnloadingLevel -= restUnloadingHook;
            }
            restUnloadingHook = null;
        }
    }

    private void CommitSingleWin()
    {
        if (singleWinCommitted || fightAssisted || runFight || CurrentBoss == null)
        {
            return;
        }
        singleWinCommitted = true;
        CountAttempt();
        BossRecord r = GodhomePlugin.Instance.Records.Get(CurrentBoss.Id);
        bool first = r.ClearsAt(CurrentTier) == 0;
        float best = r.BestAt(CurrentTier);
        r.RecordWin(CurrentTier, pendingWinDuration);
        r.FirstClearUtc ??= DateTime.UtcNow.ToString("o");
        if (first || best < 0f || pendingWinDuration < best)
        {
            Awards.Single(CurrentBoss, CurrentTier, first);
        }
    }

    /// <summary>
    /// 退出到标题画面前（ReturnToMainMenuPatch.Prefix，在 SaveGame 之前）调用：
    /// 若单雕像战已判胜且主角仍存活（非同归于尽），在写盘前补提交战绩，避免玩家在 BossesDeadWait 期间退出而丢失本次通关记录。
    /// 万神殿的最后一场打赢了也一样（0.25.0）；还没打到最后一场就退出，照旧作废。
    /// </summary>
    internal void OnReturningToTitle()
    {
        if (State != LoomState.Won || fightAssisted || CurrentBoss == null
            || (Run != null ? !Run.IsLast || !Run.Ranked || Run.ClearCommitted : singleWinCommitted))
        {
            return;
        }
        HeroController? hc = HeroController.SilentInstance;
        if (hc == null || hc.cState.dead || (PlayerData.instance?.health ?? 0) <= 0)
        {
            return;
        }
        if (Run != null)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 最后一场判胜后退出到标题，先记下万神殿完成 / committing the finished pantheon before returning to title ({Run}，{L.Time(Run.Elapsed)})");
            CommitRunClear(Run);
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 判胜等待期间退出到标题，先提交单雕像战绩 / committing single-statue win before returning to title ({CurrentBoss.Id} tier {CurrentTier})");
        CommitSingleWin();
    }

    /// <summary>记一次万神殿完成。只记一次：退出到标题没退成、接着走完离场的，不重复记。</summary>
    private void CommitRunClear(PantheonRun run)
    {
        if (!run.Ranked || run.ClearCommitted)
        {
            return;
        }
        run.ClearCommitted = true;
        lastDefeats.Remove(run.Def);
        PantheonRecord rec = GodhomePlugin.Instance.Records.Pantheon(run.Def.Id);
        bool first = !rec.Completed;
        bool newCrown = first || (!run.Damaged && !rec.NoHits) || (run.Bindings == Binding.All && !rec.AllBindings);
        bool faster = rec.BestTime < 0f || run.Elapsed < rec.BestTime;
        Binding earned = run.Bindings;
        foreach (Binding mark in PantheonMenu.Order)
        {
            if (rec.Bound(mark))
            {
                earned &= ~mark;
            }
        }
        rec.Attempts++;
        rec.RecordClear(run.Bindings, run.Damaged, run.Elapsed);
        if (newCrown || earned != Binding.None || faster)
        {
            Awards.Pantheon(run.Def, earned, newCrown, first);
        }
    }

    private void LeaveWon()
    {
        // 危险复活结束之后再读取带去下一战的血量。
        HeroController hero = HeroController.SilentInstance;
        if (hero != null && (hero.cState.hazardDeath || hero.cState.hazardRespawning || hero.DoingHazardRespawn))
        {
            if (!waitingForHazard)
            {
                waitingForHazard = true;
                hazardStarted = Time.unscaledTime;
                GodhomePlugin.Log.LogInfo("[Godhome] 胜利后受伤，等危险复活后换场 / waiting for hazard respawn before leaving");
            }
            if (Time.unscaledTime - hazardStarted < HazardWaitCap)
            {
                return;
            }
            LastWonFallback = true;
            GodhomePlugin.Log.LogWarning("[Godhome] 危险复活超时，继续胜利转场 / hazard respawn timed out, continuing after victory");
        }
        waitingForHazard = false;
        outgoingScene = SceneManager.GetActiveScene().handle;
        if (Run != null)
        {
            ContinueRun(null);
        }
        else
        {
            CommitSingleWin();
            ReturnToLobby("win");
        }
    }

    /// <summary>场地控制器：Boss 都倒下了（BossSceneController.OnBossesDead，Arena 已核对是这一场）。</summary>
    private void OnArenaBossesDead(string how)
    {
        if (State == LoomState.Fight && CurrentBoss != null)
        {
            OnWin(how);
            return;
        }
        if (State == LoomState.ToFight && CurrentBoss != null)
        {
            // 人还没进场就判了胜（结束状态在加载时就走到了之类）：控制器的结束机会已经用掉（EndBossScene 防重入），
            // 这一场再也赢不了。进场后按场地出错回大厅、不记尝试（Codex 审查 0.9.0 第二轮 #2）。
            Arena.MarkFatal(fightSerial, $"进场前就判了胜 / bosses-dead before the hero entered: {how}");
            return;
        }
        // 已经在回程（Won、ToLobby……）收到的判胜不算（Codex 审查 0.9.0 #6）：记下来，出了问题查得到。
        GodhomePlugin.Log.LogWarning($"[Godhome] 不在战斗中收到判胜，不算 / bosses-dead outside a fight ignored: {how} (state {State})");
    }

    /// <summary>场地控制器：倒下后等完了（BossSceneController.OnBossSceneComplete）。人死了、正在转场时游戏不会调它。</summary>
    private void OnArenaComplete()
    {
        if (State == LoomState.Won)
        {
            StartCoroutine(FinishAfterBind(fightSerial));
        }
    }

    private IEnumerator FinishAfterBind(int serial)
    {
        // 缚丝先耗丝后回血。已经起手时，等本次结算后再读取要带去下一场的血量。
        float until = Time.time + 1.5f;
        while (State == LoomState.Won && fightSerial == serial)
        {
            var hero = HeroController.SilentInstance;
            if (hero == null || !hero.cState.isBinding || Time.time >= until)
            {
                LeaveWon();
                yield break;
            }
            yield return null;
        }
    }

    // ───────────────────────────── 接管神居存档 ─────────────────────────────

    /// <summary>读进了神居存档、能操作了：补满配，在大厅就直接进入大厅状态，不在就送回大厅。普通存档什么都不做。</summary>
    private void TryAttach(GameManager gm)
    {
        if (!GodhomeSave.IsGodhome(gm))
        {
            return;
        }
        HeroController hero = HeroController.SilentInstance;
        if (hero == null || !gm.IsGameplayScene() || gm.IsInSceneTransition || gm.GameState != GlobalEnums.GameState.PLAYING)
        {
            return;
        }
        if (SaveGuard.Active)
        {
            // 不该有快照（上一个存档的快照在回标题时就清了）。
            GodhomePlugin.Log.LogWarning("[Godhome] 接管时还有旧快照，丢弃 / a stale snapshot was still around when attaching, discarding");
            SaveGuard.Clear();
        }
        int kitChanges = 0;
        if (!ReferenceEquals(kitAppliedTo, gm.playerData))
        {
            kitAppliedTo = gm.playerData;
            kitChanges = GodhomeSave.ApplyKit(gm.playerData);
        }
        bool justCreated = GodhomeSave.TakeJustCreated(gm.playerData);
        LastResult = FightResult.None;
        string scene = gm.GetSceneNameString();
        bool repairedCutsceneData = HeroRecovery.NormalizeLoadedData(gm);
        GodhomePlugin.Log.LogInfo($"[Godhome] 接管神居存档 / attached to godhome save (slot {gm.profileID}, scene {scene})");
        if (Lobby.Is(scene))
        {
            SetState(LoomState.Lobby);
            SetDeathRespawnToLobby();
            Heal();
            heroRecovery.ArmLobby(gm, fightSerial);
            StartCoroutine(Sanctum.BuildRoutine(LobbyAlive));
            ShowBanner(L.F("BANNER_LOBBY", L.Get("LOOM_NAME")), 5f);
            // 新建的神居存档马上存一次（游戏的神居分支不播开场、也不存档，不存的话关游戏后槽还是空的）；
            // 补了满配也存一次。这时没有快照，写的是大厅的实时数据。
            if (justCreated || kitChanges > 0 || repairedCutsceneData)
            {
                SaveNow(justCreated ? "new godhome save / 新建神居存档" : repairedCutsceneData ? "repaired cutscene state / 修复演出标记" : "kit / 补满配");
            }
        }
        else
        {
            SetState(LoomState.ToLobby);
            lobbyAttempts = 0;
            // 新建的存档、补了满配：到了大厅（OnLobbyArrive）会存（复活点照样写本作的场景，见 SaveSanitizePatch）。
            GoLobby();
        }
    }

    private void OnLoomKey()
    {
        switch (State)
        {
            case LoomState.Fight:
                // 调试放弃也受存档槽白名单限制（Codex 复审）。
                if (DebugAllowed)
                {
                    ReturnToLobby("debug key / 调试键放弃");
                }
                break;
        }
    }

    /// <summary>调试开着，而且当前存档槽在白名单里。</summary>
    private static bool DebugAllowed
    {
        get
        {
            GameManager gm = GameManager.UnsafeInstance;
            return GodhomeConfig.DebugMode.Value && gm != null && GodhomeConfig.IsSlotEnabled(gm.profileID);
        }
    }

    internal void ForceReset(string reason)
    {
        GodhomePlugin.Log.LogInfo($"[Godhome] 模式重置 / mode reset: {reason}");
        // 每一步单独兜底（审查）：前面哪一步抛异常，后面的清理（尤其是束缚、快照）照样做，最后一定回到 Off，
        // 否则模式状态会带进接着读的普通存档（死亡不致命、出口改道、成就被拦）。
        static void Step(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogError($"[Godhome] 模式重置时这一步出错 / mode reset step failed ({what}): {e}");
            }
        }
        WorkshopBindings = Binding.None;
        lastStatueBoss = null;
        lastDefeats.Clear();
        Awards.Reset();
        Step("hero recovery", heroRecovery.Clear);
        Step("bindings", () => Bindings.Clear("mode reset / 模式重置"));
        Step("snapshot", SaveGuard.Clear);
        // 万神殿连战作废（回标题、换存档：这次不记录），束缚解开，结算不再弹。
        Step("damage hook", UnhookDamage);
        if (Run != null)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿作废 / pantheon dropped: {Run}（{reason}）");
        }
        Run = null;
        runFight = false;
        pendingResult = null;
        Step("result", () => LoomUI.Instance?.AbortResult("mode reset"));
        CurrentBoss = null;
        bossHms.Clear();
        ourTransition = false;
        pendingTransition = null;
        pendingReturn = null;
        pendingReturnFault = false;
        returnStatue = null;
        deathReturn = null;
        Step("rest unloading", UnhookRestUnloading);
        Step("arena", Arena.Clear);
        Step("music swaps", GodhomeMusic.ReleaseSwaps);
        Step("challenge", () => LoomUI.Instance?.AbortChallenge("mode reset"));
        // 复制的挑战面板挂在常驻的 UICanvas 下：模式重置（回标题、换存档）时销毁，下次打开再复制。
        Step("challenge menu", () => ChallengeMenu.Destroy("mode reset / 模式重置"));
        Step("pantheon menu", () => PantheonMenu.Destroy("mode reset / 模式重置"));
        Step("result screen", () => PantheonResultScreen.Destroy("mode reset / 模式重置"));
        Step("cover", () => LoomUI.Instance?.ClearCover());
        lobbyRespawn = null;
        restoreFailed = false;
        fightSerial++;
        SetState(LoomState.Off);
        // 大厅实例还在（人还在里面，或者正在转场还没卸载）就留着圣所，卸载时（OnUnitySceneUnloaded）再放；
        // 大厅已经不在了才在这里放（Codex 审查 v0.6.0 #10：不按“是不是活动场景”猜）。
        if (LobbyGone)
        {
            Step("sanctum", () => ReleaseSanctum("mode reset / 模式重置"));
        }
    }

    /// <summary>由我们发起一次存档，结果记在 LastSaveResult（自检结束时用）。</summary>
    internal void SaveNow(string why)
    {
        LastSaveResult = null;
        SaveCount++;
        GameManager.instance.SaveGame(ok =>
        {
            LastSaveResult = ok;
            GodhomePlugin.Log.LogInfo($"[Godhome] 存档 / save ({why}): {ok}");
        });
    }

    // ───────────────────────────── 大厅 ─────────────────────────────

    private void GoLobby()
    {
        SetDeathRespawnToLobby();
        (string scene, string gate, bool respawning) = LobbyEntry();
        Transition(scene, gate, respawning);
    }

    /// <summary>
    /// 回大厅的入口。从雕像（或万神殿的门）开的战：以 door_dreamReturn 为入口，把那尊雕像前的回程门名写进
    /// playerData.bossReturnEntryGate，GameManager.EnterHero 换过去（GameManager.cs:3313），游戏自己把人放在雕像前。
    /// 在快照拷回（RestoreForLobby）之后调，不然会被快照里的值盖掉。
    /// </summary>
    private (string Scene, string Gate, bool Respawning) LobbyEntry()
    {
        PlayerData pd = GameManager.instance.playerData;
        string? gate = returnStatue != null ? Sanctum.ReturnGateName(returnStatue) : null;
        if (gate != null)
        {
            pd.bossReturnEntryGate = gate;
            return (Lobby.Scene, Arena.ReturnGate, false);
        }
        pd.bossReturnEntryGate = "";
        // 死后的复活转场超时、走错场景要重试：还是回到那尊雕像、那扇门前（平时在 FilterTransition 里就改道了）。
        if (deathReturn is string origin && Sanctum.HasReturnSpot(origin))
        {
            pd.ResetTempRespawn();
            return (Lobby.Scene, Sanctum.DeathReturnPrefix + origin, true);
        }
        return (Lobby.Scene, Lobby.Marker, true);
    }

    /// <summary>
    /// 回大厅前把快照拷回实时数据（战斗里的改动全部撤掉），从这一刻到进入大厅都不保存场景状态，
    /// 免得把战场的场景状态写进还原后的数据（第一版离开圣所时的做法，Codex 复审）。
    /// 还原失败（含核对不一致）时保留快照：存档照样只写快照，回标题重新读档即可；之后不能再开战。
    /// </summary>
    private void RestoreForLobby(string why)
    {
        Arena.Clear();
        UnhookRestUnloading();
        GodhomeMusic.ReleaseSwaps();
        Bindings.Clear(why);
        if (!SaveGuard.Active)
        {
            return;
        }
        try
        {
            // 连战里在休息点换过配装（RunGear）：拷回快照后配装回到开殿前，工具缓存、纹章招式要跟着刷新。
            // 上面解开束缚时发的刷新在拷回之前，按的还是换过的配装（Codex 审计 0.10.3 风险“装备字段恢复后缓存是否刷新”）。
            RunGear gear = RunGear.Take(PlayerData.instance);
            // 先拷回、快照留着（Codex 审查 v0.6.0 #5）：到大厅之前人还在战场，转场途中的存档照样只写快照，
            // 到了以后 FinishRestore 再拷一次、丢掉快照。
            lobbyRespawn = SaveGuard.RestoreKeep(GameManager.instance, why);
            SaveGuard.SuppressLevelState = true;
            restoreFailed = false;
            if (gear.Differs(PlayerData.instance))
            {
                RunGear.Refresh("back to the lobby / 回大厅，配装回到开殿前");
            }
            heroRecovery.LeaveFight(GameManager.instance, fightSerial, why);
        }
        catch (Exception e)
        {
            restoreFailed = true;
            GodhomePlugin.Log.LogError($"[Godhome] 回大厅时还原失败（{why}），快照保留，存档只写快照 / restore failed on the way back ({why}); keeping the snapshot: {e}");
        }
    }

    /// <summary>
    /// 已经离开战场（到了大厅，或者回不去大厅只能停下）：最后再从快照拷一次（转场途中战场脚本改过的实时数据也撤掉），
    /// 核对一致后丢掉快照。失败就保留快照：存档照样只写快照，回标题重新读档即可，之后不能再开战。
    /// </summary>
    private void FinishRestore(string why)
    {
        if (!SaveGuard.Active)
        {
            return;
        }
        try
        {
            lobbyRespawn = SaveGuard.RestoreAndClear(GameManager.instance);
            restoreFailed = false;
        }
        catch (Exception e)
        {
            restoreFailed = true;
            GodhomePlugin.Log.LogError($"[Godhome] 到达后还原失败（{why}），快照保留，存档只写快照 / final restore failed ({why}); keeping the snapshot: {e}");
        }
    }

    /// <param name="arenaFault">场地出错（门没建成、判胜没装上、Boss 场景没加载）：不是玩家放弃，不记这场和万神殿的尝试（Codex 审查 0.9.0 #3）。</param>
    internal void ReturnToLobby(string reason, bool arenaFault = false)
    {
        if (State is not (LoomState.Fight or LoomState.Won or LoomState.ToFight))
        {
            return;
        }
        // 场地已经判定这一场赢不了（Watch 还没来得及报，比如进场后第一帧先处理了别的回大厅请求）：照样按场地出错算。
        arenaFault |= Arena.FatalFor(fightSerial);
        if (GameManager.instance.IsGamePaused())
        {
            // 暂停中不还原快照：转场要等继续游戏，这段时间人还在战场，快照得一直护着存档（Codex 审查 v0.5.0 #1）。
            if (pendingReturn == null)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 游戏暂停中，继续后再回大厅 / game paused; going back to the lobby after it resumes ({reason})");
            }
            pendingReturn = reason;
            // 暂停中又来了一次回大厅：场地出错的标记留着（Codex 审查 0.9.0 第二轮 #7），不被普通请求盖掉。
            pendingReturnFault |= arenaFault;
            return;
        }
        if (State != LoomState.Won)
        {
            LastResult = FightResult.Abandoned;
            // 进了战场才算一次尝试（进场失败、场地出错退回来的不算）。
            if (State == LoomState.Fight && !arenaFault)
            {
                CountAttempt();
            }
        }
        // 连战中途回大厅 = 这次万神殿作废（打完最后一个时 FinishRun 先清掉了 Run 再回来）。
        if (Run != null)
        {
            FailRun(reason, countAttempt: !arenaFault);
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 回大厅 / back to the lobby: {reason}");
        SetState(LoomState.ToLobby);
        lobbyAttempts = 0;
        RestoreForLobby(reason);
        GoLobby();
    }

    private void OnLobbyArrive()
    {
        if (!Sanctum.IsStatueSpot(returnStatue ?? deathReturn))
        {
            WorkshopBindings = Binding.None;
        }
        deathReturn = null;
        FinishRestore("arrived / 到达大厅");
        SaveGuard.SuppressLevelState = false;
        Bindings.Clear("arrived / 到达大厅");
        runFight = false;
        lobbyRespawn?.Apply(PlayerData.instance);
        lobbyRespawn = null;
        // 临时纹章标记、Boss 演出关掉的暂停等：在离开战场时（SaveGuard.RestoreKeep）就处理了，不在到达时清（Codex 复查）。
        SetState(LoomState.Lobby);
        CurrentBoss = null;
        bossHms.Clear();
        Arena.Clear();
        SetDeathRespawnToLobby();
        Heal();
        // 战斗里用掉的裂痕面具、储备缚丝跟着快照回来了，图标也要跟上（0.24.2）。
        RunToolSupply.RefreshPassiveHud();
        // 药量已回到开战前，不能再带着战斗中喝下的秘酿等效果去下一场。
        HeroController.instance.ClearEffects();
        heroRecovery.ArmLobby(GameManager.instance, fightSerial);
        // 兜底：战斗中放弃、Boss 演出收着 HUD 时被改道回来、判胜后死了，到了大厅 HUD 还收着就叫回来（大厅里没有该藏 HUD 的演出）。
        // 放在回满血之后：RestoreHud 见没血就当人在死，不叫。
        RestoreHud("arrived / 到达大厅");
        // 丝的数值到这里才定（拷回快照、回满丝）：丝轴跟上（HUD 还在滑入就等它出来）。
        SyncSilkHud("arrived / 到达大厅");
        // 从雕像开的战：游戏已经按回程门把人放在雕像前了（door_dreamReturn → bossReturnEntryGate），这里只核对。
        if (returnStatue != null)
        {
            string want = Sanctum.ReturnGateName(returnStatue) ?? "-";
            string via = HeroController.SilentInstance != null ? HeroController.SilentInstance.GetEntryGateName() : "";
            if (via == want)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 回到 / back at {returnStatue}（回程门 / return gate {via}）");
            }
            else
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 没有从回程门进来 / did not come back through the return gate: want {want}, came via '{via}'");
            }
        }
        StartCoroutine(Sanctum.BuildRoutine(LobbyAlive));
        returnStatue = null;
        if (restoreFailed)
        {
            ShowNotice(L.Get("ERR_RETURN"), 12f);
        }
        else
        {
            ShowBanner(L.F("BANNER_LOBBY", L.Get("LOOM_NAME")), 5f);
        }
        // 把战绩写盘：DataManager 跟着游戏存档保存模式进度。这时快照已丢弃，写的是大厅的实时数据
        // （还原失败时快照还在，写的是快照）。
        SaveNow("lobby / 大厅");
        // 万神殿打完：站到门前、黑幕揭开以后弹出结算（照前作 BossDoorChallengeCompleteUI）。
        if (pendingResult != null)
        {
            PantheonResult r = pendingResult;
            pendingResult = null;
            StartCoroutine(ShowResultWhenReady(r));
        }
    }

    /// <summary>等圣所搭好、黑幕揭开、人站好（最多 25 秒），再弹出万神殿的结算。期间离开大厅就不弹。</summary>
    private IEnumerator ShowResultWhenReady(PantheonResult r)
    {
        float waited = 0f;
        while (true)
        {
            if (State != LoomState.Lobby)
            {
                yield break;
            }
            HeroController hero = HeroController.SilentInstance;
            // 别的交互（门前、雕像的挑战面板）开着时一直等，超时也不弹（Codex 审查 0.8.0）：
            // 结算会接管操控和暂停，和面板抢着还原就会把暂停一直关着。
            bool otherUi = LoomUI.Instance == null || LoomUI.Instance.ChallengeBusy || LoomUI.Instance.ResultBusy;
            // 圣所先搭场景并揭开遮幕。两条路径都在打开结算前等待束缚图标、丝封和无伤光效。
            if (LoomUI.Instance?.CoverAlpha >= 0.02f)
            {
                yield return null;
                continue;
            }
            bool art = waited >= 5f || (SanctumArt.Has("inventory") && SanctumArt.Has("ui")
                && (r.Damaged || SanctumArt.Has("core_glows")));
            bool ready = !otherUi && art && Lobby.Ready && LoomUI.Instance!.CoverAlpha < 0.02f
                && hero != null && hero.isHeroInPosition && hero.acceptingInput && !hero.controlReqlinquished
                && !GameManager.instance.IsGamePaused();
            if (ready || (!otherUi && waited >= 25f && !GameManager.instance.IsGamePaused()))
            {
                break;
            }
            if (!GameManager.instance.IsGamePaused())
            {
                waited += SteadyDelta;
            }
            yield return null;
        }
        if (State == LoomState.Lobby && LoomUI.Instance != null)
        {
            LoomUI.Instance.ShowResult(r);
            Awards.AfterResult(r.Def);
        }
    }

    // ───────────────────────────── 战斗 ─────────────────────────────

    /// <summary>神居存档里每个 Boss 都能挑战。</summary>
    internal bool IsAvailable(BossDef b) => true;

    internal void StartFight(BossDef b, int tier = 0)
    {
        if (State != LoomState.Lobby)
        {
            return;
        }
        // 表里没有场地数据：运行时不猜，不开战（拍快照之前就拒绝）。
        if (!b.ArenaReady)
        {
            GodhomePlugin.Log.LogError($"[Godhome] {b.Id} 不能开战 / cannot fight: {(b.Arena.Broken.Length > 0 ? b.Arena.Broken : "没有场地数据（arena.door）/ no arena data")}");
            ShowNotice(L.Get("ERR_FIGHT"), 5f);
            return;
        }
        // 难度和雕像等快照拍成功以后再记（Codex 审查 v0.5.0 #7：被拒绝的开战不能留下它们）。
        if (SaveGuard.BlockAll || restoreFailed || SaveGuard.Active)
        {
            // 上一场没能还原（快照还在）或者出过异常：不能再拍新快照，只能回标题重新读档。
            ShowNotice(L.Get("ERR_NEED_RELOAD"), 6f);
            return;
        }
        // 游戏的存档在后台线程序列化，捕获的对象引用的是存档开始时的数据；还有没写完的存档时先不改数据（Codex 复审）。
        if (SaveGuard.SaveQueueBusy())
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 正在存档，稍后再开战 / a save is still being written, not starting {b.Id} yet");
            ShowNotice(L.Get("WAIT_SAVING"), 3f, error: false);
            return;
        }
        string statue = StatueCatalog.Of(b).Id;
        // 挑战面板开着（自检、调试键直接开战）：先关掉并交还暂停和交互，快照里不能带着面板的 disablePause（Codex 审查 v0.5.0 #2）。
        LoomUI.Instance?.AbortChallenge("fight starting");
        HeroRecovery.NormalizeLoadedData(GameManager.instance);
        try
        {
            // 给大厅的状态拍快照：战斗中存档写它，回大厅时拷回来。失败时还什么都没改，留在大厅（Codex 审查 #5）。
            SaveGuard.Take(GameManager.instance);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 开战前拍快照失败，取消 / snapshot before the fight failed, cancelled: {e}");
            SaveGuard.Clear();
            ShowNotice(L.Get("ERR_FIGHT"), 5f);
            return;
        }
        lastStatueBoss = b;
        CurrentTier = Mathf.Clamp(tier, 0, 2);
        returnStatue = statue;
        if (WorkshopBindings != Binding.None && GodhomeSave.IsGodhome(GameManager.instance)
            && GameManager.instance.GetSceneNameString() == Lobby.Scene && Sanctum.Find(statue) != null)
        {
            Bindings.Apply(WorkshopBindings, GameManager.instance.playerData, "workshop " + b.Id);
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 开始重温 / reliving {b.Id}（{L.Get("TIER_" + CurrentTier)}，雕像 / statue {statue}）");
        BeginBoss(b, firstFight: true, null);
    }

    /// <summary>
    /// 开一场（单场和万神殿的每一场都走这里）：这一场的状态清零、按表改 PlayerData、清持久记录，
    /// 然后以场地的 door_dreamEnter 为入口切到战场（场景加载时 Arena.Prepare 建门、建控制器）。
    /// redirect 不为空时是在游戏自己的转场里（FilterTransition）：改它的目的地，不另起转场。
    /// </summary>
    private void BeginBoss(BossDef b, bool firstFight, GameManager.SceneLoadInfo? redirect)
    {
        Awards.Leave();
        CurrentBoss = b;
        fightSerial++;
        singleWinCommitted = false;
        pendingWinDuration = 0f;
        heroRecovery.BeginFight(GameManager.instance, fightSerial);
        LastResult = FightResult.None;
        bossHms.Clear();
        ignoredHms.Clear();
        WinRedirects = 0;
        Arena.Begin(b, CurrentTier, fightSerial, OnArenaBossesDead, OnArenaComplete);
        ApplyBossState(b);
        ClearPersistent(b);
        if (firstFight)
        {
            GodhomeResources.RefillShards(GameManager.instance.playerData);
            Heal();
        }
        SetDeathRespawnToLobby();
        runFight = Run != null;
        if (Run != null)
        {
            // 结算使用最后一战开始时的纹章，连战直接沿用身上的配装。
            Run.FightCrestId = PlayerData.instance.CurrentCrestID;
        }
        // 万神殿里用过一次调试辅助，整串都算（前作没有这个，是我们不记录辅助战绩的规则）。
        fightAssisted = Run != null && Run.Assisted;
        attemptCounted = false;
        SetState(LoomState.ToFight);
        if (DebugTools.Instance != null && DebugTools.Instance.SelfTestRunning)
        {
            MarkAssisted("self-test / 自检");
        }
        else if (DebugTools.Instance != null && DebugTools.Instance.InvincibleActive)
        {
            // 无敌在大厅里就开着：开战时就算辅助，不等下一帧（Codex 复审）。
            MarkAssisted("invincible / 调试无敌");
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 进场 / to the arena: {b.Id} → {b.EntryScene} @ {Arena.EnterGate}{(Run != null ? "（万神殿 / pantheon " + Run + "）" : "")}");
        // 上一场的回程门名不能留着（万神殿连战中途不回大厅）。
        GameManager.instance.playerData.bossReturnEntryGate = "";
        if (redirect != null)
        {
            retriedTransition = false;
            Redirect(GameManager.instance, redirect, b.EntryScene, Arena.EnterGate, respawning: false, "pantheon next / 万神殿下一场");
        }
        else
        {
            Transition(b.EntryScene, Arena.EnterGate, respawning: false);
        }
    }

    // ───────────────────────────── 万神殿 ─────────────────────────────

    /// <summary>这个万神殿开了没有（要先完成的都完成了；前作第五扇门要前四扇都完成）。</summary>
    internal static bool PantheonUnlocked(PantheonDef p)
    {
        GodhomeSaveData rec = GodhomePlugin.Instance.Records;
        return p.Requires.All(rec.PantheonDone);
    }

    /// <summary>
    /// 开始一次万神殿连战（门前的挑战面板选好束缚后）：拍一份快照（整串共用），套上束缚，进第一场。
    /// 开殿前验证整条路线，快照贯穿所有战斗和休息点。
    /// </summary>
    internal void StartPantheon(PantheonDef p, Binding bindings)
    {
        if (State != LoomState.Lobby || p.Bosses.Count == 0)
        {
            return;
        }
        if (!PantheonUnlocked(p) && DebugTools.Instance?.SelfTestPrivileged != true)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 万神殿还没开 / pantheon locked: {p.Id}（要先完成 / requires {string.Join(", ", p.Requires)}）");
            return;
        }
        // 每一场都要有场地数据（运行时不猜），有一个没有就不开始。
        List<string> noArena = p.Bosses.Where(x => !x.ArenaReady).Select(x => x.Id).Distinct().ToList();
        if (noArena.Count > 0)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 万神殿 {p.Id} 里有 Boss 没有场地数据，不能开始 / pantheon has bosses without arena data: {string.Join(", ", noArena)}");
            ShowNotice(L.Get("ERR_FIGHT"), 5f);
            return;
        }
        if (SaveGuard.BlockAll || restoreFailed || SaveGuard.Active)
        {
            ShowNotice(L.Get("ERR_NEED_RELOAD"), 6f);
            return;
        }
        if (SaveGuard.SaveQueueBusy())
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 正在存档，稍后再开始 / a save is still being written, not starting pantheon {p.Id} yet");
            ShowNotice(L.Get("WAIT_SAVING"), 3f, error: false);
            return;
        }
        LoomUI.Instance?.AbortChallenge("pantheon starting");
        HeroRecovery.NormalizeLoadedData(GameManager.instance);
        try
        {
            SaveGuard.Take(GameManager.instance);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 万神殿开始前拍快照失败，取消 / snapshot before the pantheon failed, cancelled: {e}");
            SaveGuard.Clear();
            ShowNotice(L.Get("ERR_FIGHT"), 5f);
            return;
        }
        lastStatueBoss = null;
        CurrentTier = 0;
        returnStatue = DoorSpot(p.Id);
        Run = new PantheonRun(p, bindings & Binding.All);
        LastPantheonResult = null;
        LastPantheonFail = "";
        pendingResult = null;
        Bindings.Apply(Run.Bindings, GameManager.instance.playerData, "pantheon " + p.Id);
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿开始 / pantheon started: {Run}");
        BeginBoss(p.Bosses[0], firstFight: true, null);
        HookDamage();
    }

    /// <summary>自检用：在休息点直接走去下一场（玩家是从出口走出去，FilterTransition 改道；这里自己发起转场）。</summary>
    internal void DebugLeaveRest() => LeaveRest(null);

    /// <summary>
    /// 离开休息点去下一场。redirect 不为空是玩家从出口走出去（FilterTransition 把那次转场改道）；为空是自己发起转场（自检）。
    /// 走之前记下现在的血、丝、蓝血带到下一场（0.10.8，PR #2：丝不再到场回满，在长椅上回了多少就带多少）。
    /// </summary>
    private void LeaveRest(GameManager.SceneLoadInfo? redirect)
    {
        if (State != LoomState.Rest || Run == null)
        {
            return;
        }
        GameManager gm = GameManager.instance;
        PlayerData pd = gm.playerData;
        PantheonRun run = Run;
        run.Carry = (pd.health, pd.silk, pd.healthBlue + gm.QueuedBlueHealth);
        run.CarrySupply = new RunToolSupply(pd);
        // 蓝虫的吸收动画还没结束就走门时，游戏在 UnloadingLevel 才把这格蓝血排进 HUD。
        // 此时已击杀的蓝虫先收到事件，再补记它们交付的蓝血。
        UnhookRestUnloading();
        Action? hook = null;
        hook = () =>
        {
            if (ReferenceEquals(restUnloadingHook, hook))
            {
                restUnloadingHook = null;
            }
            if (gm != null)
            {
                gm.UnloadingLevel -= hook;
            }
            if (ReferenceEquals(Run, run) && run.Carry is { } carry)
            {
                run.Carry = (carry.Hp, carry.Silk, Math.Max(carry.Blue, pd.healthBlue + gm!.QueuedBlueHealth));
            }
        };
        restUnloadingHook = hook;
        gm.UnloadingLevel += hook;
        GodhomePlugin.Log.LogInfo($"[Godhome] 离开休息点 / leaving the rest stop → {Run.Current.Id}");
        BeginBoss(Run.Current, firstFight: false, redirect);
    }

    /// <summary>万神殿的门在 returnStatue 里的写法（和雕像共用回程门那条路，见 Sanctum.ReturnGateName）。</summary>
    internal static string DoorSpot(string pantheonId) => Sanctum.DoorPrefix + pantheonId;

    /// <summary>
    /// 这一场赢了：后面还有就带着血和丝进下一场（或者先去休息点），最后一个打完就结算。
    /// 每场之间把快照拷回实时数据（快照留着），上一场改过的剧情标记、场景状态都撤掉，再给下一场改。
    /// redirect：在游戏自己的转场里（Boss 倒下后的演出直接切场景）就改它的目的地。
    /// </summary>
    private void ContinueRun(GameManager.SceneLoadInfo? redirect)
    {
        PantheonRun? run = Run;
        if (run == null)
        {
            return;
        }
        run.Assisted |= fightAssisted;
        if (run.IsLast)
        {
            FinishRun(redirect);
            return;
        }
        PlayerData pd = PlayerData.instance;
        int hp = pd.health;
        int silk = pd.silk;
        int blue = pd.healthBlue;
        int queuedBlue = GameManager.instance.QueuedBlueHealth;
        bool rest = run.RestNext;
        try
        {
            RunGear gear = RunGear.Take(pd);
            var supply = new RunToolSupply(pd);
            bool refreshTools = pd.HasStoredMemoryState || ToolItemManager.ActiveState != ToolsActiveStates.Active;
            // 记忆区域的入场流程会覆盖工具存量，直连战斗时要在进场后重新应用。
            run.CarrySupply = rest ? null : supply;
            SaveGuard.RestoreKeep(GameManager.instance, "pantheon next / 万神殿下一场", beforeEvents: live =>
            {
                // 完整核对快照后、清理记忆区临时用量之前，放回实战配装和剩余次数。
                // 休息点换过的配装已在角色身上生效，和开殿时不同也不用再发换装事件。
                gear.PutBack(live);
                Bindings.ReapplyNeedleLevel(live);
                if (refreshTools)
                {
                    supply.RestoreBeforeEvents(live);
                }
                ToolItemManager.RefreshEquippedState();
                // 深海珍珠按实战血量摆护盾。排队的蓝血仍由原版逐格入账。
                live.health = Mathf.Clamp(hp, 1, Mathf.Max(1, live.CurrentMaxHealth));
                live.healthBlue = Mathf.Max(0, blue);
                // 丝先不按上限裁：游戏还在过场状态时装着的工具不算数，这里读到的上限少了 Spool Extender 加的那几格。
                live.silk = Mathf.Max(0, silk);
                run.RestoringGearFor = HeroController.SilentInstance;
            });
            // 清掉场景的临时指定工具也可能修改次数。此时按最终工具栏再对一次并通知红工具。
            supply.Restore(pd);
            // 工具已经恢复启用，上限是对的了，再裁。
            pd.silk = Mathf.Clamp(silk, 0, Mathf.Max(0, pd.CurrentSilkMax));
        }
        catch (Exception e)
        {
            // 拷不回去：这次连战到此为止，按回大厅的规矩走（快照留着，存档只写快照）。
            GodhomePlugin.Log.LogError($"[Godhome] 万神殿换场时还原失败，作废 / restore between pantheon fights failed, dropping the run: {e}");
            // 先作废连战（Codex 审查 0.8.0）：redirect 不为空时 LeaveForLobby 直接改道，不经过 ReturnToLobby 里的 FailRun，
            // 连战和受伤事件会留到大厅里。
            FailRun("pantheon restore failed / 万神殿换场还原失败", countAttempt: false);
            LeaveForLobby(redirect, "pantheon restore failed / 万神殿换场还原失败");
            return;
        }
        finally
        {
            run.RestoringGearFor = null;
        }
        // 从这一刻到进下一个战场，不把旧战场（或休息点）的场景状态写进拷回的数据（下一场可能还是同一个场景）。
        SaveGuard.SuppressLevelState = true;
        run.Index++;
        // 仍在旧场景、仍是旧场次：下一场 BeginBoss 会换编号并登记新的角色所有权。
        // 不能挪到新场景 FinishedEnteringScene 后，那时新 Boss 的开场可能已经拿走控制。
        heroRecovery.LeaveFight(GameManager.instance, fightSerial, "pantheon next / 万神殿下一场");
        // 血、丝、蓝血和换场前一样；丝轴在进下一场后再对一次（0.12.5 排查第 2 项：拷回快照时丝轴可能画过别的值）。
        run.Carry = (pd.health, pd.silk, pd.healthBlue + queuedBlue);
        // 从这里到旧场景卸载：玩家还能缚丝，回血、花丝、建筑师的现场打造都要记进去（CarryLatePatches，0.13.2）。
        run.CarryLate = true;
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿下一场 / pantheon next: {run}，带过去 / carried hp {pd.health}、silk {pd.silk}、blue {pd.healthBlue}{(rest ? "，先去休息点 / resting first" : "")}");
        if (rest)
        {
            GoRest(redirect);
        }
        else
        {
            BeginBoss(run.Current, firstFight: false, redirect);
        }
    }

    /// <summary>
    /// 上一场的演出把 HUD 收起来了，叫回来。HUD 本来就在就什么都不做。
    /// 例：寡妇倒下的过场给 HUD 发 OUT（正常游戏里过场放完才 IN），万神殿不放完过场就去下一场，
    /// 下一场（蕾丝）整场都没有血量显示（探针实测，2026-11-26）。
    /// 调用的地方：SetState 从 Won 离开时（在旧场景里发，下一场的开场演出要藏 HUD 的照样能在加载后再藏）；到达大厅时兜底。
    /// </summary>
    private static void RestoreHud(string why)
    {
        GameCameras gc = GameCameras.SilentInstance;
        if (gc == null || gc.hudCanvasSlideOut == null || gc.IsHudVisible)
        {
            return;
        }
        // 人正在死（判胜以后、离场之前死了，OnHeroDying 从 Won 切到 ToLobby）：不在死亡演出前叫，复活到大厅时兜底（Codex 复查 #3）。
        HeroController hero = HeroController.SilentInstance;
        if (hero != null && (hero.cState.dead || PlayerData.instance.health <= 0))
        {
            return;
        }
        // 已经在滑入（In Wait → Come In，“Is Visible”要到 Come In 才变真）：不用再叫。
        string was = gc.hudCanvasSlideOut.ActiveStateName;
        if (was is "In Wait" or "Come In")
        {
            return;
        }
        gc.HUDIn();
        GodhomePlugin.Log.LogInfo($"[Godhome] HUD 是收起的，叫回来 / the HUD was hidden, bringing it back（{why}，HUD {was} → {gc.hudCanvasSlideOut.ActiveStateName}）");
    }

    private float fightHudHidden;

    /// <summary>
    /// 每帧（没暂停时）：开战以后 HUD 一直收着就叫回来。
    /// 例：原初罪者进场走神龛召唤，神龛的 Look Back 给 HUD 发 OUT，神龛和原初罪者的 FSM 里都没有再发 IN 的地方，
    /// 整场没有血量显示（0.10.1 玩家报）。Boss 开场演出、打斗中的对话会收 HUD，这时人一般不能操作（对话、过场都收回了控制），
    /// 所以只在人能操作（acceptingInput、没交出控制、没死）时才数；收着的时间（不算暂停）连续满 arena.hudGrace 秒（默认 2 秒）才叫，
    /// 给演出自己叫回来的机会。崇高圣母灵丝：自检替玩家直接给挑战 FSM 发 INTERACT，开场演出里人能动
    /// （玩家自己按挑战走 InteractEvents，收不收控制没核实）；原版要到 Silk Boss 的 Begin 才发 IN（挑战以后约 20 秒），
    /// 表里写了 hudGrace 45，免得演出中途提前叫回来。
    /// </summary>
    private void CheckFightHud()
    {
        if (State != LoomState.Fight || !Arena.Started)
        {
            fightHudHidden = 0f;
            return;
        }
        GameCameras gc = GameCameras.SilentInstance;
        HeroController hero = HeroController.SilentInstance;
        bool hidden = gc != null && gc.hudCanvasSlideOut != null && !gc.IsHudVisible;
        bool canAct = hero != null && hero.acceptingInput && !hero.controlReqlinquished && !hero.cState.dead;
        if (!hidden || !canAct)
        {
            fightHudHidden = 0f;
            return;
        }
        float grace = CurrentBoss?.Arena.HudGrace ?? 2f;
        fightHudHidden += SteadyDelta;
        if (fightHudHidden >= grace)
        {
            fightHudHidden = 0f;
            RestoreHud($"开战后一直收着 / hidden for {grace:0.#} s after the fight started（{CurrentBoss?.Id}）");
        }
    }

    private static readonly HarmonyLib.AccessTools.FieldRef<SilkSpool, Transform> SpoolCapR = HarmonyLib.AccessTools.FieldRefAccess<SilkSpool, Transform>("capR");

    private bool pearlHudPending;

    internal void RequestPearlHudSync() => pearlHudPending = true;

    /// <summary>进场或坐下清掉蓝血后，让放错格的珍珠护盾按最终血量重选位置（PearlHud.Sync）。正常战斗中的受击、充能动画交给原版。</summary>
    private void CheckPearlHud(GameManager gm)
    {
        if (!pearlHudPending || gm.IsInSceneTransition || gm.QueuedBlueHealth > 0)
        {
            return;
        }
        GameCameras gc = GameCameras.SilentInstance;
        if (gc == null || gc.hudCanvasSlideOut == null || !gc.IsHudVisible)
        {
            return;
        }
        pearlHudPending = false;
        try
        {
            PearlHud.Sync(PlayerData.instance);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 刷新深海珍珠显示失败 / Deep Pearl HUD refresh failed: {e.Message}");
        }
    }

    /// <summary>HUD 收着时等它出来再对齐丝轴：(哪一场, 原因)。场次变了就作废（新的一场到时自己会再对）。</summary>
    private (int Serial, string Why)? pendingSilkHud;

    /// <summary>
    /// 灵丝的数值定下来以后，让 HUD 的丝轴跟上（0.12.5 排查第 2 项）。丝轴只在游戏自己加丝、扣丝（HeroController.AddSilk / TakeSilk）
    /// 或重画（SilkSpool.DrawSpool）时按 PlayerData 画；我们直接写 pd.silk（拷回快照、万神殿带过去的丝）时它不知道：
    /// - 回大厅：解开束缚时重画了一次（那时还是战斗里的丝），之后才拷回快照，回满丝（RefillSilkToMaxSilent）又在本来就满时什么都不做；
    /// - 万神殿换场：ContinueRun、ReapplyCarry 直接写 pd.silk，值一样时提前返回。
    /// HeroController.RefreshSilk 只扣掉超出上限的部分，不画 HUD（反编译核实），所以这里调的是丝轴自己的 SilkSpool.RefreshSilk
    /// （按 pd.silk、silkParts 增减丝块，再放好缚丝刻度）；丝轴的长度和现在的上限对不上（束缚改过上限）就 DrawSpool 重画（它也会刷新丝块）。
    /// 只画 HUD，不加不减丝、不碰蓝血。HUD 收着（演出、转场）时不画，等它出来、还是这一场时再画，不提前把 HUD 叫出来。
    /// </summary>
    private void SyncSilkHud(string why)
    {
        // HUD 收着、或者丝轴还没有：记下来，CheckSilkHud 每帧再试（Codex 审查：以前丝轴没就绪时这次对齐就丢了）。
        if (HudHidden() || !DrawSilkHud(why))
        {
            pendingSilkHud = (fightSerial, why);
            return;
        }
        pendingSilkHud = null;
    }

    /// <summary>每帧：等着的丝轴对齐，HUD 出来了（丝轴也在）就画；场次变了就丢掉（新的一场进场时自己会再对）。</summary>
    private void CheckSilkHud()
    {
        if (pendingSilkHud is not (int serial, string why))
        {
            return;
        }
        if (serial != fightSerial)
        {
            pendingSilkHud = null;
            return;
        }
        if (!HudHidden() && DrawSilkHud(why + "，推迟后 / deferred"))
        {
            pendingSilkHud = null;
        }
    }

    /// <summary>HUD 收着（滑出去了）。没有 HUD 的滑入滑出 FSM 时当作没收着。</summary>
    private static bool HudHidden()
    {
        GameCameras gc = GameCameras.SilentInstance;
        return gc != null && gc.hudCanvasSlideOut != null && !gc.IsHudVisible;
    }

    /// <summary>丝轴右端现在的位置和照现在的上限该在的位置（SilkSpool.DrawSpool 的算法）。没有右端时 Have 是 NaN。</summary>
    internal static (float Have, float Want) SpoolCap(SilkSpool spool, PlayerData pd)
    {
        Transform cap = SpoolCapR(spool);
        int length = Mathf.Max(pd.CurrentSilkMaxBasic, 9);
        return (cap != null ? cap.localPosition.x : float.NaN, spool.firstChunk_x + spool.chunkDistance_x * (length - 1) + 0.15f);
    }

    /// <summary>画一次丝轴。返回 false：丝轴还没有，留着下次再画；出错算画过（记警告，不每帧重试）。</summary>
    private static bool DrawSilkHud(string why)
    {
        PlayerData pd = PlayerData.instance;
        SilkSpool? spool = SilkSpool.Instance;
        if (pd == null || spool == null)
        {
            return false;
        }
        try
        {
            (float have, float want) = SpoolCap(spool, pd);
            bool redraw = !float.IsNaN(have) && Mathf.Abs(have - want) > 0.001f;
            if (redraw)
            {
                spool.DrawSpool();
            }
            else
            {
                spool.RefreshSilk();
            }
            GodhomePlugin.Log.LogInfo($"[Godhome] 丝轴对齐 / silk hud synced（{why}）：丝 / silk {pd.silk}/{pd.CurrentSilkMax}{(redraw ? "，按新上限重画 / redrawn for the new capacity" : "")}");
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 丝轴对齐出错 / silk hud sync failed（{why}）: {e.Message}");
        }
        return true;
    }

    /// <summary>去休息点（RestStop）。</summary>
    private void GoRest(GameManager.SceneLoadInfo? redirect)
    {
        CurrentBoss = null;
        bossHms.Clear();
        // 和回大厅一样清场地（0.10.9）：还掉 Boss 开场演出可能还拿着的输入锁，上一场的场地状态不带进休息点。
        Arena.Clear();
        runFight = false;
        SetState(LoomState.ToRest);
        lobbyAttempts = 0;
        SetDeathRespawnToLobby();
        string scene = PantheonCatalog.RestScene;
        string gate = PantheonCatalog.RestMarker;
        if (redirect != null)
        {
            retriedTransition = false;
            Redirect(GameManager.instance, redirect, scene, gate, respawning: true, "pantheon rest / 万神殿休息点");
        }
        else
        {
            Transition(scene, gate, respawning: true);
        }
    }

    /// <summary>最后一个打完：记完成情况（照前作 FinishLastBossScene），回到这扇门前，弹出结算。</summary>
    private void FinishRun(GameManager.SceneLoadInfo? redirect)
    {
        PantheonRun run = Run!;
        run.Assisted |= fightAssisted;
        UnhookDamage();
        var result = new PantheonResult
        {
            Def = run.Def,
            Bindings = run.Bindings,
            Damaged = run.Damaged,
            Seconds = run.Elapsed,
            Assisted = run.Assisted,
            Practice = run.Practice,
            ThirdMode = Bindings.ThirdMode,
            CrestId = run.FightCrestId ?? PlayerData.instance?.CurrentCrestID,
        };
        CommitRunClear(run);
        LastPantheonResult = result;
        pendingResult = result;
        returnStatue = DoorSpot(run.Def.Id);
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿完成 / pantheon complete: {run}，用时 / time {L.Time(run.Elapsed)}，{(run.Damaged ? "受过伤 / damaged" : "无伤 / no hits")}{(run.Ranked ? "" : "，不记战绩 / unranked")}");
        Run = null;
        LeaveForLobby(redirect, "pantheon complete / 万神殿完成");
    }

    /// <summary>这次连战作废（死亡、放弃、离开战场）：记一次尝试（场地出错、进错场景、切场景卡住这类技术故障不记），不记完成。</summary>
    private void FailRun(string why, bool countAttempt = true)
    {
        PantheonRun? run = Run;
        if (run == null)
        {
            return;
        }
        run.Assisted |= fightAssisted;
        UnhookDamage();
        if (run.Ranked && countAttempt && !run.ClearCommitted)
        {
            GodhomePlugin.Instance.Records.Pantheon(run.Def.Id).Attempts++;
        }
        LastPantheonFail = $"{run.Def.Id}@{run.Index + 1}: {why}";
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿失败 / pantheon failed: {run}（{why}）");
        Run = null;
    }

    /// <summary>回大厅：自己发起（ReturnToLobby），或者在游戏自己的转场里改道（和离开战场的那条路一样）。</summary>
    private void LeaveForLobby(GameManager.SceneLoadInfo? redirect, string why)
    {
        if (redirect == null)
        {
            if (State is LoomState.Rest or LoomState.ToRest)
            {
                // 在休息点（不在战场）：按回大厅的规矩直接走。
                SetState(LoomState.ToLobby);
                lobbyAttempts = 0;
                RestoreForLobby(why);
                GoLobby();
                return;
            }
            ReturnToLobby(why);
            return;
        }
        SetState(LoomState.ToLobby);
        lobbyAttempts = 0;
        RestoreForLobby(why);
        SetDeathRespawnToLobby();
        (string scene, string gate, bool respawning) = LobbyEntry();
        Redirect(GameManager.instance, redirect, scene, gate, respawning, why);
    }

    /// <summary>前作 BossSceneController 判“无伤”的做法：挂在 HeroController.OnTakenDamage 上。</summary>
    private void HookDamage()
    {
        PantheonRun? run = Run;
        HeroController hero = HeroController.SilentInstance;
        if (run == null || hero == null || ReferenceEquals(run.DamageHook, hero))
        {
            return;
        }
        UnhookDamage();
        hero.OnTakenDamage += OnRunDamaged;
        run.DamageHook = hero;
    }

    private void UnhookDamage()
    {
        HeroController? h = Run?.DamageHook;
        if (h == null)
        {
            return;
        }
        try
        {
            h.OnTakenDamage -= OnRunDamaged;
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 摘受伤事件出错 / unhooking damage failed: {e.Message}");
        }
        Run!.DamageHook = null;
    }

    private void OnRunDamaged() => NoteRunDamage("hit / 挨打");

    /// <summary>这次连战受过伤（OnTakenDamage，或者不发这个事件的特殊伤害：TierSpecialDamagePatch）。</summary>
    internal void NoteRunDamage(string how)
    {
        PantheonRun? run = Run;
        if (run != null && !run.Damaged && State is LoomState.ToFight or LoomState.Fight or LoomState.Won)
        {
            run.Damaged = true;
            GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿：受伤了，这次不算无伤 / pantheon: took damage, no no-hit this run ({run}，{how})");
        }
    }

    /// <summary>这场用了调试辅助：不记战绩。同一场只记一次日志。</summary>
    internal void MarkAssisted(string why)
    {
        if (fightAssisted || CurrentBoss == null || State is not (LoomState.ToFight or LoomState.Fight or LoomState.Lobby))
        {
            return;
        }
        fightAssisted = true;
        GodhomePlugin.Log.LogInfo($"[Godhome] 调试辅助，这场不记战绩 / debug-assisted, not recorded: {CurrentBoss.Id} ({why})");
    }

    /// <summary>
    /// 一场打完（赢、死、放弃）时记一次尝试。开战时不记（Codex 复审）：中途崩溃、或者后来用了调试辅助，
    /// 都不会留下这次尝试；调试辅助的场次也不会建出空记录。
    /// </summary>
    private void CountAttempt()
    {
        if (fightAssisted || attemptCounted || CurrentBoss == null || runFight)
        {
            return;
        }
        GodhomePlugin.Instance.Records.Get(CurrentBoss.Id).Attempts++;
        attemptCounted = true;
    }

    /// <summary>按数据表改 PlayerData，让 Boss 重新出现（回大厅时快照会还原）。</summary>
    private static void ApplyBossState(BossDef b)
    {
        PlayerData pd = PlayerData.instance;
        foreach (string flag in b.DefeatedFlags)
        {
            SetField(pd, flag, new JValue(false));
        }
        // 当作见过这个 Boss，走“重打”分支（没有初见对话和开场演出）。表里的前置条件在后面，可以再改回来。
        if (b.Arena.Encountered)
        {
            foreach (string flag in b.EncounteredFlags)
            {
                SetField(pd, flag, new JValue(true));
            }
        }
        foreach (KeyValuePair<string, JToken> kv in b.PlayerDataSet)
        {
            SetField(pd, kv.Key, kv.Value);
        }
    }

    private static void SetField(PlayerData pd, string name, JToken value)
    {
        FieldInfo? f = BossCatalog.PlayerDataField(name);
        if (f == null)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] PlayerData 没有字段 / no field {name}");
            return;
        }
        try
        {
            object? v = value.ToObject(f.FieldType);
            f.SetValue(pd, v);
            GodhomePlugin.Log.LogInfo($"[Godhome]   {name} = {v}");
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 设置字段失败 / failed to set {name}: {e.Message}");
        }
    }

    /// <summary>
    /// 这场战斗的场景：主场景、宿主场景、入口场景，以及 allowScenes（多场景 Boss 战的后续场景，Codex 复审）。
    /// 场景调整、持久记录、血量判定都只在这些场景里找。
    /// </summary>
    internal static List<string> ScenesOf(BossDef b)
    {
        var l = new List<string> { b.Scene };
        void Add(string? s)
        {
            if (!string.IsNullOrEmpty(s) && !l.Contains(s!))
            {
                l.Add(s!);
            }
        }
        Add(b.HostScene);
        Add(b.EntryScene);
        foreach (string s in b.AllowScenes)
        {
            Add(s);
        }
        return l;
    }

    /// <summary>删掉“这个敌人已被击杀”的持久记录（PersistentBoolItem 默认 ID 是物体名），否则 Boss 进场就被隐藏。回大厅时快照还原。</summary>
    private static void ClearPersistent(BossDef b)
    {
        SceneData sd = SceneData.instance;
        if (sd == null)
        {
            return;
        }
        // 门盖等场景物体在 Start 时会读自己的持久记录，进场前按表清掉，离场时随快照一起恢复。
        foreach (string id in b.Arena.ClearPersistent)
        {
            sd.PersistentBools.Remove(b.EntryScene, id);
        }
        foreach (string scene in ScenesOf(b))
        {
            foreach (string id in b.BossObjects)
            {
                if (sd.PersistentBools.Remove(scene, id))
                {
                    GodhomePlugin.Log.LogInfo($"[Godhome]   清除持久记录 / cleared persistent bool {scene}/{id}");
                }
            }
        }
    }

    internal bool ShouldForceAdditive(string sceneName) =>
        State is LoomState.ToFight or LoomState.Fight
        && CurrentBoss != null
        && CurrentBoss.Additive
        && sceneName == CurrentBoss.Scene;

    /// <summary>这一场的表里写了不加载这个附加场景（arena.noAdditive）。</summary>
    internal bool ShouldBlockAdditive(string sceneName) =>
        State is LoomState.ToFight or LoomState.Fight
        && CurrentBoss != null
        && CurrentBoss.Arena.NoAdditive.Contains(sceneName);

    /// <summary>战斗中按原条件附加加载了这一场以外的场景（只记日志：宿主场景还带着别的 Boss 场景时看得出来）。</summary>
    internal bool IsForeignAdditive(string sceneName) =>
        State is LoomState.ToFight or LoomState.Fight
        && CurrentBoss != null
        && !ScenesOf(CurrentBoss).Contains(sceneName);

    /// <summary>
    /// 找当前 Boss 的血量组件（只给自检、调试用：秒杀键、自检的“打 Boss”；判胜由场地控制器管）。
    /// 只看这个 Boss 的场景（Codex 审查 #21：别的已加载场景里同名的敌人不算）。
    /// </summary>
    internal void ScanBoss()
    {
        bossHms.Clear();
        BossDef? b = CurrentBoss;
        if (b == null || b.BossObjects.Length == 0)
        {
            return;
        }
        List<string> scenes = ScenesOf(b);
        foreach (HealthManager hm in FindObjectsByType<HealthManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (hm == null || !hm.gameObject.scene.IsValid())
            {
                continue;
            }
            string name = hm.gameObject.name.Replace("(Clone)", "").Trim();
            if (!b.BossObjects.Contains(name))
            {
                continue;
            }
            string scene = hm.gameObject.scene.name;
            if (!scenes.Contains(scene))
            {
                if (ignoredHms.Add($"{scene}/{name}"))
                {
                    GodhomePlugin.Log.LogInfo($"[Godhome] 忽略别的场景里的同名血量组件 / ignoring {name} in scene {scene} (boss scenes: {string.Join(", ", scenes)})");
                }
                continue;
            }
            bossHms.Add(hm);
        }
    }

    private void OnWin(string how)
    {
        BossDef b = CurrentBoss!;
        // 这一帧要是时钟跳了、Update 还没处理，先把跳掉的那段从用时里去掉（Codex 审查 0.10.9）。
        CatchUpClockJump();
        fightEnd = Time.unscaledTime;
        float t = Mathf.Max(0f, fightEnd - fightStart);
        pendingWinDuration = t;
        LastResult = FightResult.Won;
        LastWinHow = how;
        LastWonFallback = false;
        // 单雕像战绩延后到确认安全度过 BossesDeadWait 离开战场时（CommitSingleWin）才写入，避免同归于尽误记断丝通关。
        SetState(LoomState.Won);
        GodhomeMusic.OnVictory(this);
        ShowBanner(L.F(fightAssisted ? "BANNER_WIN_ASSISTED" : "BANNER_WIN", b.DisplayName + "·" + L.Get("TIER_" + CurrentTier), L.Time(t)), Arena.BossesDeadWait + 1f);
        GodhomePlugin.Log.LogInfo($"[Godhome] 胜利 / victory: {b.Id} tier {CurrentTier} in {t:0.0}s (by {how}){(fightAssisted ? "，调试辅助不记战绩 / assisted, not recorded" : "")}");
    }
    /// <summary>HeroController.Die 前缀调用。返回 true 表示按非致命死亡处理。</summary>
    internal bool OnHeroDying()
    {
        if (!InMode)
        {
            return false;
        }
        SetDeathRespawnToLobby();
        // 保留本战的非致死复活点，直到游戏发起复活转场。
        deathReturn = State is LoomState.Fight or LoomState.ToFight or LoomState.Won or LoomState.Rest or LoomState.ToRest
            ? returnStatue
            : null;
        // 死亡走游戏自己的复活。挂起的普通回程都作废（Codex 审查 v0.5.0 #6），
        // 否则复活转场迟迟不来、超时重试时 GoLobby 还会按雕像走长廊入口。
        pendingTransition = null;
        pendingReturn = null;
        pendingReturnFault = false;
        returnStatue = null;
        if (State is LoomState.Fight or LoomState.ToFight or LoomState.Won)
        {
            LastResult = FightResult.Died;
            if (State is LoomState.Fight or LoomState.Won)
            {
                if (!fightAssisted && Run is { Ranked: true, ClearCommitted: false } run)
                {
                    lastDefeats[run.Def] = run.Index;
                }
                CountAttempt();
            }
            ShowBanner(L.Get("BANNER_DEATH"), 4f);
            GodhomePlugin.Log.LogInfo($"[Godhome] 战斗中死亡 / died fighting {CurrentBoss?.Id}{(State == LoomState.Won ? "（胜利等待期同归于尽，不计通关 / died during post-kill wait, clear cancelled）" : "")}");
        }
        // 万神殿里死了：这次连战作废（照前作，死亡就要从第一个重新打）。
        if (Run != null)
        {
            FailRun("death / 死亡");
        }
        // 快照在游戏发起的复活转场开始时（FilterTransition）拷回，那之前死亡演出还在战场里进行。
        SetState(LoomState.ToLobby);
        lobbyAttempts = 0;
        return true;
    }

    /// <summary>
    /// 游戏要预加载一个场景（ScenePreloader：死亡时按复活点预加载，场景里的预加载组件、走近出口时按目的地预加载）。
    /// 这个场景的转场会不会被 FilterTransition 改道去别处。会的话就不该预加载：预加载的场景加载完不激活，
    /// 会挡住后面的场景加载，而 SceneLoad 要等目标场景加载完才去激活别的预加载 —— 互相等，卡在加载里。
    /// </summary>
    internal bool WouldRedirect(string scene)
    {
        switch (State)
        {
            case LoomState.ToLobby:
            case LoomState.Lobby:
                return !Lobby.Is(scene);
            case LoomState.Fight:
            case LoomState.Won:
                return CurrentBoss == null || !CurrentBoss.AllowScenes.Contains(scene);
            case LoomState.ToFight:
                // 刚进战场、还没切到 Fight 时（场景里的预加载组件 Start 就在这时）也一样：战场以外的都会被改道（审查）。
                return CurrentBoss == null || !(scene == CurrentBoss.EntryScene || scene == CurrentBoss.Scene || CurrentBoss.AllowScenes.Contains(scene));
            case LoomState.Rest:
            case LoomState.ToRest:
                // 休息点：离开就改道去下一场（没有连战就回大厅），FilterTransition 一律改道（Codex 复审）。
                // 预加载多跳过一个只是慢一点，少跳过一个会卡死。
                return true;
            default:
                return false;
        }
    }

    private static void SetDeathRespawnToLobby()
    {
        PlayerData pd = PlayerData.instance;
        pd.nonLethalRespawnScene = Lobby.Scene;
        pd.nonLethalRespawnMarker = Lobby.Marker;
    }

    /// <summary>
    /// 万神殿换场黑屏里（PantheonRun.CarryLate：已经记下要带过去的血丝、旧场景还没卸载）血或丝变了：
    /// 玩家赶在换场前缚丝，回血在记下以后才到账（花丝可能也在记下以后）。把变化加到要带过去的数上，不然进场后 ReapplyCarry 改回旧值，
    /// 回的面具在下一场消失（0.13.1 玩家反馈）。只认当前实时的神居数据（存档副本、别的 PlayerData 不管）。
    /// </summary>
    internal void NoteLateCarry(PlayerData pd, int dHp, int dSilk, string what)
    {
        PantheonRun? run = Run;
        if ((dHp == 0 && dSilk == 0) || run == null || !run.CarryLate || run.Carry is not (int hp, int silk, int blue)
            || !ReferenceEquals(pd, PlayerData.instance) || !GodhomeSave.IsGodhome(pd))
        {
            return;
        }
        run.Carry = (hp + dHp, Math.Max(0, silk + dSilk), blue);
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿换场黑屏里{what}：带过去的血 / carried hp {hp}→{hp + dHp}，丝 / silk {silk}→{Math.Max(0, silk + dSilk)}（late {what} during the pantheon transition）");
    }

    /// <summary>换场黑屏里游戏给工具补了次数（建筑师缚丝的现场打造），加到要带过去的工具次数上。</summary>
    internal void NoteLateTools(PlayerData pd, Dictionary<string, int> before)
    {
        PantheonRun? run = Run;
        if (run == null || !run.CarryLate || run.CarrySupply is not RunToolSupply supply
            || !ReferenceEquals(pd, PlayerData.instance) || !GodhomeSave.IsGodhome(pd))
        {
            return;
        }
        foreach (var entry in before)
        {
            int delta = pd.GetToolData(entry.Key).AmountLeft - entry.Value;
            if (delta != 0 && supply.Add(entry.Key, delta))
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿换场黑屏里补了工具 / late tool replenish during the pantheon transition: {entry.Key} {(delta > 0 ? "+" : "")}{delta} → 带过去 / carried {supply.AmountOf(entry.Key)}");
            }
        }
    }

    /// <summary>换场黑屏里、还有要带过去的工具次数：工具补充前要不要记一份（CarryLatePatches）。</summary>
    internal bool LateToolsOpen => Run is { CarryLate: true, CarrySupply: not null };

    /// <summary>
    /// 万神殿进场后把带过来的血、丝和蓝血再设一次（进入游戏自己的记忆区域时 EnteredNewMapZone 会回满血，见 PantheonRun.Carry）。
    /// 只用一次：之后这一场里的回血照常。
    /// </summary>
    private void ReapplyCarry()
    {
        if (Run?.Carry is not (int hp, int silk, int blue))
        {
            return;
        }
        Run.CarryLate = false;
        PlayerData pd = PlayerData.instance;
        HeroController hero = HeroController.SilentInstance;
        if (pd == null || hero == null)
        {
            return;
        }
        Run.Carry = null;
        Run.CarrySupply?.Restore(pd);
        Run.CarrySupply = null;
        int wantHp = Mathf.Clamp(hp, 1, Mathf.Max(1, pd.CurrentMaxHealth));
        int wantSilk = Mathf.Clamp(silk, 0, Mathf.Max(0, pd.CurrentSilkMax));
        int wantBlue = Mathf.Max(0, blue);
        bool blueChanged = pd.healthBlue + GameManager.instance.QueuedBlueHealth != wantBlue;
        if (pd.health == wantHp && pd.silk == wantSilk && !blueChanged)
        {
            // 值一样也不跳过丝轴：调用处接着 SyncSilkHud（0.12.5 排查第 2 项）。
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿：进场后改回带过来的血和丝 / pantheon: restoring carried hp {pd.health}→{wantHp}, silk {pd.silk}→{wantSilk}, blue {pd.healthBlue}→{wantBlue} after entering");
        pd.health = wantHp;
        pd.silk = wantSilk;
        hero.RefreshSilk();
        EventRegister.SendEvent(EventRegisterEvents.HealthUpdate);
        if (blueChanged)
        {
            SetBlueHealth(pd, hero, wantBlue);
        }
    }

    /// <summary>
    /// 把蓝血改成 want，HUD 的蓝面具跟着对上（例如离开记忆场景时游戏把蓝血清了：GameManager 里 PreMemoryState 还原后 UpdateBlueHealth）。
    /// 丝之歌的 UPDATE BLUE HEALTH 事件是“清零”：HUD 的 Blue Health Control 收到后移掉蓝面具、调 GameManager.UpdateBlueHealth 把 healthBlue 设成 0，
    /// 不能拿来“刷新”（0.10.4 实测：发了它蓝血就没了）。加蓝血照游戏自己的做法：GameManager.AddBlueHealthQueued，
    /// HUD 一格一格加（healthBlue +1、画一个蓝面具）；要变少时先清零再加。
    /// </summary>
    private static void SetBlueHealth(PlayerData pd, HeroController hero, int want)
    {
        GameManager gm = GameManager.instance;
        if (gm == null)
        {
            pd.healthBlue = want;
            return;
        }
        gm.QueuedBlueHealth = Math.Min(gm.QueuedBlueHealth, Math.Max(0, want - pd.healthBlue));
        if (pd.healthBlue > want)
        {
            EventRegister.SendEvent(EventRegisterEvents.UpdateBlueHealth);
            // HUD 不在收这个事件的状态时也要清零。
            hero.UpdateBlueHealth();
        }
        int add = want - pd.healthBlue - gm.QueuedBlueHealth;
        for (int i = 0; i < add; i++)
        {
            gm.AddBlueHealthQueued();
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 万神殿：蓝血排队加回 / pantheon: queued {Mathf.Max(0, add)} blue masks to reach {want}");
    }

    private static void Heal()
    {
        HeroController hero = HeroController.SilentInstance;
        if (hero == null)
        {
            return;
        }
        hero.MaxHealth();
        hero.RefillSilkToMaxSilent();
    }

    // ───────────────────────────── 场景切换 ─────────────────────────────

    private void Transition(string scene, string gate, bool respawning)
    {
        GameManager gm = GameManager.instance;
        if (gm.IsGamePaused())
        {
            // 暂停中开始转场会卡死（见 Update）：记下来，继续游戏后再切。
            if (pendingTransition == null)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 游戏暂停中，继续后再切场景 / game paused; the scene change to {scene} waits until it resumes");
            }
            pendingTransition = (scene, gate, respawning, State, fightSerial);
            return;
        }
        pendingTransition = null;
        ourTransition = true;
        retriedTransition = false;
        gm.RespawningHero = respawning;
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo
        {
            SceneName = scene,
            EntryGateName = gate,
            PreventCameraFadeOut = false,
            WaitForSceneTransitionCameraFade = true,
            Visualization = GameManager.SceneLoadVisualizations.Default,
            AlwaysUnloadUnusedAssets = true,
        });
    }

    /// <summary>GameManager.sceneLoad（私有）：不为空 = 正在加载场景，这时再来的转场会被游戏丢掉。</summary>
    private static readonly HarmonyLib.AccessTools.FieldRef<GameManager, SceneLoad> SceneLoadField =
        HarmonyLib.AccessTools.FieldRefAccess<GameManager, SceneLoad>("sceneLoad");

    /// <summary>BeginSceneTransition 前缀：不是自己发起的切换，按当前状态改目的地。</summary>
    internal void FilterTransition(GameManager gm, GameManager.SceneLoadInfo info)
    {
        if (State == LoomState.Off)
        {
            if (info.IsFirstLevelForPlayer && gm.RespawningHero && GodhomeSave.IsGodhome(gm))
            {
                // GetRespawnInfo 可能已把旧版本不可用的复活场景改成 Tut_01，始终从本作长椅载入。
                gm.playerData.ResetTempRespawn();
                GodhomeSave.SetLobbyCheckpoint(gm.playerData);
                Redirect(gm, info, Lobby.Scene, Lobby.Marker, respawning: true, "神居读档 / godhome save entry");
            }
            return;
        }
        if (ourTransition)
        {
            ourTransition = false;
            return;
        }
        // 已经有场景在加载：游戏会直接丢掉这次转场（BeginSceneTransitionRoutine 开头 sceneLoad != null 就 yield break），
        // 不能按它改状态（Codex 审查 0.8.0：去休息点的淡出途中 Boss 的演出又发起转场，会被当成“离开”作废连战）。
        if (SceneLoadField(gm) != null)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 已经在切场景，游戏会丢掉这次 / a scene load is already running; the game will drop this transition to {info.SceneName}");
            return;
        }
        // 游戏自己发起了转场：暂停时挂起的请求不再执行（Codex 审查 v0.5.0 #6）。
        if (pendingTransition != null || pendingReturn != null)
        {
            GodhomePlugin.Log.LogInfo("[Godhome] 游戏自己开始切场景，丢弃挂起的请求 / the game started its own transition; dropping the pending request");
            pendingTransition = null;
            pendingReturn = null;
            pendingReturnFault = false;
        }
        string target = info.SceneName;
        string lobby = Lobby.Scene;
        switch (State)
        {
            case LoomState.ToLobby:
                // 战斗中死亡后游戏自己发起的复活转场：这时才把快照拷回（死亡演出已经结束）。
                // 非致死复活本来就指向圣所。即便目标场景相同，也要换掉临时长椅和入口。
                returnStatue = null;
                RestoreForLobby("death / 死亡");
                if (deathReturn is string origin && Sanctum.HasReturnSpot(origin))
                {
                    gm.playerData.ResetTempRespawn();
                    Redirect(gm, info, Lobby.Scene, Sanctum.DeathReturnPrefix + origin, respawning: true, $"death: back to {origin}");
                    return;
                }
                if (!Lobby.Is(target))
                {
                    Redirect(gm, info, lobby, Lobby.Marker, respawning: true, "to lobby");
                }
                return;
            case LoomState.Lobby:
                // 圣所没有出口：走出大厅的门都送回大厅的长椅。
                SetDeathRespawnToLobby();
                SetState(LoomState.ToLobby);
                lobbyAttempts = 0;
                Redirect(gm, info, lobby, Lobby.Marker, respawning: true, "the Loom has no exit");
                return;
            case LoomState.ToFight:
                if (CurrentBoss != null && (target == CurrentBoss.EntryScene || target == CurrentBoss.Scene || CurrentBoss.AllowScenes.Contains(target)))
                {
                    return;
                }
                GodhomePlugin.Log.LogWarning($"[Godhome] 进场途中收到非战场转场，中止并回大厅 / foreign transition during ToFight → {target}@{info.EntryGateName}; redirecting to lobby");
                if (Run != null)
                {
                    FailRun("foreign transition during ToFight / 进场途中异场转场", countAttempt: false);
                }
                SetState(LoomState.ToLobby);
                lobbyAttempts = 0;
                RestoreForLobby("foreign transition during ToFight / 进场途中异场转场");
                SetDeathRespawnToLobby();
                {
                    (string backScene, string gate, bool respawning) = LobbyEntry();
                    Redirect(gm, info, backScene, gate, respawning, "foreign transition during ToFight");
                }
                return;
            case LoomState.Fight:
            case LoomState.Won:
                if (CurrentBoss != null && CurrentBoss.AllowScenes.Contains(target))
                {
                    return;
                }
                if (State == LoomState.Won)
                {
                    WinRedirects++;
                    outgoingScene = SceneManager.GetActiveScene().handle;
                }
                if (State == LoomState.Fight)
                {
                    // 出口都堵上了，还没赢（场地控制器没报 Boss 倒下）就切场景 = 离开战场，算放弃。
                    // Boss 倒下的演出直接切场景的，要在表里把 arena.end 写在演出之前的状态。
                    GodhomePlugin.Log.LogWarning($"[Godhome] 还没赢就切场景，算放弃 / scene change before the win, counted as abandoned: → {target}@{info.EntryGateName}");
                    LastResult = FightResult.Abandoned;
                    CountAttempt();
                }
                if (Run != null)
                {
                    if (State == LoomState.Won)
                    {
                        // 万神殿：Boss 倒下后游戏自己要切场景（演出、记忆），改道去下一场（或者休息点、结算）。
                        ContinueRun(info);
                        return;
                    }
                    FailRun("left the arena / 离开战场");
                }
                else if (State == LoomState.Won)
                {
                    CommitSingleWin();
                }
                SetState(LoomState.ToLobby);
                lobbyAttempts = 0;
                RestoreForLobby("left the arena / 离开战场");
                SetDeathRespawnToLobby();
                {
                    (string backScene, string gate, bool respawning) = LobbyEntry();
                    Redirect(gm, info, backScene, gate, respawning, "left the arena / 离开战场");
                }
                return;
            case LoomState.Rest when Run != null:
                // 休息点：从任意出口离开就进下一场（休息点场景的出口都改道到下一个战场）。
                LeaveRest(info);
                return;
            case LoomState.Rest:
            case LoomState.ToRest:
                // 去休息点的路上游戏自己切了场景，或者没有连战却在休息点（都不该发生）：这次连战作废，回大厅。
                if (Run != null)
                {
                    // 技术故障，不记尝试（和 OnSceneEntered 里“去休息点到了别的场景”一样，Codex 审查 0.9.0 第三轮 #9）。
                    FailRun("transition on the way to the rest stop / 去休息点途中切场景", countAttempt: false);
                }
                SetState(LoomState.ToLobby);
                lobbyAttempts = 0;
                RestoreForLobby("rest without a run / 休息点没有连战");
                SetDeathRespawnToLobby();
                Redirect(gm, info, lobby, Lobby.Marker, respawning: true, "rest without a run");
                return;
            default:
                return;
        }
    }

    private static void Redirect(GameManager gm, GameManager.SceneLoadInfo info, string scene, string gate, bool respawning, string why)
    {
        GodhomePlugin.Log.LogInfo($"[Godhome] 改道 / redirect {info.SceneName}@{info.EntryGateName} → {scene}@{gate} ({why})");
        info.SceneName = scene;
        info.EntryGateName = gate;
        info.SceneResourceLocation = null;
        gm.RespawningHero = respawning;
    }

    /// <summary>GameManager.FinishedEnteringScene 后缀。</summary>
    internal void OnSceneEntered()
    {
        if (State == LoomState.Off)
        {
            return;
        }
        GameManager gm = GameManager.instance;
        // 到场时内存里已经不是神居存档（Codex 审查 v0.6.0 #1）：不按模式处理（不设复活点、不回血、不搭圣所、不存档）。
        if (!GodhomeSave.IsGodhome(gm))
        {
            ForceReset("entered a scene without a godhome save / 到场时不是神居存档");
            return;
        }
        // 危险复活也调 FinishedEnteringScene。下一场已经排好、旧场地还没卸载时，
        // 旧场地的复活不能当成下一场到达（加蒙德 Library_09 → 机枢舞者 Cog_Dancers）。
        if (LeavingArena && State is LoomState.ToFight or LoomState.ToRest or LoomState.ToLobby)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 忽略退场时旧场景的到达 / ignoring entry in the outgoing arena: {gm.GetSceneNameString()} ({State})");
            return;
        }
        string scene = gm.GetSceneNameString();
        switch (State)
        {
            case LoomState.ToLobby:
                if (Lobby.Is(scene))
                {
                    OnLobbyArrive();
                }
                else if (++lobbyAttempts <= 3)
                {
                    // 到了别的场景（不该发生）：下一帧再回大厅。场景状态照样不保存。
                    GodhomePlugin.Log.LogWarning($"[Godhome] 回大厅时到了别的场景，再走一次 / reached {scene} on the way to the lobby, retrying ({lobbyAttempts}/3)");
                    StartCoroutine(NextFrame(() =>
                    {
                        if (State == LoomState.ToLobby)
                        {
                            GoLobby();
                        }
                    }));
                }
                else
                {
                    GodhomePlugin.Log.LogError($"[Godhome] 回不了大厅，停在 {scene} / could not reach the lobby, staying in {scene}");
                    // 不丢快照、不放开场景状态（Codex 审查 0.8.0）：人还在别的场景，之后的存档只写快照，
                    // 这个场景的状态也不写进数据；快照在，就不能再开战，回标题重新读档时才清掉。
                    Arena.Clear();
                    UnhookRestUnloading();
                    restoreFailed = true;
                    // 这次回程作废：落点不留给以后的回程。
                    returnStatue = null;
                    deathReturn = null;
                    SetState(LoomState.Lobby);
                    ShowNotice(L.Get("ERR_NEED_RELOAD"), 10f);
                }
                break;
            case LoomState.ToFight:
                if (CurrentBoss != null)
                {
                    if (transitionGaveUp)
                    {
                        // 已经放弃过这次进场（连战作废、束缚解开）：迟到的加载不再开战，下一帧回大厅（Codex 审查 0.9.0 #4）。
                        // 状态还是 ToFight，回大厅不记尝试。
                        GodhomePlugin.Log.LogWarning($"[Godhome] 进场已经放弃过，迟到的场景不开战，回大厅 / the entry was given up; late scene {scene} is not fought, back to the lobby");
                        StartCoroutine(NextFrame(() => ReturnToLobby("late entry after giving up / 放弃后迟到的进场", arenaFault: true)));
                        break;
                    }
                    if (scene != CurrentBoss.EntryScene && scene != CurrentBoss.Scene)
                    {
                        // 进错场景不开战（Codex 审查 #13）：下一帧回大厅，不在别的场景里按战斗处理。
                        // 是技术故障，不是玩家放弃：万神殿也不记尝试（Codex 审查 0.9.0 第二轮 #7）。
                        GodhomePlugin.Log.LogWarning($"[Godhome] 进入的场景不对，回大厅 / unexpected scene {scene}, expected {CurrentBoss.EntryScene}; back to the lobby");
                        StartCoroutine(NextFrame(() => ReturnToLobby("unexpected scene / 进错场景", arenaFault: true)));
                        break;
                    }
                    fightStart = Time.unscaledTime;
                    SetState(LoomState.Fight);
                    // 连战和原地重试都已离开旧场景，多场景战斗可以照常保存场景状态。
                    SaveGuard.SuppressLevelState = false;
                    if (Run != null)
                    {
                        HookDamage();
                        ReapplyCarry();
                        Run.CaptureEntry(gm);
                    }
                    // 丝到这里定了（单场：开战前回满、套束缚；万神殿：上面改回带过来的，值一样时 ContinueRun 直接写的 pd.silk 丝轴也不一定画过）。
                    // 每一场进场都对一次丝轴；大厅里推迟的那次对齐换场次时作废，也由这里补上（0.12.5 排查第 2 项、Codex 审查）。
                    SyncSilkHud("arena entered / 进入战场");
                    // 大厅场景卸载时（OnUnitySceneUnloaded）已经放过；万一没收到卸载回调，这里兜底（大厅确实不在了才放）。
                    if (LobbyGone && (SanctumArt.Holding || Tk2dArt.Holding || SanctumAudio.Holding || Sanctum.Prepared))
                    {
                        ReleaseSanctum("arena entered / 进入战场");
                    }
                    ShowBanner(L.F("BANNER_FIGHT", CurrentBoss.DisplayName), 3f);
                    GodhomePlugin.Log.LogInfo($"[Godhome] 进入战场 / arena entered: {scene}");
                    // 场地在加载时已经改好（Arena.Prepare）；人应该是从 door_dreamEnter 进来的。不是（门没建成、游戏退回了别的入口）
                    // 就不在没改过的原场景里打，下一帧回大厅。
                    if (!Arena.OnHeroEntered(this))
                    {
                        StartCoroutine(NextFrame(() => ReturnToLobby("arena not prepared / 场地没准备好", arenaFault: true)));
                    }
                }
                break;
            case LoomState.ToRest:
                if (transitionGaveUp)
                {
                    // 去休息点放弃过（连战已经作废）：迟到的到达直接回大厅，不停在休息点（Codex 审查 0.9.0 #4）。
                    GodhomePlugin.Log.LogWarning($"[Godhome] 去休息点已经放弃过，回大厅 / the rest-stop transition was given up; reached {scene}, back to the lobby");
                    StartCoroutine(NextFrame(() =>
                    {
                        if (State == LoomState.ToRest)
                        {
                            LeaveForLobby(null, "late rest stop after giving up / 放弃后迟到的休息点");
                        }
                    }));
                    break;
                }
                if (Run == null)
                {
                    break;
                }
                if (scene != PantheonCatalog.RestScene)
                {
                    GodhomePlugin.Log.LogWarning($"[Godhome] 去休息点时到了别的场景，这次万神殿作废 / reached {scene} instead of the rest stop {PantheonCatalog.RestScene}; dropping the run");
                    StartCoroutine(NextFrame(() =>
                    {
                        if (State == LoomState.ToRest)
                        {
                            FailRun("wrong rest scene / 休息点场景不对", countAttempt: false);
                            LeaveForLobby(null, "wrong rest scene / 休息点场景不对");
                        }
                    }));
                    break;
                }
                SaveGuard.SuppressLevelState = false;
                SetState(LoomState.Rest);
                SetDeathRespawnToLobby();
                if (Run.Carry is { } carry)
                {
                    gm.playerData.silk = Mathf.Clamp(carry.Silk, 0, gm.playerData.CurrentSilkMax);
                    HeroController.SilentInstance?.RefreshSilk();
                    Run.Carry = null;
                    SyncSilkHud("rest stop / 休息点");
                }
                Run.CarrySupply = null;
                HeroController.SilentInstance?.MaxHealth();
                RunToolSupply.RefillAtRest(gm.playerData);
                PantheonLifeblood.Arrive(SceneManager.GetSceneByName(scene));
                GodhomePlugin.Log.LogInfo($"[Godhome] 到了休息点 / at the rest stop: {scene}（下一场 / next {Run.Current.Id}，{Run}）");
                break;
        }
    }

    private static IEnumerator NextFrame(Action a)
    {
        yield return null;
        a();
    }

    /// <summary>
    /// 一帧里时钟最多算走这么多秒，超出的不算进用真实时间数的等待（转场超时、胜利后的回程兜底、战斗用时）。
    /// 0.10.8 基线自检：黑寡妇打完去下一场，切场景才十几秒，Time.unscaledTime 一帧里跳了一百多秒
    /// （这台机器上每次加载场景 unscaledTime 都比真实时间少走二十多秒，之后某一帧一次补回来），
    /// 转场超时当场判了“一直没完成”，连战作废。这些等待要等的是“游戏在跑、事情却一直没发生”，一帧跳走的时间不算。
    /// </summary>
    internal const float ClockJumpCap = 1f;

    /// <summary>
    /// 这一帧算走的真实时间，最多 ClockJumpCap 秒。给自己用 unscaledDeltaTime 一帧帧累加的等待、万神殿用时用
    /// </summary>
    internal static float SteadyDelta => Mathf.Min(Time.unscaledDeltaTime, ClockJumpCap);

    /// <summary>上一次处理时钟跳变的帧（CatchUpClockJump），同一帧只推一次。</summary>
    private int clockJumpFrame = -1;

    /// <summary>
    /// 把这一帧的时钟跳变（超出 ClockJumpCap 的那段）往后推，每帧只推一次（0.10.9，Codex 审查 0.10.9）。
    /// Update 里调；判胜（OnWin）可能在同一帧里先于 Update 发生（Boss 死亡的回调），那里也先调一次，
    /// 单场用时就不含这一帧跳掉的那段。
    /// </summary>
    private void CatchUpClockJump()
    {
        if (clockJumpFrame == Time.frameCount)
        {
            return;
        }
        clockJumpFrame = Time.frameCount;
        float jump = Time.unscaledDeltaTime - ClockJumpCap;
        if (jump > 0f)
        {
            PushTimers(jump);
            if (jump >= 5f)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 时钟一帧跳了 {Time.unscaledDeltaTime:0.0} 秒，不算进超时 / the clock jumped {Time.unscaledDeltaTime:0.0} s in one frame; not counted towards the timeouts（state {State}）");
            }
        }
    }

    /// <summary>用真实时间数的计时都往后推 dt 秒（暂停、时钟跳变时）。</summary>
    private void PushTimers(float dt)
    {
        // 不推过现在（0.10.9）：同一帧刚记下的起点（SetState、到场）再往后推，会落到将来。
        stateSince = Mathf.Min(stateSince + dt, Time.unscaledTime);
        if (State == LoomState.Fight)
        {
            // 不推过现在（0.10.9）：到场那一帧（fightStart 刚记成现在）正好跳了，整段往后推会让用时变成负数，写进最佳纪录。
            fightStart = Mathf.Min(fightStart + dt, Time.unscaledTime);
        }
        if (State == LoomState.Won)
        {
            fightStart += dt;
            fightEnd += dt;
            hazardStarted += dt;
        }
    }

    private void CheckTransitionTimeout()
    {
        // 放弃是终止：不再重试（Codex 审查 0.9.0 #4：放弃前没重试过的，加载标志解除后还会再发一次）。
        // 之后只等迟到的到达（OnSceneEntered 按放弃处理，回大厅）或回标题重新读档。
        if (transitionGaveUp)
        {
            return;
        }
        float waited = Time.unscaledTime - stateSince;
        if (waited < TransitionTimeout)
        {
            return;
        }
        GameManager gm = GameManager.UnsafeInstance;
        // 重试过还没到、或者一直卡在转场里，等到两倍超时还没好：放弃（Codex 审查 0.8.0）。
        // 连战作废、束缚解开；快照留着（存档照样只写快照），不能再开战，提示回标题重新读档。
        if (waited >= TransitionTimeout * 2f && (retriedTransition || gm == null || gm.IsInSceneTransition))
        {
            transitionGaveUp = true;
            // 游戏的切场景流程用 Time.deltaTime 倒数淡出时间（GameManager.BeginSceneTransitionRoutine），时间停住就永远走不完：把时间倍率一起记下。
            GodhomePlugin.Log.LogError($"[Godhome] 场景切换一直没完成，放弃 / the transition never finished in state {State}; giving up (in transition: {gm != null && gm.IsInSceneTransition}, "
                + $"timeScale {Time.timeScale:0.###}, TimeManager {TimeManager.TimeScale:0.###}, game state {(gm != null ? gm.GameState.ToString() : "-")}, scene {(gm != null ? gm.GetSceneNameString() : "-")})");
            if (Run != null)
            {
                // 切场景卡住是技术故障，不记万神殿的尝试（Codex 审查 0.9.0 第二轮 #7）。
                FailRun("transition timed out / 切场景超时", countAttempt: false);
            }
            Arena.Clear();
            UnhookRestUnloading();
            Bindings.Clear("transition timed out / 切场景超时");
            if (SaveGuard.Active)
            {
                restoreFailed = true;
            }
            ShowNotice(L.Get("ERR_NEED_RELOAD"), 10f);
            return;
        }
        if (gm == null || gm.IsInSceneTransition)
        {
            return;
        }
        if (retriedTransition)
        {
            return;
        }
        retriedTransition = true;
        stateSince = Time.unscaledTime;
        GodhomePlugin.Log.LogWarning($"[Godhome] 场景切换超时，重试 / transition timed out in state {State}, retrying");
        switch (State)
        {
            case LoomState.ToLobby:
                RestoreForLobby("timeout / 超时");
                GoLobby();
                break;
            case LoomState.ToFight when CurrentBoss != null:
                // 重新进一次：这一场的场地状态清零（新加载的场景重新准备）。换一个场次号（Codex 审查 0.9.0 #5）：
                // 上一次加载建的控制器、开战标记、延后步骤拿的是旧号，都不再认。
                fightSerial++;
                heroRecovery.BeginFight(gm, fightSerial);
                Arena.Begin(CurrentBoss, CurrentTier, fightSerial, OnArenaBossesDead, OnArenaComplete);
                Transition(CurrentBoss.EntryScene, Arena.EnterGate, respawning: false);
                break;
            case LoomState.ToRest:
                Transition(PantheonCatalog.RestScene, PantheonCatalog.RestMarker, respawning: true);
                break;
        }
        retriedTransition = true;
    }

    // ───────────────────────────── 其他 ─────────────────────────────

    private void SetState(LoomState s)
    {
        LoomState was = State;
        if (s is LoomState.Off or LoomState.Lobby or LoomState.Fight or LoomState.Rest)
        {
            outgoingScene = 0;
        }
        if (s != LoomState.Lobby)
        {
            heroRecovery.CancelLobby();
        }
        if (State != s)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 状态 / state {State} → {s}");
            transitionGaveUp = false;
            waitingForHazard = false;
        }
        State = s;
        pearlHudPending = s is LoomState.Fight or LoomState.Rest or LoomState.Lobby;
        stateSince = Time.unscaledTime;
        // 赢了离开战场（下一场、休息点、回大厅，包括改道游戏自己的转场）：Boss 倒下的演出收起的 HUD 叫回来。
        // 只在从 Won 走的时候：从大厅开战（面板、雕像的选难度界面自己会收、会放）、战斗中放弃、死亡都不在这里管（Codex 审查第七轮 #1、#4）。
        if (was == LoomState.Won && s is LoomState.ToFight or LoomState.ToRest or LoomState.ToLobby)
        {
            RestoreHud($"leaving the won arena / 赢了离开战场 → {s}");
        }
    }

    /// <summary>装饰性的提示（进场、回大厅、胜利、死亡）只写日志、不上屏（0.7.0 起照你的要求，界面上不画这些文字）。</summary>
    internal void ShowBanner(string text, float seconds)
    {
        GodhomePlugin.Log.LogInfo($"[Godhome] 提示（不上屏）/ notice (not shown): {text}");
    }

    /// <summary>
    /// 出错、存档被拦、要等一下：玩家得知道为什么没反应、下一步怎么做，上屏显示 seconds 秒（LoomUI 底部一行），也写日志
    /// （Codex 审计 0.10.3 F05：以前只写日志，开始按钮没反应、拒绝存档、还原失败都看不到原因）。
    /// error = false 是“请稍等”这类，和出错用不同的颜色。
    /// </summary>
    internal void ShowNotice(string text, float seconds, bool error = true)
    {
        if (error)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 提示（上屏）/ notice shown: {text}");
        }
        else
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 提示（上屏）/ notice shown: {text}");
        }
        LoomUI.Instance?.ShowNotice(text, seconds, error);
    }
}

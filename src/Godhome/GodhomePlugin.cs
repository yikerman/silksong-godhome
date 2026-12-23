using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Silksong.DataManager;

// I18N 在游戏语言没有对应文件时回退到英文（中文玩家命中 zh.json，其余语种统一回退 en.json）。
[assembly: System.Resources.NeutralResourcesLanguage("EN")]

namespace Godhome;

/// <summary>
/// [Godhome] 织忆圣所 / The Loom of Recollection：神居存档（第二版）。
/// 新建存档时选“织忆圣所”，一进来就是满配，在大厅挑战任意 Boss；每场战斗的改动在回大厅时还原，
/// 存档文件里不会出现战斗里的状态。普通存档里插件什么都不改。
/// </summary>
[BepInAutoPlugin(id: "local.silksong.godhome")]
[BepInDependency("org.silksong-modding.datamanager")]
[BepInDependency("org.silksong-modding.i18n")]
// 试验：读前作场景用（没装也能正常加载）。
[BepInDependency(Hk1Probe.RepackerId, BepInDependency.DependencyFlags.SoftDependency)]
public partial class GodhomePlugin : BaseUnityPlugin, ISaveDataMod<GodhomeSaveData>
{
    internal static GodhomePlugin Instance { get; private set; } = null!;

    internal static ManualLogSource Log { get; private set; } = null!;

    /// <summary>插件 dll 所在目录（里面有 data/ 和 languages/）。</summary>
    internal static string PluginDir { get; private set; } = "";

    /// <summary>DataManager 按存档槽读写。标题画面或该槽还没有数据时为 null。</summary>
    public GodhomeSaveData? SaveData { get; set; }

    /// <summary>是否正处于 ReturnToMainMenu 退出到标题画面的淡出流程中（期间禁止懒创建覆盖 SaveData）。</summary>
    internal bool LeavingToTitle { get; set; }

    /// <summary>当前局内神居存档槽的内存备份：防止 ReturnToMainMenu 因存档失败中止时被 DataManager 回调提前置空而丢战绩。</summary>
    private int activeSlotId = -1;
    private GodhomeSaveData? activeSlotBackup;

    /// <summary>当前存档槽的模式记录；仅在局内神居存档下自动创建并绑定，退出途中或非神居存档只返回独立空对象不污染 SaveData。</summary>
    internal GodhomeSaveData Records
    {
        get
        {
            GameManager? gm = GameManager.UnsafeInstance;
            bool inGodhomeGame = gm != null && gm.profileID > 0 && !gm.IsMenuScene() && GodhomeSave.IsGodhome(gm);
            if (SaveData != null)
            {
                GodhomeSaveData norm = SaveData.Normalized();
                if (!LeavingToTitle && inGodhomeGame)
                {
                    activeSlotId = gm!.profileID;
                    activeSlotBackup = norm;
                }
                return norm;
            }
            if (!LeavingToTitle && inGodhomeGame && gm!.profileID == activeSlotId && activeSlotBackup != null)
            {
                // ReturnToMainMenu 存档失败停留在局内时，恢复被 DataManager 回调置空的同槽内存记录。
                SaveData = activeSlotBackup.Normalized();
                return SaveData;
            }
            if (!LeavingToTitle && inGodhomeGame)
            {
                var created = new GodhomeSaveData();
                SaveData = created;
                activeSlotId = gm!.profileID;
                activeSlotBackup = created;
                return created;
            }
            // 标题画面、退出淡出窗口或普通存档：返回独立临时对象，绝不写回 SaveData 污染其他存档槽。
            return activeSlotBackup != null && gm != null && gm.profileID == activeSlotId && GodhomeSave.IsGodhome(gm)
                ? activeSlotBackup.Normalized()
                : new GodhomeSaveData();
        }
    }

    /// <summary>新建存档时重置内存中的模式进度（弥补 DataManager.OnceSetupHook 只删磁盘不清空内存 SaveData 的缺口）。</summary>
    internal void ResetForNewGame(int slot, bool bossRushMode)
    {
        LeavingToTitle = false;
        if (bossRushMode)
        {
            var fresh = new GodhomeSaveData();
            SaveData = fresh;
            activeSlotId = slot;
            activeSlotBackup = fresh;
        }
        else
        {
            SaveData = null;
            activeSlotId = -1;
            activeSlotBackup = null;
        }
    }

    /// <summary>已真正抵达标题画面或读入普通存档时彻底清空当前槽的记录缓存。</summary>
    internal void ClearSlotSaveData()
    {
        LeavingToTitle = false;
        SaveData = null;
        activeSlotId = -1;
        activeSlotBackup = null;
    }

    /// <summary>ReturnToMainMenu 因存档失败而中止并停留在局内时，立即恢复被 DataManager 回调置空的同槽战绩。</summary>
    internal void RestoreBackupIfAbortedQuit(GameManager? gm)
    {
        LeavingToTitle = false;
        if (SaveData == null && gm != null && gm.profileID > 0 && !gm.IsMenuScene()
            && gm.profileID == activeSlotId && GodhomeSave.IsGodhome(gm) && activeSlotBackup != null)
        {
            SaveData = activeSlotBackup.Normalized();
            Log.LogWarning($"[Godhome] 退出存档失败停留在局内，已恢复槽 {activeSlotId} 的内存战绩防清零 / quit aborted after failed save; restored in-memory records for slot {activeSlotId}");
        }
    }

    private Harmony? harmony;
    private bool debugPatchesApplied;

    private void Awake()
    {
        Instance = this;
        Log = Logger;
        PluginDir = Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath;
        Assembly assembly = typeof(GodhomePlugin).Assembly;
        string? build = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        string? configuration = assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
        Log.LogInfo($"[Godhome] 构建 / build {build ?? Version} ({configuration}), 游戏 / game {UnityEngine.Application.version}");
        GodhomeConfig.Bind(Config);
        CheckTypesLoad();
        // 试验：前作场景的脚本改绑要在第一次打包前登记（UnitySceneRepacker 的要求）。
        Hk1Gate.EarlyInit();
        BossCatalog.Load(Path.Combine(PluginDir, "data", "bosses.json"));
        StatueCatalog.Load(Path.Combine(PluginDir, "data", "bosses.json"));
        // 万神殿表按 id 找 Boss：要在 Boss 表之后读。
        PantheonCatalog.Load(Path.Combine(PluginDir, "data", "pantheons.json"));
        GodhomeSave.LoadKit(Path.Combine(PluginDir, "data", "kit.json"));
        // 前作神居：雕像怎么合并、特殊雕像、五扇门接哪个万神殿（要在雕像表、万神殿表之后读）。
        Hk1Hall.Load(Path.Combine(PluginDir, "data", "hk1.json"));
        PatchAll();
        // 神居战斗音乐（music/godhome.mp3）：设置开着就先读进来。
        GodhomeMusic.Install(this);
        gameObject.AddComponent<ModeController>();
        gameObject.AddComponent<LoomUI>();
        GodhomeConfig.DebugMode.SettingChanged += (_, _) => EnsureDebugRuntime();
        EnsureDebugRuntime();
        Log.LogInfo($"[Godhome] {Name} {Version} loaded / 已加载：{BossCatalog.All.Count} 个 Boss，调试模式 / debug = {GodhomeConfig.DebugMode.Value}");
    }

    /// <summary>仅当 Debug.Enabled 打开时才补打调试专用补丁并挂载调试组件；普通玩家零调试组件每帧开销。</summary>
    private void EnsureDebugRuntime()
    {
        if (!GodhomeConfig.DebugMode.Value)
        {
            return;
        }
        if (!debugPatchesApplied && harmony != null)
        {
            try
            {
                foreach (Type t in AccessTools.GetTypesFromAssembly(typeof(GodhomePlugin).Assembly))
                {
                    if (DebugOnlyPatches.Contains(t.Name))
                    {
                        harmony.CreateClassProcessor(t).Patch();
                    }
                }
                debugPatchesApplied = true;
            }
            catch (Exception e)
            {
                Log.LogError($"[Godhome] 运行时补打调试补丁失败 / late debug patch failed: {e}");
            }
        }
        if (GetComponent<DebugTools>() == null)
        {
            gameObject.AddComponent<DebugTools>();
        }
        Probe.Install(gameObject);
        AudioMenuCheck.Install(gameObject);
    }

    /// <summary>
    /// 插件里的类型要在没装 UnitySceneRepacker（软依赖）时也全部加载得了：游戏自己会扫描所有程序集的全部类型（菜单样式、Json 转换器），
    /// 有一个加载不了，游戏的管理器就初始化失败，标题菜单出不来（0.10.9 及以前没装前作的玩家都会碰上）。
    /// 这里先扫一遍，加载不了就在日志里写清楚是哪个类型，方便从玩家的日志里查。
    /// </summary>
    private static void CheckTypesLoad()
    {
        try
        {
            typeof(GodhomePlugin).Assembly.GetTypes();
        }
        catch (System.Reflection.ReflectionTypeLoadException e)
        {
            var why = new List<string>();
            foreach (Exception? x in e.LoaderExceptions)
            {
                if (x != null && !why.Contains(x.Message) && why.Count < 5)
                {
                    why.Add(x.Message);
                }
            }
            Log.LogError("[Godhome] 插件里有类型加载不了，游戏的标题菜单可能出不来 / some plugin types failed to load; the title menu may break: " + string.Join(" | ", why));
        }
    }

    /// <summary>只给调试用的补丁（录宣传片的输入、画面比例，淡入的追踪）。调试关着时不打（审查）：每帧的输入更新上不挂东西，
    /// 游戏更新后这些目标变了也不会连累别的补丁。</summary>
    private static readonly HashSet<string> DebugOnlyPatches = new(StringComparer.Ordinal)
    {
        nameof(PuppetPatch), nameof(PromoAspectPatch), nameof(FadeSceneInTrace), nameof(ArrivalDamagePatch), nameof(TopGateTrace),
        nameof(ScreenFaderTrace), nameof(ScreenFaderActionTrace),
        nameof(HazardRespawnTrace), nameof(TakeDamageTrace), nameof(SceneTransitionTrace),
    };

    /// <summary>
    /// 和 Harmony.PatchAll 一样逐个类打补丁（出错照样抛出、插件不加载），只是调试关着时跳过调试补丁。
    /// 中途有一个打不上：已经打上的全部撤掉再抛出（Codex 审计 0.10.3：不留半套补丁改着菜单、存档，组件也不会挂上）。
    /// </summary>
    private void PatchAll()
    {
        harmony = new Harmony(Id);
        bool debug = GodhomeConfig.DebugMode.Value;
        try
        {
            foreach (Type t in AccessTools.GetTypesFromAssembly(typeof(GodhomePlugin).Assembly))
            {
                if (!debug && DebugOnlyPatches.Contains(t.Name))
                {
                    continue;
                }
                harmony.CreateClassProcessor(t).Patch();
            }
            debugPatchesApplied = debug;
        }
        catch (Exception e)
        {
            Log.LogError($"[Godhome] 补丁打不上，已撤掉全部补丁，插件不加载 / a patch failed; all patches were removed and the plugin is not loaded: {e}");
            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception u)
            {
                Log.LogError($"[Godhome] 撤补丁出错 / unpatching failed: {u}");
            }
            throw;
        }
    }
}

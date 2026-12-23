using System;
using HarmonyLib;

namespace Godhome;

// [Godhome] 战斗期间（有快照时）所有“把内存数据打包成存档”的入口都临时换成快照副本。
// 这些函数在构造 SaveGameData 之前是同步的，异步写盘用的是已经捕获的快照副本。
// 正常情况下不跳过原函数：DataManager 挂在 SaveGame 上保存模式进度，跳过会让它不存。
// 换入失败（快照读不回来、存档槽对不上）时跳过这次存档并按失败回调，绝不写实时数据（Codex 审查 #1、#2）。
// SaveGame / CreateRestorePoint 里先调 SaveLevelState：场景里的持久物件写的是 SceneData.instance（实时对象），
// 不是换进来的快照副本，所以战斗里的场景状态不会进存档文件（见 PersistentBoolItem / GeoRock 反编译代码）。
// 大厅里没有快照，这些补丁什么都不做，存档照常写实时数据。
//
// 恢复点（Codex 复审）：游戏每个槽只保留约 19 个恢复点，多了删最旧的（DesktopSaveRestoreHandler: TrimAll(19, …)，
// 只有 ACT_1/2/3 不删）。Boss 场景会触发自动恢复点，内容虽然是快照，却会挤掉旧恢复点。
// 所以有快照期间不生成恢复点：CreateRestorePoint 直接按成功回调（和游戏“不允许存档”时一样），
// SaveGame 的 withAutoSave 改成 false（只写存档、不附带恢复点）。
//
// SaveGuard.BlockAll（战斗中快照意外丢失）时一律拦下，回到标题画面才放开。
//
// 分析器 Harmonize 1.0.3 只认 Prefix / Postfix / Transpiler，不认 [HarmonyFinalizer]，这几个 Finalizer 会报 HARMONIZE004。
// HarmonyX 是认的（异常路径要靠它把实时数据换回来），不能为了消告警改成 Postfix（Codex 审计 0.10.3 第 6.2 节）。
#pragma warning disable HARMONIZE004

[HarmonyPatch(typeof(GameManager), "SaveGame", new[] { typeof(int), typeof(Action<bool>), typeof(bool), typeof(AutoSaveName) })]
internal static class SaveGamePatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GameManager __instance, int saveSlot, Action<bool>? ogCallback, ref bool withAutoSave, AutoSaveName autoSaveName, out bool __state)
    {
        __state = false;
        if (!SaveGuard.BlockAll)
        {
            if (SaveGuard.TrySwapIn(__instance, saveSlot, "SaveGame", out __state))
            {
                // 换入成功、写的是快照时才去掉恢复点：换入失败（例如快照不是这个存档的）时不该动别的存档的恢复点（审查）。
                if (__state && withAutoSave)
                {
                    GodhomePlugin.Log.LogInfo($"[Godhome] 战斗中存档不附带恢复点 / no restore point with this save during a fight ({autoSaveName})");
                    withAutoSave = false;
                }
                return true;
            }
        }
        else
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 存档被拦下（等回标题画面）/ save blocked until the title screen (SaveGame, slot {saveSlot})");
        }
        SavePatchUtil.NotifyBlocked();
        if (ogCallback != null)
        {
            CoreLoop.InvokeNext(() => ogCallback(false));
        }
        return false;
    }

    [HarmonyFinalizer]
    private static Exception? Finalizer(GameManager __instance, bool __state, Exception? __exception)
    {
        if (__state)
        {
            SaveGuard.SwapOut(__instance);
        }
        return __exception;
    }
}

[HarmonyPatch(typeof(GameManager), "CreateRestorePoint", new[] { typeof(int), typeof(AutoSaveName), typeof(Action<bool>) })]
internal static class CreateRestorePointPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Prefix(GameManager __instance, int saveSlot, AutoSaveName autoSaveName, Action<bool>? callback, out bool __state)
    {
        __state = false;
        if (SaveGuard.BlockAll)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 恢复点被拦下（等回标题画面）/ restore point blocked until the title screen ({autoSaveName}, slot {saveSlot})");
            SavePatchUtil.NotifyBlocked();
            if (callback != null)
            {
                CoreLoop.InvokeNext(() => callback(false));
            }
            return false;
        }
        // 快照还是内存里这份数据的才跳过（Codex 复查）：两个数据对象都换了（读了别的档）就照常生成那份存档自己的恢复点，
        // 只换了一个的交给下面的 TrySwapIn 按失败处理。
        if (SaveGuard.Active && !SaveGuard.Stale(__instance))
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 战斗中不生成恢复点 / restore point skipped during a fight ({autoSaveName}, slot {saveSlot})");
            callback?.Invoke(true);
            return false;
        }
        if (SaveGuard.TrySwapIn(__instance, saveSlot, "CreateRestorePoint", out __state))
        {
            return true;
        }
        SavePatchUtil.NotifyBlocked();
        if (callback != null)
        {
            CoreLoop.InvokeNext(() => callback(false));
        }
        return false;
    }

    [HarmonyFinalizer]
    private static Exception? Finalizer(GameManager __instance, bool __state, Exception? __exception)
    {
        if (__state)
        {
            SaveGuard.SwapOut(__instance);
        }
        return __exception;
    }
}

// 下面两个返回 SaveGameData，没法“跳过”：换入失败时让异常抛出去（CreateRestorePoint 里有 try/catch，会按失败回调），
// 不返回实时数据。异常发生在 SwapIn 改任何东西之前，__state 是 false，Finalizer 不会多做 SwapOut。

[HarmonyPatch(typeof(GameManager), nameof(GameManager.GetSaveGameData))]
internal static class GetSaveGameDataPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GameManager __instance, int saveSlot, out bool __state)
    {
        SavePatchUtil.ThrowIfBlocked("GetSaveGameData");
        __state = SaveGuard.SwapIn(__instance, saveSlot);
    }

    [HarmonyFinalizer]
    private static Exception? Finalizer(GameManager __instance, bool __state, Exception? __exception)
    {
        if (__state)
        {
            SaveGuard.SwapOut(__instance);
        }
        return __exception;
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.CreateSaveGameData))]
internal static class CreateSaveGameDataPatch
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Prefix(GameManager __instance, int saveSlot, out bool __state)
    {
        SavePatchUtil.ThrowIfBlocked("CreateSaveGameData");
        __state = SaveGuard.SwapIn(__instance, saveSlot);
    }

    [HarmonyFinalizer]
    private static Exception? Finalizer(GameManager __instance, bool __state, Exception? __exception)
    {
        if (__state)
        {
            SaveGuard.SwapOut(__instance);
        }
        return __exception;
    }
}

/// <summary>
/// 旧版存档可能残留已移除的场景。写盘前把复活点迁到圣所长椅，防止读档时载入不存在的场景。
/// </summary>
[HarmonyPatch(typeof(GameManager), "PreparePlayerDataForSave")]
internal static class SaveSanitizePatch
{
    private static bool LegacyRoom(string? name) =>
        name is "GG_Atrium" or "GG_Atrium_Roof" or "GG_Workshop" or "GG_Blue_Room" or "GG_Spa";

    private static void Postfix(GameManager __instance)
    {
        PlayerData pd = __instance.playerData;
        if (pd == null || !pd.bossRushMode)
        {
            return;
        }
        string lobby = Lobby.Scene;
        string marker = Lobby.Marker;
        string was = "";
        if (LegacyRoom(pd.respawnScene))
        {
            was += $" respawn {pd.respawnScene}@{pd.respawnMarkerName}";
            GodhomeSave.SetLobbyCheckpoint(pd);
        }
        if (LegacyRoom(pd.tempRespawnScene))
        {
            was += $" temp {pd.tempRespawnScene}@{pd.tempRespawnMarker}";
            pd.tempRespawnScene = "";
            pd.tempRespawnMarker = "";
        }
        if (LegacyRoom(pd.nonLethalRespawnScene))
        {
            was += $" non-lethal {pd.nonLethalRespawnScene}@{pd.nonLethalRespawnMarker}";
            pd.nonLethalRespawnScene = lobby;
            pd.nonLethalRespawnMarker = marker;
        }
        if (was.Length > 0)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 存档里的复活点换回织忆圣所 / save respawn moved back to the sanctum ({lobby}@{marker}):{was}");
        }
    }
}

/// <summary>回大厅途中不保存场景状态（快照已经还原，不能再把战场的状态写进去）。</summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveLevelState))]
internal static class SaveLevelStatePatch
{
    private static bool Prefix() => !SaveGuard.SuppressLevelState;
}

/// <summary>外层 SaveGame(Action) / CreateRestorePoint(AutoSaveName, Action) 在进入 SwapIn 前会先调 FixUpSaveState：有快照且尚未换入或全局拦档时跳过，防止篡改实时战斗状态。</summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.FixUpSaveState))]
internal static class FixUpSaveStatePatch
{
    private static bool Prefix() => !SaveGuard.BlockAll && (!SaveGuard.Active || SaveGuard.IsSwappedIn);
}

/// <summary>兜底保护直接调用 SaveGameData 的第三方入口：全局拦档或战斗快照活跃且未换入时绝不写盘。</summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.SaveGameData))]
internal static class SaveGameDataDirectPatch
{
    private static bool Prefix(int saveSlot, Action<bool>? ogCallback)
    {
        if (!SaveGuard.BlockAll && (!SaveGuard.Active || SaveGuard.IsSwappedIn))
        {
            return true;
        }
        GodhomePlugin.Log.LogWarning($"[Godhome] 直接写盘被拦下（快照保护中或等回标题画面）/ SaveGameData blocked while snapshot guard is active or until the title screen (slot {saveSlot})");
        SavePatchUtil.NotifyBlocked();
        if (ogCallback != null)
        {
            CoreLoop.InvokeNext(() => ogCallback(false));
        }
        return false;
    }
}

internal static class SavePatchUtil
{
    /// <summary>存档被拦下时告诉玩家（原函数被跳过，游戏自己的“存档失败”提示也就没了，Codex 复审）。</summary>
    internal static void NotifyBlocked() => ModeController.Instance?.ShowNotice(L.Get("ERR_SAVE_BLOCKED"), 8f);

    internal static void ThrowIfBlocked(string what)
    {
        if (SaveGuard.BlockAll)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 存档数据打包被拦下（等回标题画面）/ save data blocked until the title screen ({what})");
            throw new InvalidOperationException($"[Godhome] saves are blocked until the title screen ({what})");
        }
    }
}

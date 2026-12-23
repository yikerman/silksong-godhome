using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Godhome;

/// <summary>
/// 调试：自检、巡视跑着时记下危险复活、挨打（带危险类型）、大厅里游戏自己发起的转场，连同是谁调的。
/// </summary>
internal static class HazardTrace
{
    internal static bool On => (DebugTools.Instance != null && DebugTools.Instance.SelfTestRunning);

    /// <summary>调用栈里最近几层（跳过补丁自己），够看出是哪个组件、哪个 FSM 动作发起的。</summary>
    internal static string Caller(int skip)
    {
        StackFrame[] frames = new StackTrace(skip, false).GetFrames() ?? new StackFrame[0];
        return string.Join(" ← ", frames.Take(6).Select(f => f.GetMethod() is System.Reflection.MethodBase m ? $"{m.DeclaringType?.Name}.{m.Name}" : "?"));
    }

    internal static string Hero(HeroController? h)
    {
        if (h == null)
        {
            return "-";
        }
        HeroWaterController? w = h.GetComponent<HeroWaterController>();
        return $"人在 / hero ({h.transform.position.x:0.00}, {h.transform.position.y:0.00})，水里 / in water {(w != null && w.IsInWater)}，"
            + $"hazardDeath {h.cState.hazardDeath}，hazardRespawning {h.cState.hazardRespawning}";
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.HazardRespawn))]
internal static class HazardRespawnTrace
{
    private static void Prefix(HeroController __instance)
    {
        if (!HazardTrace.On)
        {
            return;
        }
        PlayerData pd = __instance.playerData;
        GameManager gm = GameManager.UnsafeInstance;
        GodhomePlugin.Log.LogInfo($"[Godhome]   危险复活 / hazard respawn（{Time.unscaledTime:0.00}s，{HazardTrace.Hero(__instance)}，"
            + $"复活点 / respawn ({pd.hazardRespawnLocation.x:0.00}, {pd.hazardRespawnLocation.y:0.00})，入口 / entry {(gm != null ? gm.entryGateName : "-")}，"
            + $"from {HazardTrace.Caller(2)}）");
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
internal static class TakeDamageTrace
{
    private static void Prefix(HeroController __instance, GameObject go, int damageAmount, GlobalEnums.HazardType hazardType)
    {
        if (!HazardTrace.On)
        {
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome]   挨打 / take damage {damageAmount} {hazardType}（{Time.unscaledTime:0.00}s，来源 / source {(go != null ? go.name : "-")}，"
            + $"{HazardTrace.Hero(__instance)}，from {HazardTrace.Caller(2)}）");
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.BeginSceneTransition))]
internal static class SceneTransitionTrace
{
    private static void Prefix(GameManager.SceneLoadInfo info)
    {
        if (!HazardTrace.On || info == null)
        {
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome]   转场 / transition → {info.SceneName}@{info.EntryGateName}（{Time.unscaledTime:0.00}s，"
            + $"{HazardTrace.Hero(HeroController.SilentInstance)}，from {HazardTrace.Caller(2)}）");
    }
}

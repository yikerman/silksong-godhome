using System;
using System.Linq;
using HarmonyLib;

namespace Godhome;

/// <summary>
/// 普通战斗在白幕播放期间照常受伤。提交胜利或重试、开始换场以后，旧场地不能再伤害下一场的角色。
/// 截断原版结局的终点保留原有的普通伤害保护。不写入无敌标记。
/// </summary>
internal static class VictoryProtection
{
    internal static bool ShouldProtect(HeroController? hero, bool special = false)
    {
        ModeController? mode = ModeController.Instance;
        if (mode == null)
        {
            return false;
        }
        bool terminal = !special && mode.State == LoomState.Won && mode.CurrentBoss != null && mode.CurrentBoss.Arena.End.Any(e => e.Terminal);
        if (!mode.LeavingArena && !terminal)
        {
            return false;
        }
        GameManager gm = GameManager.UnsafeInstance;
        if (gm == null || !GodhomeSave.IsGodhome(gm) || !SaveGuard.Active || SaveGuard.BlockAll
            || gm.profileID != SaveGuard.Slot || SaveGuard.Stale(gm) || !PlayerData.HasInstance
            || !ReferenceEquals(gm.playerData, PlayerData.instance)
            || hero == null || !ReferenceEquals(hero, HeroController.SilentInstance))
        {
            return false;
        }
        // 不逆转已经发生的死亡、危险复活或最后一击前的伤害。
        return gm.playerData.health > 0 && !hero.cState.dead && !hero.cState.hazardDeath
            && !hero.cState.hazardRespawning && !hero.DoingHazardRespawn;
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
internal static class VictoryDamagePatch
{
    private static bool Prefix(HeroController __instance) => !VictoryProtection.ShouldProtect(__instance);
}

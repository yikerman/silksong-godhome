using System.Collections.Generic;
using System.Linq;

namespace Godhome;

/// <summary>
/// [Godhome] 万神殿连战里工具的剩余次数和药液储备（0.10.8，PR #2）。
/// 到 0.10.7 每场都回到开殿时的数量；现在和血、丝一样跨场带着走，只在休息点补（RefillAtRest），要自己省着用。
///
/// 做法和 RunGear 一样：换场前（拷回快照之前）记下，拷回以后放回去（ModeController.ContinueRun）。
/// 记的是每个已解锁工具的剩余次数（AmountLeft）和整份药液数据（ToolLiquids）；解锁、任务标记都以快照为准，不带。
/// 连战结束回大厅时不放回：工具回到开殿前的数量（和战斗里别的改动一样）。
/// </summary>
internal sealed class RunToolSupply
{
    private readonly Dictionary<string, int> amounts = new();

    // 药液的 Data 是值类型。只保存值，避免本战消耗或临时用量层修改重试记录。
    private readonly KeyValuePair<string, ToolItemLiquidsData.Data>[] liquids;

    /// <summary>记下现在（这一场打完时）每个已解锁工具的剩余次数和药液数据。要在拷回快照之前建。</summary>
    internal RunToolSupply(PlayerData pd)
    {
        liquids = (pd.ToolLiquidsOverride ?? pd.ToolLiquids).Enumerate().ToArray();
        foreach (var entry in pd.Tools.Enumerate())
        {
            if (entry.Value.IsUnlocked)
            {
                // 忆境场景另记当前用量；这里取战后剩余次数，直接读序列化字段可能是入场前的值。
                amounts[entry.Key] = pd.GetToolData(entry.Key).AmountLeft;
            }
        }
    }

    /// <summary>
    /// 记下以后（换场黑屏里，PantheonRun.CarryLate）游戏又给这个工具补了 delta 次（建筑师缚丝的现场打造）：加到要带过去的次数上。
    /// 返回有没有记上（没记过这个工具的不管）。
    /// </summary>
    internal bool Add(string tool, int delta)
    {
        if (delta == 0 || !amounts.TryGetValue(tool, out int have))
        {
            return false;
        }
        amounts[tool] = System.Math.Max(0, have + delta);
        return true;
    }

    /// <summary>记下的剩余次数（调试核对用）；没记过的返回 -1。</summary>
    internal int AmountOf(string tool) => amounts.TryGetValue(tool, out int n) ? n : -1;

    /// <summary>
    /// 离开记忆区时，ClearToolAmountsOverride 会清除临时用量并立即通知装备和被动工具图标。
    /// 在那之前直接写回快照还原出的工具栏，否则 SetToolData 只会改即将丢弃的临时用量。
    /// </summary>
    internal void RestoreBeforeEvents(PlayerData pd) => RestoreAmounts(pd, writeBase: !pd.HasStoredMemoryState);

    /// <summary>进场后按原版当前的用量层再对一次（记忆区可能已启用新的临时用量）。</summary>
    internal void Restore(PlayerData pd)
    {
        RestoreAmounts(pd, writeBase: false);
        ToolItemManager.ReportAllBoundAttackToolsUpdated();
    }

    private void RestoreAmounts(PlayerData pd, bool writeBase)
    {
        // 只带剩余次数，解锁和任务标记沿用快照。
        foreach (var entry in amounts)
        {
            var data = writeBase ? pd.Tools.GetData(entry.Key) : pd.GetToolData(entry.Key);
            if (!data.IsUnlocked || data.AmountLeft == entry.Value)
            {
                continue;
            }
            data.AmountLeft = entry.Value;
            if (writeBase)
            {
                pd.Tools.SetData(entry.Key, data);
            }
            else
            {
                pd.SetToolData(entry.Key, data);
            }
        }
        // ToolItemStatesLiquid 在忆境里读写 Override，离开忆境时这层会被丢弃。
        var restored = new ToolItemLiquidsData();
        foreach (var entry in liquids)
        {
            restored.SetData(entry.Key, entry.Value);
        }
        if (writeBase || pd.ToolLiquidsOverride == null)
        {
            pd.ToolLiquids = restored;
        }
        else
        {
            pd.ToolLiquidsOverride = restored;
        }
    }

    /// <summary>
    /// 温泉也补的药液：跳蚤秘酿（资源名 Flea Brew：红工具、药液类，效果是加速一阵子；0.21.0，PR #12）。
    /// 回蓝血的血液针剂（Lifeblood Syringe）不在温泉补：温泉不清蓝血，在温泉里补的话喝掉、再泡、再喝可以在休息点无限叠蓝血（审查）。
    /// </summary>
    internal const string SpringLiquid = "Flea Brew";

    /// <summary>
    /// 休息点长椅的补给（备用长椅房间在到场时也补，见 ModeController.OnSceneEntered、PantheonRestBench）：
    /// 会自动补充的工具（ToolItem.IsAutoReplenished）补满到携带上限，药液类工具的补充次数用游戏自己的方法重置。
    /// 长椅补全部可补充的工具；泡温泉（spring）只补红工具，药液类只补 SpringLiquid。别的药液只在长椅上补，长椅照规矩清蓝血。
    /// 到 0.20.0 温泉一种药液都不补，跳蚤秘酿也要坐长椅才补。
    /// </summary>
    internal static void RefillAtRest(PlayerData pd, bool spring = false)
    {
        foreach (ToolItem tool in ToolItemManager.GetAllTools())
        {
            if (tool == null || !tool.IsUnlocked
                || (spring && (tool.Type != ToolItemType.Red || (tool is ToolItemStatesLiquid && tool.name != SpringLiquid))))
            {
                continue;
            }
            // 建筑师临场调制还会消耗药液桶。用游戏自己的补充方法一并重置额外用量。
            if (tool is ToolItemStatesLiquid liquid)
            {
                liquid.RefillRefills(false);
            }
            if (!tool.IsAutoReplenished())
            {
                continue;
            }
            var data = pd.GetToolData(tool.name);
            int capacity = ToolItemManager.GetToolStorageAmount(tool);
            if (data.AmountLeft < capacity)
            {
                data.AmountLeft = capacity;
                pd.SetToolData(tool.name, data);
            }
        }
        ToolItemManager.ReportAllBoundAttackToolsUpdated();
        if (!spring)
        {
            // 温泉只补红工具，上面那一下就够；长椅还补被动工具。
            RefreshPassiveHud();
        }
    }

    /// <summary>
    /// 我们直接改了剩余次数以后，让被动工具的图标跟上（0.24.2，玩家报“裂痕面具战败醒来、坐长椅都不恢复”）。
    /// 裂痕面具、储备缚丝这类会用掉的被动工具，HUD 图标和大黄蜂身上的碎裂特效只在 TOOL EQUIPS CHANGED 时重查剩余次数；
    /// ReportAllBoundAttackToolsUpdated 只管按键扔的工具。次数其实已经补回来了，图标却还停在碎掉、用掉的样子。
    /// 游戏自己的长椅补完工具也发这个事件（ToolItemManager.TryReplenishTools）。
    /// 装着这类工具才发：这个事件会重画血条、重置纹章状态，用不着的人不受影响。
    /// 要在血量定下来以后调：HUD 按当时的血量重排面具和深海珍珠的护盾。
    /// </summary>
    internal static void RefreshPassiveHud()
    {
        foreach (ToolItem tool in ToolItemManager.GetAllTools())
        {
            if (tool != null && tool.Type is not (ToolItemType.Red or ToolItemType.Skill) && tool.IsAutoReplenished() && tool.IsEquipped)
            {
                ToolItemManager.SendEquippedChangedEvent(force: true);
                return;
            }
        }
    }
}

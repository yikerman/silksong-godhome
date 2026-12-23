using System;
using System.Linq;

namespace Godhome;

/// <summary>
/// [Godhome] 一次万神殿连战（照前作 BossSequenceController.BossSequenceData：束缚、计时、受过伤没有、打到第几个）。
/// 整串用开始时拍的一份快照：每场之间把快照拷回实时数据（上一场改过的剧情标记、场景状态都撤掉），
/// 带到下一场的只有（前作 FinishBossScene 也是带着血和灵魂直接进下一个场景）：
/// - 血、丝：进入战场和温泉都带，备用休息房在长椅上醒来时补给；
/// - 蓝血（PlayerData.healthBlue）：一直带，用掉的不补回来、途中得到的不丢（Codex 审计 0.10.3 F04）；长椅照游戏的规矩清掉；
/// - 配装（纹章、装着的工具，见 RunGear）：一直带，休息点长椅上换的管到这次连战结束（F03）。
/// 工具的剩余次数和药液储备随场携带，在休息点的长椅补充工具次数。
/// </summary>
internal sealed class PantheonRun
{
    internal PantheonRun(PantheonDef def, Binding bindings)
    {
        Def = def;
        Bindings = bindings;
    }

    internal PantheonDef Def { get; }

    internal Binding Bindings { get; }

    /// <summary>正在打（或者刚打完）的是第几个（从 0 数）。</summary>
    internal int Index { get; set; }

    /// <summary>用时：只数战斗中（进场、战斗、判赢后那一小段）没暂停的时间，休息点不算。</summary>
    internal float Elapsed => (float)elapsed;

    // 逐帧用 float 累加，半小时的连战在 60 和 120 帧下能相差近 4 秒。
    private double elapsed;

    internal void Advance(float seconds) => elapsed += seconds;

    /// <summary>受过伤（前作 KnightDamaged）：HeroController.OnTakenDamage。</summary>
    internal bool Damaged { get; set; }

    /// <summary>用过调试辅助（自检、秒杀键、调试无敌）：不记录完成情况。</summary>
    internal bool Assisted { get; set; }

    internal bool Practice { get; private set; }
    internal bool Ranked => !Practice && !Assisted;

    internal PantheonEntry? Entry { get; private set; }

    internal void CaptureEntry(GameManager gm)
    {
        Entry = null;
        try
        {
            Entry = new PantheonEntry(gm);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 无法记录本战配装，禁用本战重试 / cannot capture retry loadout: {e}");
        }
    }

    internal void Retry(GameManager gm)
    {
        Practice = true;
        Entry!.Restore(gm, this);
        Entry = null;
    }

    /// <summary>完成情况已经记过了（最后一场判胜后退出到标题时先记，见 ModeController.OnReturningToTitle）。</summary>
    internal bool ClearCommitted { get; set; }

    /// <summary>仅在连战快照核对后同步刷新工具时，保留当前角色的纹章状态。</summary>
    internal HeroController? RestoringGearFor { get; set; }

    /// <summary>挂着受伤事件的那个角色（结束时从它身上摘掉）。</summary>
    internal HeroController? DamageHook { get; set; }

    /// <summary>
    /// 带到下一场的血、丝和蓝血。温泉休息点也带入这三项。进场后再设一次：进入游戏自己的记忆区域时，
    /// GameManager.EnteredNewMapZone 会 MaxHealthKeepBlue 回满血（Codex 审查 0.8.0），场景加载完才发生，比我们换场时设的值晚。
    /// </summary>
    internal (int Hp, int Silk, int Blue)? Carry { get; set; }

    /// <summary>战场和休息房之间进出记忆区域时，游戏会切换工具用量。进场后还原一次。</summary>
    internal RunToolSupply? CarrySupply { get; set; }

    /// <summary>
    /// 换场时记下 Carry 以后、旧场景卸掉以前（转场黑屏那一小段）：玩家还能缚丝（回血、花丝，建筑师纹章顺带现场打造工具）。
    /// 这期间的回血、花丝、打造记进 Carry / CarrySupply（CarryLatePatches）；到 0.13.1 都被进场后的 ReapplyCarry 冲掉
    /// （玩家报：换场前缚丝回的血到下一场没了，建筑师缚丝不回工具）。旧场景一卸载、或者进场改回以后就关。
    /// </summary>
    internal bool CarryLate { get; set; }

    /// <summary>开战时的纹章，用于结算和识别换场时有没有换纹章。</summary>
    internal string? FightCrestId { get; set; }

    internal BossDef Current => Def.Bosses[Math.Max(0, Math.Min(Index, Def.Bosses.Count - 1))];

    internal bool IsLast => Index >= Def.Bosses.Count - 1;

    internal bool RestNext => Def.RestAfter(Index) || (DebugTools.Instance != null && DebugTools.Instance.ExtraRest(this));

    public override string ToString() => $"{Def.Id} {Index + 1}/{Def.Bosses.Count}（{Godhome.Bindings.Describe(Bindings)}）";
}

/// <summary>一次万神殿完成后的结算（回到门前时弹出）。</summary>
internal sealed class PantheonResult
{
    internal PantheonDef Def = null!;
    internal Binding Bindings;
    internal bool Damaged;
    internal float Seconds;
    internal bool Assisted;
    internal bool Practice;

    /// <summary>这一次的第三种束缚是工具还是纹章（套上时定的；结算时束缚已解开，不能再看 Bindings.ThirdMode）。</summary>
    internal ThirdBindingMode ThirdMode;

    /// <summary>最后一战开场时装备的纹章，回大厅恢复配装后仍用这枚。</summary>
    internal string? CrestId;

    internal int BindingCount => PantheonMenu.Order.Count(b => (Bindings & b) != 0);
}

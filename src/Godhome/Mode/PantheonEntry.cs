namespace Godhome;

/// <summary>单战开始时的补给和配装。只供本轮重试，存档始终使用 SaveGuard 的大厅快照。</summary>
internal sealed class PantheonEntry
{
    private readonly RunGear gear;
    private readonly RunToolSupply supply;
    private readonly int hp, silk, blue, shards;
    private readonly bool maggoted;

    internal PantheonEntry(GameManager gm)
    {
        PlayerData pd = gm.playerData;
        hp = pd.health;
        silk = pd.silk;
        blue = pd.healthBlue + gm.QueuedBlueHealth;
        shards = pd.ShellShards;
        maggoted = HeroController.instance.cState.isMaggoted;
        gear = RunGear.Copy(pd);
        supply = new RunToolSupply(pd);
    }

    // 每份记录只消费一次。旧对象交给实时数据后，下一次到场会重新深拷贝。
    internal void Restore(GameManager gm, PantheonRun run)
    {
        // HUD 仍保留着当前的蓝面具。先保留对应的实际血量，进场后由 ReapplyCarry 增减差额。
        int displayedBlue = gm.playerData.healthBlue;
        SaveGuard.RestoreKeep(gm, "retry / 万神殿重试", beforeEvents: pd =>
        {
            gear.PutBack(pd);
            Bindings.ReapplyNeedleLevel(pd);
            supply.RestoreBeforeEvents(pd);
            ToolItemManager.RefreshEquippedState();
            pd.health = hp;
            pd.healthBlue = displayedBlue;
            pd.silk = silk;
            pd.ShellShards = shards;
        });
        supply.Restore(gm.playerData);
        CurrencyCounter.ToValue(shards, CurrencyType.Shard);
        HeroController hero = HeroController.instance;
        if (hero.cState.isMaggoted != maggoted)
        {
            hero.SetIsMaggoted(maggoted);
        }
        run.Carry = (hp, silk, blue);
        run.CarrySupply = supply;
        run.CarryLate = false;
    }
}

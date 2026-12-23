using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;

namespace Godhome;

/// <summary>原版 SetInvincibleDelay 先比较再累加时间。慢帧内 Wait 可能先结束状态，漏掉已到期的解除动作。</summary>
internal sealed class EndSpawnProtection : SetInvincible
{
    private readonly SetInvincibleDelay delayed;

    private EndSpawnProtection(SetInvincibleDelay action)
    {
        delayed = action;
        target = action.target;
        Invincible = action.Invincible;
        InvincibleFromDirection = action.InvincibleFromDirection;
    }

    internal static bool Install(FsmState? from, FsmState? to)
    {
        if (from == null || to == null || !from.Transitions.Any(t => t.EventName == "FINISHED" && t.ToState == to.Name))
        {
            return false;
        }
        var actions = from.Actions.OfType<SetInvincibleDelay>().Where(a => a.Enabled).ToArray();
        if (actions.Length != 1)
        {
            return false;
        }
        var action = actions[0];
        if (action.resetOnStateExit || action.Invincible.IsNone || action.Invincible.UseVariable || action.Invincible.Value
            || action.Delay.UseVariable || !from.Actions.OfType<Wait>().Any(w => w.Enabled && w.finishEvent.Name == "FINISHED"
                && !w.time.UseVariable && w.time.Value >= action.Delay.Value && !w.realTime))
        {
            return false;
        }
        if (!to.Actions.Any(a => a is EndSpawnProtection))
        {
            to.Actions = to.Actions.Prepend(new EndSpawnProtection(action)).ToArray();
        }
        return true;
    }

    public override void OnEnter()
    {
        if (delayed.Finished)
        {
            Finish();
            return;
        }
        base.OnEnter();
    }
}

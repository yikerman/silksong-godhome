using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Godhome;

internal enum PauseChoice
{
    Retry,
    Abandon,
}

internal sealed partial class ModeController
{
    private bool resumingChallenge;

    internal bool CanInterrupt => State is LoomState.Fight or LoomState.Rest
        && GameManager.UnsafeInstance is { IsInSceneTransition: false, RespawningHero: false } gm
        && SaveGuard.Active && !SaveGuard.BlockAll && !SaveGuard.IsSwappedIn
        && gm.profileID == SaveGuard.Slot && !SaveGuard.Stale(gm) && GodhomeSave.IsGodhome(gm)
        && gm.playerData.health > 0 && !gm.playerData.atBench
        && HeroController.SilentInstance is { } hero && !hero.cState.dead
        && !hero.cState.hazardDeath && !hero.cState.hazardRespawning && !hero.DoingHazardRespawn
        && !hero.cState.transitioning && pendingReturn == null && pendingTransition == null;

    internal bool CanRetry => State == LoomState.Fight && !Arena.FatalFor(fightSerial)
        && (Run == null || Run.Entry != null);

    internal void ConfirmPauseChoice(PauseChoice choice)
    {
        if (resumingChallenge || !InputHandler.Instance.PauseAllowed || !GameManager.instance.IsGamePaused()
            || !CanInterrupt || (choice == PauseChoice.Retry && !CanRetry))
        {
            return;
        }
        resumingChallenge = true;
        StartCoroutine(ResumeChallenge(choice, fightSerial, State));
    }

    private IEnumerator ResumeChallenge(PauseChoice choice, int serial, LoomState state)
    {
        // 和 PauseGameToggleByMenu 一样等提交键这一帧结束。原版解除暂停后还等 0.3 秒才允许下次暂停，
        // 不能等完这段时间再离场，否则玩家确认后还可能被旧场地打死。
        yield return null;
        resumingChallenge = false;
        GameManager gm = GameManager.instance;
        if (serial != fightSerial || state != State || !gm.IsGamePaused() || !CanInterrupt
            || (choice == PauseChoice.Retry && !CanRetry))
        {
            yield break;
        }
        gm.StartCoroutine(gm.PauseGameToggle(false));
        if (gm.IsGamePaused() || gm.GameState != GlobalEnums.GameState.PLAYING || HeroController.instance.cState.isPaused
            || serial != fightSerial || state != State || !CanInterrupt)
        {
            yield break;
        }
        outgoingScene = SceneManager.GetActiveScene().handle;
        if (choice == PauseChoice.Retry)
        {
            RestartFight(gm);
        }
        else
        {
            const string reason = "abandoned from pause / 暂停菜单放弃";
            if (State == LoomState.Rest)
            {
                FailRun(reason);
            }
            LeaveForLobby(null, reason);
        }
    }

    private void RestartFight(GameManager gm)
    {
        const string reason = "retry / 重新挑战";
        PantheonRun? run = Run;
        try
        {
            GodhomeMusic.ReleaseSwaps();
            HeroController.instance.ClearEffects();
            if (run == null)
            {
                SaveGuard.RestoreKeep(gm, reason, beforeEvents: Bindings.ReapplyNeedleLevel);
                CountAttempt();
            }
            else
            {
                run.Retry(gm);
            }
            SaveGuard.SuppressLevelState = true;
            RunGear.Refresh(reason);
            heroRecovery.LeaveFight(gm, fightSerial, reason);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 重新挑战还原失败 / retry restore failed: {e}");
            ShowNotice(L.Get("ERR_ARENA"), 8f);
            ReturnToLobby(reason, arenaFault: true);
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 重新挑战 / retry {CurrentBoss!.Id} tier {CurrentTier}, practice={run != null}");
        BeginBoss(CurrentBoss, firstFight: run == null, redirect: null);
    }
}

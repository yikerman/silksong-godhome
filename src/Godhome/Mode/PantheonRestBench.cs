using System.Collections;
using HutongGames.PlayMaker;
using UnityEngine;

namespace Godhome;

/// <summary>Weave_07 既是大厅又是休息房。休息时保留原生长椅的恢复动作，但不改复活点、不写档。</summary>
internal sealed class PantheonRestBench : MonoBehaviour
{
    private PlayMakerFSM bench = null!;
    private bool hub;
    private bool seated;

    internal static void Configure(PlayMakerFSM pm)
    {
        if (pm.FsmName != "Bench Control" || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        var mode = ModeController.Instance;
        bool rest = mode?.State is LoomState.ToRest or LoomState.Rest;
        if (pm.gameObject.scene.name != (rest ? PantheonCatalog.RestScene : Lobby.Scene))
        {
            return;
        }
        if (rest)
        {
            // 模板在 Awake 重建时需要再套用一次。
            if (mode?.Run == null || !pm.Fsm.Initialized)
            {
                return;
            }
            var respawn = pm.FsmVariables.FindFsmBool("Set Respawn");
            if (respawn != null)
            {
                respawn.Value = false;
            }
            var save = pm.Fsm.GetState("Save Game");
            if (save != null)
            {
                foreach (FsmStateAction action in save.Actions)
                {
                    if (action is global::SaveGame)
                    {
                        action.Enabled = false;
                    }
                }
            }
        }
        if (!pm.TryGetComponent<PantheonRestBench>(out var supply))
        {
            supply = pm.gameObject.AddComponent<PantheonRestBench>();
            supply.bench = pm;
            supply.hub = !rest;
        }
    }

    private bool Serving(ModeController? mode) =>
        hub ? mode?.State == LoomState.Lobby : mode?.State == LoomState.Rest && mode.Run != null;

    private void Update()
    {
        var mode = ModeController.Instance;
        var pd = PlayerData.instance;
        if (!Serving(mode) || pd == null || !pd.atBench || !bench.isActiveAndEnabled
            || !GodhomeSave.IsGodhome(pd) || bench.ActiveStateName == "Get Off")
        {
            seated = false;
            return;
        }
        if (seated || bench.ActiveStateName != "Resting")
        {
            return;
        }
        seated = true;
        RunToolSupply.RefillAtRest(pd);
        mode!.RequestPearlHudSync();
        StartCoroutine(RefillShardsAfterRest(pd));
        var hero = HeroController.SilentInstance;
        if (hero != null && hero.cState.isMaggoted)
        {
            hero.SetIsMaggoted(false);
        }
    }

    private IEnumerator RefillShardsAfterRest(PlayerData pd)
    {
        // 自动制作工具的扣费在 CurrencyManager.LateUpdate 结算。
        yield return new WaitForEndOfFrame();
        if (seated && Serving(ModeController.Instance))
        {
            GodhomeResources.RefillShards(pd);
        }
    }
}

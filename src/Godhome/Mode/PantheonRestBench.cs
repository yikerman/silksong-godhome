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

    private void Start()
    {
        if (hub || ModeController.Instance?.Run is not { } run || !TryGetComponent<SpriteRenderer>(out var stone))
        {
            return;
        }
        var lamp = System.Array.Find(GetComponentsInChildren<SpriteRenderer>(true),
            s => s.sprite != null && s.sprite.name == "white_light");
        if (lamp != null)
        {
            HangKnots(run, stone, lamp);
        }
    }

    // 到达休息点时 Index 已指向下一战。沿用房间自己的材质，休息点不加载圣所图集。
    private void HangKnots(PantheonRun run, SpriteRenderer stone, SpriteRenderer lamp)
    {
        int segments = 1, passed = 0;
        foreach (int stop in run.Def.Rests)
        {
            if (stop >= run.Def.Bosses.Count)
            {
                continue;
            }
            segments++;
            if (stop <= run.Index) passed++;
        }
        if (segments == 1)
        {
            return;
        }
        var thread = new GameObject("Stages").transform;
        thread.position = transform.position + new Vector3(-2.87f, 3.55f, 1.3f);
        thread.SetParent(transform, true);
        Vector2 end = thread.position;
        float z = thread.position.z;
        Color rope = new(0.74f, 0.78f, 0.66f, 0.88f);
        LoomDetail.Tie(thread, end, end + Vector2.up * 18f, z, 0.074f, 0f, rope, stone.sharedMaterial);
        for (int i = 0; i < segments; i++)
        {
            bool lit = i < passed;
            float y = end.y + 0.65f * (segments - 1 - i);
            var gold = SanctumLayout.Gold(1f);
            LoomDetail.Ring(thread, end.x, y, z - 0.02f, 0.49f, lit ? gold : rope, stone.sharedMaterial);
            if (!lit) continue;
            var bead = new GameObject("Rest light");
            bead.transform.SetParent(thread, false);
            bead.transform.position = new Vector3(end.x, y, z - 0.04f);
            bead.transform.localScale = new Vector3(0.17f, 0.20f, 1f);
            var light = bead.AddComponent<SpriteRenderer>();
            light.sprite = lamp.sprite;
            light.sharedMaterial = lamp.sharedMaterial;
            light.color = gold;
            SanctumLayout.Pulse(light, 3.7f, 0.66f, phase: i * 0.08f);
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

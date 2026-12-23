using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>连战休息房左侧的生命血茧。每扇门每种束缚只计一次，一个休息房只生成一茧。</summary>
internal sealed class PantheonLifeblood : MonoBehaviour, IHitResponder
{
    private const string Pool = "localpoolprefabs_assets_lifeblood";
    // 这些 prefab 是场景的间接资源，没有自己的 Addressables 条目。只加载 prefab 包时，冷启动缺少贴图和动画。
    private static readonly string[] LifebloodArt = { "tk2dcollections_assets_lifeblood", "tk2danimations_assets_lifeblood", "shaders_assets_all" };
    private static readonly string[] FlyerAssets = LifebloodArt.Concat(new[] { "globalpoolprefabs_assets_all", "sharedeffects_assets_all", "journalrecords",
        "camerashake", "sfxdynamic_assets_shared", "sfxstatic_assets_shared", "sfxstatic_assets_areabellshared" }).ToArray();
    private AsyncOperationHandle<GameObject> flyerAsset;
    private AsyncOperationHandle<GameObject> globAsset;
    private GameObject? flyer;
    private Collider2D? shell;
    private int count;

    internal static int CompletedBindings(GodhomeSaveData records)
    {
        int marks = 0;
        foreach (PantheonDef door in PantheonCatalog.All)
        {
            if (records.Pantheons.TryGetValue(door.Id, out var record) && record.Completed)
            {
                marks += PantheonMenu.Order.Count(b => record.AllBindings || record.Bound(b));
            }
        }
        return marks;
    }

    internal static int SeedCount(GodhomeSaveData records) => SeedsFor(CompletedBindings(records));

    private static int SeedsFor(int marks) => marks >= 16 ? 5 : marks >= 12 ? 4 : marks >= 8 ? 3 : 0;

    internal static void Arrive(Scene scene)
    {
        var mode = ModeController.Instance;
        if (mode?.Run == null || mode.State != LoomState.Rest || !scene.IsValid() || !scene.isLoaded
            || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        GameObject[] roots = scene.GetRootGameObjects();
        if (roots.Any(r => r.GetComponent<PantheonLifeblood>() != null))
        {
            return;
        }
        int marks = CompletedBindings(GodhomePlugin.Instance.Records);
        int seeds = SeedsFor(marks);
        GodhomePlugin.Log.LogInfo($"[Godhome] 休息房蓝血 / rest lifeblood: {scene.name}, slot {GameManager.instance.profileID}, bindings {marks}, seeds {seeds}");
        if (seeds == 0)
        {
            return;
        }
        var go = new GameObject("Godhome Lifeblood Cocoon");
        SceneManager.MoveGameObjectToScene(go, scene);
        var reward = go.AddComponent<PantheonLifeblood>();
        reward.count = seeds;
        reward.StartCoroutine(reward.Load(roots));
    }

    private IEnumerator Load(GameObject[] roots)
    {
        yield return null;
        flyerAsset = GameAssetBundle.Borrow<GameObject>(Pool, "Assets/Prefabs/Items/Health Flyer.prefab", FlyerAssets);
        if (flyerAsset.IsValid())
        {
            yield return flyerAsset;
        }
        var seed = flyerAsset.IsValid() && flyerAsset.Status == AsyncOperationStatus.Succeeded ? flyerAsset.Result : null;
        if (seed == null)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 休息点没有可用的生命籽 / rest lifeseed prefab unavailable: {(flyerAsset.IsValid() ? flyerAsset.OperationException?.Message : Pool)}");
            yield break;
        }
        var bench = roots.SelectMany(r => r.GetComponentsInChildren<PlayMakerFSM>(true)).FirstOrDefault(pm => pm.FsmName == "Bench Control");
        if (bench == null)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 找不到长椅 / no bench for lifeblood cocoon in {gameObject.scene.name}");
            yield break;
        }
        globAsset = GameAssetBundle.Borrow<GameObject>(Pool, "Assets/Prefabs/Items/Blue Glob.prefab", LifebloodArt);
        if (!globAsset.IsValid())
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 休息房蓝果无法加载 / no Blue Glob asset location");
            yield break;
        }
        yield return globAsset;
        if (globAsset.Status != AsyncOperationStatus.Succeeded || globAsset.Result.GetComponent<tk2dSprite>() is not { } glob)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 蓝果没有贴图 / Blue Glob sprite unavailable: {globAsset.OperationException}");
            yield break;
        }
        flyer = seed;
        transform.position = bench.transform.position + new Vector3(-4f, 0.8f, 0f);
        gameObject.layer = seed.layer;
        var sprite = tk2dSprite.AddComponent(gameObject, glob.Collection, glob.spriteId);
        sprite.scale = Vector3.one * 1.8f;
        var box = gameObject.AddComponent<BoxCollider2D>();
        Bounds bounds = sprite.GetBounds();
        box.offset = bounds.center;
        box.size = bounds.size;
        box.isTrigger = true;
        shell = box;
        GodhomePlugin.Log.LogInfo($"[Godhome] 休息点蓝茧 / bench cocoon: {transform.position}, {count} × {seed.name}");
    }

    public IHitResponder.HitResponse Hit(HitInstance hit)
    {
        if (shell == null || !shell.enabled || flyer == null || !hit.IsFirstHit || !hit.IsNailDamage)
        {
            return IHitResponder.Response.None;
        }
        shell.enabled = false;
        GetComponent<MeshRenderer>().enabled = false;
        for (int i = 0; i < count; i++)
        {
            var bug = Instantiate(flyer, transform.position, Quaternion.identity, transform);
            bug.SetActive(true);
            bug.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(UnityEngine.Random.Range(-6f, 6f), 10f);
        }
        return IHitResponder.Response.GenericHit;
    }

    private void OnDestroy()
    {
        GameAssetBundle.SafeRelease(flyerAsset);
        GameAssetBundle.SafeRelease(globAsset);
    }
}

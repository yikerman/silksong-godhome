using System;
using System.Collections;
using HarmonyLib;
using TeamCherry.NestedFadeGroup;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Godhome;

/// <summary>用丝之歌自己的 WeaverLift 和 Animator 运行一对升降台。仅在圣所场景持有控制器。</summary>
internal static class SanctumLift
{
    internal const float ChargeSeconds = 0.22f;
    private static AsyncOperationHandle<RuntimeAnimatorController> platform;
    private static AsyncOperationHandle<RuntimeAnimatorController> flight;

    private static bool Ready(AsyncOperationHandle<RuntimeAnimatorController> h) =>
        h.IsValid() && h.IsDone && h.Status == AsyncOperationStatus.Succeeded && h.Result != null;

    internal static IEnumerator Load(Func<bool> alive)
    {
        const string group = "animations_assets_areaweaver";
        if (!platform.IsValid() && !flight.IsValid())
        {
            platform = GameAssetBundle.Borrow<RuntimeAnimatorController>(group,
                "Assets/Animations/Props/Weaver Lift/weaver_lift.controller");
            flight = GameAssetBundle.Borrow<RuntimeAnimatorController>(group,
                "Assets/Sprites/Hero/Hornet_Silksong/Hornet/weaver_lift_travel/weaver_lift_travel.controller");
        }
        float until = Time.realtimeSinceStartup + 5f;
        while (alive() && Time.realtimeSinceStartup < until &&
            ((platform.IsValid() && !platform.IsDone) || (flight.IsValid() && !flight.IsDone)))
        {
            yield return null;
        }
        if (alive() && (!Ready(platform) || !Ready(flight)))
        {
            GodhomePlugin.Log.LogWarning("[Godhome] Weaver lift animation unavailable, using the gate fade.");
        }
    }

    internal static void Release()
    {
        GameAssetBundle.SafeRelease(platform);
        GameAssetBundle.SafeRelease(flight);
        platform = flight = default;
    }

    internal static void Connect(SilkGate bottom, SilkGate top)
    {
        bottom.OtherEnd = top;
        top.OtherEnd = bottom;
        if (!Ready(platform) || !Ready(flight) || !SanctumArt.Has("weave") || !SanctumArt.Has("weaver_lift"))
        {
            return;
        }
        float slabY = top.transform.position.y - Sanctum.SlabThick / 2f;
        var slab = Physics2D.OverlapPoint(new Vector2(top.transform.position.x, slabY), 1 << 8);
        var lower = Build(bottom, slab, out GameObject rising);
        var upper = Build(top, slab, out GameObject falling);
        LiftShaft.Connect(bottom, top, rising, falling);
        Traverse.Create(lower).Field("liftUp").SetValue(upper);
        Traverse.Create(upper).Field("liftDown").SetValue(lower);
        bottom.Driver = lower;
        top.Driver = upper;
        lower.gameObject.SetActive(true);
        upper.gameObject.SetActive(true);
    }

    private static GameObject Child(Transform parent, string name, bool active = true)
    {
        var go = new GameObject(name);
        go.SetActive(active);
        go.transform.SetParent(parent, false);
        return go;
    }

    // 控制器的三条曲线分别寻址 glows/runes、glows/ground 和 glows/ground_plate 上的 AnimatedFadeGroup。
    private static Transform Track(Transform glows, string name)
    {
        GameObject go = Child(glows, name);
        var group = go.AddComponent<NestedFadeGroup>();
        var driver = Traverse.Create(go.AddComponent<AnimatedFadeGroup>());
        driver.Field("nestedFadeGroup").SetValue(group);
        driver.Field("maxChangeRate").SetValue(9f);
        return go.transform;
    }

    private static WeaverLift Build(SilkGate gate, Collider2D slab, out GameObject beam)
    {
        var go = Child(gate.transform, "Weaver Lift", active: false);
        Transform glows = Child(go.transform, "glows").transform;
        gate.Light.Bind(Track(glows, "runes"), Track(glows, "ground"), Track(glows, "ground_plate"));
        var animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = platform.Result;
        go.AddComponent<CaptureAnimationEvent>();

        var point = Child(go.transform, "Landing").transform;
        point.localPosition = Vector3.up * 0.9f;
        beam = Child(go.transform, "Hero Travel", active: false);
        beam.transform.localScale = new Vector3(1.4f, 1.98f, 1f);
        PaintBeam(beam);
        var travel = beam.AddComponent<Animator>();
        travel.runtimeAnimatorController = flight.Result;

        var lift = go.AddComponent<WeaverLift>();
        var fields = Traverse.Create(lift);
        fields.Field("mainAnimator").SetValue(animator);
        fields.Field("chargePlateShake").SetValue(new CameraShakeTarget());
        fields.Field("chargeRumble").SetValue(new CameraShakeTarget());
        fields.Field("heroTeleportPoint").SetValue(point);
        fields.Field("heroTeleportObject").SetValue(beam);
        fields.Field("cameraYPos").SetValue(gate.transform.position.y + Sanctum.CamAbove);
        fields.Field("teleportWait").SetValue(0.035f);
        fields.Field("teleportDuration").SetValue(0.20f);
        fields.Field("arriveWait").SetValue(0.10f);
        fields.Field("chargeActivate").SetValue(TravelEffect.Create(go.transform, TravelPhase.Charge));
        var departure = TravelEffect.Create(go.transform, TravelPhase.Departure);
        departure.GetComponent<TravelEffect>().Slab = slab;
        fields.Field("preTeleportActivate").SetValue(departure);
        fields.Field("arriveActivate").SetValue(TravelEffect.Create(go.transform, TravelPhase.Arrival));
        return lift;
    }

    private static void PaintBeam(GameObject beam)
    {
        var sprite = beam.AddComponent<SpriteRenderer>();
        sprite.color = new Color(1f, 0.93f, 0.76f);
        sprite.sprite = SanctumArt.Get("weave", "weaver_lift_travel0000");
        sprite.sortingLayerID = Sanctum.RefLayer;
        sprite.sortingOrder = Sanctum.RefOrder + 5;
    }

    private static readonly Func<WeaverLift, WeaverLift, NestedFadeGroupBase?, IEnumerator> Transport =
        AccessTools.MethodDelegate<Func<WeaverLift, WeaverLift, NestedFadeGroupBase?, IEnumerator>>(
            AccessTools.Method(typeof(WeaverLift), "TeleportRoutine"));

    internal static IEnumerator Ride(SilkGate gate, Func<bool> valid)
    {
        WeaverLift lift = gate.Driver!;
        // 原版踏板要站满一秒。圣所已经按键确认，蓄力后直接进入原生升降协程。
        Animator animator = lift.GetComponent<Animator>();
        GameObject charge = Traverse.Create(lift).Field("chargeActivate").GetValue<GameObject>();
        animator.speed = 1f / ChargeSeconds;
        animator.SetBool("IsCharging", true);
        charge.SetActive(true);
        float start = Time.time;
        gate.Light.WindingUp = true;
        using (new PassagePose(HeroController.instance, "Idle Windy", ChargeSeconds, step: false))
        {
            while (valid() && Time.time - start < ChargeSeconds)
            {
                yield return null;
            }
        }
        if (gate == null || lift == null)
        {
            yield break;
        }
        gate.Light.WindingUp = false;
        animator.speed = 1f;
        charge.SetActive(false);
        if (!valid())
        {
            animator.SetBool("IsCharging", false);
            yield break;
        }
        var ride = Transport(lift, gate.OtherEnd!.Driver!, null);
        var hero = HeroController.instance.GetComponent<tk2dSpriteAnimator>();
        while (lift != null && ride.MoveNext())
        {
            // 原生收势会等整段 Collect Normal 3。只改变当前播放器的速率，保持动画与还权同步。
            if (ride.Current is WaitForSeconds && hero.CurrentClip is { name: "Collect Normal 3" } clip)
            {
                const float recovery = 0.2f;
                float fps = hero.ClipFps;
                hero.ClipFps = fps * clip.Duration / recovery;
                try
                {
                    yield return new WaitForSeconds(recovery);
                }
                finally
                {
                    if (hero != null && hero.CurrentClip == clip)
                    {
                        hero.ClipFps = fps;
                    }
                }
            }
            else
            {
                yield return ride.Current;
            }
        }
    }
}

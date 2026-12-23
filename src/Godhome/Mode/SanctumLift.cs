using System;
using System.Collections;
using HarmonyLib;
using TeamCherry.NestedFadeGroup;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using static Godhome.SanctumLayout;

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
        var lower = Build(bottom, slab);
        var upper = Build(top, slab);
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

    private static WeaverLift Build(SilkGate gate, Collider2D slab)
    {
        var go = Child(gate.transform, "Weaver Lift", active: false);
        Transform glows = Child(go.transform, "glows").transform;
        gate.Light.Bind(Track(glows, "runes"), Track(glows, "ground"), Track(glows, "ground_plate"));
        var animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = platform.Result;
        go.AddComponent<CaptureAnimationEvent>();

        var point = Child(go.transform, "Landing").transform;
        point.localPosition = Vector3.up * 0.9f;
        var beam = Child(go.transform, "Hero Travel", active: false);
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
        fields.Field("teleportDuration").SetValue(0.25f);
        fields.Field("arriveWait").SetValue(0.08f);
        fields.Field("chargeActivate").SetValue(Effect(go.transform, LiftPhase.Charge));
        var departure = Effect(go.transform, LiftPhase.Departure);
        departure.GetComponent<LiftEffect>().Slab = slab;
        fields.Field("preTeleportActivate").SetValue(departure);
        fields.Field("arriveActivate").SetValue(Effect(go.transform, LiftPhase.Arrival));
        return lift;
    }

    private static void PaintBeam(GameObject beam)
    {
        var sprite = beam.AddComponent<SpriteRenderer>();
        sprite.color = new Color(1f, 0.93f, 0.76f);
        sprite.sprite = SanctumArt.Get("weave", "weaver_lift_travel0000");
        sprite.sortingLayerID = Sanctum.RefLayer;
        sprite.sortingOrder = Sanctum.RefOrder + 1;
    }

    private static GameObject Effect(Transform parent, LiftPhase phase)
    {
        var go = Child(parent, phase.ToString(), active: false);
        go.AddComponent<LiftEffect>().Phase = phase;
        return go;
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
        while (valid() && Time.time - start < ChargeSeconds)
        {
            yield return null;
        }
        if (lift == null)
        {
            yield break;
        }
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

internal enum LiftPhase
{
    Charge,
    Departure,
    Arrival,
}

internal sealed class LiftEffect : MonoBehaviour
{
    internal LiftPhase Phase;
    internal Collider2D? Slab;
    private Collider2D? rider;
    private SpriteRenderer? flash;
    private SpriteRenderer[] sparks = Array.Empty<SpriteRenderer>();
    private float start;

    private void Awake()
    {
        Vector3 p = transform.position;
        float size = Phase == LiftPhase.Charge ? 10f : 47f;
        flash = Glow(transform, p.x, p.y + 1.26f, -0.21f, size, size * 0.87f, Color.clear);
        if (Phase != LiftPhase.Departure && SanctumArt.Get("core_glows", "lantern_glow_000") is Sprite spark)
        {
            sparks = new SpriteRenderer[Phase == LiftPhase.Charge ? 21 : 32];
            for (int i = 0; i < sparks.Length; i++)
            {
                var dot = new GameObject("Mote");
                dot.transform.SetParent(transform, false);
                dot.transform.localScale = Vector3.one * (0.14f + 0.033f * (i % 5));
                var sr = dot.AddComponent<SpriteRenderer>();
                sr.sprite = spark;
                sr.sortingLayerID = Sanctum.RefLayer;
                sr.sortingOrder = Sanctum.RefOrder + 1;
                sparks[i] = sr;
            }
        }
    }

    private void OnEnable()
    {
        start = Time.time;
        if (Phase == LiftPhase.Departure)
        {
            // WeaverLift 关掉重力后才穿板，落地前重新启用。只忽略乘客与这一块楼板的碰撞。
            rider = HeroController.instance.GetComponent<Collider2D>();
            if (Slab != null)
            {
                Physics2D.IgnoreCollision(rider, Slab, true);
            }
        }
        else
        {
            SanctumAudio.PlayGate(transform.position, isLift: true, landing: Phase == LiftPhase.Arrival);
        }
        Paint();
    }

    private void Update()
    {
        Paint();
    }

    private void Paint()
    {
        float elapsed = Time.time - start;
        bool charging = Phase == LiftPhase.Charge;
        float age = charging ? elapsed / SanctumLift.ChargeSeconds : elapsed / 0.54f;
        float alpha = charging
            ? Mathf.SmoothStep(0f, 0.69f, age)
            : Mathf.SmoothStep(0.78f, 0f, elapsed / 0.28f);
        if (flash != null)
        {
            flash.color = new Color(1f, 0.94f, 0.73f, alpha);
        }
        for (int i = 0; i < sparks.Length; i++)
        {
            float lane = Mathf.Sin(i * 8.43f);
            float speed = 0.78f + 0.09f * (i % 6);
            float u = Mathf.Clamp01((charging ? age - 0.028f * i : age) * speed);
            float reach = charging ? 1f - u : u * (2f - u);
            float x = lane * (0.7f + reach * 3.62f);
            float y = 0.08f + u * (6.2f - Mathf.Abs(lane) * 2.3f);
            SpriteRenderer spark = sparks[i];
            spark.transform.localPosition = new Vector3(x, y, -0.33f);
            spark.color = new Color(1f, 0.94f, 0.73f, Mathf.Sin(u * Mathf.PI));
        }
        if (Phase == LiftPhase.Arrival && age > 1.32f)
        {
            gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        if (rider != null && Slab != null)
        {
            Physics2D.IgnoreCollision(rider, Slab, false);
        }
        rider = null;
    }
}

using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal enum TravelPhase
{
    Charge,
    Departure,
    Arrival,
    DoorArrival,
}

internal sealed class TravelEffect : MonoBehaviour
{
    internal static GameObject Create(Transform parent, TravelPhase phase)
    {
        var go = new GameObject(phase.ToString());
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        go.AddComponent<TravelEffect>().phase = phase;
        return go;
    }

    private TravelPhase phase;
    internal Collider2D? Slab;
    private Collider2D? rider;
    private SpriteRenderer? flash;
    private SpriteRenderer? lattice;
    private SpriteRenderer? core;
    private SpriteRenderer? rim;
    private Vector3 rimScale;
    private LiftDust? rear;
    private LiftDust? front;
    private float start;

    private static SpriteRenderer? Lit(SpriteRenderer? sr)
    {
        if (sr != null && Sanctum.ScreenLight != null)
        {
            sr.sharedMaterial = Sanctum.ScreenLight;
        }
        return sr;
    }

    private void Awake()
    {
        Vector3 p = transform.position;
        if (phase is TravelPhase.Arrival or TravelPhase.DoorArrival)
        {
            front = LiftDust.Create(transform, phase, front: true);
            rim = Lit(Glow(transform, p.x, p.y + 0.09f, -0.3f, 9.8f, 1.31f, Color.clear));
            if (rim != null)
            {
                rimScale = rim.transform.localScale;
            }
        }
        if (phase is TravelPhase.Charge or TravelPhase.Arrival)
        {
            rear = LiftDust.Create(transform, phase, front: false);
        }
        if (phase != TravelPhase.DoorArrival)
        {
            // 充能的光留在角色身后。落台闪光只短暂越过角色，余光贴在站台与符纹上。
            lattice = Lit(Put(transform, "weaver_lift", "weaver_lift_glows_0000_1", p.x, p.y + 2.79f,
                0.8f, 0.88f, 0.97f, Color.clear));
            core = Lit(Glow(transform, p.x, p.y + 1.7f, 0.48f, 11.6f, 14.3f, Color.clear));
            if (phase != TravelPhase.Charge)
            {
                flash = Lit(Glow(transform, p.x, p.y + 1.56f, -0.22f, 23f, 19.2f, Color.clear));
            }
        }
    }

    private void OnEnable()
    {
        start = Time.time;
        SanctumAudio.Travel(transform.position, phase);
        switch (phase)
        {
            case TravelPhase.Charge:
                CameraFeedback.Shake(global::GlobalSettings.Camera.TinyShake, this);
                break;
            case TravelPhase.Departure:
                CameraFeedback.Shake(global::GlobalSettings.Camera.SmallShake, this);
                // 只忽略乘客与这一块楼板。原生升降控制器在到站重现前关闭出发效果。
                rider = HeroController.instance.GetComponent<Collider2D>();
                if (Slab != null)
                {
                    Physics2D.IgnoreCollision(rider, Slab, true);
                }
                break;
            case TravelPhase.Arrival:
                CameraFeedback.Shake(global::GlobalSettings.Camera.AverageShakeQuick, this, vibrate: true);
                break;
        }
        Paint(0f);
    }

    private void Update()
    {
        float t = Time.time - start;
        if ((phase == TravelPhase.Arrival && t > 1.3f) || (phase == TravelPhase.DoorArrival && t > 0.52f))
        {
            gameObject.SetActive(false);
            return;
        }
        Paint(t);
    }

    private void Paint(float t)
    {
        float power = phase switch
        {
            TravelPhase.Charge => Mathf.SmoothStep(0f, 0.86f, t / SanctumLift.ChargeSeconds),
            TravelPhase.Departure => Mathf.SmoothStep(1f, 0f, t / 0.2f),
            _ => Mathf.SmoothStep(1f, 0f, (t - 0.04f) / 0.43f),
        };
        if (flash != null)
        {
            float blink = Mathf.SmoothStep(1f, 0f, t / (phase == TravelPhase.Arrival ? 0.16f : 0.13f));
            flash.color = new Color(1f, 0.91f, 0.62f, 0.74f * blink);
        }
        if (core != null)
        {
            core.color = new Color(1f, 0.93f, 0.69f, 0.77f * power);
        }
        if (lattice != null)
        {
            lattice.color = new Color(1f, 0.94f, 0.71f, power);
        }
        if (rim != null)
        {
            float u = Mathf.Clamp01(t / 0.4f);
            float width = u * (2f - u);
            rim.transform.localScale = Vector3.Scale(rimScale, new Vector3(0.36f + width, 1f - u * 0.65f, 1f));
            rim.color = new Color(1f, 0.92f, 0.68f, 1f - width);
        }
        rear?.At(t);
        front?.At(t);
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

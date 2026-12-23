using System;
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
    private SpriteRenderer[] sparks = Array.Empty<SpriteRenderer>();
    private float start;
    private bool waitingForReveal;
    private SpriteRenderer? rim;
    private Vector3 rimScale;

    private void Awake()
    {
        Vector3 p = transform.position;
        float size = phase switch
        {
            TravelPhase.Charge => 10f,
            TravelPhase.DoorArrival => 19f,
            _ => 47f,
        };
        if (phase is TravelPhase.Arrival or TravelPhase.DoorArrival)
        {
            rim = Glow(transform, p.x, p.y + 0.06f, -0.3f, 12f, 1.5f, Color.clear);
            if (rim != null)
            {
                rimScale = rim.transform.localScale;
            }
        }
        flash = Glow(transform, p.x, p.y + 1.26f, -0.21f, size, size * 0.87f, Color.clear);
        if (phase != TravelPhase.Departure && SanctumArt.Get("core_glows", "lantern_glow_000") is Sprite spark)
        {
            sparks = new SpriteRenderer[phase == TravelPhase.Charge ? 21 : 32];
            for (int i = 0; i < sparks.Length; i++)
            {
                var dot = new GameObject("Mote");
                dot.transform.SetParent(transform, false);
                dot.transform.localScale = Vector3.one * (0.14f + 0.033f * (i % 5));
                var sr = dot.AddComponent<SpriteRenderer>();
                sr.sprite = spark;
                sr.color = Color.clear;
                sr.sortingLayerID = Sanctum.RefLayer;
                sr.sortingOrder = Sanctum.RefOrder + 1;
                sparks[i] = sr;
            }
        }
    }

    private void OnEnable()
    {
        start = Time.time;
        if (phase == TravelPhase.DoorArrival)
        {
            waitingForReveal = true;
            return;
        }
        if (phase == TravelPhase.Departure)
        {
            CameraFeedback.Shake(global::GlobalSettings.Camera.SmallShake, this);
            // WeaverLift 关掉重力后才穿板，落地前重新启用。只忽略乘客与这一块楼板的碰撞。
            rider = HeroController.instance.GetComponent<Collider2D>();
            if (Slab != null)
            {
                Physics2D.IgnoreCollision(rider, Slab, true);
            }
        }
        else
        {
            if (phase == TravelPhase.Arrival)
            {
                CameraFeedback.Shake(global::GlobalSettings.Camera.AverageShakeQuick, this, vibrate: true);
            }
            SanctumAudio.PlayGate(transform.position, isLift: true, landing: phase == TravelPhase.Arrival);
        }
        Paint();
    }

    private void Update()
    {
        Paint();
    }

    private void Paint()
    {
        if (waitingForReveal)
        {
            // 门的落地反馈要等黑幕透出目的地，不能延后还权。
            if (GameManager.instance.IsGamePaused() || (LoomUI.Instance != null && LoomUI.Instance.CoverAlpha > 0.64f))
            {
                return;
            }
            waitingForReveal = false;
            start = Time.time;
            CameraFeedback.Shake(global::GlobalSettings.Camera.SmallShake, this);
            SanctumAudio.PlayGate(transform.position, isLift: false, landing: true);
        }
        float elapsed = Time.time - start;
        bool charging = phase == TravelPhase.Charge;
        float age = charging ? elapsed / SanctumLift.ChargeSeconds : elapsed / 0.54f;
        float alpha = charging
            ? Mathf.SmoothStep(0f, 0.69f, age)
            : Mathf.SmoothStep(0.78f, 0f, elapsed / 0.28f);
        if (flash != null)
        {
            flash.color = new Color(1f, 0.94f, 0.73f, alpha);
        }
        if (rim != null)
        {
            float t = Mathf.Clamp01(elapsed / 0.34f);
            float width = 1f - (1f - t) * (1f - t);
            rim.transform.localScale = Vector3.Scale(rimScale, new Vector3(0.25f + width, 1f - t * 0.6f, 1f));
            rim.color = new Color(1f, 0.92f, 0.68f, 0.85f * (1f - width));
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
        if ((phase is TravelPhase.Arrival or TravelPhase.DoorArrival) && age > 1.32f)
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

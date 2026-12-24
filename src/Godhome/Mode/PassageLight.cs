using System.Collections.Generic;
using TeamCherry.NestedFadeGroup;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal sealed class PassageLight : MonoBehaviour
{
    private readonly List<(SpriteRenderer Sprite, float Idle, float Near, float Lit)> lights = new();
    private readonly List<(Transform Panel, Vector3 Closed, float Travel, float Delay)> panels = new();
    private float open;
    private float charge;
    private bool near;
    private bool crossing;
    private bool closing;
    private GameObject? dust;

    internal bool Activated => near || crossing;
    internal bool WindingUp { set => crossing = value; }

    internal void Focus(bool value) => near = value;

    internal void OpenDoor()
    {
        crossing = true;
        closing = false;
        SanctumAudio.Slide(transform.position, opening: true);
    }

    internal void PrepareExit()
    {
        crossing = true;
        closing = false;
        charge = 1f;
        Apply();
    }

    internal void CloseDoor()
    {
        crossing = false;
        closing = true;
        SanctumAudio.Slide(transform.position, opening: false);
    }

    internal void ResetDoor() => crossing = false;

    private void Impact()
    {
        CameraFeedback.Shake(global::GlobalSettings.Camera.TinyShake, this);
        if (dust == null)
        {
            dust = TravelEffect.Create(transform, TravelPhase.DoorArrival);
        }
        dust.SetActive(true);
    }

    internal static PassageLight Install(SilkGate gate)
    {
        var light = gate.gameObject.AddComponent<PassageLight>();
        Vector3 p = gate.transform.position;
        if (gate.IsLift)
        {
            light.Lift(p.x, p.y, gate.Opening, gate.Way == Passage.Ascend);
        }
        else
        {
            light.Door(p.x, p.y, gate.Opening, gate.Way);
        }
        light.Apply();
        return light;
    }

    private void Light(SpriteRenderer? sprite, float rest, float approach, float lit)
    {
        if (sprite != null)
        {
            lights.Add((sprite, rest, approach, lit));
        }
    }

    private void Door(float x, float f, float width, Passage way)
    {
        Transform t = transform;
        Color shine = way switch
        {
            Passage.Atrium => new Color(1f, 0.81f, 0.52f),
            Passage.Hall => new Color(0.69f, 0.93f, 0.95f),
            _ => new Color(0.97f, 0.88f, 0.69f),
        };
        Threshold(t, x, f, width, shine);
        Glow(t, x, f + 4.6f, 2.8f, 14f, 18f, new Color(0.015f, 0.02f, 0.03f));
        Light(Glow(t, x, f + 3.4f, 1.9f, 9.2f, 13.5f, shine), 0.24f, 0.5f, 0.9f);
        Light(Put(t, "core_glows", "light_effect_v02", x, f + 2.74f, 1.7f, 1.5f, 1.37f, shine), 0.09f, 0.32f, 0.69f);
        for (int side = -1; side <= 1; side += 2)
        {
            float sx = x + side * (width / 2f + 0.34f);
            var leaf = PutBottom(t, "weave_gate", "song_gate_0000_2_fg_front", x + side * 1.24f,
                f - 0.29f, 1.25f, 0.58f, 0.99f, Stone, flip: side < 0);
            if (leaf != null)
            {
                panels.Add((leaf.transform, leaf.transform.position, side * 1.19f, side < 0 ? 0.24f : 0.31f));
            }
            PutBottom(t, "weave_gate", "song_gate_0000_2_open", sx, f - 0.25f, 1.04f, 0.53f, 0.91f, Stone, flip: side > 0);
            PutBottom(t, "weave", "Crest_Shrine_walls_extra_0001_1_thin_pillar", sx, f - 0.22f, 0.77f, 0.73f, 0.91f, Stone, flip: side > 0);
            var rune = Put(t, "weaver_rune_gate", "B_shrine_weaver_rune_0001_b2", x + side * 1.43f,
                f + 3.5f, 0.72f, 0.55f, 0.8f, shine, flip: side > 0);
            if (rune != null)
            {
                Light(rune, 0.34f, 0.84f, 1f);
                panels.Add((rune.transform, rune.transform.position, side * 0.83f, side < 0 ? 0f : 0.11f));
            }
        }
        PutBottom(t, "weave", "weaver_lift_deatails_0002_1_harp_arch_cut", x, f + 6.84f, 0.75f, 0.95f, 1f, Stone);
        Put(t, "weave", "weaver_heat_lamp_core_anim0000", x, f + 8.3f, 0.62f, 0.51f, 0f, shine);
        Light(Glow(t, x, f + 8.3f, 0.59f, 3.9f, 4.2f, shine), 0.18f, 0.35f, 0.63f);
    }

    private void Lift(float x, float f, float width, bool up)
    {
        Transform t = transform;
        const string atlas = "weaver_lift";
        for (int side = -1; side <= 1; side += 2)
        {
            bool right = side > 0;
            PutBottom(t, atlas, "weaver_lift_deatails_0002_1_open", x + side * 1.87f, f - 0.96f,
                3.5f, 0.91f, 1.13f, Stone, flip: right);
            PutBottom(t, "weave", "weaver_lift_deatails_0003_1", x + side * 3f,
                f - 0.79f, 1.66f, 0.53f, 0.81f, Stone, flip: right);
            PutBottom(t, "weave", "weaver_lift_deatails_0003_1_short", x + side * 4.46f,
                f - 2.94f, up ? -3.14f : -2.54f, 0.54f, up ? 0.88f : 0.78f,
                new Color(0.009f, 0.012f, 0.023f, 0.87f), flip: right);
            float crack = x + side * 1.99f;
            Put(t, atlas, "weaver_lift_deatails_0001_1", crack, f - 0.68f, 0.2f, 0.68f, 1.04f, Stone, flip: right);
            Light(Put(t, atlas, "weaver_lift_deatails_0001_1glow", crack, f - 0.27f, 0.14f, 0.68f, 1.06f,
                Color.white, flip: right), 0.16f, 0.56f, 1f);
        }
        Put(t, atlas, "weaver_lift_deatails_0000_1", x, f - 0.13f, 0.13f, width / 4.28f, 1f, Color.white);
        Light(Put(t, atlas, "weaver_lift_deatails_0000_1_lit", x, f - 0.14f, 0.11f, width / 4.32f, 1f), 0.45f, 0.8f, 1f);
        Light(Put(t, atlas, "weaver_lift_glows_0002_1", x, f + 0.44f, 0.26f, 1.08f, 1.42f), 0.26f, 0.58f, 1f);
        Light(Glow(t, x, f + 2.7f, 2f, 13f, 15.8f, new Color(0.93f, 0.84f, 0.61f)), 0.21f, 0.4f, 0.81f);
        Light(Put(t, atlas, "weaver_lift_glows_0001_1", x, f + 2.74f, 1.1f, 1.08f), 0.32f, 0.63f, 1f);
        Light(Put(t, atlas, "weaver_lift_glows_0000_1", x, f + 2.79f, 0.83f, 0.88f, 0.97f), 0.54f, 0.77f, 1f);
        Light(Put(t, atlas, "weaver_lift_glows_0001_1_top_arrow", x, f + 7.65f, 0.87f,
            0.92f, 0.92f, rot: up ? 0f : 180f), 0.61f, 0.93f, 1f);
        Light(Glow(t, x, f + 7.65f, 0.92f, 4.6f, 4.6f, Gold(1f)), 0.13f, 0.29f, 0.52f);
        for (int side = -1; side <= 1; side += 2)
        {
            Light(Put(t, atlas, "weaver_lift_glows_0000_1_outer", x + side * 3.15f, f + 3.29f,
                2.86f, 0.67f, 1.02f, Color.white, flip: side > 0), 0.12f, 0.24f, 0.63f);
        }
    }

    internal void Bind(Transform runes, Transform ground, Transform plate)
    {
        foreach (var (sprite, _, _, full) in lights)
        {
            Transform track = sprite.name switch
            {
                "weaver_lift_deatails_0001_1glow" => ground,
                "weaver_lift_deatails_0000_1_lit" or "weaver_lift_glows_0002_1" => plate,
                _ => runes,
            };
            sprite.transform.SetParent(track, true);
            var color = sprite.color;
            color.a = full;
            if (track == runes)
            {
                color = new Color(1f, 0.91f, 0.73f, full);
            }
            sprite.color = color;
            sprite.gameObject.AddComponent<NestedFadeGroupSpriteRenderer>();
        }
        lights.Clear();
        enabled = false;
    }

    private void Update()
    {
        float target = near || crossing ? 1f : 0f;
        float power = crossing ? 1f : 0f;
        if (target == open && power == charge)
        {
            return;
        }
        open = Mathf.MoveTowards(open, target, Time.deltaTime * 5f);
        float old = charge;
        charge = Mathf.MoveTowards(charge, power, Time.deltaTime / (crossing ? 0.34f : 0.28f));
        Apply();
        if ((crossing && old < 0.88f && charge >= 0.88f) || (closing && charge == 0f))
        {
            closing = false;
            Impact();
        }
    }

    private void Apply()
    {
        float u = Mathf.SmoothStep(0f, 1f, open);
        float v = Mathf.SmoothStep(0f, 1f, charge);
        foreach (var (sprite, rest, approach, full) in lights)
        {
            Color color = sprite.color;
            color.a = Mathf.Lerp(Mathf.Lerp(rest, approach, u), full, v);
            sprite.color = color;
        }
        foreach (var (panel, rest, travel, delay) in panels)
        {
            float p = Mathf.Clamp01((charge - delay) / (1f - delay));
            float slide = Mathf.SmoothStep(0f, 1f, p) + 0.08f * Mathf.Sin(Mathf.PI * p) * p;
            panel.position = rest + Vector3.right * (travel * slide);
        }
    }
}

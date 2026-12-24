using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal sealed class StatueLighting : MonoBehaviour
{
    private static readonly Color[] Lit = { new(0.79f, 0.96f, 1f), new(1f, 0.79f, 0.27f), new(1f, 0.29f, 0.26f) };
    private static readonly Color Unlit = new(0.35f, 0.36f, 0.43f, 0.94f);

    private Statue statue = null!;
    private SpriteRenderer figure = null!;
    private SpriteRenderer edge = null!;
    private SpriteRenderer? shaft;
    private SpriteRenderer? shadow;
    private SpriteRenderer?[] lamps = null!;
    private SpriteRenderer[]? rearStand;
    private Color tint;
    private float focus;
    private int litMask;

    internal float Weight { get; private set; }

    internal void Build(Statue owner)
    {
        statue = owner;
        figure = owner.Figure!;
        lamps = new SpriteRenderer?[owner.Marks.Length];
        if (owner.RearSupport != null)
        {
            rearStand = owner.RearSupport.GetComponentsInChildren<SpriteRenderer>(true);
        }
        var site = owner.Site;
        float x = owner.X, deck = owner.Floor + site.Deck;
        float height = site.Top - site.Deck;
        owner.Aura = Glow(transform, x, deck + height * 0.5f, 1.15f, site.Width + 1.2f, height + 3f, Color.clear);
        owner.Light = Pulse(owner.Aura, 6f, 0.82f, phase: x * 0.013f);
        owner.Halo = Glow(transform, x, deck + 0.08f, 1.18f, site.Width * 1.34f, 1.45f, Color.clear);
        float drop = height + 2.48f;
        shaft = Put(transform, "weave", "weaver_shrine_light", x - 0.31f, deck + drop * 0.54f,
            1.08f, site.Width * 0.51f, drop / 4f, Color.clear, rot: 185f);
        shadow = Glow(transform, x, deck, 0.79f, 1f, 1f, Color.clear);
        var back = new GameObject("Stone edge");
        back.transform.SetParent(figure.transform, false);
        edge = Sanctum.Paint(back, null, Color.clear);
    }

    internal void SetMark(int index, bool on)
    {
        SpriteRenderer? mark = statue.Marks[index];
        if (mark == null)
        {
            return;
        }
        Color color = on ? Lit[index] : Unlit;
        mark.color = color;
        int flag = 1 << index;
        litMask = on ? litMask | flag : litMask & ~flag;
        SpriteRenderer? glow = lamps[index];
        if (on && glow == null)
        {
            Vector3 p = mark.bounds.center;
            // 灯芯在原画偏上，图框包含较大的透明边。
            float scale = mark.transform.localScale.x;
            float size = scale * 2.58f;
            glow = Glow(transform, p.x, p.y + 0.34f * scale, 0.68f, size, size, Color.clear);
            lamps[index] = glow;
            if (glow != null)
            {
                glow.transform.SetParent(mark.transform, true);
            }
        }
        if (glow != null)
        {
            color.a = 0.45f;
            glow.color = color;
            glow.enabled = on && mark.enabled;
        }
    }

    internal void Pose(Color stone)
    {
        tint = stone;
        var b = figure.bounds;
        float left = b.min.x, right = b.max.x, fill = 0.5f;
        if (statue.IsStone)
        {
            var shape = StatueCarver.Shape(figure.sprite);
            left = b.min.x + shape.Left * b.size.x;
            right = b.min.x + shape.Right * b.size.x;
            fill = shape.Fill;
        }
        // 受力按实心面积估算，横出的长针不会放大落座的冲击。
        Weight = Mathf.InverseLerp(1.2f, 4.5f, Mathf.Sqrt(b.size.x * b.size.y * fill));
        float depth = Mathf.Lerp(0.035f, 0.078f, Weight);
        edge.sprite = figure.sprite;
        edge.transform.position = figure.transform.position + new Vector3(depth, -depth, 0.03f);
        if (shadow != null)
        {
            float span = statue.Site.Width;
            float width = Mathf.Clamp((right - left) * 1.7f + 1f, 1.6f, span);
            float limit = (span - width) * 0.5f;
            float x = statue.X + Mathf.Clamp((left + right) * 0.5f - statue.X, -limit, limit);
            shadow.transform.localScale = new Vector3(width / 6.25f, (0.44f + Weight * 0.28f) / 5.28f, 1f);
            shadow.transform.position = new Vector3(x, statue.Floor + statue.Site.Deck + 0.13f, 0.79f);
        }
        Opacity(1f);
        Apply();
    }

    internal void Opacity(float alpha)
    {
        var c = figure.color;
        c.a = alpha;
        figure.color = c;
        edge.color = new Color(0.065f, 0.081f, 0.13f, 0.82f * alpha);
        if (shadow != null)
        {
            shadow.color = new Color(0.01f, 0.015f, 0.033f, 0.88f * alpha);
        }
        if (rearStand != null)
        {
            foreach (var part in rearStand)
            {
                Color stone = part.color;
                stone.a = alpha;
                part.color = stone;
            }
        }
    }

    private void LateUpdate()
    {
        for (int i = 0; litMask != 0 && i < lamps.Length; i++)
        {
            if ((litMask & (1 << i)) != 0 && lamps[i] is { } glow && statue.Marks[i] is { } mark && glow.enabled != mark.enabled)
            {
                glow.enabled = mark.enabled;
            }
        }
        float target = statue.Light != null && statue.Light.Focused ? 1f : 0f;
        if (target == focus)
        {
            return;
        }
        focus = Mathf.MoveTowards(focus, target, Time.deltaTime * (target > 0f ? 5.5f : 3.3f));
        Apply();
    }

    private void Apply()
    {
        float u = Mathf.SmoothStep(0f, 1f, focus);
        float alpha = figure.color.a;
        Color c = Color.Lerp(new Color(0.89f, 0.92f, 0.97f), new Color(1f, 1f, 0.97f), u) * tint;
        c.a = alpha;
        figure.color = c;
        Color key = statue.CurrentIsBlack ? new Color(0.84f, 0.71f, 1f) : new Color(1f, 0.95f, 0.81f);
        if (shaft != null)
        {
            key.a = 0.045f + 0.43f * u;
            shaft.color = key;
        }
        if (statue.Halo != null)
        {
            key.a = 0.075f + 0.26f * u;
            statue.Halo.color = key;
        }
    }
}

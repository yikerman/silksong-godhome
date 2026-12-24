using System.Collections;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class StatueDisplay
{
    internal const float LeverWidth = 1.4f;
    private const float LeverScale = 0.85f;
    private static readonly Color Aura = new(0.66f, 0.85f, 1f, 0.08f);
    private static readonly System.Random dust = new();

    internal static void Build(Statue s)
    {
        Transform t = s.transform;
        float x = s.X, floor = s.Floor;
        StatueSite site = s.Site;
        GalleryArchitecture.Plinth(t, s);
        Cradle(t, s.Def.Id, x, floor + site.Deck);
        var fig = new GameObject("Figure");
        fig.transform.SetParent(t, false);
        s.Figure = Sanctum.Paint(fig, null, Color.white);
        s.gameObject.AddComponent<StatueLighting>().Build(s);

        float size = Mathf.Clamp(site.Deck / 1.1f, 0.79f, 1f);
        float pitch = Mathf.Clamp(site.Width * 0.16f, 0.63f, 0.82f);
        for (int i = 0; i < s.Marks.Length; i++)
        {
            float px = x + (i - 1) * pitch;
            float radius = size * (0.44f + 0.035f * i);
            float py = floor + 0.50f * size;
            s.Marks[i] = Put(t, "weave", "weaver_heat_lamp_core_anim0000",
                px, py, 0.67f, radius, tint: Color.gray);
            LoomDetail.Ring(t, px, py + radius * 0.34f, 0.69f, radius * 1.34f, Stone);
        }
        int count = s.Def.Variants.Count;
        if (count > 1)
        {
            s.Lever = PutLever(t, s.LeverX, floor);
            float left = s.LeverX - (count - 1) * 0.25f;
            float y = floor + 3.53f;
            LoomDetail.Tie(t, new Vector2(left, y), new Vector2(2f * s.LeverX - left, y),
                0.69f, 0.085f, 0f, Stone);
            for (int i = 0; i < count; i++)
            {
                float px = left + i * 0.5f;
                LoomDetail.Ring(t, px, y, 0.67f, 0.35f, Stone);
                var pip = Put(t, "core_glows", "white_fader_soft", px, y, 0.65f, 0.085f, 0.148f, Gold(0.3f));
                if (pip != null)
                {
                    s.Pips.Add(pip);
                }
            }
        }
    }

    // 悬空姿势按腹部、武器或翼根各自取承重点。
    private static void Cradle(Transform t, string id, float x, float deck)
    {
        void Rest(float dx, float width, float rise)
        {
            PutBottom(t, "weave", "weaver_heat_lamp_0005_1_plinth", x + dx, deck - 0.28f,
                1.065f, width / 3.36f, (rise + 0.27f) / 2.875f, StoneDim);
            PutBottom(t, "weave", "weaver_heat_lamp_0005_1", x + dx, deck + rise - 0.36f,
                1.055f, width / 3.75f, 0.51f, Stone);
        }
        switch (id)
        {
            case "forebrothers": Rest(0.82f, 0.90f, 2.33f); break;
            case "moorwing": Rest(-0.42f, 1.61f, 1.48f); break;
            case "gurr": Rest(0.12f, 2.94f, 0.91f); break;
            case "second_sentinel": Rest(0.22f, 0.97f, 1.34f); break;
            case "summoned_saviour": Rest(-0.12f, 1.52f, 1.02f); break;
            case "nyleth": Rest(-0.40f, 1.93f, 1.10f); break;
            case "grand_mother_silk": Rest(0.02f, 1.17f, 0.58f); break;
            case "broodmother": Rest(0.26f, 1.31f, 0.48f); break;
            case "phantom": Rest(0.72f, 0.79f, 0.33f); break;
            case "seth": Rest(0.67f, 0.75f, 0.37f); break;
            case "pinstress": Rest(0.32f, 0.73f, 0.34f); break;
            case "craggler":
                Rest(-2.55f, 1.23f, 0.48f);
                Rest(2.55f, 1.23f, 0.48f);
                break;
        }
    }

    // 直立帧的球心在画布中心右方 5.5 px、底边上方 12 px。整套侧倒帧伸入邻座，故改绕球心短摆。
    private static SpriteRenderer? PutLever(Transform t, float x, float floor)
    {
        SpriteRenderer? handle = PutBottom(t, "ant", "ant_lever_animated0000", x, floor - 0.04f, 0.7f,
            LeverScale, tint: new Color(0.84f, 0.83f, 0.88f));
        if (handle != null)
        {
            float px = LeverScale / handle.sprite.pixelsPerUnit;
            var pivot = new GameObject("Lever").transform;
            pivot.SetParent(t, false);
            pivot.position = new Vector3(x + 5.5f * px, floor - 0.04f + 12f * px, 0.7f);
            handle.transform.SetParent(pivot, true);
            LoomDetail.Ring(t, pivot.position.x, pivot.position.y, 0.68f, 0.67f, Stone);
        }
        return handle;
    }

    internal static void Strike(Statue s, GameObject? source, bool right)
    {
        Vector2 point = new(s.LeverX, s.Floor + 2.1f);
        // 长帧补判发生在攻击收回之后，碰撞体可能已经停用。
        if (source != null && source.TryGetComponent<Collider2D>(out var blade) && blade.isActiveAndEnabled)
        {
            Vector2 contact = blade.ClosestPoint(point);
            point.x += Mathf.Clamp(contact.x - point.x, -0.16f, 0.16f);
            point.y = Mathf.Clamp(contact.y, s.Floor + 0.48f, s.Floor + 2.79f);
        }
        CameraFeedback.Shake(global::GlobalSettings.Camera.TinyShake, s, vibrate: true);
        s.StartCoroutine(Glint(s.transform, point, right ? 1f : -1f));
    }

    private static IEnumerator Glint(Transform parent, Vector2 point, float side)
    {
        var flash = new GameObject("Needle spark").transform;
        flash.SetParent(parent, false);
        flash.position = new Vector3(point.x, point.y, -0.14f);
        var ray = Glow(flash, point.x, point.y, -0.14f, 3.8f, 0.32f, Silk(1f), 22f * side);
        var core = Glow(flash, point.x, point.y, -0.13f, 2.13f, 1.86f, Gold(1f));
        var sparks = new SpriteRenderer?[4];
        for (int i = 0; i < sparks.Length; i++)
        {
            float angle = side * (i * 49f - 63f);
            sparks[i] = Glow(flash, point.x, point.y, -0.12f, 0.84f, 0.18f, Gold(1f), angle);
        }
        float start = Time.time;
        for (float age = 0f; age < 0.24f; age = Time.time - start)
        {
            float t = age / 0.24f;
            float tail = 1f - t;
            if (ray != null)
            {
                ray.color = Silk(tail * tail);
            }
            if (core != null)
            {
                core.color = Gold(0.89f * tail * tail);
            }
            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i] is { } spark)
                {
                    float reach = 0.12f + (0.92f + 0.17f * i) * (1f - tail * tail);
                    spark.transform.localPosition = spark.transform.right * (side * reach) + Vector3.down * (0.31f * t * t);
                    spark.color = Gold(Mathf.SmoothStep(0f, 1f, tail * 1.7f));
                }
            }
            yield return null;
        }
        Object.Destroy(flash.gameObject);
    }

    internal static void PlayLever(Statue s, bool towardRight)
    {
        StopLever(s);
        if (s.Lever != null)
        {
            s.LeverAnim = s.StartCoroutine(Swing(s, s.Lever.transform.parent, towardRight ? -12f : 12f));
        }
        SanctumAudio.PlayLever(new Vector3(s.LeverX, s.Floor + 1f, 0f));
    }

    internal static void StopLever(Statue s)
    {
        if (s.LeverAnim != null)
        {
            s.StopCoroutine(s.LeverAnim);
            s.LeverAnim = null;
            s.Lever!.transform.parent.localRotation = Quaternion.identity;
        }
    }

    private static IEnumerator Swing(Statue s, Transform pivot, float angle)
    {
        float start = Time.time;
        for (float t = 0f; t < 0.37f; t = Time.time - start)
        {
            float u = (t - 0.05f) / 0.32f;
            float displacement = u < 0f
                ? 1f - 0.5f * Mathf.Pow(1f - t / 0.05f, 2f)
                : Mathf.Cos(2.4f * Mathf.PI * u) * (1f - u) * (1f - u);
            pivot.localRotation = Quaternion.Euler(0f, 0f, angle * displacement);
            yield return null;
        }
        pivot.localRotation = Quaternion.identity;
        s.LeverAnim = null;
    }

    private static (Sprite? Image, string Id, bool Stone) FindArt(Statue s)
    {
        BossDef current = s.Current, first = s.Def.Variants[0];
        Sprite? image = Sanctum.CarvedStatue(current);
        Sprite? primary = current == first ? image : Sanctum.CarvedStatue(first);
        bool stone = image != null || primary != null;
        if (!stone)
        {
            image = Sanctum.JournalSprite(current);
            primary = current == first ? image : Sanctum.JournalSprite(first);
        }
        // 动作帧缺失时，两种姿态可能共用同一张图鉴画。相同画面始终使用同一个摆放基准。
        string id = image == null || image == primary ? first.Id : current.Id;
        return (image ?? primary, id, stone);
    }

    internal static void Refresh(Statue s)
    {
        BossDef cur = s.Current;
        bool black = s.CurrentIsBlack;
        var (image, id, stone) = FindArt(s);
        s.HasSprite = image != null;
        s.IsStone = stone;
        bool pair = StatueCarver.IsPair(image);
        s.RearSupport?.SetActive(pair);
        SpriteRenderer figure = s.Figure!;
        figure.sprite = image ?? SanctumArt.Get("memory_weaver", "weaver_memory_silhouettes_0001_1");
        if (figure.sprite != null)
        {
            Bounds b = figure.sprite.bounds;
            var (scale, offset, bottom) = StatueSizing.Fit(pair ? id : StatueSizing.Single(id), b.size.x, b.size.y);
            s.FigureBase = s.Floor + bottom;
            figure.transform.localScale = new Vector3(scale, scale, 1f);
            figure.transform.position = new Vector3(s.X + offset - b.center.x * scale, s.FigureBase - b.min.y * scale, 1f);
            if (s.Aura != null)
            {
                s.Aura.transform.position = new Vector3(s.X + offset, s.FigureBase + b.extents.y * scale, 1.15f);
            }
        }
        // 提示跟随整座的最高形态，拉杆换像时不会跳到另一个高度。
        s.Interact!.PromptMarker.position = new Vector3(s.X, s.Floor + Mathf.Max(5.7f, s.Site.Top + 1.42f), 0f);
        Color tint = stone
            ? (black ? new Color(0.72f, 0.62f, 0.93f) : Color.white)
            : black ? new Color(0.62f, 0.5f, 0.75f) : s.HasSprite ? new Color(0.86f, 0.88f, 0.97f) : StoneDim;
        SetColor(s.Aura, black ? new Color(0.74f, 0.68f, 1f, 0.22f) : Aura);
        var lighting = s.GetComponent<StatueLighting>();
        lighting.Pose(tint);

        GodhomePlugin.Instance.Records.Bosses.TryGetValue(cur.Id, out BossRecord? record);
        for (int i = 0; i < s.Marks.Length; i++)
        {
            lighting.SetMark(i, record != null && record.ClearsAt(i) > 0);
        }
        int selected = s.Def.Variants.IndexOf(cur);
        for (int i = 0; i < s.Pips.Count; i++)
        {
            SetColor(s.Pips[i], i == selected ? (black ? new Color(0.8f, 0.5f, 1f) : Gold(0.95f)) : new Color(0.5f, 0.5f, 0.55f, 0.25f));
        }
    }

    internal static void SetMark(Statue s, int index, bool lit) =>
        s.GetComponent<StatueLighting>().SetMark(index, lit);

    private static void SetColor(SpriteRenderer? sr, Color c)
    {
        if (sr == null)
        {
            return;
        }
        sr.color = c;
        sr.GetComponent<SanctumPulse>()?.Rebase();
    }

    /// <summary>
    /// 换像各阶段共用同一时钟，避免低帧率下累积等待。
    /// 石像在底座和地面的后面（z 更远），沉下去时被它们挡住，同时淡出；用游戏时间，暂停时停住。
    /// </summary>
    internal static IEnumerator Swap(Statue s)
    {
        SpriteRenderer? fig = s.Figure;
        if (fig == null)
        {
            s.Refresh();
            s.EndSwap();
            yield break;
        }
        var lighting = s.GetComponent<StatueLighting>();
        Transform ft = fig.transform;
        Vector3 home = ft.position;
        float weight = lighting.Weight;
        float Depth() => Mathf.Clamp(fig.bounds.size.y * 0.70f, 1.4f, 3.75f);
        float sink = Depth();
        float loosen = 0.085f + weight * 0.075f;
        float change = 0.38f + weight * 0.10f;
        float started = Time.time;
        while (Time.time - started < change)
        {
            if (fig == null)
            {
                yield break;
            }
            float t = Time.time - started;
            float down = Mathf.Clamp01((t - loosen) / (change - loosen));
            float shake = Mathf.Sin(t * 81f) * StatueSizing.Shake * (1f - down);
            ft.position = home + new Vector3(shake, -sink * down * down, 0f);
            lighting.Opacity(1f - Mathf.SmoothStep(0f, 1f, down * down));
            yield return null;
        }
        s.Refresh();
        Vector3 home2 = ft.position;
        weight = lighting.Weight;
        sink = Depth();
        float seat = 0.78f + 0.12f * weight;
        Dust(s, weight, false);
        while (Time.time - started < seat)
        {
            if (fig == null)
            {
                yield break;
            }
            float u = (Time.time - started - change) / (seat - change);
            float rise = 1f - (1f - u) * (1f - u);
            ft.position = home2 + Vector3.down * (sink * (1f - rise));
            lighting.Opacity(Mathf.SmoothStep(0f, 1f, rise * 1.35f));
            yield return null;
        }
        ft.position = home2;
        lighting.Opacity(1f);
        SanctumAudio.PlaySeat(new Vector3(s.X, s.FigureBase, 0f), weight);
        CameraFeedback.Shake(weight > 0.54f ? global::GlobalSettings.Camera.SmallShake : global::GlobalSettings.Camera.TinyShake, s);
        Dust(s, weight, true);
        while (Time.time - started < 0.98f)
        {
            float u = (Time.time - started - seat) / (0.98f - seat);
            ft.position = home2 + Vector3.down * ((0.07f + weight * 0.15f) * Mathf.Sin(u * Mathf.PI) * (1f - u));
            yield return null;
        }
        ft.position = home2;
        s.EndSwap();
    }

    /// <summary>底座上扬起一阵灰尘（换像时）。</summary>
    private static void Dust(Statue s, float weight, bool seated)
    {
        Sprite? puff = SanctumArt.Get("core_glows", "white_light");
        if (puff == null)
        {
            return;
        }
        int n = seated ? 5 + Mathf.RoundToInt(8f * weight) : 4;
        float half = s.Site.Width * (seated ? 0.34f : 0.24f);
        static float Range(float low, float high) => Mathf.Lerp(low, high, (float)dust.NextDouble());
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Statue Dust");
            go.transform.SetParent(s.transform, false);
            float side = i % 2 == 0 ? 1f : -1f;
            float dx = side * Range(0.12f, half);
            go.transform.position = new Vector3(s.X + dx, s.FigureBase + Range(0.03f, 0.24f), 0.72f);
            SpriteRenderer sr = Sanctum.Paint(go, puff, new Color(0.80f, 0.82f, 0.88f, 0f));
            float vx = seated ? side * (1.3f + weight) : side * 0.56f;
            float size = Range(0.11f, 0.22f) * (1f + weight * 0.47f);
            go.AddComponent<SanctumDust>().Init(sr, size, Range(0.38f, 0.76f), new Vector2(vx, Range(0.43f, 1.38f)));
        }
    }

}

/// <summary>换像时的一小团灰尘：慢慢飘起、变大、淡出，自己销毁（用游戏时间）。</summary>
internal sealed class SanctumDust : MonoBehaviour
{
    private SpriteRenderer? sr;
    private float size;
    private float life;
    private Vector2 vel;
    private float start;
    private Vector3 origin;

    internal void Init(SpriteRenderer r, float startSize, float seconds, Vector2 velocity)
    {
        sr = r;
        size = startSize;
        life = seconds;
        vel = velocity;
        origin = transform.position;
        start = Time.time;
        transform.localScale = Vector3.one * size;
    }

    private void Update()
    {
        float t = Time.time - start;
        float k = t / life;
        if (k >= 1f || sr == null)
        {
            Destroy(gameObject);
            return;
        }
        transform.position = origin + (Vector3)vel * ((1f - Mathf.Exp(-1.5f * t)) / 1.5f);
        transform.localScale = Vector3.one * size * (1f + 1.2f * k);
        Color c = sr.color;
        c.a = 0.55f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, k * 1.3f)) * (1f - k);
        sr.color = c;
    }
}

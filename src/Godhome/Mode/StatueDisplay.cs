using System.Collections;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

internal static class StatueDisplay
{
    internal const float LeverWidth = 1.4f;
    private const float LeverScale = 0.85f;
    private const float SinkDepth = 3f;

    private static readonly Color StoneTint = new(0.95f, 0.96f, 1f);
    private static readonly Color Aura = new(0.61f, 0.8f, 0.94f, 0.13f);
    private static readonly Color[] Lit = { new(1f, 1f, 0.95f), new(1f, 0.8f, 0.32f), new(1f, 0.3f, 0.24f) };

    internal static void Build(Statue s)
    {
        Transform t = s.transform;
        float x = s.X, floor = s.Floor;
        StatueSite site = s.Site;
        GalleryArchitecture.Plinth(t, s);
        float height = site.Top - site.Deck;
        s.Aura = Glow(t, x, floor + site.Deck + height * 0.5f, 1.15f, site.Width + 2.5f, height + 4f, Aura);
        s.Light = Pulse(s.Aura, 6f, 0.82f, phase: x * 0.013f);
        s.Halo = Glow(t, x, floor + site.Deck, 1.18f, site.Width * 1.32f, 2.2f, Gold(0.14f));
        var fig = new GameObject("Figure");
        fig.transform.SetParent(t, false);
        s.Figure = Sanctum.Paint(fig, null, Color.white);

        float size = Mathf.Clamp(site.Deck / 1.1f, 0.75f, 1f);
        float pitch = Mathf.Clamp(site.Width * 0.15f, 0.56f, 0.75f);
        for (int i = 0; i < s.Marks.Length; i++)
        {
            s.Marks[i] = Put(t, "weave", "weaver_heat_lamp_core_anim0000", x + (i - 1) * pitch,
                floor + 0.60f * size, 0.67f, 0.42f * size, tint: Color.gray);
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
                var pip = Glow(t, px, y, 0.65f, 0.65f, 0.65f, Gold(0.3f));
                if (pip != null)
                {
                    s.Pips.Add(pip);
                }
            }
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
        figure.color = stone
            ? (black ? new Color(0.57f, 0.51f, 0.72f) : StoneTint)
            : black ? new Color(0.62f, 0.5f, 0.75f) : s.HasSprite ? new Color(0.86f, 0.88f, 0.97f) : StoneDim;
        SetColor(s.Aura, black ? new Color(0.76f, 0.73f, 1f, 0.35f) : Aura);
        SetColor(s.Halo, black ? new Color(0.64f, 0.46f, 0.81f, 0.21f) : Gold(0.14f));

        GodhomePlugin.Instance.Records.Bosses.TryGetValue(cur.Id, out BossRecord? record);
        for (int i = 0; i < s.Marks.Length; i++)
        {
            SetColor(s.Marks[i], record != null && record.ClearsAt(i) > 0 ? Lit[i] : new Color(0.35f, 0.36f, 0.43f, 0.94f));
        }
        int selected = s.Def.Variants.IndexOf(cur);
        for (int i = 0; i < s.Pips.Count; i++)
        {
            SetColor(s.Pips[i], i == selected ? (black ? new Color(0.8f, 0.5f, 1f) : Gold(0.95f)) : new Color(0.5f, 0.5f, 0.55f, 0.25f));
        }
    }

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
    /// 换像时，两个阶段共用同一时钟，避免低帧率下累积等待。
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
        Transform ft = fig.transform;
        Vector3 home = ft.position;
        Color c0 = fig.color;
        const float loosen = 0.18f, change = 0.5f, finish = 0.98f;
        float started = Time.time;
        Dust(s, 7);
        while (Time.time - started < change)
        {
            if (fig == null)
            {
                yield break;
            }
            float t = Time.time - started;
            float down = Mathf.Clamp01((t - loosen) / (change - loosen));
            float shake = Mathf.Sin(t * 91f) * StatueSizing.Shake * (1f - down);
            ft.position = home + new Vector3(shake, -SinkDepth * down * down, 0f);
            fig.color = new Color(c0.r, c0.g, c0.b, c0.a * (1f - down * down));
            yield return null;
        }
        s.Refresh();
        Vector3 home2 = ft.position;
        Color c1 = fig.color;
        Dust(s, 9);
        while (Time.time - started < finish)
        {
            if (fig == null)
            {
                yield break;
            }
            float u = (Time.time - started - change) / (finish - change);
            float rise = 1f - (1f - u) * (1f - u);
            ft.position = home2 + Vector3.down * (SinkDepth * (1f - rise));
            fig.color = new Color(c1.r, c1.g, c1.b, c1.a * Mathf.Clamp01(rise * 1.4f));
            yield return null;
        }
        ft.position = home2;
        fig.color = c1;
        CameraFeedback.Shake(global::GlobalSettings.Camera.TinyShake, s);
        Dust(s, 5);
        s.EndSwap();
    }

    /// <summary>底座上扬起一阵灰尘（换像时）。</summary>
    private static void Dust(Statue s, int n)
    {
        Sprite? puff = SanctumArt.Get("core_glows", "white_light");
        if (puff == null)
        {
            return;
        }
        float half = s.Site.Width * 0.37f;
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Statue Dust");
            go.transform.SetParent(s.transform, false);
            go.transform.position = new Vector3(s.X + Random.Range(-half, half), s.FigureBase + Random.Range(-0.1f, 0.3f), 0.7f);
            SpriteRenderer sr = Sanctum.Paint(go, puff, new Color(0.62f, 0.6f, 0.57f, 0f), 1);
            go.AddComponent<SanctumDust>().Init(sr, Random.Range(0.22f, 0.42f), Random.Range(0.8f, 1.3f), new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(0.5f, 1.3f)));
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
    private float t;

    internal void Init(SpriteRenderer r, float startSize, float seconds, Vector2 velocity)
    {
        sr = r;
        size = startSize;
        life = seconds;
        vel = velocity;
        transform.localScale = Vector3.one * size;
    }

    private void Update()
    {
        t += Time.deltaTime;
        float k = t / Mathf.Max(0.01f, life);
        if (k >= 1f || sr == null)
        {
            Destroy(gameObject);
            return;
        }
        transform.position += (Vector3)(vel * Time.deltaTime);
        vel *= 1f - 1.5f * Time.deltaTime;
        transform.localScale = Vector3.one * size * (1f + 1.2f * k);
        Color c = sr.color;
        c.a = 0.55f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, k * 1.3f)) * (1f - k);
        sr.color = c;
    }
}

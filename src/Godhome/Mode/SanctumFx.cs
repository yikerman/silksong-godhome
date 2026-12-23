using UnityEngine;

namespace Godhome;

// [Godhome] 圣所里的小动效：发光呼吸、慢转、浮尘。都只改自己物体上的渲染器，不碰游戏逻辑。

/// <summary>透明度（可选缩放）按正弦呼吸。</summary>
internal sealed class SanctumPulse : MonoBehaviour
{
    internal float Period = 4f;
    internal float MinAlpha = 0.6f;
    internal float MaxAlpha = 1f;
    internal float ScaleAmp;
    internal float Phase;
    private SpriteRenderer? sr;
    private Color baseColor;
    private Vector3 baseScale;
    private float focus;
    internal bool Focused { get; set; }

    private void Start()
    {
        sr = GetComponent<SpriteRenderer>();
        baseColor = sr != null ? sr.color : Color.white;
        baseScale = transform.localScale;
    }

    private void Update()
    {
        float k = 0.5f + 0.5f * Mathf.Sin((Time.time / Mathf.Max(0.1f, Period) + Phase) * Mathf.PI * 2f);
        if (sr != null)
        {
            Color c = baseColor;
            focus = Mathf.MoveTowards(focus, Focused ? 1f : 0f, Time.deltaTime * (Focused ? 5.5f : 3f));
            c.a = baseColor.a * Mathf.Lerp(MinAlpha, MaxAlpha, k) + Mathf.SmoothStep(0f, 0.19f, focus);
            sr.color = c;
        }
        if (ScaleAmp > 0f)
        {
            transform.localScale = baseScale * (1f + ScaleAmp * (k - 0.5f));
        }
    }

    /// <summary>外部改了颜色（雕像换版本）以后重新记底色。</summary>
    internal void Rebase()
    {
        if (sr != null)
        {
            baseColor = sr.color;
        }
    }
}

/// <summary>慢慢转。</summary>
internal sealed class SanctumSpin : MonoBehaviour
{
    internal float DegreesPerSecond = 6f;

    private void Update() => transform.Rotate(0f, 0f, DegreesPerSecond * Time.deltaTime);
}

/// <summary>每个深度分段合批。微粒坐标在各自楼层内，视差由透视镜头产生。</summary>
internal sealed class SanctumMotes : MonoBehaviour
{
    internal Rect Area;
    internal float Z;
    internal Sprite? Sprite;
    internal Color Tint;
    internal int Count;
    internal float MinSize;
    internal float MaxSize;
    internal float Speed;
    internal Material? Material;
    internal int SortingLayer;
    internal int SortingOrder;

    private struct Mote
    {
        internal float X, Z, Sway, Height, Rise, Phase, Rate, Alpha;
        internal float Radius, Tilt;
        internal bool Silk;
    }

    private Mote[] motes = null!;
    private Vector3[] vertices = null!;
    private Color32[] colors = null!;
    private MeshRenderer batch = null!;
    private Mesh mesh = null!;

    internal static void Room(Transform t, float left, float right, float floor, Color light)
    {
        Color mist = Color.Lerp(new Color(0.57f, 0.8f, 1f), light, 0.34f);
        mist.a = 0.43f;
        // 镜头只看得见长廊的一小段。按段剔除，画面外的批次不更新网格。
        int sections = Mathf.CeilToInt((right - left) / 20f);
        float width = (right - left) / sections;
        for (int i = 0; i < sections; i++)
        {
            float x = left + i * width;
            // 越远，透视越会把相邻楼层拉入画面。远景上下都多留空。
            SanctumLayout.Motes(t, new Rect(x, floor + 1.45f, width, 9.35f), 6.4f, mist,
                Mathf.RoundToInt(width * 0.46f), 0.06f, 0.1f, -0.15f);
            SanctumLayout.Motes(t, new Rect(x, floor + 0.65f, width, 11f), 1.65f, SanctumLayout.Gold(0.6f),
                Mathf.RoundToInt(width * 0.73f), 0.066f, 0.124f, 0.29f);
            SanctumLayout.Motes(t, new Rect(x, floor + 1.2f, width, 11.1f), -3.8f, SanctumLayout.Silk(0.21f),
                Mathf.RoundToInt(width * 0.19f), 0.17f, 0.33f, -0.23f);
        }
    }

    private void Start()
    {
        if (Sprite == null || Material == null)
        {
            enabled = false;
            return;
        }
        transform.position = new Vector3(Area.center.x, Area.center.y, Z);
        batch = gameObject.AddComponent<MeshRenderer>();
        batch.sharedMaterial = Material;
        batch.sortingLayerID = SortingLayer;
        batch.sortingOrder = SortingOrder;
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", Sprite.texture);
        batch.SetPropertyBlock(properties);

        mesh = new Mesh { name = "Motes" };
        mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        motes = new Mote[Count];
        vertices = new Vector3[4 * Count];
        colors = new Color32[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[6 * Count];
        // white_fader_soft 是圆形渐变，半亮处的直径约等于四边形的半宽。
        Vector4 rect = UnityEngine.Sprites.DataUtility.GetOuterUV(Sprite);
        var rng = new System.Random((int)(Area.x * 73f + Area.y * 193f + Z * 419f));
        float Vary(float low, float high) => Mathf.Lerp(low, high, (float)rng.NextDouble());
        for (int i = 0; i < Count; i++)
        {
            bool silk = Z > 0f && Z < 5f && rng.Next(6) == 0;
            float x = Area.width * ((i + Vary(0f, 1f)) / Count - 0.5f);
            motes[i] = new Mote
            {
                X = x,
                Z = Vary(-0.42f, 0.42f),
                Height = Vary(0f, 1f),
                Rise = Speed * Vary(0.58f, 1.35f) * (silk ? -1f : 1f) / Area.height,
                Sway = Mathf.Min(Area.width * 0.5f - Mathf.Abs(x), Vary(0.32f, 0.92f) * (Z < 0f ? 1.8f : 1f)),
                Phase = Vary(0f, 2f * Mathf.PI),
                Rate = Vary(0.32f, 0.79f),
                Alpha = Vary(0.62f, 1f),
                Radius = Vary(MinSize, MaxSize),
                Silk = silk,
                Tilt = Vary(-1.35f, 1.35f),
            };

            int v = 4 * i;
            uv[v] = new Vector2(rect.x, rect.y);
            uv[v + 1] = new Vector2(rect.x, rect.w);
            uv[v + 2] = new Vector2(rect.z, rect.w);
            uv[v + 3] = new Vector2(rect.z, rect.y);
            int j = 6 * i;
            triangles[j] = triangles[j + 3] = v;
            triangles[j + 1] = v + 1;
            triangles[j + 2] = triangles[j + 4] = v + 2;
            triangles[j + 5] = v + 3;
        }
        Draw(0f);
        mesh.uv = uv;
        mesh.triangles = triangles;
        // 剔除边界包住整段轨迹，否则画面外暂停的粒子无法重新飘进镜头。
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(Area.width + 1f, Area.height + 1f, 1f));
    }

    private void Update()
    {
        if (batch.isVisible && Time.deltaTime > 0f)
        {
            Draw(Time.deltaTime);
        }
    }

    private void Draw(float dt)
    {
        for (int i = 0; i < Count; i++)
        {
            ref Mote m = ref motes[i];
            m.Phase += m.Rate * dt;
            float drift = Mathf.Sin(m.Phase * 0.61f + m.Tilt);
            m.Height = Mathf.Repeat(m.Height + m.Rise * (1f + 0.32f * drift) * dt, 1f);
            float sway = 0.78f * Mathf.Sin(m.Phase) + 0.22f * drift;
            Vector3 center = new(m.X + m.Sway * sway, (m.Height - 0.5f) * Area.height, m.Z);
            Vector3 right = Vector3.right * m.Radius;
            Vector3 up = Vector3.up * m.Radius;
            if (m.Silk)
            {
                float angle = m.Tilt + 0.93f * sway;
                float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                up = new Vector3(-sin, cos) * (m.Radius * 2.4f);
                right = new Vector3(cos, sin) * (m.Radius * 0.52f);
            }
            int v = 4 * i;
            vertices[v] = center - right - up;
            vertices[v + 1] = center - right + up;
            vertices[v + 2] = center + right + up;
            vertices[v + 3] = center + right - up;

            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(4f * m.Height, 6f * (1f - m.Height)));
            Color c = m.Silk ? SanctumLayout.Silk(Tint.a) : Tint;
            c.a *= m.Alpha * fade * (0.79f + 0.21f * Mathf.Sin(m.Phase * 1.83f));
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = c;
        }
        mesh.SetVertices(vertices, 0, vertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetColors(colors);
    }

    private void OnDestroy() => Destroy(mesh);
}

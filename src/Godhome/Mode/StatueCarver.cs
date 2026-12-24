using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>
/// [Godhome] 把 Boss 的图鉴立绘“雕”成石像。
///
/// 前作的神居雕像（反编译里还留着 BossStatue / BossStatueTrophyPlaque / BossStatueLever 这些类）是每个 Boss 专门画的
/// 石雕精灵；丝之歌没有这套美术，前作的素材又不能用。所以用丝之歌自己的图鉴立绘在运行时雕：
/// - 读像素：图集贴图不可读，先用 GPU 把整页拷进临时 RenderTexture，再只读回这张精灵占的那一块；
///   按精灵自己的网格三角形把像素画出来（不管图集怎么打包、旋转都对）。
/// - 雕刻：颜色压成一种石料；原画的细黑线当刻痕，大块黑色当深色石料；透明度模糊出体积，按左上方的光打出浮雕明暗；
///   边缘压暗、迎光的外缘一道亮边；石头颗粒。
/// - 生成的像素和摆放参数写入本地缓存，回标题时只释放 Unity 贴图、精灵。
/// </summary>
internal static partial class StatueCarver
{
    private const string SpritePrefix = "Statue ";
    private const int NativeLimit = 400;
    private const int MinPixels = 300;
    private const int Pad = 10;

    /// <summary>
    /// 要雕的一张画：贴图上的一块（按网格三角形取，图集怎么打包、旋转都对）。
    /// 可以是图鉴立绘（Sprite），也可以是 tk2d 动作帧（Tk2dArt）。Pair = 雕成一前一后两尊（“双生”的形态）。
    /// </summary>
    internal sealed class Source
    {
        internal readonly string Key;
        internal readonly string Name;
        internal readonly Texture Texture;
        internal readonly Vector2[] Verts;
        internal readonly Vector2[] Uvs;
        internal readonly int[] Tris;
        internal readonly Bounds Bounds;
        internal readonly bool Premultiplied;
        internal string? Pair;
        internal int Pixels;

        internal Source(string key, string name, Texture texture, Vector2[] verts, Vector2[] uvs, int[] tris, Bounds bounds, bool premultiplied = false)
        {
            Key = key;
            Name = name;
            Texture = texture;
            Verts = verts;
            Uvs = uvs;
            Tris = tris;
            Bounds = bounds;
            Premultiplied = premultiplied;
        }

        internal static Source FromSprite(string key, Sprite s)
        {
            ushort[] t = s.triangles;
            var tris = new int[t.Length];
            for (int i = 0; i < t.Length; i++)
            {
                tris[i] = t[i];
            }
            return new Source(key, s.name, s.texture, s.vertices, s.uv, tris, s.bounds);
        }
    }

    // 阴影和落座力度取自最终投影。合像、热缓存和重新雕刻共用这一套测量。
    internal readonly struct Silhouette
    {
        internal readonly float Left, Right, Fill;

        internal Silhouette(StatuePixels image)
        {
            int w = image.Width, h = image.Height;
            byte[] pixels = image.Rgba;
            int left = w, right = -1;
            long mass = 0;
            int foot = Math.Max(4, h / 17);
            for (int y = 0; y < h; y++)
            {
                int row = y * w * 4 + 3;
                for (int x = 0; x < w; x++)
                {
                    int alpha = pixels[row + x * 4];
                    mass += alpha;
                    if (y < foot && alpha >= 128)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }
                }
            }
            Fill = mass / (255f * w * h);
            Left = left <= right ? (float)left / w : 0.25f;
            Right = left <= right ? (right + 1f) / w : 0.75f;
        }
    }

    private static readonly Dictionary<Sprite, Silhouette> shapes = new();

    internal static Silhouette Shape(Sprite sprite) => shapes[sprite];

    private static readonly Dictionary<string, Sprite?> cache = new(StringComparer.Ordinal);
    private static readonly List<Texture2D> made = new();

    /// <summary>这次搭建雕了几尊、失败几尊、几轮、用时（日志、巡视用）。</summary>
    internal static string Note { get; private set; } = "";

    private static int sessOk, sessFailed, sessRounds, sessLoaded;
    private static float sessStart;

    /// <summary>这次搭建用的磁盘缓存目录（StatueDiskCache；定不下来是 null，这次不读不写磁盘，照样现雕）。</summary>
    private static string? diskDirectory;

    /// <summary>正在后台写磁盘的那一张（最多一张：下一张要雕之前等它写完，后台不积压像素）。</summary>
    private static Task? diskWrite;

    /// <summary>
    /// 这份插件 DLL 的标识（模块的 MVID：每次编译出来都不一样，同一个 DLL 永远一样）。磁盘缓存按它分目录。
    /// PR #2 原来按版本号（GodhomePlugin.Version）分：同一个版本号下改了雕刻代码，读到的还是旧石像，要手动删缓存
    /// （审查 PR #2 时指出）。按 DLL 分就不会：玩家装的每个版本各一份，开发时每次编译一份（旧的由 StatueDiskCache 清）。
    /// </summary>
    private static readonly string BuildStamp = typeof(StatueCarver).Module.ModuleVersionId.ToString("N");

    /// <summary>一次搭建开始雕（可能分几轮调 CarveAll）。</summary>
    internal static void BeginSession()
    {
        sessOk = sessFailed = sessRounds = sessLoaded = 0;
        sessStart = Time.realtimeSinceStartup;
        try
        {
            diskDirectory = StatueDiskCache.DirectoryFor(BepInEx.Paths.CachePath,
                GodhomePlugin.Version + "+" + BuildStamp + "/" + Application.buildGUID + "/" + Application.version + "/" + QualitySettings.activeColorSpace);
        }
        catch (Exception e)
        {
            diskDirectory = null;
            StatueDiskCache.Warn(e);
        }
    }

    internal static void EndSession()
    {
        Note = $"石像 / statues carved: {sessOk}，磁盘读取 / disk hits {sessLoaded}，失败 / failed {sessFailed}，{sessRounds} 轮 / round(s)，{Time.realtimeSinceStartup - sessStart:0.00}s，缓存共 / cached {cache.Count}";
        GodhomePlugin.Log.LogInfo($"[Godhome] {Note}");
    }

    internal static int Count => made.Count;

    internal static bool IsPair(Sprite? sprite) =>
        sprite != null && sprite.name.StartsWith(SpritePrefix + "pair:", StringComparison.Ordinal);

    internal static Sprite? Get(string? key) => key != null && cache.TryGetValue(key, out Sprite? s) ? s : null;

    /// <summary>
    /// 从磁盘缓存读回这些键的石像（0.10.8，PR #2：雕一次要几秒，重启游戏以后不用重雕）。读文件、校验在后台线程
    /// （StatueDiskCache.Read，只碰字节），贴图和精灵在主线程建；一批 8 张，一帧里建贴图最多花 4 毫秒。
    /// </summary>
    internal static IEnumerator Restore(string[] keys, Func<bool> alive)
    {
        string? dir = diskDirectory;
        if (keys.Length == 0 || dir == null)
        {
            yield break;
        }
        // 一屋有近五十种形态，分批读回以限制尚未上传到显卡的像素占用。
        const int batchSize = 8;
        for (int i = 0; i < keys.Length && alive(); i += batchSize)
        {
            var batch = new ArraySegment<string>(keys, i, Math.Min(batchSize, keys.Length - i));
            var read = Task.Run(() => StatueDiskCache.Read(dir, batch));
            while (!read.IsCompleted && alive())
            {
                yield return null;
            }
            if (!alive())
            {
                yield break;
            }
            if (read.IsFaulted)
            {
                StatueDiskCache.Warn(read.Exception!.GetBaseException());
                yield break;
            }
            float frameStart = Time.realtimeSinceStartup;
            foreach (var pair in read.Result)
            {
                if (!alive())
                {
                    yield break;
                }
                try
                {
                    if (Get(pair.Key) == null)
                    {
                        cache[pair.Key] = CreateSprite(pair.Key, pair.Value);
                        sessLoaded++;
                    }
                }
                catch (Exception e)
                {
                    StatueDiskCache.Warn(e);
                }
                if (Time.realtimeSinceStartup - frameStart >= 0.004f)
                {
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
        }
    }

    /// <summary>
    /// 把这些画都雕好（已经雕好的跳过）。同一页贴图只拷一次；每雕几尊让一帧。alive 返回 false 就停。
    /// 只缓存雕成的：没雕成的这次由调用方换下一个候选，下次搭建还会再试（Codex 审查 v0.6.3 #3/#4）。
    /// </summary>
    internal static IEnumerator CarveAll(IEnumerable<Source> sources, Func<bool> alive)
    {
        float t0 = Time.realtimeSinceStartup;
        var todo = new List<Source>();
        foreach (Source s in sources)
        {
            if (s != null && s.Texture != null && !cache.ContainsKey(s.Key) && !todo.Any(x => x.Key == s.Key))
            {
                todo.Add(s);
            }
        }
        if (todo.Count == 0)
        {
            yield break;
        }
        // 同一页贴图的放在一起，一页只拷一次。
        todo.Sort((a, b) => a.Texture.GetInstanceID().CompareTo(b.Texture.GetInstanceID()));
        int ok = 0, failed = 0;
        RenderTexture? rt = null;
        Texture? page = null;
        try
        {
            float frameStart = Time.realtimeSinceStartup;
            const float frameBudget = 0.012f;
            foreach (Source src in todo)
            {
                // 慢盘上让协程等上一张写完；主线程继续跑，后台最多持有一张待写的像素。
                while (diskWrite is { IsCompleted: false } && alive())
                {
                    yield return null;
                }
                if (!alive())
                {
                    break;
                }
                Sprite? carved = null;
                RenderTexture? prev = RenderTexture.active;
                try
                {
                    Texture tex = src.Texture;
                    if (page != tex || rt == null)
                    {
                        // 换页：先还旧的并清空引用，新的分配、拷好以后才算数（Codex 审查 v0.6.3 低 #1）。
                        if (rt != null)
                        {
                            RenderTexture.ReleaseTemporary(rt);
                            rt = null;
                            page = null;
                        }
                        RenderTexture next = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                        rt = next;
                        Graphics.Blit(tex, next);
                        page = tex;
                    }
                    carved = Carve(src, rt);
                }
                catch (Exception e)
                {
                    GodhomePlugin.Log.LogWarning($"[Godhome] 雕石像失败 / statue carving failed for {src.Key}: {e.Message}");
                }
                finally
                {
                    RenderTexture.active = prev;
                }
                if (carved != null)
                {
                    cache[src.Key] = carved;
                    ok++;
                }
                else
                {
                    failed++;
                }
                if (Time.realtimeSinceStartup - frameStart >= frameBudget)
                {
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
        }
        finally
        {
            if (rt != null)
            {
                RenderTexture.ReleaseTemporary(rt);
            }
        }
        sessOk += ok;
        sessFailed += failed;
        sessRounds++;
        GodhomePlugin.Log.LogInfo($"[Godhome] 雕石像一轮 / carving round: {ok}，失败 / failed {failed}，{Time.realtimeSinceStartup - t0:0.00}s");
    }

    /// <summary>回标题时销毁雕好的贴图（雕像只在大厅里，那时大厅已经卸载）。回大厅之间留着缓存，不用每次重雕。</summary>
    internal static void ReleaseAll()
    {
        if (cache.Count == 0 && made.Count == 0)
        {
            return;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 石像贴图已销毁 / carved statue textures released ({made.Count})");
        foreach (Sprite? s in cache.Values)
        {
            if (s != null)
            {
                Object.Destroy(s);
            }
        }
        foreach (Texture2D t in made)
        {
            if (t != null)
            {
                Object.Destroy(t);
            }
        }
        cache.Clear();
        shapes.Clear();
        made.Clear();
    }

    // ───────────────────────────── 读像素 ─────────────────────────────

    private static Sprite? Carve(Source src, RenderTexture rt, float zoom = 1f)
    {
        Vector2[] verts = src.Verts;
        Vector2[] uvs = src.Uvs;
        int[] tris = src.Tris;
        if (verts.Length == 0 || tris.Length < 3 || uvs.Length < verts.Length)
        {
            return null;
        }
        int texW = rt.width, texH = rt.height;
        // 精灵在贴图上占的那一块（像素）
        float u0 = 1f, v0 = 1f, u1 = 0f, v1 = 0f;
        foreach (Vector2 uv in uvs)
        {
            u0 = Mathf.Min(u0, uv.x);
            v0 = Mathf.Min(v0, uv.y);
            u1 = Mathf.Max(u1, uv.x);
            v1 = Mathf.Max(v1, uv.y);
        }
        int rx = Mathf.Clamp(Mathf.FloorToInt(u0 * texW) - 1, 0, texW - 1);
        int ry = Mathf.Clamp(Mathf.FloorToInt(v0 * texH) - 1, 0, texH - 1);
        int rw = Mathf.Clamp(Mathf.CeilToInt(u1 * texW) + 1, rx + 1, texW) - rx;
        int rh = Mathf.Clamp(Mathf.CeilToInt(v1 * texH) + 1, ry + 1, texH) - ry;
        RenderTexture.active = rt;
        var region = new Texture2D(rw, rh, TextureFormat.RGBA32, false, false);
        Color32[] px;
        try
        {
            region.ReadPixels(new Rect(rx, ry, rw, rh), 0, 0, false);
            px = region.GetPixels32();
        }
        finally
        {
            Object.Destroy(region);
        }

        // 原图已有的细节保留到 NativeLimit。大像即使原画较小，也按展出的尺寸计算浮雕和亮边。
        // 清晰度按网格自己的包围盒和它在贴图上占的像素估（不受包围盒里透明留白影响；
        // tk2d 的帧可能在图集里转了 90 度，取两边里长的那条比，取样时按三角形自动转回来）（Codex 审查 v0.6.3 低）。
        Bounds b = src.Bounds;
        float bw = Mathf.Max(0.01f, b.size.x), bh = Mathf.Max(0.01f, b.size.y);
        Vector2 vmin = verts[0], vmax = verts[0];
        foreach (Vector2 v in verts)
        {
            vmin = Vector2.Min(vmin, v);
            vmax = Vector2.Max(vmax, v);
        }
        float meshLong = Mathf.Max(0.01f, Mathf.Max(vmax.x - vmin.x, vmax.y - vmin.y));
        float srcPpu = Mathf.Max(Mathf.Max((u1 - u0) * texW, (v1 - v0) * texH) / meshLong, 1f);
        float longSide = Mathf.Max(bw, bh);
        float density = Mathf.Min(srcPpu, NativeLimit / longSide);
        int minimum = Mathf.Max(MinPixels, src.Pixels);
        float ppu = Mathf.Max(density, minimum / longSide) * zoom;
        int w = Mathf.CeilToInt(bw * ppu) + Pad * 2;
        int h = Mathf.CeilToInt(bh * ppu) + Pad * 2;
        var r = new float[w * h];
        var g = new float[w * h];
        var bl = new float[w * h];
        var a = new float[w * h];
        Rasterize(verts, uvs, tris, b.min, ppu, texW, texH, rx, ry, rw, rh, px, w, h, r, g, bl, a, src.Premultiplied);

        if (src.Key == "journal:Song Golem")
        {
            RestoreChorusHands(r, g, bl, a, w, h);
        }
        bool ghost = src.Key == "journal:Clover Dancer";
        // 裁到实心的部分（留 2 像素边）：摆放按包围盒算，这样石像的最低点正好落在底座上，不会悬空。
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (a[i] > 0f && StoneAlpha(r[i], g[i], bl[i], a[i], ghost, out _) >= 24)
                {
                    x0 = Mathf.Min(x0, x);
                    x1 = Mathf.Max(x1, x);
                    y0 = Mathf.Min(y0, y);
                    y1 = Mathf.Max(y1, y);
                }
            }
        }
        if (x1 < 0)
        {
            return null;
        }
        x0 = Mathf.Max(0, x0 - 2);
        y0 = Mathf.Max(0, y0 - 2);
        x1 = Mathf.Min(w - 1, x1 + 2);
        y1 = Mathf.Min(h - 1, y1 + 2);
        int tw = x1 - x0 + 1, th = y1 - y0 + 1;
        int solidLong = Mathf.Max(tw, th);
        if (zoom == 1f && solidLong < minimum * 0.85f)
        {
            return Carve(src, rt, Mathf.Min(4f, minimum / (float)solidLong));
        }
        // 首轮取样可能因透明留边过多而需要重采。尺寸确定后才做浮雕的多轮模糊。
        Color32[] full = Stone(r, g, bl, a, w, h, src.Name.GetHashCode(), y0, th, solidLong, ghost: ghost);
        // 合像从已裁好的单体量起。镜像雕刻时把光向也翻转，使两尊都从左上受光。
        StatuePixels image;
        if (src.Pair is string twin)
        {
            Color32[] mirror = Stone(r, g, bl, a, w, h, src.Name.GetHashCode(), y0, th, solidLong, reflected: true);
            image = PairUp(twin, full, mirror, w, x0, y0, tw, th, ppu);
        }
        else
        {
            var rgba = new byte[tw * th * 4];
            for (int y = 0; y < th; y++)
            {
                MemoryMarshal.AsBytes(full.AsSpan((y + y0) * w + x0, tw)).CopyTo(rgba.AsSpan(y * tw * 4));
            }
            float ox = Pad - b.min.x * ppu - x0, oy = Pad - b.min.y * ppu - y0;
            image = new StatuePixels(tw, th, ox / tw, oy / th, ppu, rgba);
        }
        Sprite sprite = CreateSprite(src.Key, image);
        if (diskDirectory is string dir)
        {
            string key = src.Key;
            diskWrite = Task.Run(() => StatueDiskCache.Write(dir, key, image));
        }
        return sprite;
    }

    /// <summary>
    /// 像素和摆放参数 → 贴图和精灵（现雕的、从磁盘读回的都走这里，两条路出来的石像一样）。
    /// 贴图记进 made，回标题时销毁；建精灵出错时贴图当场销毁，不留下没人管的贴图。
    /// </summary>
    private static Sprite CreateSprite(string key, StatuePixels image)
    {
        var tex = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false, false)
        {
            name = "Godhome Statue " + key,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave,
        };
        try
        {
            tex.LoadRawTextureData(image.Rgba);
            tex.Apply(false, true);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, image.Width, image.Height),
                new Vector2(image.PivotX, image.PivotY), image.Ppu, 0, SpriteMeshType.FullRect);
            sp.name = SpritePrefix + key;
            shapes.Add(sp, new Silhouette(image));
            made.Add(tex);
            return sp;
        }
        catch
        {
            Object.Destroy(tex);
            throw;
        }
    }

    private static StatuePixels PairUp(string id, Color32[] one, Color32[] mirror, int stride,
        int x0, int y0, int width, int height, float ppu)
    {
        var (step, rise) = StatueSizing.PairShift(id, width, height);
        int w = width + step, h = height + rise;
        var rgba = new byte[w * h * 4];
        Span<Color32> pixels = MemoryMarshal.Cast<byte, Color32>(rgba.AsSpan());
        bool faceRight = id == "moss_mother_duo";
        for (int y = 0; y < height; y++)
        {
            int row = (y + y0) * stride + x0;
            for (int x = 0; x < width; x++)
            {
                Color32 c = faceRight ? one[row + x] : mirror[row + width - 1 - x];
                pixels[(y + rise) * w + x] = new Color32((byte)(c.r * 0.76f), (byte)(c.g * 0.78f), (byte)(c.b * 0.82f), c.a);
            }
        }
        for (int y = 0; y < height; y++)
        {
            int row = (y + y0) * stride + x0;
            for (int x = 0; x < width; x++)
            {
                Color32 front = faceRight ? mirror[row + width - 1 - x] : one[row + x];
                if (front.a == 0)
                {
                    continue;
                }
                int k = y * w + x + step;
                Color32 back = pixels[k];
                float a = front.a, b = back.a * (1f - a / 255f);
                float opacity = a + b;
                pixels[k] = new Color32(
                    (byte)((front.r * a + back.r * b) / opacity),
                    (byte)((front.g * a + back.g * b) / opacity),
                    (byte)((front.b * a + back.b * b) / opacity),
                    (byte)opacity);
            }
        }
        return new StatuePixels(w, h, 0.5f, 0f, ppu, rgba);
    }

    /// <summary>按精灵网格的三角形，把图集上的像素（双线性取样）画到输出格子里。</summary>
    private static void Rasterize(Vector2[] verts, Vector2[] uvs, int[] tris, Vector3 min, float ppu,
        int texW, int texH, int rx, int ry, int rw, int rh, Color32[] px, int w, int h,
        float[] r, float[] g, float[] b, float[] a, bool premultiplied)
    {
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
            Vector2 p0 = (verts[i0] - (Vector2)min) * ppu + new Vector2(Pad, Pad);
            Vector2 p1 = (verts[i1] - (Vector2)min) * ppu + new Vector2(Pad, Pad);
            Vector2 p2 = (verts[i2] - (Vector2)min) * ppu + new Vector2(Pad, Pad);
            Vector2 q0 = new(uvs[i0].x * texW - rx, uvs[i0].y * texH - ry);
            Vector2 q1 = new(uvs[i1].x * texW - rx, uvs[i1].y * texH - ry);
            Vector2 q2 = new(uvs[i2].x * texW - rx, uvs[i2].y * texH - ry);
            float area = (p1.x - p0.x) * (p2.y - p0.y) - (p2.x - p0.x) * (p1.y - p0.y);
            if (Mathf.Abs(area) < 1e-6f)
            {
                continue;
            }
            int xMin = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x))));
            int xMax = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x))));
            int yMin = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y))));
            int yMax = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y))));
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    float cx = x + 0.5f, cy = y + 0.5f;
                    float w0 = ((p1.x - cx) * (p2.y - cy) - (p2.x - cx) * (p1.y - cy)) / area;
                    float w1 = ((p2.x - cx) * (p0.y - cy) - (p0.x - cx) * (p2.y - cy)) / area;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f)
                    {
                        continue;
                    }
                    float sx = w0 * q0.x + w1 * q1.x + w2 * q2.x - 0.5f;
                    float sy = w0 * q0.y + w1 * q1.y + w2 * q2.y - 0.5f;
                    Sample(px, rw, rh, sx, sy, premultiplied, out float cr, out float cg, out float cb, out float ca);
                    int k = y * w + x;
                    r[k] = cr;
                    g[k] = cg;
                    b[k] = cb;
                    a[k] = ca;
                }
            }
        }
    }

    private static void Sample(Color32[] px, int rw, int rh, float x, float y, bool premultiplied, out float r, out float g, out float b, out float a)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, rw - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, rh - 1);
        int x1 = Mathf.Min(x0 + 1, rw - 1), y1 = Mathf.Min(y0 + 1, rh - 1);
        float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
        Color32 c00 = px[y0 * rw + x0], c10 = px[y0 * rw + x1], c01 = px[y1 * rw + x0], c11 = px[y1 * rw + x1];
        float w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
        if (premultiplied)
        {
            // 预乘透明度的贴图：颜色已经乘过透明度，按普通权重插值后只除一次透明度（Codex 审查 v0.6.3 #5）。
            float pa = (c00.a * w00 + c10.a * w10 + c01.a * w01 + c11.a * w11) / 255f;
            a = pa;
            if (pa <= 0.002f)
            {
                r = g = b = 0f;
                return;
            }
            r = Mathf.Clamp01((c00.r * w00 + c10.r * w10 + c01.r * w01 + c11.r * w11) / 255f / pa);
            g = Mathf.Clamp01((c00.g * w00 + c10.g * w10 + c01.g * w01 + c11.g * w11) / 255f / pa);
            b = Mathf.Clamp01((c00.b * w00 + c10.b * w10 + c01.b * w01 + c11.b * w11) / 255f / pa);
            return;
        }
        // 按透明度加权（避免透明像素的颜色渗进边缘）
        float a00 = c00.a * w00, a10 = c10.a * w10, a01 = c01.a * w01, a11 = c11.a * w11;
        float sa = a00 + a10 + a01 + a11;
        a = sa / 255f;
        if (sa <= 0f)
        {
            r = g = b = 0f;
            return;
        }
        r = (c00.r * a00 + c10.r * a10 + c01.r * a01 + c11.r * a11) / sa / 255f;
        g = (c00.g * a00 + c10.g * a10 + c01.g * a01 + c11.g * a11) / sa / 255f;
        b = (c00.b * a00 + c10.b * a10 + c01.b * a01 + c11.b * a11) / sa / 255f;
    }

    // ───────────────────────────── 雕刻 ─────────────────────────────

    private static Color32[] Stone(float[] r, float[] g, float[] b, float[] a, int w, int h, int seed,
        int bottom, int height, int longSide, bool reflected = false, bool ghost = false)
    {
        // 同一块石料在不同精度下保持相同的倒角比例。裁切框不随材质变化。
        int n = w * h;
        float unit = longSide / 360f;
        var cover = new float[n];
        var ink = new float[n];
        var luma = new float[n];
        var form = new float[n];
        var veil = ghost ? new float[n] : null;
        for (int i = 0; i < n; i++)
        {
            if (a[i] <= 0f)
            {
                continue;
            }
            float opacity = StoneAlpha(r[i], g[i], b[i], a[i], ghost, out float mist) / 255f;
            // 把原画的运动虚边收进轮廓内。三叶草的舞伴仍透光，局部雕出实边。
            if (veil != null)
            {
                veil[i] = mist;
            }
            float solid = ghost
                ? Smooth(0.08f, 0.36f, opacity) * (1f - 0.10f * mist)
                : Smooth(0.20f, 0.76f, opacity);
            float v = 0.30f * r[i] + 0.59f * g[i] + 0.11f * b[i];
            cover[i] = solid;
            ink[i] = (1f - Smooth(0.08f, 0.32f, v)) * solid;
            luma[i] = v * solid;
            form[i] = solid - 0.45f * ink[i];
        }

        float[] body = Blur(cover, w, h, 29f * unit);
        float[] plane = Blur(form, w, h, 7.5f * unit);
        float[] edge = Blur(cover, w, h, 1.6f * unit);
        float[] lines = Blur(ink, w, h, 3.2f * unit);
        float[] accent = Blur(luma, w, h, 2.1f * unit);
        // 大块暗面仍有体积。细线保留阴刻，避免把眼窝和整片背甲都刻成洞。
        for (int i = 0; i < n; i++)
        {
            float dark = Smooth(0.42f, 0.86f, lines[i]);
            ink[i] *= 1f - 0.76f * dark;
            luma[i] = 0.50f + 0.21f * luma[i] - 0.11f * dark;
            form[i] = 3.8f * body[i] + 1.35f * plane[i] + 0.56f * accent[i] - 0.10f * ink[i];
        }

        float lx = reflected ? 0.48f : -0.48f;
        const float ly = 0.73f, lz = 0.486f;
        var grain = Noise(w, h, new System.Random(seed));
        var pixels = new Color32[n];
        for (int y = 1; y < h - 1; y++)
        {
            float sky = Mathf.Clamp01((float)(y - bottom) / height);
            float bounce = 0.71f + 0.36f * sky;
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                float alpha = cover[i];
                if (alpha <= 0f)
                {
                    continue;
                }
                float nx = (form[i - 1] - form[i + 1]) * (5.3f * unit);
                float ny = (form[i - w] - form[i + w]) * (5.3f * unit);
                float light = Mathf.Clamp01((nx * lx + ny * ly + lz) / Mathf.Sqrt(1f + nx * nx + ny * ny));
                float shade = 0.42f + 0.62f * light + 0.21f * Smooth(0.68f, 0.97f, light);
                float ridge = (edge[i - 1] - edge[i + 1]) * lx + (edge[i - w] - edge[i + w]) * ly;
                float lip = Mathf.Clamp01(ridge * 3.75f * unit);
                float v = luma[i] * shade * bounce * (0.92f + 0.16f * grain[i]);
                v *= (0.74f + 0.26f * edge[i]) * (1f - 0.72f * ink[i]);
                if (veil != null)
                {
                    v = Mathf.Lerp(v, 0.32f + 0.45f * light, 0.62f * veil[i]);
                }
                v = Mathf.Clamp01(v + 0.54f * lip * (1f - v));
                // 深槽取环境冷色。只有朝光的薄棱露出较暖的石面。
                float warm = Smooth(0.54f, 0.96f, v);
                pixels[i] = new Color32(
                    (byte)(v * (223f + 32f * warm)),
                    (byte)(v * (235f + 10f * warm)),
                    (byte)(v * (255f - 27f * warm)),
                    (byte)(alpha * 255f));
            }
        }
        return pixels;
    }

    private static byte StoneAlpha(float r, float g, float b, float a, bool ghost, out float veil)
    {
        float alpha = Smooth(0.1f, 0.55f, a);
        veil = 0f;
        // 三叶草舞伴是原画中的半透明白影。保留透光，在暗窗前也能读出舞步。
        if (ghost)
        {
            float white = Smooth(0.8f, 0.97f, Mathf.Min(r, Mathf.Min(g, b)));
            veil = white * (1f - Smooth(0.62f, 0.9f, a));
            alpha = Mathf.Lerp(alpha, 0.88f * Smooth(0.055f, 0.47f, a), veil);
        }
        return (byte)(alpha * 255f);
    }

    private static float Smooth(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>近似高斯模糊：三次可分离的盒式模糊。</summary>
    private static float[] Blur(float[] src, int w, int h, float sigma)
    {
        if (sigma < 0.5f)
        {
            return (float[])src.Clone();
        }
        int radius = Mathf.Max(1, Mathf.RoundToInt(sigma * 0.9f));
        float[] a = (float[])src.Clone();
        float[] tmp = new float[a.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxH(a, tmp, w, h, radius);
            BoxV(tmp, a, w, h, radius);
        }
        return a;
    }

    private static void BoxH(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (r * 2 + 1);
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = 0f;
            for (int x = -r; x <= r; x++)
            {
                sum += src[row + Mathf.Clamp(x, 0, w - 1)];
            }
            for (int x = 0; x < w; x++)
            {
                dst[row + x] = sum * inv;
                sum += src[row + Mathf.Min(x + r + 1, w - 1)] - src[row + Mathf.Max(x - r, 0)];
            }
        }
    }

    private static void BoxV(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (r * 2 + 1);
        for (int x = 0; x < w; x++)
        {
            float sum = 0f;
            for (int y = -r; y <= r; y++)
            {
                sum += src[Mathf.Clamp(y, 0, h - 1) * w + x];
            }
            for (int y = 0; y < h; y++)
            {
                dst[y * w + x] = sum * inv;
                sum += src[Mathf.Min(y + r + 1, h - 1) * w + x] - src[Mathf.Max(y - r, 0) * w + x];
            }
        }
    }

    /// <summary>三层值噪声（石头颗粒），0..1。</summary>
    private static float[] Noise(int w, int h, System.Random rng)
    {
        var outN = new float[w * h];
        (int Cell, float Amp)[] layers = { (8, 0.5f), (24, 0.3f), (64, 0.2f) };
        foreach ((int cell, float amp) in layers)
        {
            int gw = w / cell + 2, gh = h / cell + 2;
            var grid = new float[gw * gh];
            for (int i = 0; i < grid.Length; i++)
            {
                grid[i] = (float)rng.NextDouble();
            }
            for (int y = 0; y < h; y++)
            {
                float fy = y / (float)cell;
                int y0 = (int)fy;
                float ty = fy - y0;
                ty = ty * ty * (3f - 2f * ty);
                for (int x = 0; x < w; x++)
                {
                    float fx = x / (float)cell;
                    int x0 = (int)fx;
                    float tx = fx - x0;
                    tx = tx * tx * (3f - 2f * tx);
                    float a0 = Mathf.Lerp(grid[y0 * gw + x0], grid[y0 * gw + x0 + 1], tx);
                    float a1 = Mathf.Lerp(grid[(y0 + 1) * gw + x0], grid[(y0 + 1) * gw + x0 + 1], tx);
                    outN[y * w + x] += amp * Mathf.Lerp(a0, a1, ty);
                }
            }
        }
        return outN;
    }
}

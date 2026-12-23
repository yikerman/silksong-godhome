using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace Godhome;

/// <summary>
/// [Godhome] 音量探针（Debug.Probe 里写 volume 或 volume=master，见 Probe）：照游戏的音量滑块（MenuAudioSlider）把声音压到 0，
/// 一路量最终输出，还有声音就说明有东西绕过了音量设置。只改运行中的混音器参数，不碰游戏设置（GameSettings），退出就没了。
/// - volume：音乐、音效两个滑块压到 0（主音量不动）。界面声（UIVolume）、过场声（CinematicVolume）也归音效滑块管。
/// - volume=master：只压主音量。
/// - volume=once：只在开头压一次，之后盯着这几个参数有没有被谁改回去（玩家就是只设一次）。
/// - volume=adjust：平时不压；每进一个场景，照玩家拖滑块那样依次把音效、音乐、主音量单独拉到 0 再拉回来，
///   各量 1 秒最响的一刻。
/// - volume=title：进入圣所，回标题重新读档后复查。
/// 停下（读了别的存档、关了调试）时把参数改回去。
/// 记三样：
/// 1. 压到 0 以后还有输出的时刻（dBFS），连同当时在放、没经过滑块那几个混音器的声源；
/// 2. 在放的声源里没经过滑块的混音器的（每种记一次，带物体、音频、一路输出到哪）；
/// 3. 换场景后内存里（包括还没生成的预制体）声源按输出路径数个数，只列不受滑块管的。
/// </summary>
internal sealed class VolumeProbe : MonoBehaviour
{
    internal string Mode = "";

    private bool MasterOnly => Mode == "master";

    private const float SilentDb = -75f;

    private readonly float[] buf = new float[1024];
    private readonly HashSet<string> reported = new(StringComparer.Ordinal);
    private readonly HashSet<string> leaks = new(StringComparer.Ordinal);
    private AudioMixer? master, music, sound, ui, cinematic;
    private readonly List<(AudioMixer M, string P, float V)> before = new();
    private bool muted, adjusting;
    private string lastValues = "";
    private readonly HashSet<string> adjusted = new(StringComparer.Ordinal);
    private bool logged;
    private float mutedAt = -1f, nextLeak, listAt = -1f;
    private string lastScene = "";
    private int leakFrames;
    private float leakPeak = -200f;

    private static Harmony? harmony;
    private static readonly Dictionary<int, string> lastClip = new();

    private void Awake()
    {
        if (harmony != null)
        {
            return;
        }
        try
        {
            harmony = new Harmony("local.silksong.godhome.probe.volume");
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) }),
                prefix: new HarmonyMethod(typeof(VolumeProbe), nameof(OneShotPrefix)));
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 音量探针：PlayOneShot 的补丁没打上 / volume probe: PlayOneShot patch failed: {e.Message}");
        }
    }

    private static void OneShotPrefix(AudioSource __instance, AudioClip clip)
    {
        if (__instance != null && clip != null)
        {
            lastClip[__instance.GetInstanceID()] = clip.name;
        }
    }

    /// <summary>三个滑块各自挂着的混音器（每个滑块的 masterMixer 不一定是同一个）。</summary>
    private bool FindMixers()
    {
        if (sound != null && music != null && master != null)
        {
            return true;
        }
        UIManager uim = UIManager.instance;
        if (uim == null)
        {
            return false;
        }
        foreach (MenuAudioSlider s in new[] { uim.masterSlider, uim.musicSlider, uim.soundSlider }.Where(x => x != null))
        {
            Traverse t = Traverse.Create(s);
            AudioMixer? m = t.Field("masterMixer").GetValue<AudioMixer>();
            switch (t.Field("audioSetting").GetValue()?.ToString())
            {
                case "MasterVolume":
                    master = m;
                    break;
                case "MusicVolume":
                    music = m;
                    break;
                case "SoundVolume":
                    sound = m;
                    ui = t.Field("uiMixer").GetValue<AudioMixer>();
                    cinematic = t.Field("cinematicMixer").GetValue<AudioMixer>();
                    break;
            }
        }
        if (!logged && sound != null)
        {
            logged = true;
            static string N(AudioMixer? m, string p) => m == null ? "-" : $"{m.name}#{m.GetInstanceID()} {p}={(m.GetFloat(p, out float v) ? v.ToString("0.#") : "没有 / none")}";
            GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 滑块 / volume probe sliders: master {N(master, "MasterVolume")}，music {N(music, "MusicVolume")}，sound {N(sound, "SFXVolume")}，ui {N(ui, "UIVolume")}，cinematic {N(cinematic, "CinematicVolume")}（只压主音量 / master only {MasterOnly}）");
            GodhomePlugin.Log.LogInfo("[Godhome] 音量探针 混音器 / volume probe mixers: " + Probe.MixerGraph());
        }
        return sound != null && music != null && master != null;
    }

    private void Mute()
    {
        void Zero(AudioMixer? m, string p)
        {
            if (m == null)
            {
                return;
            }
            if (!before.Any(x => x.M == m && x.P == p) && m.GetFloat(p, out float v))
            {
                before.Add((m, p, v));
            }
            m.SetFloat(p, -80f);
        }
        if (MasterOnly)
        {
            Zero(master, "MasterVolume");
            return;
        }
        Zero(music, "MusicVolume");
        Zero(sound, "SFXVolume");
        Zero(ui, "UIVolume");
        Zero(cinematic, "CinematicVolume");
    }

    private void Restore()
    {
        foreach ((AudioMixer m, string p, float v) in before)
        {
            if (m != null)
            {
                m.SetFloat(p, v);
            }
        }
        before.Clear();
        muted = false;
    }

    private void OnDisable() => Restore();

    /// <summary>声源一路输出到哪；受不受滑块管（经过任何一个滑块的混音器；只压主音量时只看主混音器）。</summary>
    private string Route(AudioSource a, out bool held)
    {
        held = false;
        AudioMixerGroup? g = a.outputAudioMixerGroup;
        if (g == null)
        {
            return "没有混音组 / no group";
        }
        var path = new List<string>();
        for (int guard = 0; g != null && guard < 16; guard++)
        {
            AudioMixer m = g.audioMixer;
            path.Add($"{g.name}@{m.name}#{m.GetInstanceID()}");
            // 过场音量（CinematicVolume）就在主混音器上，按组名认；别的滑块各有自己的混音器。
            held |= MasterOnly ? m == master : m == music || m == sound || m == ui || (m == cinematic && g.name.IndexOf("Cinematic", StringComparison.OrdinalIgnoreCase) >= 0);
            g = m.outputAudioMixerGroup;
        }
        return string.Join(" → ", path);
    }

    private string Values()
    {
        static string V(AudioMixer? m, string p) => m != null && m.GetFloat(p, out float v) ? v.ToString("0.#") : "-";
        return $"master {V(master, "MasterVolume")} music {V(music, "MusicVolume")} sound {V(sound, "SFXVolume")} ui {V(ui, "UIVolume")} cinematic {V(cinematic, "CinematicVolume")}";
    }

    private float Rms()
    {
        double sum = 0;
        for (int ch = 0; ch < 2; ch++)
        {
            AudioListener.GetOutputData(buf, ch);
            foreach (float x in buf)
            {
                sum += x * x;
            }
        }
        return (float)(20 * Math.Log10(Math.Sqrt(sum / (2 * buf.Length)) + 1e-9));
    }

    private System.Collections.IEnumerator Adjust(string scene)
    {
        adjusting = true;
        yield return new WaitForSecondsRealtime(3f);
        yield return Measure(scene, "现场调 / volume probe adjust");
        adjusting = false;
    }

    private System.Collections.IEnumerator Measure(string scene, string label)
    {
        GameManager gm = GameManager.instance;
        var notes = new List<string>();
        float peak = -200f;
        System.Collections.IEnumerator Loudest()
        {
            yield return new WaitForSecondsRealtime(0.25f);
            peak = -200f;
            float until = Time.unscaledTime + 1f;
            while (Time.unscaledTime < until)
            {
                peak = Mathf.Max(peak, Rms());
                yield return null;
            }
        }
        var soundSet = new[] { (sound, "SFXVolume"), (ui, "UIVolume"), (cinematic, "CinematicVolume") };
        var steps = new List<(string Name, (AudioMixer? M, string P)[] Set)>
        {
            ("平时 / normal", Array.Empty<(AudioMixer?, string)>()),
            ("音效 0 / sound 0", soundSet),
            ("音乐 0 / music 0", new[] { (music, "MusicVolume") }),
            ("音效音乐都 0 / both 0", soundSet.Append((music, "MusicVolume")).ToArray()),
            ("主音量 0 / master 0", new[] { (master, "MasterVolume") }),
        };
        for (int index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            if (gm == null || gm.GetSceneNameString() != scene || gm.IsInSceneTransition)
            {
                notes.Add("换场了 / scene changed");
                break;
            }
            var was = new List<(AudioMixer M, string P, float V)>();
            foreach ((AudioMixer? m, string p) in step.Set)
            {
                if (m != null && m.GetFloat(p, out float v))
                {
                    was.Add((m, p, v));
                    m.SetFloat(p, -80f);
                }
            }
            try
            {
                yield return Loudest();
                notes.Add($"{step.Name} {peak:0.0}");
            }
            finally
            {
                foreach ((AudioMixer m, string p, float v) in was)
                    m.SetFloat(p, v);
            }
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 {label}（{scene}，{ModeController.Instance?.State}，dBFS）：{string.Join("；", notes)}");
    }

    /// <summary>同一个测试音分别接到各个混音组，量出来的响度：FightAudio 把声源换组以后，响度不该变。</summary>
    private System.Collections.IEnumerator Gain()
    {
        GameManager gm = GameManager.instance;
        var clip = AudioClip.Create("godhome probe tone", 48000, 1, 48000, false);
        var data = new float[48000];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = 0.5f * Mathf.Sin(2f * Mathf.PI * 440f * i / 48000f);
        }
        clip.SetData(data, 0);
        var go = new GameObject("Godhome probe tone");
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.spatialBlend = 0f;
        MixerRouting.Refresh(gm);
        var notes = new List<string>();
        var groups = new List<AudioMixerGroup?> { null };
        groups.AddRange(master!.FindMatchingGroups(string.Empty));
        foreach (AudioMixerGroup? g in groups)
        {
            AudioMixerGroup? to = MixerRouting.SliderFor(g) ?? g;
            var db = new float[2];
            for (int k = 0; k < 2; k++)
            {
                src.outputAudioMixerGroup = k == 0 ? g : to;
                src.Play();
                yield return new WaitForSecondsRealtime(0.4f);
                float max = -200f;
                float until = Time.unscaledTime + 0.4f;
                while (Time.unscaledTime < until)
                {
                    max = Mathf.Max(max, Rms());
                    yield return null;
                }
                db[k] = max;
                src.Stop();
            }
            notes.Add($"{(g != null ? g.name + "@" + g.audioMixer.name : "没有混音组 / no group")} {db[0]:0.0} → {(to != null ? to.name + "@" + to.audioMixer.name : "-")} {db[1]:0.0}");
        }
        Destroy(go);
        Destroy(clip);
        GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 换组前后的响度 / volume probe gain before → after rerouting（dBFS）：{string.Join("；", notes)}");
    }

    /// <summary>
    /// volume=title：在圣所量一遍，回标题（存档），再读同一个槽量一遍。游戏回标题时会把自己的管理器和混音器放掉重读（QuitToMenu），
    /// 我们记着的混音器要是没跟着换，第二遍就会漏。自动读档进来以后开始（Debug.AutoLoadSlot），量完按 Debug.QuitAfterSelfTest 退出游戏。
    /// </summary>
    private System.Collections.IEnumerator TitleRoundTrip()
    {
        adjusting = true;
        for (int round = 1; round <= 2; round++)
        {
            float until = Time.unscaledTime + 180f;
            bool Ready()
            {
                GameManager g = GameManager.UnsafeInstance;
                return g != null && Probe.Allowed(g) && g.GetSceneNameString() == Lobby.Scene && !g.IsInSceneTransition
                    && ModeController.Instance?.State == LoomState.Lobby && HeroController.SilentInstance != null && HeroController.SilentInstance.acceptingInput;
            }
            while (!Ready() && Time.unscaledTime < until)
            {
                yield return null;
            }
            if (!Ready())
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 音量探针 回标题 / volume probe title: 第 {round} 遍没进到前厅 / round {round} never reached the atrium");
                break;
            }
            yield return new WaitForSecondsRealtime(4f);
            FindMixers();
            int slot = GameManager.instance.profileID;
            GodhomePlugin.Log.LogInfo($"[Godhome] Volume probe, title round {round} {Probe.MixerGraph()}");
            if (round == 1)
            {
                yield return Gain();
            }
            yield return Measure(Lobby.Scene, $"回标题第 {round} 遍 / volume probe title round {round}");
            if (round == 2)
            {
                break;
            }
            GameManager gm = GameManager.instance;
            gm.StartCoroutine(gm.ReturnToMainMenu(true));
            until = Time.unscaledTime + 120f;
            yield return new WaitForSecondsRealtime(5f);
            while (Time.unscaledTime < until && (GameManager.UnsafeInstance == null || !GameManager.UnsafeInstance.IsMenuScene() || UIManager.instance == null
                || GameManager.UnsafeInstance.GameState != GlobalEnums.GameState.MAIN_MENU))
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(8f);
            if (GameManager.UnsafeInstance == null || !GameManager.UnsafeInstance.IsMenuScene() || !GodhomeConfig.IsSlotEnabled(slot))
            {
                GodhomePlugin.Log.LogWarning("[Godhome] 音量探针 回标题 / volume probe title: 没回到标题 / never got back to the title");
                break;
            }
            GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 回标题 / volume probe title: 再读槽 {slot} / loading slot {slot} again");
            GameManager.UnsafeInstance.LoadGameFromUI(slot);
        }
        if (GodhomeConfig.DebugQuitAfterSelfTest.Value)
        {
            Application.Quit();
        }
    }
    /// <summary>这个场景里谁会从不经过音效滑块的预制体放声音（FSM 动作、组件字段里挂的声源预制体），带音频名。只读。</summary>
    private string Users()
    {
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        AudioSource? Src(object? v)
        {
            v = v is HutongGames.PlayMaker.NamedVariable nv ? nv.RawValue : v;
            return v is AudioSource a ? a : v is GameObject g && g != null && !g.scene.IsValid() ? g.GetComponent<AudioSource>() : null;
        }
        static IEnumerable<string> ClipNames(object? v)
        {
            v = v is HutongGames.PlayMaker.NamedVariable nv ? nv.RawValue : v;
            switch (v)
            {
                case AudioClip c when c != null:
                    yield return c.name;
                    break;
                case AudioEvent e when e.Clip != null:
                    yield return e.Clip.name;
                    break;
                case AudioClip[] cs:
                    foreach (AudioClip c in cs.Where(x => x != null))
                    {
                        yield return c.name;
                    }
                    break;
            }
        }
        void Look(object o, string where)
        {
            var srcs = new List<AudioSource>();
            var clips = new List<string>();
            foreach (System.Reflection.FieldInfo f in o.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                if (!typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && !typeof(HutongGames.PlayMaker.NamedVariable).IsAssignableFrom(f.FieldType)
                    && f.FieldType != typeof(AudioEvent) && f.FieldType != typeof(AudioClip[]))
                {
                    continue;
                }
                object? v = f.GetValue(o);
                AudioSource? a = Src(v);
                if (a != null)
                {
                    srcs.Add(a);
                }
                clips.AddRange(ClipNames(v));
            }
            foreach (AudioSource a in srcs)
            {
                string path = Route(a, out bool held);
                if (held)
                {
                    continue;
                }
                string key = $"{a.name} → {path}";
                if (!found.TryGetValue(key, out HashSet<string> set))
                {
                    found[key] = set = new HashSet<string>(StringComparer.Ordinal);
                }
                set.Add($"{where}[{string.Join("/", clips)}]");
            }
        }
        foreach (MonoBehaviour mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
        {
            if (mb == null || mb.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene())
            {
                continue;
            }
            try
            {
                if (mb is PlayMakerFSM pm)
                {
                    foreach (HutongGames.PlayMaker.FsmState st in pm.FsmStates)
                    {
                        foreach (HutongGames.PlayMaker.FsmStateAction act in st.Actions)
                        {
                            Look(act, $"{mb.name}|{pm.FsmName}|{st.Name}");
                        }
                    }
                }
                else
                {
                    Look(mb, $"{mb.name}|{mb.GetType().Name}");
                }
            }
            catch (Exception)
            {
                // 读不了的跳过，只是列清单。
            }
        }
        return found.Count == 0 ? "没有 / none" : string.Join("；", found.Select(kv => $"{kv.Key}：{kv.Value.Count} 处 / uses {string.Join("，", kv.Value.Take(60))}"));
    }

    private static string Name(AudioSource a)
    {
        var names = new List<string>();
        for (Transform? t = a.transform; t != null && names.Count < 4; t = t.parent)
        {
            names.Insert(0, t.name);
        }
        string clip = lastClip.TryGetValue(a.GetInstanceID(), out string c) ? c : a.clip != null ? a.clip.name : "-";
        return $"{string.Join("/", names)}[{clip}] v{a.volume:0.##}";
    }

    private void LateUpdate()
    {
        GameManager gm = GameManager.UnsafeInstance;
        if (gm == null || !Probe.Allowed(gm) || !FindMixers())
        {
            if (before.Count > 0 && gm != null && !Probe.Allowed(gm))
            {
                Restore();
            }
            return;
        }
        if (Mode == "title")
        {
            if (!adjusting)
            {
                StartCoroutine(TitleRoundTrip());
            }
            return;
        }
        if (Mode == "adjust")
        {
            string now = gm.GetSceneNameString();
            if (!adjusting && gm.IsGameplayScene() && !gm.IsInSceneTransition && ModeController.Instance?.State is LoomState.Lobby or LoomState.Fight && adjusted.Add(now))
            {
                StartCoroutine(Adjust(now));
            }
            return;
        }
        if (Mode != "once" || !muted)
        {
            muted = true;
            Mute();
        }
        string values = Values();
        if (values != lastValues)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 参数 / volume probe values（{gm.GetSceneNameString()}）：{values}");
            lastValues = values;
        }
        if (mutedAt < 0f)
        {
            mutedAt = Time.unscaledTime;
        }
        if (Time.unscaledTime - mutedAt < 0.5f)
        {
            return;
        }
        string scene = gm.GetSceneNameString();
        string at = $"{scene}，{ModeController.Instance?.State}";
        if (scene != lastScene)
        {
            lastScene = scene;
            listAt = Time.unscaledTime + 3f;
        }
        if (listAt > 0f && Time.unscaledTime >= listAt)
        {
            listAt = -1f;
            var loose = Resources.FindObjectsOfTypeAll<AudioSource>().Where(a => a != null)
                .Select(a => (Src: a, Path: Route(a, out bool held), Held: held)).Where(x => !x.Held)
                .GroupBy(x => x.Path).OrderByDescending(g => g.Count())
                .Select(g => $"{g.Key} ×{g.Count()}（预制体 / prefabs {g.Count(x => !x.Src.gameObject.scene.IsValid())}；{string.Join("，", g.Take(6).Select(x => Name(x.Src)))}）").ToList();
            GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 内存里不受滑块管的声源 / volume probe loaded sources outside the sliders（{at}）：{(loose.Count == 0 ? "没有 / none" : string.Join("；", loose))}");
        }
        List<AudioSource>? playing = null;
        var outside = new List<string>();
        foreach (AudioSource a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (a == null || !a.isPlaying)
            {
                continue;
            }
            (playing ??= new List<AudioSource>()).Add(a);
            string path = Route(a, out bool held);
            if (held)
            {
                continue;
            }
            string what = $"{Name(a)} → {path}";
            outside.Add(what);
            if (reported.Add($"{scene}|{what}"))
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 音量探针 不受滑块管的声源在放 / volume probe playing outside the sliders（{at}）：{what}");
            }
        }
        float db = Rms();
        if (db > SilentDb)
        {
            leakFrames++;
            leakPeak = Mathf.Max(leakPeak, db);
            string key = $"{scene}|{string.Join("|", outside.Count > 0 ? outside : playing?.Select(a => Name(a)) ?? Enumerable.Empty<string>())}";
            if (Time.unscaledTime >= nextLeak || leaks.Add(key))
            {
                leaks.Add(key);
                nextLeak = Time.unscaledTime + 2f;
                GodhomePlugin.Log.LogWarning($"[Godhome] 音量探针 漏声 / volume probe LEAK {db:0.0} dBFS（{at}，第 / frame {leakFrames}，最响 / peak {leakPeak:0.0}）："
                    + (outside.Count > 0 ? "不受滑块管 / outside: " + string.Join("；", outside)
                        : "在放的都经过滑块 / all playing sources go through the sliders: " + string.Join("；", (playing ?? new List<AudioSource>()).Take(12).Select(a => $"{Name(a)} → {Route(a, out _)}"))));
            }
        }
    }
}

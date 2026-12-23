using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>
/// [Godhome] 神居战场里绕过音量滑块的声源（0.23.1）。丝之歌自己的战斗场景里，有的声源直接接在主混音器上，原版游戏里也只有主音量管得到：
/// 例如 Coral_29 的 Audio Tension（音乐 Tension Two，Music@Master），音乐拉到 0 照样响，实测最响 -18.7 dBFS。
/// 进战场时（场景刚加载）把它们接到对应滑块的入口：音乐接音乐，界面接界面，别的接音效。实测换组前后同一个声音响度差不到 0.3 dB。
/// 只改战场场景里的、只改直接接在主混音器上的；没有混音组的声源（战斗门之类）实测从没响过，不动（Codex 审查：那里面可能有别的模组的）。
/// </summary>
internal static class FightAudio
{
    internal static void Route(Scene scene)
    {
        try
        {
            GameManager gm = GameManager.UnsafeInstance;
            if (gm == null || !MixerRouting.Refresh(gm))
            {
                return;
            }
            var moved = new List<string>();
            foreach (AudioSource a in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AudioSource>(true)))
            {
                AudioMixerGroup? from = a.outputAudioMixerGroup;
                AudioMixerGroup? to = MixerRouting.SliderFor(from);
                if (to == null)
                {
                    continue;
                }
                a.outputAudioMixerGroup = to;
                moved.Add($"{a.name}（{from!.name}@{from.audioMixer.name} → {to.name}@{to.audioMixer.name}）");
            }
            if (moved.Count > 0)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 场地的声音接到音量滑块 / arena sounds moved under the volume sliders（{scene.name}）：{string.Join("，", moved)}");
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 场地的声音接音量滑块出错 / moving arena sounds under the sliders failed: {e.Message}");
        }
    }
}
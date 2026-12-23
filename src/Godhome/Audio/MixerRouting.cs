using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace Godhome;

/// <summary>从角色音源沿输出链找到本作的主混音器，避免把其他模组的同名组接入游戏滑块。</summary>
internal static class MixerRouting
{
    private static readonly AccessTools.FieldRef<MenuAudioSlider, AudioMixer> SliderMixer =
        AccessTools.FieldRefAccess<MenuAudioSlider, AudioMixer>("masterMixer");
    private static readonly AccessTools.FieldRef<MenuAudioSlider, AudioMixer> SliderUiMixer =
        AccessTools.FieldRefAccess<MenuAudioSlider, AudioMixer>("uiMixer");

    private static AudioMixer? master;
    private static AudioMixerGroup? music, ui, sound;

    internal static bool Refresh(GameManager gm)
    {
        if (gm.actorSnapshotUnpaused == null)
        {
            return false;
        }
        master = gm.actorSnapshotUnpaused.audioMixer;
        while (master.outputAudioMixerGroup != null)
        {
            master = master.outputAudioMixerGroup.audioMixer;
        }

        var mixers = new HashSet<AudioMixer> { master };
        var all = Resources.FindObjectsOfTypeAll<AudioMixer>();
        bool grew;
        do
        {
            grew = false;
            foreach (AudioMixer m in all)
            {
                if (m != null && m.outputAudioMixerGroup != null && mixers.Contains(m.outputAudioMixerGroup.audioMixer))
                {
                    grew |= mixers.Add(m);
                }
            }
        } while (grew);

        AudioMixerGroup? Inlet(AudioMixer? slider, string name)
        {
            if (slider == null || !mixers.Contains(slider))
            {
                slider = mixers.FirstOrDefault(m => m.name == name);
            }
            if (slider == null)
            {
                return null;
            }
            var input = mixers.Select(m => m.outputAudioMixerGroup).FirstOrDefault(g => g != null && g.audioMixer == slider);
            return input != null ? input : slider.FindMatchingGroups("Master").FirstOrDefault(g => g != null && g.name == "Master");
        }

        var settings = gm.ui;
        var effects = settings != null ? settings.soundSlider : null;
        var songs = settings != null ? settings.musicSlider : null;
        music = Inlet(songs != null ? SliderMixer(songs) : null, "Music Options");
        sound = Inlet(effects != null ? SliderMixer(effects) : null, "Sound Options");
        ui = Inlet(effects != null ? SliderUiMixer(effects) : null, "UI");
        return true;
    }

    internal static AudioMixerGroup? SliderFor(AudioMixerGroup? group)
    {
        if (group == null || group.audioMixer != master || group.name.IndexOf("Cinematic", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return null;
        }
        return group.name switch
        {
            "Music" => music,
            "UI" => ui,
            _ => sound,
        };
    }
}

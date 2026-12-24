using System;
using UnityEngine;

namespace Godhome;

// 短促的入门和迎风动作只接管当前播放器。场景切换或死亡若接手了动作，旧的门不再还权。
internal readonly struct PassagePose : IDisposable
{
    private readonly HeroController hero;
    private readonly int version;
    private readonly tk2dSpriteAnimator player;
    private readonly tk2dSpriteAnimationClip? clip;
    private readonly float previous;
    private readonly bool forceWalk;

    internal PassagePose(HeroController hero, string name, float seconds, bool step)
    {
        this.hero = hero;
        player = hero.GetComponent<tk2dSpriteAnimator>();
        clip = player.Library.GetClipByName(name);
        forceWalk = hero.ForceWalkingSound;
        version = -1;
        previous = 0f;
        if (clip == null || !hero.HasAnimationControl)
        {
            return;
        }
        version = hero.StopAnimationControlVersioned();
        hero.ForceWalkingSound = step;
        player.Play(clip);
        previous = player.ClipFps;
        player.ClipFps = clip.frames.Length / seconds;
    }

    public void Dispose()
    {
        if (version < 0 || hero == null || hero.AnimationControlVersion != version)
        {
            return;
        }
        if (player.CurrentClip == clip)
        {
            player.ClipFps = previous;
        }
        hero.ForceWalkingSound = forceWalk;
        hero.StartAnimationControl(version);
    }
}

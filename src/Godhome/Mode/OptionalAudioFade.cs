using HutongGames.PlayMaker.Actions;

namespace Godhome;

/// <summary>音源先于淡出结束时，原版 FadeAudio.DoSetAudioVolume 直接返回，顺序状态永远等不到 Finish。</summary>
internal sealed class OptionalAudioFade : FadeAudio
{
    internal OptionalAudioFade(FadeAudio original)
    {
        gameObject = original.gameObject;
        time = original.time;
        startVolume = original.startVolume;
        endVolume = original.endVolume;
    }

    public override void OnUpdate()
    {
        if (UpdateCache(Fsm.GetOwnerDefaultTarget(gameObject)))
        {
            base.OnUpdate();
        }
        else
        {
            Finish();
        }
    }
}

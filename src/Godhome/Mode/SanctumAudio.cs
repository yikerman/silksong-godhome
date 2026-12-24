using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Godhome;

internal static class SanctumAudio
{
    private const string Weaver = "sfxstatic_assets_areaweaver";
    private const string Bone = "sfxstatic_assets_areabone";

    private static readonly Cue Lever = new(Bone, "Props/bone_switch");
    private static readonly Cue Seat = new(Bone, "Props/bone_boulder_ground_impact");
    private static readonly Cue DoorOpen = new(Weaver, "weaver_auto_slide_gate_open_start_on_flash");
    private static readonly Cue DoorClose = new(Weaver, "weaver_auto_slide_gate_close");
    private static readonly Cue Plate = new(Weaver, "weaver_lift_activate_on_button_2d");
    private static readonly Cue LiftOff = new(Weaver, "weaver_lift_off_2d");
    private static readonly Cue Land = new(Weaver, "weaver_lift_arrive_2d");
    private static readonly Cue Inscribe = new(Weaver, "HornetEnemy/weaver_servitor_rune_flash");
    private static readonly Cue[] All = { Lever, Seat, DoorOpen, DoorClose, Plate, LiftOff, Land, Inscribe };

    internal static AudioClip? LeverClip => Lever.Clip;
    internal static bool Holding => All.Any(c => c.Held);
    internal static bool Loaded => All.All(c => c.Clip != null);
    internal static string Note { get; private set; } = "";
    internal static int LeverPlays { get; private set; }

    private sealed class Cue
    {
        private readonly string group;
        private readonly string path;
        private AsyncOperationHandle<AudioClip> handle;

        internal Cue(string group, string name)
        {
            this.group = group;
            path = "Assets/Audio/SFX/" + name + ".wav";
        }

        internal bool Held => handle.IsValid();
        internal bool Pending => Held && !handle.IsDone;
        internal AudioClip? Clip => Held && handle.IsDone && handle.Status == AsyncOperationStatus.Succeeded ? handle.Result : null;

        internal void Load()
        {
            if (!Held)
            {
                handle = GameAssetBundle.Borrow<AudioClip>(group, path);
            }
        }

        internal void Release()
        {
            GameAssetBundle.SafeRelease(handle);
            handle = default;
        }

        internal bool Play(Vector3 at, float volume, float pitch = 1f, float variation = 0.05f)
        {
            if (Clip is not { } clip)
            {
                return false;
            }
            try
            {
                var sound = new AudioEvent { Clip = clip, PitchMin = pitch - variation, PitchMax = pitch + variation, Volume = volume };
                return sound.SpawnAndPlayOneShot(at) != null;
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] {path}: {e.Message}");
                return false;
            }
        }
    }

    // 音效随圣所场景持有。搭建协程可被替换，只有场景卸载才能释放这些引用。
    internal static IEnumerator Load(Func<bool> alive)
    {
        foreach (Cue cue in All)
        {
            cue.Load();
        }
        float until = Time.realtimeSinceStartup + 30f;
        while (alive() && Time.realtimeSinceStartup < until && All.Any(c => c.Pending))
        {
            yield return null;
        }
        if (alive())
        {
            Note = $"Sanctum SFX {All.Count(c => c.Clip != null)}/{All.Length} · {string.Join(", ", All.Select(c => c.Clip?.name ?? "—"))}";
            GodhomePlugin.Log.LogInfo($"[Godhome] {Note}");
        }
    }

    internal static bool PlayLever(Vector3 pos)
    {
        if (!Lever.Play(pos, 1f))
        {
            return false;
        }
        LeverPlays++;
        return true;
    }

    internal static void PlaySeat(Vector3 at, float weight) =>
        Seat.Play(at, Mathf.Lerp(0.20f, 0.44f, weight), Mathf.Lerp(1.14f, 0.88f, weight));

    internal static void PlayMark(Vector3 at) => Inscribe.Play(at, 0.35f);

    internal static void Slide(Vector3 at, bool opening) =>
        (opening ? DoorOpen : DoorClose).Play(at, opening ? 0.46f : 0.30f, variation: 0.02f);

    internal static void Travel(Vector3 at, TravelPhase phase)
    {
        switch (phase)
        {
            case TravelPhase.Charge: Plate.Play(at, 0.33f); break;
            case TravelPhase.Departure: LiftOff.Play(at, 0.59f); break;
            case TravelPhase.Arrival: Land.Play(at, 0.61f); break;
        }
    }

    internal static void ReleaseAll(string why)
    {
        if (!Holding)
        {
            return;
        }
        foreach (Cue cue in All)
        {
            cue.Release();
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] Sanctum SFX released ({why})");
    }
}

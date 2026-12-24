using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Godhome.SanctumLayout;

namespace Godhome;

// 只保存本次读档内尚未呈现的变化。灯的最终状态永远来自战绩，动画不参与判胜或存档。
internal sealed class VictoryMarks
{
    private (BossDef Boss, int Tier, bool First)? statue;
    private (PantheonDef Door, Binding Earned, bool Crown)? door;
    private readonly HashSet<string> unlocking = new();

    internal void Reset()
    {
        Leave();
        unlocking.Clear();
        SanctumBoard.ResetFocus();
    }

    internal void Leave()
    {
        statue = null;
        door = null;
    }

    internal void Single(BossDef boss, int tier, bool first)
    {
        statue = (boss, tier, first);
        SanctumBoard.MarkUpdated(boss.Id);
    }

    internal void Pantheon(PantheonDef def, Binding earned, bool crown, bool first)
    {
        door = (def, earned, crown);
        if (first)
        {
            foreach (var next in PantheonCatalog.All)
            {
                if (next.Requires.Contains(def.Id) && ModeController.PantheonUnlocked(next))
                {
                    unlocking.Add(next.Id);
                }
            }
        }
    }

    internal void Dress(Transform art)
    {
        CocoonThreads.Dress(art, GodhomePlugin.Instance.Records);
        foreach (var d in Sanctum.Doors)
        {
            if (d.Cage != null && !d.Locked && unlocking.Contains(d.Def.Id))
            {
                d.Cage.gameObject.SetActive(true);
                d.StartCoroutine(Approach(d));
            }
        }
        if (statue is { } change)
        {
            statue = null;
            var s = Sanctum.Statues.FirstOrDefault(a => a.Current == change.Boss);
            if (s != null && s.Marks[change.Tier] != null)
            {
                s.StartCoroutine(Kindle(s, change.Boss, change.Tier, change.First));
            }
        }
    }

    internal void AfterResult(PantheonDef def)
    {
        if (door is not { } change || change.Door != def)
        {
            return;
        }
        door = null;
        if (Sanctum.FindDoor(def.Id) is { } d)
        {
            d.StartCoroutine(Impress(d, change.Earned, change.Crown));
        }
    }

    private static bool InHall => ModeController.Instance?.State == LoomState.Lobby;
    private static bool Free => InHall && !Sanctum.InteractionBlocked && !GameManager.instance.IsGamePaused();

    // 先结束黑幕，再把丝光收到对应档位里。途中可立刻敲杆或开战，不替换后来选中的像。
    private static IEnumerator Kindle(Statue s, BossDef boss, int tier, bool first)
    {
        var lamp = s.Marks[tier]!;
        Color tone = lamp.color;
        if (first)
        {
            StatueDisplay.SetMark(s, tier, false);
        }
        try
        {
            while (InHall && LoomUI.Instance?.CoverAlpha > 0.2f)
            {
                yield return null;
            }
            if (!Free || s.Current != boss || s.Swapping)
            {
                yield break;
            }
            if (first)
            {
                Vector3 start = lamp.bounds.center + new Vector3(0f, Mathf.Min(4.2f, s.Site.Top * 0.74f));
                float begin = Time.time;
                var bead = Spark(s.transform, start, tone, 1.4f);
                try
                {
                    while (Time.time - begin < 0.31f)
                    {
                        if (!Free || s.Current != boss || s.Swapping)
                        {
                            yield break;
                        }
                        float t = (Time.time - begin) / 0.31f;
                        if (bead != null)
                        {
                            Vector3 p = Vector3.Lerp(start, lamp.bounds.center, t * t);
                            p.x += Mathf.Sin(t * Mathf.PI) * 0.42f;
                            bead.transform.position = p - Vector3.forward * 0.06f;
                            bead.color = Color.Lerp(Color.clear, tone, t * 3f);
                        }
                        yield return null;
                    }
                }
                finally
                {
                    if (bead != null) Object.Destroy(bead.gameObject);
                }
            }
        }
        finally
        {
            if (first && s != null && s.Current == boss && !s.Swapping)
            {
                StatueDisplay.SetMark(s, tier, true);
            }
        }
        if (first)
        {
            SanctumAudio.PlayMark(lamp.bounds.center);
        }
        s.StartCoroutine(Bloom(lamp, tone, first ? 3.8f : 2.5f, s));
    }

    private static IEnumerator Impress(PantheonDoor d, Binding earned, bool crown)
    {
        // 结算期间只遮住刚得到的徽章。玩家提前再次挑战时，也要一次性还原整组。
        for (int i = 0; i < d.Marks.Length; i++)
        {
            if ((earned & PantheonMenu.Order[i]) != 0)
            {
                AtriumLayout.SetMark(d, i, false, false);
            }
        }
        try
        {
            while (InHall && LoomUI.Instance != null && LoomUI.Instance.ResultBusy)
            {
                yield return null;
            }
            if (!Free) yield break;
            var record = GodhomePlugin.Instance.Records.Pantheons[d.Def.Id];
            if (crown || earned != Binding.None)
            {
                SanctumAudio.PlayMark(d.transform.position);
            }
            for (int i = 0; i < d.Marks.Length; i++)
            {
                if ((earned & PantheonMenu.Order[i]) == 0 || d.Marks[i] == null)
                {
                    continue;
                }
                AtriumLayout.SetMark(d, i, true, record.AllBindings);
                d.StartCoroutine(Bloom(d.Marks[i]!, Gold(1f), 4.7f));
                yield return new WaitForSeconds(0.095f);
                if (!Free) yield break;
            }
            if (d.Emblem != null)
            {
                d.StartCoroutine(Bloom(d.Emblem, d.Light, crown ? 7.4f : 4.2f));
            }
        }
        finally
        {
            if (d != null && InHall)
            {
                d.Refresh();
            }
        }
    }

    private IEnumerator Approach(PantheonDoor d)
    {
        while (InHall)
        {
            HeroController hero = HeroController.SilentInstance;
            if (Free && hero != null && LoomUI.Instance?.CoverAlpha < 0.1f
                && Mathf.Abs(hero.transform.position.x - d.X) < 10.5f
                && Mathf.Abs(hero.transform.position.y - d.Floor - 1.5f) < 6f)
            {
                if (unlocking.Remove(d.Def.Id))
                {
                    yield return SummitSeal.Open(d);
                }
                yield break;
            }
            yield return null;
        }
    }

    internal static SpriteRenderer? Spark(Transform parent, Vector3 center, Color tint, float size)
    {
        var light = Glow(parent, center.x, center.y, center.z - 0.06f, size, size, tint);
        if (light != null && Sanctum.ScreenLight != null)
        {
            light.sharedMaterial = Sanctum.ScreenLight;
        }
        return light;
    }

    internal static IEnumerator Bloom(SpriteRenderer mark, Color tone, float size, Statue? owner = null)
    {
        Vector3 p = mark.bounds.center;
        var halo = Spark(mark.transform, p, tone, size);
        var ray = Glow(mark.transform, p.x, p.y, p.z - 0.07f, size * 1.5f, 0.36f, tone);
        if (ray == null || halo == null)
        {
            if (halo != null) Object.Destroy(halo.gameObject);
            if (ray != null) Object.Destroy(ray.gameObject);
            yield break;
        }
        Vector3 width = ray.transform.localScale;
        try
        {
            float start = Time.time;
            while (Time.time - start < 0.73f && Free && !(owner != null && owner.Swapping))
            {
                float t = (Time.time - start) / 0.73f;
                float decay = 1f - t;
                ray.transform.localScale = Vector3.Scale(width, new Vector3(1f - decay * decay, decay, 1f));
                ray.color = Color.Lerp(Color.clear, Color.white, decay * decay);
                halo.color = Color.Lerp(Color.clear, tone, 1f - Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
        }
        finally
        {
            if (halo != null) Object.Destroy(halo.gameObject);
            if (ray != null) Object.Destroy(ray.gameObject);
        }
    }
}

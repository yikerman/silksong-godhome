using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using HutongGames.PlayMaker;
using UnityEngine;

namespace Godhome;

/// <summary>
/// 调试：切磋战中途出范围（0.13.1）。玩家报“连战里掉下平台吃了一次刺，上来就变成交谈要重新打”：加蒙德每回 Idle、
/// 急停转身都查一次人在不在 Spar Unalert Range 里，不在就取消切磋（回满血、走回原位、变回邀请切磋的对话 NPC），
/// 神居里把这两处跳转改成了“在范围里”的去向（bosses.json 加蒙德的 arena.patch）。
/// 只对 SparRangeBosses 跑，在万神殿自检里开战以后、开打之前：
/// 1. 出范围站着：把人放到范围外最近的一块地上，等加蒙德查过一次范围、查的时候人确实不在范围里，再多看一会儿；
/// 2. 掉进刺坑：关掉调试无敌，把人放到范围里离她最近的刺坑正上方，掉下去吃刺、走原版的危险复活（玩家报的那种）。
/// 两步都要：加蒙德没进过 Citadel Unalart Idle / Cit WalkTo / Cit NPC，邀请切磋的对话 NPC 没打开，血没涨回去，还在这一场战斗里；
/// 第二步还要真的走了危险复活、复活后人在范围里。
/// 查范围的两个状态和取消切磋的状态最前面临时插一个计数动作（记进状态的次数、那一刻人在不在范围里），查完拿掉；
/// 危险复活点先记下、查完还原。之后照常打（加蒙德要是变回了 NPC 就打不赢，这一场失败）。
/// </summary>
internal sealed partial class DebugTools
{
    private static readonly HashSet<string> SparRangeBosses = new() { "garmond_zaza" };

    /// <summary>原版取消切磋走的状态（Check Spar Unalert 的 UNALERT → 这几个 → 对话 NPC）。</summary>
    private const string SparCancelStates = "Citadel Unalart Idle|Cit WalkTo|Cit NPC";

    /// <summary>还没真打起来的状态（冲进来、对话、开场吼叫）。</summary>
    private const string SparIntroStates = "Dormant|Citadel Charge|Citadel Skid|Citadel P|Cit WalkTo|Cit NPC|Setup 1|Setup 2|Enemy Roar|Music|Roar End 2|Player Regain Control";

    /// <summary>临时插在状态最前面：进这个状态一次记一次，顺带记那一刻人在不在范围里。</summary>
    private sealed class SparProbe : FsmStateAction
    {
        private readonly AlertRange range;

        internal int Count;

        internal int Outside;

        internal SparProbe(AlertRange range) => this.range = range;

        public override void OnEnter()
        {
            Count++;
            if (range == null || !range.IsHeroInRange())
            {
                Outside++;
            }
            Finish();
        }
    }

    private IEnumerator SparRangeCheck(ModeController mc, BossDef b, List<string> scenes, string shot, Row row)
    {
        const string Out = "切磋时站到范围外 / standing outside the spar range";
        const string Spikes = "切磋时掉进刺坑 / falling into the spikes mid-spar";
        WakeDef? wake = b.Arena.Wake;
        PlayMakerFSM? pm = wake != null ? SceneTools.FindFsm(wake.Path, wake.Fsm, scenes) : null;
        HealthManager? hm = pm != null ? pm.GetComponent<HealthManager>() : null;
        AlertRange? range = pm != null ? pm.FsmVariables.FindFsmObject("Spar Unalert Range")?.Value as AlertRange : null;
        Collider2D? rangeCol = range != null ? range.GetComponent<Collider2D>() : null;
        FsmState? check1 = pm != null ? pm.Fsm.GetState("Check Spar Unalert") : null;
        FsmState? check2 = pm != null ? pm.Fsm.GetState("Check Spar Unalert 2") : null;
        FsmState? cancel = pm != null ? pm.Fsm.GetState("Citadel Unalart Idle") : null;
        Transform? npc = pm != null ? pm.transform.Find("Citadel Library NPC") : null;
        FsmBool? heroBattle = pm != null ? pm.FsmVariables.FindFsmBool("Hero Battle") : null;
        HeroController hero = HeroController.instance;
        if (pm == null || hm == null || range == null || rangeCol == null || check1 == null || check2 == null || cancel == null
            || npc == null || heroBattle == null || hero == null)
        {
            Check(Out, false, "没找到要用的东西 / missing: "
                + $"FSM {(pm != null ? "ok" : "-")}，血量 / hp {(hm != null ? "ok" : "-")}，范围 / range {(rangeCol != null ? "ok" : "-")}，"
                + $"状态 / states {(check1 != null && check2 != null && cancel != null ? "ok" : "-")}，对话 NPC / npc {(npc != null ? "ok" : "-")}");
            yield break;
        }

        // 等开场演出走完、真打起来，也等进场检查的窗口过去（故意吃的刺不算进场伤害）。
        yield return WaitFor(() => mc.State != LoomState.Fight || !Allowed()
            || (heroBattle.Value && !SceneTools.InState(pm, SparIntroStates) && hero.acceptingInput && !ArrivalWatch.Watching), 25f);
        if (mc.State != LoomState.Fight || !Allowed() || !heroBattle.Value || SceneTools.InState(pm, SparIntroStates))
        {
            Check(Out, false, $"没等到开打 / the spar never got going（{pm.ActiveStateName}，Hero Battle {heroBattle.Value}，state {mc.State}）");
            yield break;
        }

        // 先打掉一截血，回满血（取消切磋时 AddHP healToMax）才看得出来。
        KillBoss(mc, verbose: false, out _, out bool dealt, fraction: 0.25f, onlyOnScreen: false);
        yield return Frames(2);

        PlayerData pd = PlayerData.instance;
        Vector3 hzAt = pd.hazardRespawnLocation;
        HazardRespawnMarker.FacingDirection hzFace = pd.hazardRespawnFacing;
        Vector3 home = hero.transform.position;
        Bounds rb = rangeCol.bounds;
        string rangeText = $"范围 / range x {rb.min.x:0.0}..{rb.max.x:0.0} y {rb.min.y:0.0}..{rb.max.y:0.0}";
        var p1 = new SparProbe(range);
        var p2 = new SparProbe(range);
        var pc = new SparProbe(range);
        check1.Actions = check1.Actions.Prepend(p1).ToArray();
        check2.Actions = check2.Actions.Prepend(p2).ToArray();
        cancel.Actions = cancel.Actions.Prepend(pc).ToArray();

        var seen = new HashSet<string>();
        bool npcOn = false, left = false;
        int hp0 = hm.hp, hpMax = hp0, cancelBase = 0, checksBase = 0, outsideBase = 0;
        void Restart()
        {
            seen.Clear();
            npcOn = false;
            left = false;
            hp0 = hm.hp;
            hpMax = hp0;
            cancelBase = pc.Count;
            checksBase = p1.Count + p2.Count;
            outsideBase = p1.Outside + p2.Outside;
        }
        void Sample()
        {
            if (SceneTools.InState(pm, SparCancelStates))
            {
                seen.Add(pm.ActiveStateName);
            }
            npcOn |= npc.gameObject.activeInHierarchy;
            left |= mc.State != LoomState.Fight;
            hpMax = Math.Max(hpMax, hm.hp);
        }
        bool Clean() => pc.Count == cancelBase && seen.Count == 0 && !npcOn && !left && hpMax <= hp0;
        string Garmond() =>
            $"加蒙德查范围 / range checks {p1.Count + p2.Count - checksBase} 次，人在范围外时 / with the hero outside {p1.Outside + p2.Outside - outsideBase} 次；"
            + $"取消切磋 / cancel state entered {pc.Count - cancelBase} 次，走过 / visited {(seen.Count > 0 ? string.Join(",", seen) : "-")}，"
            + $"对话 NPC 打开过 / npc shown {npcOn}，血 / boss hp {hp0}→{hm.hp}（最高 / max {hpMax}{(dealt ? "" : "，开头那一击没打进去 / the opening hit missed")}），"
            + $"加蒙德现在 / now {pm.ActiveStateName}，状态 / state {mc.State}";

        try
        {
            // 1. 出范围站着。
            Restart();
            if (!FindOutsideSpot(rb, home, out Vector2 spot))
            {
                Check(Out, false, $"范围外左右各 20 格内找不到能站的地面 / no ground to stand on outside the range; {rangeText}");
            }
            else
            {
                Sanctum.StandAt(hero, spot.x, spot.y);
                float t = 0f, firstOutside = -1f;
                while (t < 8f && Allowed())
                {
                    Sample();
                    if (firstOutside < 0f && p1.Outside + p2.Outside > outsideBase)
                    {
                        firstOutside = t;
                    }
                    // 原版查到人不在范围里当帧就进 Citadel Unalart Idle，多看 1 秒足够。
                    if (firstOutside >= 0f && t - firstOutside >= 1f)
                    {
                        break;
                    }
                    yield return null;
                    t += IsPaused() ? 0f : Time.unscaledDeltaTime;
                }
                Sample();
                yield return Shots.Capture(shot + "-1c-spar-outside.jpg", row.Shots);
                bool tested = p1.Outside + p2.Outside > outsideBase;
                Check(Out, tested && Clean(),
                    $"站在 / stood at ({spot.x:0.0}, {spot.y:0.0})，{rangeText}；{Garmond()}"
                    + (tested ? "" : "；人在范围外时加蒙德一次也没查，没测到 / never checked while the hero was outside, not tested"));
            }
            MoveHero(hero, home);
            pd.hazardRespawnLocation = hzAt;
            pd.hazardRespawnFacing = hzFace;
            yield return Wait(1f);

            // 2. 掉进刺坑（玩家报的那种）。
            Restart();
            if (!FindSpikeDrop(rb, home, hero, out Vector2 drop, out string spike))
            {
                Check(Spikes, false, $"范围里找不到能掉进去的刺坑 / no spike pit to drop into inside the range; {rangeText}");
                yield break;
            }
            if (pd.health <= 2)
            {
                hero.AddHealth(3 - pd.health);
            }
            AllowHeroDamage = true;
            yield return WaitFor(() => !InvincibleActive && hero.CanTakeDamage(), 8f);
            if (InvincibleActive || !hero.CanTakeDamage() || mc.State != LoomState.Fight || !Allowed())
            {
                Check(Spikes, false, $"没能挨打，没有测 / could not take damage (invincible={InvincibleActive}, can={hero.CanTakeDamage()}, state={mc.State})");
                yield break;
            }
            Restart();
            int heroHp = pd.health;
            MoveHero(hero, drop);
            bool sawHazard = false;
            int hazardFrames = 0, hazardOutside = 0;
            float t2 = 0f, back = -1f;
            while (t2 < 14f && Allowed())
            {
                Sample();
                bool hz = hero.cState.hazardDeath || hero.cState.hazardRespawning;
                sawHazard |= hz;
                if (hz)
                {
                    hazardFrames++;
                    if (!range.IsHeroInRange())
                    {
                        hazardOutside++;
                    }
                }
                if (back < 0f && sawHazard && !hz && hero.acceptingInput && !hero.controlReqlinquished && hero.cState.onGround)
                {
                    back = t2;
                }
                // 复活后再看 1.5 秒：加蒙德回 Idle 查范围要一点时间。
                if (back >= 0f && t2 - back >= 1.5f)
                {
                    break;
                }
                yield return null;
                t2 += IsPaused() ? 0f : Time.unscaledDeltaTime;
            }
            AllowHeroDamage = false;
            Sample();
            Vector2 at = hero.transform.position;
            bool inRange = range.IsHeroInRange();
            Check(Spikes, sawHazard && back >= 0f && inRange && Clean(),
                $"刺 / spikes {spike}，从 / dropped from ({drop.x:0.0}, {drop.y:0.0})；走了危险复活 / hazard respawn {sawHazard}"
                + $"（{hazardFrames} 帧，其中算作不在范围里 / counted as outside {hazardOutside} 帧），血 / hero hp {heroHp}→{pd.health}；"
                + $"复活到 / back at ({at.x:0.0}, {at.y:0.0})，在范围里 / in range {inRange}；{Garmond()}");
            yield return Shots.Capture(shot + "-1d-spar-spikes.jpg", row.Shots);
        }
        finally
        {
            AllowHeroDamage = false;
            check1.Actions = check1.Actions.Where(a => a != p1).ToArray();
            check2.Actions = check2.Actions.Where(a => a != p2).ToArray();
            cancel.Actions = cancel.Actions.Where(a => a != pc).ToArray();
            pd.hazardRespawnLocation = hzAt;
            pd.hazardRespawnFacing = hzFace;
        }
    }

    /// <summary>范围外最近的一块能站的地（左右轮流往外找，每 0.5 格往下找地面；站的地方不能有伤害，头顶要有空间）。返回地面上的点。</summary>
    private static bool FindOutsideSpot(Bounds rb, Vector3 home, out Vector2 spot)
    {
        const int terrain = 1 << 8;
        for (int k = 1; k <= 40; k++)
        {
            foreach (int side in new[] { 1, -1 })
            {
                float x = side > 0 ? rb.max.x + 0.5f * k : rb.min.x - 0.5f * k;
                var top = new Vector2(x, home.y + 6f);
                if (Physics2D.OverlapPoint(top, terrain) != null)
                {
                    continue;
                }
                RaycastHit2D g = Physics2D.Raycast(top, Vector2.down, 30f, terrain);
                if (!g || Physics2D.OverlapPoint(g.point + Vector2.up * 1.6f, terrain) != null)
                {
                    continue;
                }
                bool hurts = Physics2D.OverlapPointAll(g.point + Vector2.up * 0.8f).Concat(Physics2D.OverlapPointAll(g.point + Vector2.up * 0.1f))
                    .Any(c => c != null && c.GetComponent<DamageHero>() is DamageHero d && d.enabled && d.damageDealt > 0);
                if (hurts)
                {
                    continue;
                }
                spot = g.point;
                return true;
            }
        }
        spot = default;
        return false;
    }

    private static bool FindSpikeDrop(Bounds rb, Vector3 home, HeroController hero, out Vector2 drop, out string spike)
    {
        const int terrain = 1 << 8;
        Bounds body = hero.GetComponent<Collider2D>().bounds;
        Vector2 offset = body.center - hero.transform.position;
        float halfWidth = body.extents.x + Physics2D.defaultContactOffset;
        for (int k = 0; k <= 80; k++)
        {
            foreach (int side in k == 0 ? new[] { 1 } : new[] { 1, -1 })
            {
                float x = home.x + side * 0.5f * k;
                if (x <= rb.min.x + 1f || x >= rb.max.x - 1f)
                {
                    continue;
                }
                var top = new Vector2(x, home.y + 3f);
                if (Physics2D.OverlapPoint(top, terrain) != null)
                {
                    continue;
                }
                foreach (RaycastHit2D h in Physics2D.RaycastAll(top, Vector2.down, 30f).OrderBy(r => r.distance))
                {
                    Collider2D c = h.collider;
                    if (c == null || !c.enabled)
                    {
                        continue;
                    }
                    if (c.isTrigger && c.GetComponent<DamageHero>() is DamageHero d && d.enabled
                        && d.hazardType is HazardType.SPIKES or HazardType.COAL_SPIKES)
                    {
                        // 中心射线能穿过的缝隙，角色的脚仍可能搭在平台边缘。
                        Vector2 center = top + offset;
                        var low = new Vector2(center.x - halfWidth, h.point.y);
                        var high = new Vector2(center.x + halfWidth, center.y + body.extents.y);
                        if (Physics2D.OverlapAreaAll(low, high, terrain).Any(col => !col.isTrigger))
                        {
                            break;
                        }
                        drop = top;
                        spike = SceneTools.PathOf(c.transform);
                        return true;
                    }
                    if (!c.isTrigger && c.gameObject.layer == 8)
                    {
                        break;
                    }
                }
            }
        }
        drop = default;
        spike = "";
        return false;
    }

    private static void MoveHero(HeroController hero, Vector2 to)
    {
        Transform t = hero.transform;
        t.position = new Vector3(to.x, to.y, t.position.z);
        if (hero.Body != null)
        {
            hero.Body.linearVelocity = Vector2.zero;
        }
        Physics2D.SyncTransforms();
        GameCameras cams = GameCameras.SilentInstance;
        if (cams != null && cams.cameraController != null)
        {
            cams.cameraController.PositionToHero(false);
        }
    }
}

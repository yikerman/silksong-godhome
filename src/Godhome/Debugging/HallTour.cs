using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using GlobalEnums;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Godhome;

/// <summary>
/// [Godhome] 调试：圣所和忆像长廊巡视（配置 Debug.HallTour）。自动读档进大厅后：
/// 1. 记下圣所、长廊、雕像、图鉴立绘、借来的图集；在圣所里走几个点截图；
/// 2. 用丝门传送到长廊，下层截图（右端没有台阶缺口）；丝线升降到上层截图；降回下层；
/// 3. 扳一次拉杆（只预览不记存档，看完换回原版本）截图；
/// 4. 核对回程门：每尊雕像、每扇万神殿的门前各一个门型 TransitionPoint，名字、位置对；
/// 5. 在第一尊雕像前打开挑战面板截图，选重织开战；进场后核对 BossLevel，并打自己 1 点伤害核对“伤害翻倍”（应该少 2 血）；
///    放弃回来，核对英雄是从这尊雕像的回程门（door_dreamReturn → bossReturnEntryGate）进来的、站在雕像前。
/// 结果写进日志和 BepInEx\Godhome\halltour-*.md，截图在 shots\hall-*。不替玩家打 Boss。
/// </summary>
internal static class HallTour
{
    internal static bool Running { get; private set; }

    internal static IEnumerator Run(DebugTools host)
    {
        Running = true;
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string dir = Path.Combine(Paths.BepInExRootPath, "Godhome", "shots", "hall-" + stamp);
        Directory.CreateDirectory(dir);
        var lines = new List<string> { $"# 圣所巡视 / sanctum tour {stamp}", "", $"- 版本 / version: {GodhomePlugin.Version}" };
        int fails = 0;
        // 必测步骤全部跑完才算通过（Codex 审查 v0.6.0 #16）。
        bool completed = false;
        // 巡视固定在开始时的存档槽和数据对象上；有副作用的操作前都核对（Codex 审查 v0.6.0 #6）。
        GameManager gm0 = GameManager.instance;
        int slot = gm0 != null ? gm0.profileID : -1;
        PlayerData? pd0 = PlayerData.instance;
        bool Same() => GameManager.instance != null && GameManager.instance.profileID == slot && ReferenceEquals(PlayerData.instance, pd0)
            && GodhomeConfig.DebugMode.Value && GodhomeConfig.IsSlotEnabled(slot) && ModeController.Instance != null;
        void Log(string s)
        {
            lines.Add("- " + s);
            GodhomePlugin.Log.LogInfo("[Godhome] 巡视 / tour: " + s);
        }
        void Check(bool ok, string what)
        {
            if (!ok)
            {
                fails++;
            }
            Log((ok ? "✓ " : "✗ ") + what);
        }
        ModeController? mc = ModeController.Instance;
        int k = 0;
        HeroController hero = HeroController.instance;
        CameraController? cc = GameCameras.instance != null ? GameCameras.instance.cameraController : null;

        string Where()
        {
            Vector3 p = hero.transform.position;
            string zones = cc == null || cc.lockZoneList == null ? "-" : string.Join(",", cc.lockZoneList.Where(z => z != null).Select(z => z.name));
            return $"大黄蜂 / hero ({p.x:0.0}, {p.y:0.0})，镜头 / cam ({(cc != null ? cc.transform.position.x : 0f):0.0}, {(cc != null ? cc.transform.position.y : 0f):0.0}) locks=[{zones}]";
        }
        IEnumerator Shot(string name, bool ui = false)
        {
            Log($"{name}: {Where()}");
            // 看画面用：主镜头单独画一张 1440×810（屏幕是竖屏、很小也一样）；要看界面（面板）的才截屏。
            string file = Path.Combine(dir, $"{++k:00}-{name}.jpg");
            yield return ui ? Shots.CaptureWithUi(file) : Shots.CaptureWorld(file);
        }
        IEnumerator Stand(float x, float floor, string name, bool shot = true)
        {
            Sanctum.StandAt(hero, x, floor);
            yield return new WaitForSecondsRealtime(1.2f);
            float dy = hero.transform.position.y - floor;
            Check(Mathf.Abs(hero.transform.position.x - x) < 1.5f && dy > -0.3f && dy < 2.5f, $"{name} 站稳 / standing (离地 / above floor {dy:0.00})");
            if (shot)
            {
                yield return Shot(name);
            }
        }
        IEnumerator Travel(string gateName, Vector2 expect, string name)
        {
            SilkGate? gate = UnityEngine.Object.FindObjectsByType<SilkGate>(FindObjectsSortMode.None).FirstOrDefault(g => g != null && g.name == gateName);
            if (gate == null)
            {
                Check(false, $"找不到丝门 / gate not found: {gateName}");
                yield break;
            }
            Vector3 gp = gate.transform.position;
            float side = gate.Way == Passage.Descend ? 1f : -1f;
            Sanctum.StandAt(hero, gp.x + side * 2f, gp.y);
            float until = Time.unscaledTime + 4f;
            do
            {
                yield return null;
            } while (Same() && Time.unscaledTime < until && (!InteractManager.IsPromptVisible || CameraController.IsPositioningCamera));
            if (!Same() || gate == null || !InteractManager.IsPromptVisible)
            {
                Check(false, $"没有交互提示 / no prompt: {gateName}");
                yield break;
            }
            yield return Puppet.PressUp();
            until = Time.unscaledTime + 9f;
            bool moved = false;
            do
            {
                yield return null;
                moved |= Sanctum.Busy;
            } while (Same() && Time.unscaledTime < until && (!moved || Sanctum.Busy || LoomUI.Instance?.CoverAlpha > 0.01f));
            if (!Same() || gate == null || hero == null)
            {
                yield break;
            }
            Vector3 p = hero.transform.position;
            float feet = hero.GetComponent<Collider2D>().bounds.min.y;
            Check(moved && Mathf.Abs(p.x - expect.x) < 0.5f && Mathf.Abs(feet - expect.y) < 0.15f
                && !Sanctum.Busy && !hero.controlReqlinquished && hero.acceptingInput && hero.GetComponent<MeshRenderer>().enabled
                && hero.HasAnimationControl && !hero.ForceWalkingSound && hero.Body.gravityScale > 0f
                && cc != null && Mathf.Abs(cc.transform.position.y - expect.y - Sanctum.CamAbove) < 0.5f,
                $"{gateName} → ({p.x:0.0}, {feet:0.0})，预期 / expected ({expect.x:0.0}, {expect.y:0.0})，{Where()}");
            yield return Shot(name);
        }

        try
        {
            if (mc == null || mc.State != LoomState.Lobby)
            {
                Log($"不在大厅，不巡视 / not in the lobby (state={mc?.State})");
                yield break;
            }
            Puppet.GamepadInUse = true;
            // 坐在长椅上先起身：等能操作。
            float until = Time.unscaledTime + 15f;
            while (Time.unscaledTime < until && (PlayerData.instance.atBench || !hero.acceptingInput))
            {
                if (PlayerData.instance.atBench)
                {
                    PlayMakerFSM? bench = UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None)
                        .FirstOrDefault(f => f != null && f.FsmName == "Bench Control");
                    // 长椅 FSM 的 Resting 状态等 GET UP（跳跃或攻击键发的，Weave_07 场景数据）。
                    bench?.SendEvent("GET UP");
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Log($"起身 / standing: atBench={PlayerData.instance.atBench} acceptingInput={hero.acceptingInput}");
            // 等画面搭好、黑幕揭开。
            until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until && (!Sanctum.Built || (LoomUI.Instance != null && LoomUI.Instance.CoverAlpha > 0.02f)))
            {
                yield return null;
            }
            Check(Sanctum.Built && Sanctum.BuildOk, "圣所画面搭好 / sanctum built: " + (Sanctum.Built ? Sanctum.Note : "-"));
            Log(SanctumArt.Note);
            Log(Tk2dArt.Note);
            Check(!Tk2dArt.Holding, "动作帧包雕完已还 / tk2d bundles released after carving");
            int stones = Sanctum.Statues.Count(s => s.IsStone);
            Check(stones == Sanctum.Statues.Count(s => s.HasSprite), $"石像 / stone statues: {stones}/{Sanctum.Statues.Count}（{StatueCarver.Note}）");
            // 长椅：直接读当前大厅的长椅本体和子物体（包括 Lit），都是没有青苔的织者长椅。
            string benchNow = Sanctum.BenchSprite;
            int cleanBench = benchNow.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Count(e => e.EndsWith("=weaver_bench", StringComparison.Ordinal));
            Check(cleanBench >= 2 && benchNow.IndexOf("moss", StringComparison.OrdinalIgnoreCase) < 0, $"长椅换成没有青苔的织者长椅（本体和 Lit）/ bench and Lit without moss: {benchNow}");
            // 音效和图集同时借（不挡黑幕）：最多再等 10 秒。
            until = Time.unscaledTime + 10f;
            while (Time.unscaledTime < until && !SanctumAudio.Loaded && SanctumAudio.Holding)
            {
                yield return null;
            }
            Check(SanctumAudio.LeverClip != null, $"拉杆原版音效借到了 / lever sound loaded: {SanctumAudio.Note}");
            Check(SanctumAudio.Loaded, $"机关和奖记音效 / passage and award sounds: {SanctumAudio.Note}");
            var gates = UnityEngine.Object.FindObjectsByType<SilkGate>(FindObjectsSortMode.None);
            Check(gates.Length == 17, $"升降台和丝门 / lifts and gates: {gates.Length}");
            foreach (SilkGate g in gates)
            {
                var box = g.GetComponent<BoxCollider2D>();
                Check(box.isTrigger && Mathf.Abs(box.bounds.min.y - g.transform.position.y) < 0.02f && box.size.x >= 4f
                    && (!g.IsLift || g.Driver != null && g.OtherEnd?.OtherEnd == g),
                    $"门槛与升降 / threshold and lift: {g.name} {box.size}");
                var landing = g.OtherEnd;
                float stride = g.IsLift ? 0f : g.FaceRight ? Sanctum.LandingOffset : -Sanctum.LandingOffset;
                Check(landing != null && landing != g && landing.IsLift == g.IsLift
                    && Vector2.Distance((Vector2)landing.transform.position + Vector2.right * stride, g.Target) < 0.01f,
                    $"目的地与落点 / destination and landing: {g.name} → {landing?.name}");
            }
            Log("界面结构 / UI dump: " + UiDump.Write(Path.Combine(dir, "ui-dump.txt")));
            if (!Sanctum.Built || Sanctum.Statues.Count == 0)
            {
                yield break;
            }
            // 验收用实际显示的边界。换过所有形态后检查并集，避免只验证默认姿势。
            var displays = new Dictionary<Statue, Bounds>();
            void Measure(Statue s)
            {
                SpriteRenderer figure = s.Figure!;
                Bounds b = figure.bounds;
                Vector3 marker = s.Interact!.PromptMarker.position;
                Vector3 scale = figure.transform.lossyScale;
                bool pair = s.Current.StatueArt.Any(a => a.StartsWith("pair:", StringComparison.OrdinalIgnoreCase));
                bool fits = s.IsStone && b.size.x > 0f && b.size.y > 0f && Mathf.Abs(scale.x - scale.y) < 0.001f
                    && Mathf.Abs(b.min.y - s.FigureBase) < 0.01f && b.min.y >= s.Floor
                    && Mathf.Abs(marker.x - s.X) < 0.01f && marker.y > b.max.y + 1f
                    && marker.y < s.Floor + Sanctum.UpperRise - Sanctum.SlabThick
                    && StatueCarver.IsPair(figure.sprite) == pair && (s.RearSupport != null && s.RearSupport.activeSelf) == pair;
                Check(fits, $"展位 / display {s.Current.Id} {b.size.x:F2}×{b.size.y:F2}, base {b.min.y - s.Floor:F2}, prompt gap {marker.y - b.max.y:F2}");
                if (displays.TryGetValue(s, out Bounds other))
                {
                    b.Encapsulate(other);
                }
                displays[s] = b;
            }
            foreach (Statue s in Sanctum.Statues)
            {
                Measure(s);
                lines.Add($"  - {s.Def.Id}: {string.Join(" / ", s.Def.Variants.Select(v => v.Id + (s.Def.IsBlack(v) ? "(黑线)" : "")))} 立绘 / art={(s.HasSprite ? (s.Figure != null && s.Figure.sprite != null ? s.Figure.sprite.name : "?") : "无 / none")} x={s.X:0.0} {(s.Upper ? "上 / upper" : "下 / lower")}");
            }
            // 全部图鉴条目（给缺立绘的雕像补 journal 名用）。
            var journal = new StringBuilder();
            foreach (EnemyJournalRecord r in EnemyJournalManager.GetAllEnemies())
            {
                if (r != null)
                {
                    journal.AppendLine($"{r.name}\t{r.DisplayName.ToString(false)}\t{(r.EnemySprite != null ? r.EnemySprite.name : "-")}");
                }
            }
            File.WriteAllText(Path.Combine(dir, "journal.tsv"), journal.ToString(), new UTF8Encoding(false));
            if (cc != null)
            {
                Check(cc.xLimit.End >= Sanctum.WantXLimit - 0.1f && cc.yLimit.End >= Sanctum.WantYLimit - 0.1f, $"镜头边界 / camera limits x≤{cc.xLimit.End:0.0}（要 / want {Sanctum.WantXLimit:0.0}）y≤{cc.yLimit.End:0.0}（要 / want {Sanctum.WantYLimit:0.0}）");
            }
            float f = Sanctum.FloorY;
            float u = Sanctum.UpperY;
            SceneColorManager? scm = GameCameras.instance != null ? GameCameras.instance.sceneColorManager : null;
            if (scm != null)
            {
                Log($"光照 / lighting: factor={scm.Factor:0.00} satA={scm.SaturationA:0.00} R/G/B(0.5)={scm.RedA.Evaluate(0.5f):0.00}/{scm.GreenA.Evaluate(0.5f):0.00}/{scm.BlueA.Evaluate(0.5f):0.00} ambient={RenderSettings.ambientLight}");
            }

            // 1. 圣所
            yield return Shot("hub-bench");
            yield return Shot("hub-bench-ui", ui: true);
            yield return Stand(14f, f, "hub-west");
            yield return Stand(Sanctum.AltarX - 2.5f, f, "hub-altar");
            yield return Stand(Sanctum.HubGateX - 4f, f, "hub-gate");

            // 2. 丝门 → 长廊下层
            yield return Travel("Gate Hub→Hall", new Vector2(Sanctum.HallLeft + Sanctum.HallGateOffset + Sanctum.LandingOffset, f), "hall-entrance");
            int n = Sanctum.Statues.Count;
            List<Statue> lower = Sanctum.Statues.Where(s => !s.Upper).ToList();
            List<Statue> upper = Sanctum.Statues.Where(s => s.Upper).ToList();
            foreach (int i in new[] { 0, lower.Count / 2, lower.Count - 1 }.Distinct())
            {
                if (i >= 0 && i < lower.Count)
                {
                    yield return Stand(lower[i].X - 2f, f, $"lower-{i:00}-{lower[i].Def.Id}");
                }
            }
            // 右端：台阶删了，楼板一直铺到右墙。下层右端站一次；从下层往上打射线，先碰到的应该是楼板底（不再有缺口）。
            yield return Stand(Sanctum.HallRight - 2f, f, "lower-right-end");
            RaycastHit2D gapHit = Physics2D.Raycast(new Vector2(Sanctum.HallRight - 3f, f + 1f), Vector2.up, 30f, 1 << 8);
            Check(gapHit.collider != null && Mathf.Abs(gapHit.point.y - (u - Sanctum.SlabThick)) < 0.25f,
                $"右端没有台阶缺口 / no stair gap at the right end: 往上碰到 / hit {(gapHit.collider != null ? gapHit.collider.name : "-")} y={gapHit.point.y:0.0}（楼板底 / slab bottom {u - Sanctum.SlabThick:0.0}）");
            // 3. 升降：两端都从亮纹边缘按交互键。
            yield return Travel("East Lift Up", new Vector2(Sanctum.HallRight - Sanctum.LiftOffset, u), "east-up");
            yield return Travel("East Lift Down", new Vector2(Sanctum.HallRight - Sanctum.LiftOffset, f), "east-down");
            yield return Travel("Lift Up", new Vector2(Sanctum.HallLeft + Sanctum.LiftOffset, u), "lift-up");
            foreach (int i in new[] { 0, upper.Count / 2, upper.Count - 1 }.Distinct())
            {
                if (i >= 0 && i < upper.Count)
                {
                    yield return Stand(upper[i].X - 2f, u, $"upper-{i:00}-{upper[i].Def.Id}");
                }
            }
            yield return Stand(Sanctum.HallRight - 2f, u, "upper-right-end");

            // 4. 拉杆：只预览（不记存档），看完换回原来的版本（Codex 审查 v0.5.0 #8）。
            List<Statue> multi = Sanctum.Statues.Where(s => s.Def.Variants.Count > 1).ToList();
            Check(multi.All(s => s.Lever != null), $"拉杆的图都借到了 / every lever has its art ({multi.Count(s => s.Lever != null)}/{multi.Count})");
            Statue? lever = multi.FirstOrDefault(s => s.Def.Variants.Count > 2 && s.Lever != null) ?? multi.FirstOrDefault(s => s.Lever != null);
            if (lever != null)
            {
                GodhomeSaveData rec = GodhomePlugin.Instance.Records;
                string? savedBefore = rec.StatueVariant.TryGetValue(lever.Def.Id, out string? sv) ? sv : null;
                BossDef orig = lever.Current;
                // 低帧率下等一次就可能错过整段摆动，方向在受击当帧核对。
                yield return Stand(lever.LeverX + 1.6f, lever.Floor, $"lever-before-{lever.Def.Id}");
                int plays = SanctumAudio.LeverPlays;
                try
                {
                    lever.Cycle(save: false, towardRight: false);
                    Check(SanctumAudio.LeverPlays > plays, $"拉杆响了原版音效 / lever played its sound ({SanctumAudio.LeverPlays - plays})");
                    float left = LeverAngle(lever);
                    Check(left > 0f && left <= 12.01f, $"拉杆向左摆 / lever swings left: {left:F1}°");
                    yield return Shot($"lever-swing-left-{lever.Def.Id}");
                    yield return new WaitForSeconds(0.3f);
                    yield return Shot($"lever-sinking-{lever.Def.Id}");
                    until = Time.unscaledTime + 6f;
                    while (Time.unscaledTime < until && lever.Swapping)
                    {
                        yield return null;
                    }
                    Check(!lever.Swapping, $"拉杆换像动画播完 / lever swap animation finished (stone={lever.IsStone})");
                    yield return new WaitForSecondsRealtime(0.3f);
                    Check(Mathf.Abs(LeverAngle(lever)) < 0.01f, $"拉杆立回去 / lever back upright: {LeverAngle(lever):F1}°");
                    Log($"拉杆 / lever {lever.Def.Id}: {orig.Id} → {lever.Current.Id}");
                    yield return Shot($"lever-after-{lever.Def.Id}");
                    StatueDisplay.PlayLever(lever, towardRight: true);
                    float right = LeverAngle(lever);
                    Check(right < 0f && right >= -12.01f, $"拉杆向右摆 / lever swings right: {right:F1}°");
                    yield return Shot($"lever-swing-right-{lever.Def.Id}");
                    yield return new WaitForSecondsRealtime(0.6f);
                    Check(Mathf.Abs(LeverAngle(lever)) < 0.01f, $"拉杆立回去 / lever back upright: {LeverAngle(lever):F1}°");
                }
                finally
                {
                    // 中途停下也换回原来的版本（Codex 审查 v0.6.3 #7）。
                    if (lever != null)
                    {
                        lever.SetCurrent(orig, save: false);
                    }
                }
                string? savedAfter = rec.StatueVariant.TryGetValue(lever.Def.Id, out string? sa) ? sa : null;
                Check(savedBefore == savedAfter && lever.Current == orig, $"拉杆预览没写存档、已换回 / lever preview not saved and restored ({savedBefore ?? "-"} / {savedAfter ?? "-"})");
            }
            else
            {
                Log("没有带拉杆的雕像 / no statue with a lever");
            }

            // 4b. 有几种形态的雕像：每种形态的石像都得不一样，各拍一张（直接换，不播动画、不记存档），看完换回来。
            foreach (Statue st in multi)
            {
                List<Sprite?> carved = st.Def.Variants.Select(v => Sanctum.CarvedStatue(v)).ToList();
                bool distinct = carved.All(c => c != null) && carved.Select(c => c!.name).Distinct().Count() == carved.Count;
                Check(distinct, $"每种形态各有石像 / every form has its own statue: {st.Def.Id}: " +
                    string.Join(" / ", st.Def.Variants.Select((v, i) => v.Id + "=" + (carved[i] != null ? carved[i]!.name : "无 / none"))));
                GodhomeSaveData rec = GodhomePlugin.Instance.Records;
                string? savedBefore = rec.StatueVariant.TryGetValue(st.Def.Id, out string? sv) ? sv : null;
                // 先等正在播的换像播完，不把它截断（Codex 审查 v0.6.3 #7）。
                until = Time.unscaledTime + 6f;
                while (Time.unscaledTime < until && st.Swapping)
                {
                    yield return null;
                }
                BossDef orig = st.Current;
                yield return Stand(st.X + 1.6f, st.Floor, $"form-{st.Def.Id}-{st.Current.Id}");
                try
                {
                    foreach (BossDef v in st.Def.Variants.Where(v => v != orig).ToList())
                    {
                        st.SetCurrent(v, save: false);
                        Measure(st);
                        Sprite? want = Sanctum.CarvedStatue(v);
                        Check(st.IsStone && st.Figure != null && want != null && st.Figure.sprite == want, $"显示的是这个形态的石像 / showing this form's statue: {st.Def.Id}/{v.Id} = {(st.Figure != null && st.Figure.sprite != null ? st.Figure.sprite.name : "-")}");
                        yield return new WaitForSecondsRealtime(0.25f);
                        yield return Shot($"form-{st.Def.Id}-{v.Id}");
                    }
                }
                finally
                {
                    st.SetCurrent(orig, save: false);
                }
                string? savedAfter = rec.StatueVariant.TryGetValue(st.Def.Id, out string? sa) ? sa : null;
                Check(savedBefore == savedAfter && st.Current == orig, $"形态预览没写存档、已换回 / form preview not saved and restored: {st.Def.Id}");
            }
            foreach (List<Statue> row in new[] { lower, upper })
            {
                float edge = Sanctum.HallLeft + Sanctum.BindingOffset;
                foreach (Statue s in row)
                {
                    Bounds b = displays[s];
                    bool clear = b.min.x > edge;
                    edge = b.max.x;
                    if (s.Def.Variants.Count > 1)
                    {
                        Bounds rod = s.GetComponentInChildren<StatueLever>().GetComponent<BoxCollider2D>().bounds;
                        clear &= edge < rod.min.x && s.Lever != null && Mathf.Abs(s.Lever.bounds.center.x - rod.center.x) < 0.15f;
                        edge = rod.max.x;
                    }
                    Check(clear, $"相邻展位和拉杆 / adjacent displays and lever {s.Def.Id}");
                }
            }
            // 5. 升降：上层 → 下层
            yield return Stand(Sanctum.HallLeft + Sanctum.LiftOffset + 4f, u, "upper-near-lift");
            yield return Travel("Lift Down", new Vector2(Sanctum.HallLeft + Sanctum.LiftOffset, f), "lift-down");

            // 6. 回程门：每尊雕像、每扇万神殿的门前各一个（打完从 door_dreamReturn 回来，游戏按 bossReturnEntryGate 找它）。
            //    门名能被游戏找到（登记在 TransitionPoint.TransitionPoints）、是门型、不能交互、在雕像左边 2 格 / 门左边。
            {
                int ok = 0, bad = 0;
                foreach (Statue s in Sanctum.Statues)
                {
                    string name = Sanctum.ReturnGateName(s.Def.Id)!;
                    TransitionPoint? tp = TransitionPoint.TransitionPoints.FirstOrDefault(p => p != null && p.name == name);
                    bool good = tp != null && tp.isADoor && tp.isInactive && tp.GetGatePosition() == GatePosition.door
                        && Mathf.Abs(tp.transform.position.x - (s.X - 2f)) < 0.1f && Mathf.Abs(tp.transform.position.y - (s.Floor + 1f)) < 0.1f;
                    if (good)
                    {
                        ok++;
                    }
                    else
                    {
                        bad++;
                        lines.Add($"- 回程门不对 / bad return gate {name}: {(tp == null ? "没有 / missing" : $"({tp.transform.position.x:0.0}, {tp.transform.position.y:0.0}) door={tp.isADoor} inactive={tp.isInactive} side={tp.GetGatePosition()}")}，雕像 / statue x={s.X:0.0} floor={s.Floor:0.0}");
                    }
                }
                foreach (PantheonDoor d in Sanctum.Doors)
                {
                    string name = Sanctum.ReturnGateName(ModeController.DoorSpot(d.Def.Id))!;
                    TransitionPoint? tp = TransitionPoint.TransitionPoints.FirstOrDefault(p => p != null && p.name == name);
                    bool good = tp != null && tp.isADoor && tp.isInactive && tp.GetGatePosition() == GatePosition.door && Mathf.Abs(tp.transform.position.x - (d.X - 3.6f * d.Size)) < 0.1f
                        && Mathf.Abs(tp.transform.position.y - (d.Floor + 1f)) < 0.1f;
                    if (good)
                    {
                        ok++;
                    }
                    else
                    {
                        bad++;
                        lines.Add($"- 回程门不对 / bad return gate {name}: {(tp == null ? "没有 / missing" : $"({tp.transform.position.x:0.0}, {tp.transform.position.y:0.0})")}，门 / door x={d.X:0.0} floor={d.Floor:0.0}");
                    }
                }
                Check(bad == 0 && ok == Sanctum.Statues.Count + Sanctum.Doors.Count, $"回程门 / return gates: {ok} 个对 / ok, {bad} 个不对 / bad（雕像 / statues {Sanctum.Statues.Count} + 门 / doors {Sanctum.Doors.Count}）");
            }

            // 在当前存档里只预览两块牌子。四锁按一轮再撤回，异常退出也还原。
            var roots = Sanctum.LobbySceneRef.GetRootGameObjects();
            var markers = roots.SelectMany(r => r.GetComponentsInChildren<RespawnMarker>())
                .Where(m => m.name.StartsWith(Sanctum.DeathReturnPrefix, StringComparison.Ordinal)).ToList();
            var spots = Sanctum.Statues.Select(s => s.Def.Id).Concat(Sanctum.Doors.Select(d => ModeController.DoorSpot(d.Def.Id)));
            foreach (string spot in spots)
            {
                var match = markers.Where(m => m.name == Sanctum.DeathReturnPrefix + spot).ToList();
                Check(match.Count == 1 && match[0].respawnFacingRight
                    && Sanctum.ReturnGates.TryGetValue(Sanctum.ReturnGateName(spot)!, out var gate)
                    && Vector3.Distance(match[0].transform.position, gate.transform.position) < 0.05f, $"复活点 / death return {spot}");
            }
            var board = roots.SelectMany(r => r.GetComponentsInChildren<SanctumBoard>()).FirstOrDefault();
            var stand = roots.SelectMany(r => r.GetComponentsInChildren<BindingStand>()).FirstOrDefault();
            Check(board != null && stand != null, "挑战记录和四锁台 / challenge records and binding stand");
            if (board != null && stand != null && LoomUI.Instance != null)
            {
                yield return Stand(board.transform.position.x, f, "records");
                if (!Same() || board == null || mc.State != LoomState.Lobby)
                    yield break;
                board.Interact();
                yield return new WaitForSecondsRealtime(0.8f);
                if (!Same() || board == null || mc.State != LoomState.Lobby)
                    yield break;
                Check(board.Menu.Open && board.RowCount == StatueCatalog.All.Sum(s => s.Variants.Count),
                    $"总览包含所有形态 / summary rows {board.RowCount}");
                yield return Shot("records-ui", ui: true);
                if (!Same() || board == null || mc.State != LoomState.Lobby)
                    yield break;
                Check(CheckRecordGrid(board), "逐项选择全部形态，核对三档战绩与返回导航 / record navigation, wins and best times for every form");
                yield return Puppet.CheckPointer((ok, what) => Check(ok, "挑战记录 / records: " + what));
                if (!Same() || board == null || mc.State != LoomState.Lobby)
                    yield break;
                LoomUI.Instance.CloseChallenge(false);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Stand(stand.transform.position.x, f, "binding-stand");
                if (!Same() || stand == null || mc.State != LoomState.Lobby)
                    yield break;
                Binding saved = mc.WorkshopBindings;
                try
                {
                    stand.Interact();
                    yield return new WaitForSecondsRealtime(0.8f);
                    int session = PantheonMenu.Session;
                    if (!Same() || stand == null || mc.State != LoomState.Lobby)
                        yield break;
                    Check(PantheonMenu.Open && PantheonMenu.TitleText == L.Get("HALL_BINDINGS"), "四锁面板 / binding menu");
                    for (int i = 0; i < 4; i++)
                    {
                        Binding next = mc.WorkshopBindings ^ PantheonMenu.Order[i];
                        Check(PantheonMenu.PressForTest(i, session) && mc.WorkshopBindings == next, $"切换束缚 / toggle {i}");
                    }
                    yield return Shot("binding-stand-ui", ui: true);
                    yield return Puppet.CheckPointer((ok, what) => Check(ok, "束缚台 / binding stand: " + what));
                    if (!Same() || stand == null || mc.State != LoomState.Lobby || session != PantheonMenu.Session)
                        yield break;
                    LoomUI.Instance.CloseChallenge(false);
                    yield return new WaitForSecondsRealtime(0.8f);
                }
                finally
                {
                    if (Same() && stand != null && mc.State == LoomState.Lobby)
                    {
                        mc.WorkshopBindings = saved;
                        stand.Refresh(saved);
                    }
                }
            }

            // 7. 挑战：第一尊雕像选重织。
            Statue target = Sanctum.Statues[0];
            yield return Stand(target.X - 1f, target.Floor, "before-challenge");
            if (target.Interact == null || LoomUI.Instance == null)
            {
                Check(false, "雕像没有交互组件 / statue has no interact component");
                yield break;
            }
            // 打开前的界面输入（三位）和暂停开关：关掉以后要原样还回来。
            string UiBits()
            {
                UnityEngine.EventSystems.EventSystem? es = UnityEngine.EventSystems.EventSystem.current;
                bool acc = InputHandler.Instance != null && InputHandler.Instance.acceptingInput;
                bool nav = es != null && es.sendNavigationEvents;
                bool mouse = UIManager.instance != null && UIManager.instance.inputModule != null && UIManager.instance.inputModule.allowMouseInput;
                return $"accept={acc} nav={nav} mouse={mouse} pauseOff={PlayerData.instance.disablePause}";
            }
            string bitsBefore = UiBits();
            target.Interact.Interact();
            yield return new WaitForSecondsRealtime(0.8f);
            // 这次打开的编号：之后每次动手前都核对还是同一个槽、同一份数据、同一尊雕像、同一次打开（Codex 审查 v0.7.0 #8）。
            int menuId = LoomUI.Instance.ChallengeSession;
            bool SameMenu() => Same() && mc.State == LoomState.Lobby && LoomUI.Instance != null && LoomUI.Instance.Challenge == target
                && menuId > 0 && LoomUI.Instance.ChallengeSession == menuId && ChallengeMenu.Session == menuId;
            Check(LoomUI.Instance.Challenge == target, $"挑战面板 / challenge panel open, control relinquished={hero.controlReqlinquished}");
            // 挑战面板是游戏自己的界面（复制“模式选择”）：Boss 名字、三档难度、默认选第一档。
            Check(LoomUI.Instance.ChallengeNative, $"挑战面板是游戏自己的界面 / challenge menu is the game's own UI: {ChallengeMenu.Note}");
            Check(ChallengeMenu.TitleText == target.Current.DisplayName && ChallengeMenu.TierText(0) == L.Get("TIER_0") && ChallengeMenu.TierText(1) == L.Get("TIER_1") && ChallengeMenu.TierText(2) == L.Get("TIER_2"),
                $"面板文字 / menu text: {ChallengeMenu.TitleText} | {ChallengeMenu.TierText(0)} | {ChallengeMenu.TierText(1)} | {ChallengeMenu.TierText(2)}");
            Check(ChallengeMenu.Selected == 0, $"默认选中第一档 / first tier selected: {ChallengeMenu.Selected}");
            string expectedBindings = mc.WorkshopBindings == Binding.None ? "" : L.F("PAN_BOUND_N", Bindings.Describe(mc.WorkshopBindings));
            Check(ChallengeMenu.BindingText == expectedBindings, $"长廊束缚 / active workshop bindings: {ChallengeMenu.BindingText}");
            yield return Shot("challenge", ui: true);
            if (!SameMenu())
            {
                Check(false, "挑战面板变了，停止巡视 / the challenge menu changed, tour stopped");
                yield break;
            }
            // 方向键：照输入模块发移动事件，走按钮自己的导航（第一档下 → 第二档；第二档上、再上 → 返回，循环）。
            ChallengeMenu.MoveForTest(UnityEngine.EventSystems.MoveDirection.Down, menuId);
            yield return null;
            int afterDown = ChallengeMenu.Selected;
            ChallengeMenu.MoveForTest(UnityEngine.EventSystems.MoveDirection.Up, menuId);
            yield return null;
            ChallengeMenu.MoveForTest(UnityEngine.EventSystems.MoveDirection.Up, menuId);
            yield return null;
            int afterUpUp = ChallengeMenu.Selected;
            Check(afterDown == 1 && afterUpUp == 3, $"方向键导航 / navigation: down→{afterDown}, up up→{afterUpUp}（预期 / expected 1, 3）");
            // 焦点丢了（比如鼠标点了空白处）：下一帧选回上次选中的按钮，手柄、键盘还能接着用。
            if (UnityEngine.EventSystems.EventSystem.current != null)
            {
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            }
            yield return null;
            yield return null;
            Check(ChallengeMenu.Selected == 3, $"焦点丢了以后选回上次的按钮 / focus restored after losing it: {ChallengeMenu.Selected}");
            ChallengeMenu.Highlight(2, menuId);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(ChallengeMenu.Selected == 2, $"选中第三档 / third tier selected: {ChallengeMenu.Selected}");
            yield return Shot("challenge-tier3", ui: true);
            yield return Puppet.CheckPointer((ok, what) => Check(ok, "雕像面板 / statue panel: " + what));
            if (!SameMenu())
            {
                Check(false, "挑战面板变了，停止巡视 / the challenge menu changed, tour stopped");
                yield break;
            }
            // 取消键：走游戏界面的取消（按钮上的取消触发器）。淡出期间还扣着交互、暂停和操作；淡出完面板关掉、交还操作、界面输入原样还回。
            Check(ChallengeMenu.PressForTest(2, menuId, cancel: true), "按取消键 / pressed cancel");
            int fadeFrames = 0;
            bool held = true;
            until = Time.unscaledTime + 4f;
            while (ChallengeMenu.Busy && Time.unscaledTime < until)
            {
                held &= LoomUI.Instance.ChallengeBusy && Sanctum.InteractionBlocked && PlayerData.instance.disablePause && hero.controlReqlinquished;
                fadeFrames++;
                yield return null;
            }
            Check(held && !ChallengeMenu.Busy, $"淡出期间保持输入锁 / control held throughout fade ({fadeFrames} frames)");
            yield return null;
            string bitsAfter = UiBits();
            UnityEngine.EventSystems.EventSystem? esNow = UnityEngine.EventSystems.EventSystem.current;
            Check(!LoomUI.Instance.ChallengeBusy && !ChallengeMenu.Busy && !Sanctum.InteractionBlocked && !hero.controlReqlinquished && bitsAfter == bitsBefore
                && (esNow == null || esNow.currentSelectedGameObject == null),
                $"取消后面板关掉、能操作、界面输入和暂停原样还回 / cancel closes the menu (control={!hero.controlReqlinquished}; {bitsBefore} → {bitsAfter})");
            yield return Shot("challenge-closed", ui: true);
            // 再打开，用确认键选“重织”开战（和玩家按确认走同一条路）。
            target.Interact.Interact();
            yield return new WaitForSecondsRealtime(0.8f);
            menuId = LoomUI.Instance.ChallengeSession;
            Check(LoomUI.Instance.ChallengeNative && menuId > 0, $"再次打开挑战面板 / challenge menu reopened (#{menuId})");
            if (!SameMenu())
            {
                Check(false, "挑战面板变了，停止巡视 / the challenge menu changed, tour stopped");
                yield break;
            }
            ChallengeMenu.Highlight(1, menuId);
            yield return new WaitForSecondsRealtime(0.3f);
            if (!SameMenu())
            {
                Check(false, "挑战面板变了，停止巡视 / the challenge menu changed, tour stopped");
                yield break;
            }
            Check(ChallengeMenu.PressForTest(1, menuId), "按确认键选重织 / pressed submit on tier 2");
            // 面板淡出完才开战。
            until = Time.unscaledTime + 5f;
            while (Time.unscaledTime < until && mc.State == LoomState.Lobby && LoomUI.Instance != null && LoomUI.Instance.ChallengeBusy)
            {
                yield return null;
            }
            yield return null;
            // 没能开战（快照失败、正在存档）就停在这里，不当成战斗处理（Codex 审查 v0.5.0 #5）。
            if (mc.State != LoomState.ToFight)
            {
                Check(false, $"没能开战 / fight did not start (state={mc.State})");
                yield break;
            }
            mc.MarkAssisted("hall tour / 长廊巡视");
            until = Time.unscaledTime + 60f;
            while (Time.unscaledTime < until && mc.State == LoomState.ToFight)
            {
                yield return null;
            }
            if (mc.State != LoomState.Fight)
            {
                Check(false, $"没进战场 / did not reach the arena (state={mc.State})");
                yield break;
            }
            // 固定这一场：等待以后还是同一个槽、同一份数据、同一场战斗才继续动手。
            int serial = mc.FightSerial;
            BossDef? fightBoss = mc.CurrentBoss;
            bool SameFight() => Same() && mc.State == LoomState.Fight && mc.FightSerial == serial && mc.CurrentBoss == fightBoss;
            yield return new WaitForSecondsRealtime(2f);
            if (!SameFight())
            {
                Check(false, $"等待期间战斗变了，停止巡视 / the fight changed while waiting, tour stopped (state={mc.State})");
                yield break;
            }
            hero = HeroController.instance;
            bool boss = BossSceneController.IsBossScene;
            int level = boss ? BossSceneController.Instance.BossLevel : -1;
            Check(boss && level == 1, $"进场 / arena: tier={mc.CurrentTier} IsBossScene={boss} BossLevel={level}");
            Check(SanctumArt.LoadedCount == 0, $"进战场后图集已释放 / atlases released in the arena ({SanctumArt.LoadedCount} left)");
            yield return Shot("arena-tier1");

            // 伤害翻倍：打自己 1 点敌人伤害，应该少 2 血（HeroController.TakeDamage：BossLevel 1 时伤害 ×2）。
            until = Time.unscaledTime + 8f;
            while (Time.unscaledTime < until && !hero.CanTakeDamage())
            {
                yield return null;
            }
            PlayerData pd = PlayerData.instance;
            bool can = hero.CanTakeDamage();
            if (!SameFight() || !can)
            {
                // 前提不满足就不扣血（不能受伤时打了也不算数）。
                Check(false, $"重织伤害翻倍：前提不满足，没有测 / double damage not tested (same fight={SameFight()}, canTakeDamage={can})");
            }
            else
            {
                int before = pd.health + pd.healthBlue;
                string mods = $"barbedWire={Equipped(GlobalSettings.Gameplay.BarbedWireTool)} luckyDice={Equipped(GlobalSettings.Gameplay.LuckyDiceTool)} bellBind={hero.WillDoBellBindHit()}";
                var dummy = new GameObject("Godhome Tour Hit");
                dummy.transform.position = hero.transform.position + Vector3.right;
                hero.TakeDamage(dummy, CollisionSide.other, 1, HazardType.ENEMY);
                int after = pd.health + pd.healthBlue;
                UnityEngine.Object.Destroy(dummy);
                Check(before - after == 2, $"重织伤害翻倍 / double damage: 打 1 点 / hit for 1 → 血 / health {before} → {after}（少了 / lost {before - after}，预期 / expected 2）canTakeDamage={can} {mods}");
                // 特殊伤害（FSM 直接调 TakeQuickDamage，失落的蕾丝、魅影等的招）也要翻倍（TierSpecialDamagePatch）。不看无敌帧，先回满血再打。
                hero.MaxHealth();
                before = pd.health + pd.healthBlue;
                hero.TakeQuickDamage(1, true);
                after = pd.health + pd.healthBlue;
                Check(before - after == 2, $"重织特殊伤害翻倍 / double special damage: TakeQuickDamage(1) → 血 / health {before} → {after}（少了 / lost {before - after}，预期 / expected 2）{mods}");
            }
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("arena-after-hit");

            if (!SameFight())
            {
                Check(false, $"回大厅前战斗变了，不再请求回大厅 / the fight changed, not requesting the return (state={mc.State})");
                yield break;
            }
            mc.ReturnToLobby("hall tour / 长廊巡视");
            until = Time.unscaledTime + 60f;
            while (Time.unscaledTime < until && mc.State != LoomState.Lobby)
            {
                yield return null;
            }
            // 等画面重新搭好、黑幕揭开。
            until = Time.unscaledTime + 30f;
            while (Time.unscaledTime < until && (!Sanctum.Built || (LoomUI.Instance != null && LoomUI.Instance.CoverAlpha > 0.02f)))
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(1f);
            hero = HeroController.instance;
            // 回大厅时场景重新读过，长廊和雕像都是新搭的：按 id 重新找。
            // 回程走游戏自己的 door_dreamReturn：英雄应该是从这尊雕像的回程门进来的，站在门那里（雕像左边 2 格）。
            Statue? again = Sanctum.Find(target.Def.Id);
            string wantGate = Sanctum.ReturnGateName(target.Def.Id)!;
            string gotGate = hero.GetEntryGateName() ?? "";
            float off = again != null ? hero.transform.position.x - again.X : float.NaN;
            Check(mc.State == LoomState.Lobby && !BossSceneController.IsBossScene && again != null && gotGate == wantGate && Mathf.Abs(off + 2f) < 1.5f && !PlayerData.instance.atBench,
                $"回来 / back: state={mc.State} IsBossScene={BossSceneController.IsBossScene} 进门 / entry gate {gotGate}（预期 / expected {wantGate}） 离雕像 / from statue {off:+0.0;-0.0} atBench={PlayerData.instance.atBench} 血 / health {PlayerData.instance.health}/{PlayerData.instance.maxHealth}");
            yield return Shot("back-at-statue");
            if (!Same() || mc.State != LoomState.Lobby || again == null || again.Interact == null
                || again.Current != fightBoss || Sanctum.InteractionBlocked)
            {
                Check(false, "未能重新打开同一场挑战 / cannot revisit the same fight");
                yield break;
            }
            Puppet.GamepadInUse = true;
            again.Interact.Interact();
            yield return new WaitForSecondsRealtime(0.8f);
            if (!Same() || LoomUI.Instance?.Challenge != again)
            {
                Check(false, "未能重新打开同一场挑战 / failed to reopen the challenge");
                yield break;
            }
            Check(ChallengeMenu.Selected == 1, $"再次挑战预选重织 / previous tier selected: {ChallengeMenu.Selected}");
            LoomUI.Instance.CloseChallenge(false);
            completed = true;
        }
        finally
        {
            Running = false;
            string result = !completed ? $"没跑完 / incomplete（{fails} 项没通过 / failed）" : fails == 0 ? "全部通过 / all passed" : fails + " 项没通过 / failed";
            lines.Insert(3, $"- 结果 / result: {result}");
            string report = Path.Combine(Paths.BepInExRootPath, "Godhome", $"halltour-{stamp}.md");
            File.WriteAllText(report, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            GodhomePlugin.Log.LogInfo($"[Godhome] 巡视结束 / tour finished ({result}): {report}");
        }
        // 调试关了、换了档就不替人退出游戏。
        if (GodhomeConfig.DebugQuitAfterSelfTest.Value && Same())
        {
            yield return new WaitForSecondsRealtime(5f);
            // 等的 5 秒里关了调试、取消了退出、换了档：不退（Codex 审计 0.10.3 D04）。
            if (GodhomeConfig.DebugQuitAfterSelfTest.Value && Same())
            {
                GodhomePlugin.Log.LogInfo("[Godhome] 巡视后退出游戏 / quitting after the hall tour");
                Application.Quit();
            }
        }
    }

    private static bool CheckRecordGrid(SanctumBoard board)
    {
        var events = EventSystem.current;
        var forms = StatueCatalog.All.SelectMany(s => s.Variants).ToList();
        if (events == null || board.Menu.Root == null || board.Menu.State != MenuClone.Phase.Open)
            return false;
        var root = board.Menu.Root.transform;
        var tiles = root.GetComponentsInChildren<RecordTile>();
        if (tiles.Length != forms.Count || tiles.Length == 0)
            return false;
        var previous = events.currentSelectedGameObject;
        int count = GodhomePlugin.Instance.Records.Bosses.Count;
        string TextAt(string path) => root.Find(path).GetComponent<UnityEngine.UI.Text>().text.TrimEnd('\n');
        bool Move(MoveDirection direction) => ExecuteEvents.Execute(events.currentSelectedGameObject,
            new AxisEventData(events) { moveDir = direction }, ExecuteEvents.moveHandler);
        try
        {
            tiles[0].Select();
            for (int i = 0; i < forms.Count; i++)
            {
                BossDef boss = forms[i];
                if (i > 0 && !Move(MoveDirection.Right))
                    return false;
                if (events.currentSelectedGameObject != tiles[i].gameObject || board.Current != boss
                    || TextAt("Enemy") != (L.IsChinese ? boss.NameZh : boss.NameEn))
                    return false;
                GodhomePlugin.Instance.Records.Bosses.TryGetValue(boss.Id, out var record);
                for (int tier = 0; tier < 3; tier++)
                {
                    int wins = record?.ClearsAt(tier) ?? 0;
                    float best = record?.BestAt(tier) ?? -1f;
                    string time = wins > 0 && best >= 0f && !float.IsInfinity(best) ? L.Time(best) : "—";
                    if (TextAt("Wins " + tier) != wins.ToString() || TextAt("Best " + tier) != time)
                        return false;
                }
            }
            return Move(MoveDirection.Down) && events.currentSelectedGameObject == board.Menu.Screen!.backButton.gameObject
                && Move(MoveDirection.Up) && board.Current == forms[forms.Count - 1]
                && events.currentSelectedGameObject == tiles[tiles.Length - 1].gameObject
                && GodhomePlugin.Instance.Records.Bosses.Count == count;
        }
        finally
        {
            events.SetSelectedGameObject(previous);
        }
    }

    private static float LeverAngle(Statue s) => Mathf.DeltaAngle(0f, s.Lever!.transform.eulerAngles.z);

    private static bool Equipped(ToolItem? t)
    {
        try
        {
            return t != null && t.IsEquipped;
        }
        catch
        {
            return false;
        }
    }
}

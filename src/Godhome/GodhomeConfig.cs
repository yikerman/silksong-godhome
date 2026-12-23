using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Godhome;

/// <summary>神居战斗音乐（Audio.BossMusic）。序号就是“声音”设置里那一行的选项顺序。</summary>
internal enum BossMusicMode
{
    /// <summary>针姬、沙克拉、加蒙德与扎扎（bosses.json 的 music.replace）换神居战斗曲。</summary>
    Godhome,

    /// <summary>除了有专属曲的 Boss（music.own），神居里 Boss 战的曲子都换神居战斗曲。</summary>
    AllBosses,

    /// <summary>都放原版。</summary>
    Original,
}

/// <summary>万神殿和雕像挑战的第三种束缚（Gameplay.ThirdBinding）。序号就是“游戏”设置里那一行的选项顺序。</summary>
internal enum ThirdBindingMode
{
    /// <summary>工具束缚：红、蓝、黄工具都不算装备，丝技照常（0.10.6 起的做法）。</summary>
    Tools,

    /// <summary>纹章束缚（0.14.0，PR #11）：黄、蓝槽封住，主动槽按纹章留两个（见 CrestBinding）。</summary>
    Crest,
}

/// <summary>[Godhome] BepInEx 配置（BepInEx\config\local.silksong.godhome.cfg）。说明一律中英双语。</summary>
internal static class GodhomeConfig
{
    /// <summary>BepInEx ConfigurationManager 通过反射识别此标签对象，隐藏内部调试/自动化配置，避免在游戏内配置菜单暴露给普通玩家。</summary>
    private sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
        public bool? IsAdvanced;
    }

    private static readonly ConfigurationManagerAttributes HiddenAdvanced = new() { Browsable = false, IsAdvanced = true };

    private static ConfigEntry<T> BindHidden<T>(ConfigFile cfg, string section, string key, T defaultValue, string description)
        => cfg.Bind(section, key, defaultValue, new ConfigDescription(description, null, HiddenAdvanced));

    internal static ConfigEntry<KeyboardShortcut> LoomKey = null!;
    internal static ConfigEntry<string> EnabledSlots = null!;
    internal static ConfigEntry<bool> DebugHallTour = null!;

    internal static ConfigEntry<bool> DebugMode = null!;
    internal static ConfigEntry<bool> DebugInvincible = null!;
    internal static ConfigEntry<KeyboardShortcut> DebugKillKey = null!;
    internal static ConfigEntry<KeyboardShortcut> DebugSelfTestKey = null!;
    internal static ConfigEntry<string> SelfTestBosses = null!;
    internal static ConfigEntry<float> SelfTestStepTimeout = null!;
    internal static ConfigEntry<float> SelfTestWatch = null!;
    internal static ConfigEntry<bool> SelfTestTrace = null!;
    internal static ConfigEntry<string> SelfTestPantheon = null!;
    internal static ConfigEntry<string> SelfTestBindings = null!;
    internal static ConfigEntry<int> SelfTestPantheonAbortAt = null!;
    internal static ConfigEntry<int> SelfTestPantheonRestAfter = null!;
    internal static ConfigEntry<int> DebugAutoLoadSlot = null!;
    internal static ConfigEntry<bool> DebugAutoNewGodhome = null!;
    internal static ConfigEntry<bool> DebugAutoSelfTest = null!;
    internal static ConfigEntry<bool> DebugQuitAfterSelfTest = null!;
    internal static ConfigEntry<string> DebugPromo = null!;
    internal static ConfigEntry<string> DebugPromoOut = null!;
    internal static ConfigEntry<string> DebugPromoFfmpeg = null!;
    internal static ConfigEntry<string> DebugPromoBosses = null!;
    internal static ConfigEntry<float> DebugPromoBotSeconds = null!;
    internal static ConfigEntry<bool> DebugPromoMuteMusic = null!;
    internal static ConfigEntry<string> DebugProbe = null!;
    internal static ConfigEntry<BossMusicMode> BossMusic = null!;
    internal static ConfigEntry<ThirdBindingMode> ThirdBinding = null!;
    internal static ConfigEntry<bool> DebugAudioMenuCheck = null!;

    internal static void Bind(ConfigFile cfg)
    {
        // 面向玩家的配置项（可见于 ConfigurationManager）。
        bool bossMusicInFile = InFile(cfg, "Audio", "BossMusic");
        BossMusic = cfg.Bind("Audio", "BossMusic", BossMusicMode.Godhome,
            "游戏“声音”设置里的“神居战斗音乐”。Godhome（默认）只为针姬、沙克拉、加蒙德与扎扎播放神居战斗曲。" +
            "AllBosses 为所有没有专属战斗曲的 Boss 播放神居战斗曲。Original 保留原版音乐。\n" +
            "Godhome Battle Music in the game's Sound settings. Godhome (default) plays the Godhome track only for Pinstress, Shakra, and Garmond & Zaza. " +
            "AllBosses plays it for every boss without a theme of its own. Original keeps the game's music.");
        if (InFile(cfg, "Audio", "GodhomeBossMusic"))
        {
            MigrateBossMusic(cfg, bossMusicInFile);
        }
        ThirdBinding = cfg.Bind("Gameplay", "ThirdBinding", ThirdBindingMode.Tools,
            "万神殿、雕像挑战的第三种束缚。Tools = 工具束缚：工具都不算装备，丝技照常；Crest = 纹章束缚：黄、蓝槽封住，萨满留两个丝技槽、" +
            "建筑师留两个红工具槽、其他纹章各留一个丝技槽和一个红工具槽。下一次挑战开始时生效。游戏“游戏”设置里的“第三种束缚”就是这一项。\n" +
            "The third binding of pantheons and statue fights. Tools = every tool falls silent, silk skills still work; Crest = blue and yellow slots are sealed; " +
            "Shaman keeps two silk skill slots, Architect two red tool slots, other crests one of each. Takes effect from the next challenge. Same as \"Third Binding\" in the game's Game settings.");
        // BepInEx 也认数字：配置文件里手填了没有的选项，换回默认（设置行、音乐、束缚读到的就都是有的选项；Codex 审查 0.14.0）。
        if (!Enum.IsDefined(typeof(BossMusicMode), BossMusic.Value))
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] Audio.BossMusic = {(int)BossMusic.Value} 不是可选的值，换回 {BossMusic.DefaultValue} / not a valid choice, reset");
            BossMusic.Value = (BossMusicMode)BossMusic.DefaultValue;
        }
        if (!Enum.IsDefined(typeof(ThirdBindingMode), ThirdBinding.Value))
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] Gameplay.ThirdBinding = {(int)ThirdBinding.Value} 不是可选的值，换回 Tools / not a valid choice, reset");
            ThirdBinding.Value = ThirdBindingMode.Tools;
        }
        ThirdBinding.SettingChanged += (_, _) => PantheonMenu.ThirdBindingChanged();

        // 以下为内部调试与自动化自检项：在 ConfigurationManager 中默认隐藏，仅需手动改配置文件时使用。
        DebugAudioMenuCheck = BindHidden(cfg, "Debug", "AudioMenuCheck", false,
            "调试用：到标题画面后自动打开“选项 → 音频”，选中“神居战斗音乐”、左右各切一次（最后切回原来的值），每步连界面截图到 BepInEx\\Godhome\\shots\\audiomenu-*。Debug.QuitAfterSelfTest 开着就之后退出游戏。\n" +
            "Debug: at the title screen, open Options → Audio, select \"Godhome Battle Music\" and switch it both ways (ending on the original value), taking a screenshot with the UI at each step into BepInEx\\Godhome\\shots\\audiomenu-*. Quits afterwards when Debug.QuitAfterSelfTest is on.");
        DebugPromo = BindHidden(cfg, "Debug", "Promo", "",
            "调试用：录宣传片。按顺序跑这些段落（逗号分隔：menu,tools,atrium,hall,fights,pantheon,roof），边跑边把画面（1920×1080，60 帧）和声音录下来。留空 = 关。只在 Debug.Enabled、Safety.EnabledSlots 允许的槽里生效。\n" +
            "Debug: record promo footage. Runs these segments in order (comma separated: menu,tools,atrium,hall,fights,pantheon,roof) while recording the picture (1920x1080, 60 fps) and the sound. Empty = off. Only with Debug.Enabled on a slot allowed by Safety.EnabledSlots.");
        DebugPromoOut = BindHidden(cfg, "Debug", "PromoOut", "",
            "调试用：宣传片录像放在哪个目录。留空 = BepInEx\\Godhome\\promo。\nDebug: folder for the promo recordings. Empty = BepInEx\\Godhome\\promo.");
        DebugPromoFfmpeg = BindHidden(cfg, "Debug", "PromoFfmpeg", "",
            "调试用：录像要用的 ffmpeg 可执行文件完整路径（Windows 为 ffmpeg.exe）。找不到就不录。\nDebug: full path of the ffmpeg executable used for the promo recording (ffmpeg.exe on Windows). Nothing is recorded without it.");
        DebugPromoBosses = BindHidden(cfg, "Debug", "PromoBosses", "",
            "调试用：宣传片 fights 段落依次打的 Boss id（逗号分隔，从各自的雕像开打）。\nDebug: boss ids fought in order by the promo 'fights' segment (comma separated; each started from its statue).");
        DebugPromoBotSeconds = BindHidden(cfg, "Debug", "PromoBotSeconds", 8f,
            "调试用：宣传片里每场先让自动操作的大黄蜂真打这么多秒，之后才用调试伤害收尾。\nDebug: in the promo, let the auto-piloted Hornet really fight for this many seconds before the debug damage finishes the boss.");
        DebugPromoMuteMusic = BindHidden(cfg, "Debug", "PromoMuteMusic", true,
            "调试用：录宣传片时把游戏音乐调成静音（只在运行时改混音器，不改设置），只录音效。\nDebug: mute the game's music while recording the promo (runtime mixer only, settings untouched), so only sound effects are recorded.");
        DebugProbe = BindHidden(cfg, "Debug", "Probe", "",
            "调试用：探针，只记日志。逗号分隔：hud（HUD 的显示状态和谁改的）、audio（每秒的输出音量、场景的音频快照）、arena=场景名前缀（进场后大黄蜂的位置、附近地面、FSM 状态变化）。留空 = 关。改了要重启游戏（运行中改了探针就停下）。\n" +
            "Debug: probes that only log. Comma separated: hud (HUD visibility and who changed it), audio (output level every second, the scene's audio snapshots), arena=<scene prefix> (hero position, nearby ground and FSM state changes after entering). Empty = off. Restart the game after changing it (a change at runtime stops the probe).");
        LoomKey = BindHidden(cfg, "General", "LoomKey", new KeyboardShortcut(KeyCode.F6),
            "织忆键：只在调试模式下有用，战斗中按它放弃这一场（0.7.0 起没有名录了：在大厅里走到雕像、万神殿的门前按上）。\n" +
            "Loom key: only used in debug mode, to abandon the current fight (there has been no list since 0.7.0: walk up to a statue or pantheon door in the lobby and press up).");
        EnabledSlots = BindHidden(cfg, "Safety", "EnabledSlots", "3",
            "调试功能只在这些存档槽生效（逗号分隔，例如 \"3,4\"；写 all 表示所有槽；留空表示一个槽都不开）。开发期间默认只开槽 3（神居存档的测试槽）。神居存档本身不受这项限制。\n" +
            "Debug features only work on these save slots (comma separated, e.g. \"3,4\"; \"all\" = every slot; empty = no slot). During development only slot 3 (the godhome test slot) is enabled. Godhome saves themselves are not limited by this.");
        DebugHallTour = BindHidden(cfg, "Debug", "HallTour", false,
            "调试用：自动读档进大厅后走一遍长廊截图，再从一尊雕像开一场重织、放弃、看是否回到雕像前。\n" +
            "Debug: after the auto-load, tour the hall taking screenshots, then start a tier-2 fight from a statue, abandon it and check the return spot.");
        DebugMode = BindHidden(cfg, "Debug", "Enabled", false,
            "调试模式（默认关）：可用秒杀键、战斗中按织忆键放弃、自检。\n" +
            "Debug mode (off by default): enables the instakill key, abandoning a fight with the Loom key, and the self-test.");
        DebugInvincible = BindHidden(cfg, "Debug", "Invincible", false,
            "调试模式下在神居存档里无敌。\nInvincible in a godhome save while debug mode is on.");
        DebugKillKey = BindHidden(cfg, "Debug", "KillKey", new KeyboardShortcut(KeyCode.F8),
            "秒杀当前 Boss。\nInstantly kill the current boss.");
        DebugSelfTestKey = BindHidden(cfg, "Debug", "SelfTestKey", new KeyboardShortcut(KeyCode.F10),
            "开始自检：对每个 Boss 依次跑 从入场门进场 → 秒杀 → 回大厅，结果写到 BepInEx\\Godhome\\selftest-latest.md。\n" +
            "Run the self-test: enter through door_dreamEnter → kill → return for every boss; results go to BepInEx\\Godhome\\selftest-latest.md.");
        SelfTestBosses = BindHidden(cfg, "Debug", "SelfTestBosses", "",
            "自检只跑这些 Boss id（逗号分隔，留空=全部）。\nOnly self-test these boss ids (comma separated; empty = all).");
        SelfTestStepTimeout = BindHidden(cfg, "Debug", "SelfTestStepTimeout", 45f,
            "自检每一步的超时秒数。\nTimeout in seconds for each self-test step.");
        SelfTestWatch = BindHidden(cfg, "Debug", "SelfTestWatch", 0f,
            "调试用：自检开战后先不打，观察这么多秒（每半秒记下场景里所有激活的大体型敌人的位置、在不在画面里，每 3 秒截图）。0 = 不观察。\n" +
            "Debug: after a self-test fight starts, watch it for this many seconds without attacking (log every active large enemy's position and whether it is on screen every 0.5 s, screenshot every 3 s). 0 = off.");
        SelfTestTrace = BindHidden(cfg, "Debug", "SelfTestTrace", false,
            "调试用：自检打 Boss 时，Boss 物体的激活状态和它身上每个 FSM 的状态一变就记一行日志（带血量、位置），用来查 Boss 卡在哪一步。\n" +
            "Debug: while the self-test attacks a boss, log every change of the boss objects' active state and of each of their FSMs' states (with hp and position), to find where a boss gets stuck.");
        SelfTestPantheon = BindHidden(cfg, "Debug", "SelfTestPantheon", "",
            "调试用：自检改跑这个万神殿（id，如 p1）：巡视前厅的门 → 在门前的面板里套上 SelfTestBindings → 开始 → 逐个打完（经过休息点）→ 看结算 → 回到门前。留空 = 照常测单个 Boss。\n" +
            "Debug: make the self-test run this pantheon (id such as p1): tour the atrium doors, set SelfTestBindings in the door panel, begin, fight through (via rest stops), check the result screen and the return to the door. Empty = the usual per-boss self-test.");
        SelfTestBindings = BindHidden(cfg, "Debug", "SelfTestBindings", "",
            "调试用：万神殿自检要套上的束缚（needle,mask,crest,silk，逗号分隔，all = 全部，留空 = 不套；crest、tools 都是第三种，是工具还是纹章看 Gameplay.ThirdBinding）。\n" +
            "Debug: bindings for the pantheon self-test (needle,mask,crest,silk; comma separated; all = every one; empty = none; crest and tools both mean the third binding, Gameplay.ThirdBinding picks which).");
        SelfTestPantheonAbortAt = BindHidden(cfg, "Debug", "SelfTestPantheonAbortAt", 0,
            "调试用：万神殿自检打到第几场时放弃（回大厅，测“作废”那条路；0 = 不放弃）。\n" +
            "Debug: abandon the pantheon self-test at this fight (back to the lobby, to test the failed-run path; 0 = never).");
        SelfTestPantheonRestAfter = BindHidden(cfg, "Debug", "SelfTestPantheonRestAfter", 0,
            "调试用：万神殿自检时临时在第几场之后加一个休息点（测休息点那条路；0 = 照表）。\n" +
            "Debug: during the pantheon self-test, add a rest stop after this fight (to test the rest stop; 0 = as in the table).");
        DebugAutoLoadSlot = BindHidden(cfg, "Debug", "AutoLoadSlot", 0,
            "调试用：到标题画面后自动读取这个存档槽（0=关）。受 Safety.EnabledSlots 限制。\n" +
            "Debug: automatically load this save slot at the title screen (0 = off). Limited by Safety.EnabledSlots.");
        DebugAutoNewGodhome = BindHidden(cfg, "Debug", "AutoNewGodhome", false,
            "调试用：自动读档的槽是空的时，在那里自动新建神居存档（只用空槽，绝不覆盖已有存档）。\n" +
            "Debug: if the auto-load slot is empty, create a new godhome save there (empty slots only; never overwrites a save).");
        DebugAutoSelfTest = BindHidden(cfg, "Debug", "AutoSelfTest", false,
            "调试用：自动读档后自动开始自检。\nDebug: start the self-test automatically after the auto-load.");
        DebugQuitAfterSelfTest = BindHidden(cfg, "Debug", "QuitAfterSelfTest", false,
            "调试用：自检结束后退出游戏。\nDebug: quit the game when the self-test finishes.");
    }

    /// <summary>
    /// 只迁移 0.14.0 以前写入的开关。新旧设置并存时以 Audio.BossMusic 为准，移除旧开关。
    /// </summary>
    private static void MigrateBossMusic(ConfigFile cfg, bool newInFile)
    {
        try
        {
            ConfigEntry<bool> old = cfg.Bind("Audio", "GodhomeBossMusic", false, "0.14.0 起换成 Audio.BossMusic / replaced by Audio.BossMusic since 0.14.0");
            if (!newInFile)
            {
                BossMusic.Value = old.Value ? BossMusicMode.Godhome : BossMusicMode.Original;
                GodhomePlugin.Log.LogInfo($"[Godhome] 旧设置 Audio.GodhomeBossMusic = {old.Value} 换成 Audio.BossMusic = {BossMusic.Value} / migrated the old music switch");
            }
            cfg.Remove(old.Definition);
            cfg.Save();
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 旧的音乐设置没换过来 / could not migrate Audio.GodhomeBossMusic: {e.Message}");
        }
    }

    /// <summary>配置文件里写着这一项、还没绑（BepInEx 5 读文件时先放在 OrphanedEntries 里，测试游戏的 5.4.23 核对过）。读不到当没写。</summary>
    private static bool InFile(ConfigFile cfg, string section, string key)
    {
        try
        {
            var orphans = HarmonyLib.Traverse.Create(cfg).Property("OrphanedEntries").GetValue<System.Collections.Generic.Dictionary<ConfigDefinition, string>>();
            return orphans != null && orphans.ContainsKey(new ConfigDefinition(section, key));
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 这个存档槽能不能用织忆圣所的调试功能。留空 = 一个都不开（安全设置写错或被清空时宁可不开，Codex 审查 #9）；
    /// 要所有槽必须明确写 all（或 *）。
    /// 只认游戏真有的存档槽（Codex 复审）：Platform.IsSaveSlotIndexValid 认 0..4，0 不是玩家的槽，所以是 1..4；
    /// 写 all 也只放开这几个。
    /// </summary>
    internal static bool IsSlotEnabled(int slot)
    {
        if (slot < 1 || !Platform.IsSaveSlotIndexValid(slot))
        {
            return false;
        }
        string raw = EnabledSlots.Value?.Trim() ?? "";
        string[] parts = raw.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(s => s == "*" || s.Equals("all", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        return parts.Any(s => int.TryParse(s, out int n) && n == slot);
    }
}

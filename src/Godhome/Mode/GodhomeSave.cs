using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace Godhome;

/// <summary>
/// [Godhome] 神居存档。
/// 新建存档时在“选择模式”里选“织忆圣所”，走游戏自己留下的前作神居分支：
/// GameManager.StartNewGame(bossRushMode: true) 新建 PlayerData → AddGGPlayerDataOverrides()（丝之歌里是空函数）→
/// 不播开场，直接按“继续游戏”的流程在 respawnScene / respawnMarkerName 出生（GameManager.cs:5184-5298）。
/// PlayerData.bossRushMode 会存进存档（PlayerData.cs:2721），存档列表对这种存档有专门的显示（SaveSlotButton.cs:1544）。
/// 插件只在 bossRushMode = true 的存档里做事。
/// 满配的内容在 data/kit.json。
/// </summary>
internal static class GodhomeSave
{
    private static readonly Dictionary<string, JToken> kitFields = new();
    private static readonly Dictionary<string, int> kitCollectables = new(StringComparer.Ordinal);
    private static readonly HashSet<string> ForbiddenKitFields = new(StringComparer.Ordinal)
    {
        nameof(PlayerData.bossRushMode),
        nameof(PlayerData.permadeathMode),
        nameof(PlayerData.profileID),
        nameof(PlayerData.respawnScene),
        nameof(PlayerData.respawnMarkerName),
        nameof(PlayerData.respawnType),
    };
    private static int kitMaxHealthBase = -1;
    private static bool kitTools;
    private static bool kitCrests;
    internal static bool KitLoaded { get; private set; }

    /// <summary>刚新建、还没存过档的神居存档数据（进游戏后要马上存一次，否则关游戏时存档槽还是空的）。</summary>
    private static PlayerData? justCreated;

    internal static bool IsGodhome(PlayerData? pd) => pd != null && pd.bossRushMode;

    /// <summary>这份数据是不是刚新建的（取一次就清掉）。</summary>
    internal static bool TakeJustCreated(PlayerData pd)
    {
        bool yes = ReferenceEquals(justCreated, pd);
        justCreated = null;
        return yes;
    }

    internal static bool IsGodhome(GameManager? gm) => gm != null && IsGodhome(gm.playerData);

    /// <summary>读满配表。读不了就不补满配（神居存档照样能玩，只是要自己去拿能力），并记错误日志。</summary>
    internal static void LoadKit(string path)
    {
        kitFields.Clear();
        kitCollectables.Clear();
        kitMaxHealthBase = -1;
        kitTools = kitCrests = false;
        KitLoaded = false;
        try
        {
            JObject root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (root["playerData"] is JObject fields)
            {
                foreach (JProperty p in fields.Properties())
                {
                    if (ForbiddenKitFields.Contains(p.Name))
                    {
                        GodhomePlugin.Log.LogWarning($"[Godhome] 满配表：禁止覆盖关键存档字段 '{p.Name}'，已跳过 / kit: refusing to override protected field '{p.Name}'");
                        continue;
                    }
                    FieldInfo? f = BossCatalog.PlayerDataField(p.Name);
                    if (f == null)
                    {
                        GodhomePlugin.Log.LogWarning($"[Godhome] 满配表：PlayerData 没有字段，跳过 / kit: no PlayerData field '{p.Name}', skipped");
                        continue;
                    }
                    try
                    {
                        _ = p.Value.ToObject(f.FieldType);
                        kitFields[p.Name] = p.Value;
                    }
                    catch (Exception e)
                    {
                        GodhomePlugin.Log.LogWarning($"[Godhome] 满配表：'{p.Name}' 的值不是 {f.FieldType.Name}，跳过 / kit: bad value for '{p.Name}': {e.Message}");
                    }
                }
            }
            if (root["maxHealthBase"] is JValue mh && mh.Type == JTokenType.Integer && (long)mh is >= 1 and <= 99)
            {
                kitMaxHealthBase = (int)(long)mh;
            }
            kitTools = root["unlockAllTools"] is JValue t && t.Type == JTokenType.Boolean && (bool)t;
            kitCrests = root["unlockAllCrests"] is JValue c && c.Type == JTokenType.Boolean && (bool)c;
            if (root["collectables"] is JObject cols)
            {
                foreach (JProperty p in cols.Properties())
                {
                    if (string.IsNullOrWhiteSpace(p.Name))
                    {
                        continue;
                    }
                    if (p.Value is JValue cv && cv.Type == JTokenType.Integer && (long)cv is >= 1 and <= 999)
                    {
                        kitCollectables[p.Name] = (int)(long)cv;
                    }
                    else
                    {
                        GodhomePlugin.Log.LogWarning($"[Godhome] 满配表：collectables['{p.Name}'] 需要 1..999 的正整数，跳过 / kit: invalid collectable amount for '{p.Name}', skipped");
                    }
                }
            }
            KitLoaded = true;
            GodhomePlugin.Log.LogInfo($"[Godhome] 满配表 / kit: {kitFields.Count} 个字段, 面具 / masks {kitMaxHealthBase}, 工具 / tools {kitTools}, 纹章 / crests {kitCrests}, 收集物 / collectables {kitCollectables.Count}");
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 读取满配表失败 / failed to load the kit {path}: {e.Message}");
        }
    }

    /// <summary>
    /// 新建神居存档（GameManager.StartNewGame 神居分支的后缀，见 NewGamePatches.cs 的 GodhomeNewSavePatch）：
    /// 打上神居标记、出生点设在大厅长椅、写入满配的数值。
    /// 这时还在标题画面，只改数据；工具和纹章要用到游戏里的管理器，进游戏后（ApplyKit）再解锁。
    /// </summary>
    internal static void SetupNew(PlayerData pd)
    {
        pd.bossRushMode = true;
        pd.permadeathMode = GlobalEnums.PermadeathModes.Off;
        SetLobbyCheckpoint(pd);
        int n = ApplyFields(pd);
        pd.health = pd.maxHealth;
        pd.ShellShards = GodhomeResources.FullShards;
        justCreated = pd;
        GodhomePlugin.Log.LogInfo($"[Godhome] 新建神居存档 / new godhome save: respawn {pd.respawnScene} @ {pd.respawnMarkerName}, {n} 个满配字段 / kit fields set, masks {pd.maxHealthBase}, silk {pd.silkMax}");
    }

    /// <summary>
    /// 模式存档始终使用本作长椅作为复活点。
    /// </summary>
    internal static void SetLobbyCheckpoint(PlayerData pd)
    {
        pd.respawnScene = Lobby.Scene;
        pd.respawnMarkerName = Lobby.Marker;
        // 1 = 在长椅上醒来（HeroController.cs:7215）。
        pd.respawnType = 1;
    }

    /// <summary>
    /// 每次进入神居存档补一遍满配：数值字段、全部工具、全部纹章和纹章上锁着的槽。已经有的不变，不弹获得提示。
    /// 解锁时游戏会排成就，神居存档里都被拦下（AchievementGate）。
    /// </summary>
    /// <returns>改了多少项（0 = 本来就是满配）。</returns>
    internal static int ApplyKit(PlayerData pd)
    {
        int fields = ApplyFields(pd);
        // 读档时已经写进去的也算（接管时照样存一次档）。
        if (ReferenceEquals(loadApplied, pd))
        {
            fields += loadChanges;
        }
        loadApplied = null;
        loadChanges = 0;
        int tools = kitTools ? UnlockTools() : 0;
        int crests = kitCrests ? UnlockCrests() : 0;
        int slots = kitCrests ? UnlockCrestSlots() : 0;
        int collectables = ApplyCollectables(pd);
        int liquids = RefillDepletedLiquids();
        GodhomePlugin.Log.LogInfo($"[Godhome] 满配 / kit applied: {fields} 个字段, 新解锁工具 / tools {tools}, 新解锁纹章 / crests {crests}, 新开的纹章槽 / crest slots {slots}, 收集物 / collectables {collectables}, 补药液 / liquids {liquids}");
        return fields + tools + crests + slots + collectables + liquids;
    }

    /// <summary>读档时（ApplyFieldsOnLoad）写进去的是哪份数据、改了几项：接管时 ApplyKit 算进去。</summary>
    private static PlayerData? loadApplied;
    private static int loadChanges;

    /// <summary>读进的不是神居存档：丢掉上一份神居存档读档时的记录（没走到接管就回标题时，它还拿着那份数据）。</summary>
    internal static void ForgetLoad()
    {
        loadApplied = null;
        loadChanges = 0;
    }

    /// <summary>
    /// 读进神居存档时（标题画面，SetLoadedGameData 之后，见 NewGamePatches.cs 的 GodhomeLoadPatch）先写满配的数值字段。
    /// 主要是 bindCutscenePlayed：HUD 要它为真才画血、丝轴（以前的神居存档里是假，进游戏前不补上 HUD 就一直不出来）。
    /// 工具、纹章照旧进游戏后（ApplyKit）再解锁。
    /// </summary>
    internal static void ApplyFieldsOnLoad(PlayerData pd)
    {
        bool hudWaiting = !pd.bindCutscenePlayed;
        int n = ApplyFields(pd);
        loadApplied = pd;
        loadChanges = n;
        GodhomePlugin.Log.LogInfo($"[Godhome] 读进神居存档 / godhome save loaded: 满配字段 / kit fields set {n}" +
            (hudWaiting && pd.bindCutscenePlayed ? "（HUD 不再等开场 / the HUD no longer waits for the opening）" : ""));
    }

    private static int ApplyFields(PlayerData pd)
    {
        int changed = 0;
        foreach (KeyValuePair<string, JToken> kv in kitFields)
        {
            FieldInfo? f = BossCatalog.PlayerDataField(kv.Key);
            if (f == null)
            {
                continue;
            }
            try
            {
                object? v = kv.Value.ToObject(f.FieldType);
                if (!Equals(f.GetValue(pd), v))
                {
                    f.SetValue(pd, v);
                    changed++;
                }
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 满配字段设置失败 / failed to set kit field {kv.Key}: {e.Message}");
            }
        }
        // 面具用游戏自己的函数加，maxHealthBase 和 maxHealth 一起变（PlayerData.AddToMaxHealth）。
        if (kitMaxHealthBase > 0 && pd.maxHealthBase < kitMaxHealthBase)
        {
            pd.AddToMaxHealth(kitMaxHealthBase - pd.maxHealthBase);
            changed++;
        }
        // 旧版的无限储备可能超过 800。读档只裁掉多出的碎片，已经花掉的不补回。
        if (pd.ShellShards > GodhomeResources.FullShards)
        {
            pd.ShellShards = GodhomeResources.FullShards;
            changed++;
        }
        changed += GodhomeResources.RefillRosaries(pd);
        return changed;
    }

    /// <summary>解锁全部工具（含灵丝技能），不弹提示。后来的版本会替换掉的旧版本照游戏的规则锁上（ToolItem.getReplaces）。</summary>
    private static int UnlockTools()
    {
        int n = 0;
        var unlocked = new List<string>();
        try
        {
            PlayerData pd = PlayerData.instance;
            pd.SeenToolGetPrompt = true;
            pd.SeenToolWeaponGetPrompt = true;
            List<ToolItem> all = ToolItemManager.GetAllTools().Where(t => t != null).ToList();
            // 先收集会被高级版本替换掉的旧工具：避免先解锁旧版再立刻锁回，导致每次读档都误记变更并触发多余写盘。
            var replaced = new HashSet<ToolItem>();
            var replacers = new List<(ToolItem Old, ToolItem New)>();
            foreach (ToolItem t in all)
            {
                ToolItem? old = Traverse.Create(t).Field("getReplaces").GetValue<ToolItem>();
                if (old != null)
                {
                    replaced.Add(old);
                    replacers.Add((old, t));
                }
            }
            foreach (ToolItem t in all)
            {
                if (t.IsUnlocked || replaced.Contains(t))
                {
                    continue;
                }
                t.SetUnlockedTestsComplete();
                t.Unlock(null, ToolItem.PopupFlags.None);
                n++;
                unlocked.Add(t.name);
            }
            // 已解锁且尚未隐藏的被替换旧版本：换成新版本并锁回。
            // 注意 ToolItem.Lock() 只设 IsHidden = true 不清 IsUnlocked，必须用 IsUnlockedNotHidden 避免每次读档重复触发锁回与写盘。
            foreach ((ToolItem old, ToolItem newer) in replacers)
            {
                if (newer.IsUnlocked && old.IsUnlockedNotHidden)
                {
                    ToolItemManager.ReplaceToolEquips(old, newer);
                    old.Lock();
                    n++;
                    GodhomePlugin.Log.LogInfo($"[Godhome]   {old.name} 被 {newer.name} 替换，锁上 / replaced by {newer.name}, locked");
                }
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 解锁工具出错 / unlocking tools failed: {e}");
        }
        if (unlocked.Count > 0)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome]   新解锁工具 / tools unlocked: {string.Join(", ", unlocked)}");
        }
        return n;
    }

    /// <summary>解锁全部不隐藏的纹章（升级版会连带解锁前一版，ToolCrest.Unlock），加上额外的蓝、黄槽（kit.json）。</summary>
    private static int UnlockCrests()
    {
        int n = 0;
        var unlocked = new List<string>();
        try
        {
            foreach (ToolCrest c in ToolItemManager.GetAllCrests().Where(c => c != null))
            {
                if (c.IsHidden || c.IsUnlocked)
                {
                    continue;
                }
                c.Unlock();
                n++;
                unlocked.Add(c.name);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 解锁纹章出错 / unlocking crests failed: {e}");
        }
        if (unlocked.Count > 0)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome]   新解锁纹章 / crests unlocked: {string.Join(", ", unlocked)}");
        }
        return n;
    }

    /// <summary>
    /// 纹章上锁着的槽全部打开（玩家反馈“纹章的槽开不了”）。
    /// 槽锁没锁看存档里这个纹章的 Slots[i].IsUnlocked（反编译 InventoryToolCrestSlot.IsLocked）。
    /// 解锁纹章（ToolCrest.Unlock）只给不锁的槽设 true；锁着的（SlotInfo.IsLocked）要在长椅上用“记忆挂坠盒”一个个开
    /// （InventoryToolCrestSlot.UnlockHoldRoutine），神居存档里没有挂坠盒。已经装在槽里的工具不动。
    /// </summary>
    private static int UnlockCrestSlots()
    {
        int n = 0;
        var opened = new List<string>();
        try
        {
            foreach (ToolCrest c in ToolItemManager.GetAllCrests().Where(c => c != null && !c.IsHidden && c.IsUnlocked))
            {
                ToolCrest.SlotInfo[] infos = c.Slots ?? Array.Empty<ToolCrest.SlotInfo>();
                if (infos.Length == 0)
                {
                    continue;
                }
                ToolCrestsData.Data data = c.SaveData;
                List<ToolCrestsData.SlotData> list = data.Slots ?? new List<ToolCrestsData.SlotData>();
                bool changed = data.Slots == null;
                int k = 0;
                for (int i = 0; i < infos.Length; i++)
                {
                    if (i >= list.Count)
                    {
                        // 存档里少了的槽补上（开着的）。
                        list.Add(new ToolCrestsData.SlotData { IsUnlocked = true });
                        changed = true;
                        k += infos[i].IsLocked ? 1 : 0;
                        continue;
                    }
                    if (!list[i].IsUnlocked)
                    {
                        ToolCrestsData.SlotData s = list[i];
                        s.IsUnlocked = true;
                        list[i] = s;
                        changed = true;
                        k++;
                    }
                }
                if (changed)
                {
                    data.Slots = list;
                    c.SaveData = data;
                }
                if (k > 0)
                {
                    n += k;
                    opened.Add($"{c.name}×{k}");
                }
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 开纹章槽出错 / unlocking crest slots failed: {e}");
        }
        if (opened.Count > 0)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome]   新开的纹章槽 / crest slots unlocked: {string.Join(", ", opened)}");
        }
        return n;
    }

    /// <summary>
    /// 补齐神居终局战斗向收集物（如生质液腺 Plasmium Gland、永绽花 White Flower）：
    /// 静默写入，不弹拾取提示、不发成就；只在当前神居存档里生效。
    /// </summary>
    private static int ApplyCollectables(PlayerData pd)
    {
        if (!IsGodhome(pd) || kitCollectables.Count == 0 || pd.Collectables == null)
        {
            return 0;
        }
        int changed = 0;
        var added = new List<string>();
        try
        {
            foreach (KeyValuePair<string, int> kv in kitCollectables)
            {
                string name = kv.Key;
                int want = kv.Value;
                CollectableItemsData.Data data = pd.Collectables.GetData(name);
                if (data.Amount >= want)
                {
                    continue;
                }
                int delta = want - data.Amount;
                CollectableItem? item = CollectableItemManager.GetItemByName(name);
                if (item != null && ReferenceEquals(pd, PlayerData.instance))
                {
                    CollectableItemManager.AddItem(item, delta);
                }
                else
                {
                    data.Amount = want;
                    pd.Collectables.SetData(name, data);
                }
                changed++;
                added.Add($"{name}×{want}");
            }
            if (changed > 0)
            {
                CollectableItemManager.IncrementVersion();
                ToolItemManager.ReportAllBoundAttackToolsUpdated();
                GodhomePlugin.Log.LogInfo($"[Godhome]   补齐收集物 / collectables granted: {string.Join(", ", added)}");
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 补齐收集物出错 / granting collectables failed: {e}");
        }
        return changed;
    }

    /// <summary>接管时若药液类工具（如跳蚤秘酿）的储液已被旧版无前作长椅耗空，兜底补满一次。</summary>
    private static int RefillDepletedLiquids()
    {
        int n = 0;
        try
        {
            foreach (ToolItem tool in ToolItemManager.GetAllTools())
            {
                if (tool is ToolItemStatesLiquid liquid && liquid.IsUnlocked && !liquid.HasInfiniteRefills && liquid.LiquidSavedData.RefillsLeft <= 0)
                {
                    liquid.RefillRefills(false);
                    n++;
                }
            }
            if (n > 0)
            {
                ToolItemManager.ReportAllBoundAttackToolsUpdated();
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 补药液储液失败 / refilling depleted liquids failed: {e.Message}");
        }
        return n;
    }
}

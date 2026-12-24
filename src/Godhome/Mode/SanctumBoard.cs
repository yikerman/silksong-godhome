using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Godhome;

internal sealed class SanctumBoard : InteractableBase
{
    private static string? updatedId;
    private static string? lastId;

    internal static void MarkUpdated(string bossId) => updatedId = bossId;
    internal static void ResetFocus() => lastId = updatedId = null;

    internal readonly MenuClone Menu = new("Sanctum Records", dimAlpha: 0.91f);
    private readonly List<BossDef> entries = new();
    private RecordGrid? grid;
    private int selected;
    private Action? close;

    public override string InteractLabelDisplay => "LOOM_RECORDS";
    internal int RowCount => grid?.Count ?? entries.Count;
    internal BossDef Current => entries[selected];

    internal static void Prepare(Transform parent, float x, float floor)
    {
        // 目录载入失败时没有可选目标，不能先让交互组件接管玩家操作。
        if (!StatueCatalog.All.Exists(statue => statue.Variants.Count > 0))
            return;
        var go = new GameObject("Sanctum Records") { layer = Sanctum.InteractLayer };
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, floor, 0f);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(3.2f, 4f);
        box.offset = Vector2.up * 2f;
        var marker = new GameObject("Prompt Marker");
        marker.transform.SetParent(go.transform, false);
        marker.transform.localPosition = Vector3.up * 5.1f;
        var board = go.AddComponent<SanctumBoard>();
        foreach (StatueDef statue in StatueCatalog.All)
            board.entries.AddRange(statue.Variants);
        board.PromptMarker = marker.transform;
        board.InteractLabel = PromptLabels.Inspect;

        SanctumLayout.Glow(parent, x, floor + 3.4f, 1.6f, 9f, 12f, SanctumLayout.Gold(0.37f));
        SanctumLayout.PutBottom(parent, "weave", "furniture__0030_loom_shelf", x, floor - 0.14f, 1.1f, 0.82f, 0.76f, SanctumLayout.Stone);
        SanctumLayout.PutBottom(parent, "weave", "weaver_scroll_pile_type_02", x, floor, 0.94f, 0.6f, 0.66f, SanctumLayout.Stone);
        SanctumLayout.PutBottom(parent, "weave", "weaver_shrine_statues_0001_1_short", x, floor - 0.2f, 0.85f, 0.61f, 0.73f, SanctumLayout.Stone);
        for (int i = -1; i <= 1; i++)
            SanctumLayout.Put(parent, "weave", "weaver_heat_lamp_core_anim0000", x + i * 0.75f,
                floor + 3f - Mathf.Abs(i) * 0.27f, 0.7f, 0.48f, 0f, new Color(1f, 0.84f, 0.5f));
    }

    public override void Interact()
    {
        if (ModeController.Instance?.State != LoomState.Lobby || LoomUI.Instance == null || Sanctum.InteractionBlocked)
            return;
        DisableInteraction();
        RecordControlVersion();
        LoomUI.Instance.OpenSummary(this);
    }

    internal void Release()
    {
        close = null;
        EnableInteraction();
    }

    private void OnDestroy() => Menu.Destroy("leaving sanctum");

    internal void Tick()
    {
        // 画布在菜单中途卸载时，先让 MenuClone 清理，LoomUI 接手文本回退。
        Menu.Tick(grid?.Focus);
        if (Menu.Open)
            grid!.Tick();
    }

    internal int Show(MonoBehaviour runner, Action cancel)
    {
        close = cancel;
        // 只给下一次主动查看的玩家定位。之后保留实际浏览位置，包括换场后重建的记录碑。
        string? focusId = updatedId ?? lastId;
        Select(Math.Max(0, entries.FindIndex(b => b.Id == focusId)));
        updatedId = null;
        if (!Menu.Ensure(Build, out _))
            return 0;
        try
        {
            Menu.Title!.text = L.Get("HALL_SUMMARY");
            grid!.Open(selected);
            return Menu.Show(runner, input: true);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] Challenge records unavailable: {e}");
            Menu.ForceClose("records setup failed");
            return 0;
        }
    }

    private bool Build(GameObject go, MenuScreen ms)
    {
        grid = new RecordGrid(Menu, go, ms, entries, Select, () => close?.Invoke());
        return true;
    }

    private void Select(int index)
    {
        selected = index;
        lastId = Current.Id;
    }

    internal const int VisibleRows = 9;

    internal void BrowseFallback(int move)
    {
        if (move != 0)
            Select(Mathf.Clamp(selected + move, 0, entries.Count - 1));
    }

    internal bool DrawFallback(float width, Texture2D panel, GUIStyle title, GUIStyle row, GUIStyle active, GUIStyle cancel)
    {
        GUI.DrawTexture(new Rect(24f, 24f, width - 48f, 1032f), panel);
        GUI.Label(new Rect(0f, 36f, width, 66f), L.Get("HALL_SUMMARY"), title);
        float split = width * 0.48f;
        var cell = new GUIStyle(row) { fontSize = 26, wordWrap = true };
        var focus = new GUIStyle(active) { fontSize = 26, wordWrap = true };
        int first = Mathf.Clamp(selected - VisibleRows / 2, 0, Math.Max(0, entries.Count - VisibleRows));
        for (int i = first; i < Math.Min(entries.Count, first + VisibleRows); i++)
        {
            var rect = new Rect(56f, 130f + (i - first) * 86f, split - 90f, 82f);
            if (GUI.Button(rect, entries[i].DisplayName, i == selected ? focus : cell))
                Select(i);
        }
        if (Event.current.type == EventType.ScrollWheel)
        {
            BrowseFallback((int)Mathf.Sign(Event.current.delta.y));
            Event.current.Use();
        }
        if (GUI.Button(new Rect(60f, 914f, 92f, 62f), "<", cancel))
            BrowseFallback(-VisibleRows);
        if (GUI.Button(new Rect(split - 130f, 914f, 92f, 62f), ">", cancel))
            BrowseFallback(VisibleRows);
        GUI.Label(new Rect(153f, 914f, split - 284f, 62f), $"{selected + 1} / {entries.Count}", cancel);

        float right = width - split - 56f;
        GUI.Label(new Rect(split, 148f, right, 140f), Current.DisplayName, new GUIStyle(title) { wordWrap = true });
        string[] records = TierRecordHint.Read(Current);
        for (int i = 0; i < records.Length; i++)
        {
            string stats = records[i].Length != 0 ? records[i] : L.Get("REC_NONE");
            GUI.Label(new Rect(split, 325f + i * 180f, right, 146f), $"<color=#ffe4a2>{L.Get("TIER_" + i)}</color>\n{stats}", cell);
        }
        return GUI.Button(new Rect(width / 2f - 120f, 974f, 240f, 64f), L.Get("CH_CANCEL"), cancel);
    }
}

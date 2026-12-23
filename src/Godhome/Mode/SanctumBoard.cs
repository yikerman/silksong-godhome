using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Godhome;

internal sealed class SanctumBoard : InteractableBase
{
    internal readonly MenuClone Menu = new("Sanctum Records");
    private readonly List<(string Name, int Tier)> entries = new();
    private readonly List<(Text Name, Text Tier)> rows = new();
    private MenuButton? back;
    private Action? close;
    internal int RowCount => rows.Count;
    public override string InteractLabelDisplay => "LOOM_RECORDS";
    private const int Columns = 3;
    private int RowsPerColumn => Math.Max(1, (entries.Count + Columns - 1) / Columns);

    internal static void Prepare(Transform parent, float x, float floor)
    {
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

    internal void Tick() => Menu.Tick(back);

    internal int Show(MonoBehaviour runner, Action cancel)
    {
        close = cancel;
        entries.Clear();
        var records = GodhomePlugin.Instance.Records.Bosses;
        foreach (StatueDef statue in StatueCatalog.All)
        {
            foreach (BossDef boss in statue.Variants)
            {
                int tier = -1;
                if (records.TryGetValue(boss.Id, out BossRecord? record) && record != null)
                    for (int i = 2; i >= 0; --i)
                        if (record.ClearsAt(i) > 0)
                        {
                            tier = i;
                            break;
                        }
                entries.Add((boss.DisplayName, tier));
            }
        }
        if (!Menu.Ensure(Build, out _) || rows.Count != entries.Count)
            return 0;
        Menu.Title!.text = L.Get("HALL_SUMMARY");
        for (int i = 0; i < entries.Count; i++)
        {
            (string name, int tier) = entries[i];
            rows[i].Name.text = name;
            rows[i].Name.color = tier >= 0 ? Color.white : new Color(0.72f, 0.72f, 0.78f);
            rows[i].Tier.text = Label(tier);
            rows[i].Tier.color = tier == 2 ? new Color(1f, 0.84f, 0.5f) : new Color(0.8f, 0.81f, 0.87f);
        }
        return Menu.Show(runner, input: true);
    }

    private static string Label(int tier) => tier < 0 ? "—" : L.Get("TIER_" + tier);

    private bool Build(GameObject go, MenuScreen ms)
    {
        Transform content = go.transform.Find("Content");
        Text template = content.Find("NormalButton/DescriptionText").GetComponent<Text>();
        back = go.transform.Find("Controls/ApplyButton").GetComponent<MenuButton>();
        MenuClone.Hook(back, () => close?.Invoke(), () => close?.Invoke());
        MenuClone.Link(back, null, null);
        Menu.FirstSelect = () => back;
        ms.defaultHighlight = ms.backButton = back;
        rows.Clear();
        int count = RowsPerColumn;
        float step = Mathf.Min(52f, 835f / count);
        var columns = new RectTransform[Columns];
        for (int i = 0; i < Columns; i++)
        {
            var col = new GameObject("Records " + i, typeof(RectTransform)) { layer = go.layer };
            columns[i] = (RectTransform)col.transform;
            columns[i].SetParent(go.transform, false);
            Menu.Motion.Add(columns[i], Vector2.down * 38f, 0.045f * i);
        }
        for (int i = 0; i < entries.Count; i++)
        {
            float x = (i / count - 1) * 710f;
            float y = (0.5f * (count - 1) - i % count) * step;
            Text Cell(float center, float width, TextAnchor anchor)
            {
                int size = Mathf.Min(31, Mathf.FloorToInt(step * 0.76f));
                Text t = MenuClone.CloneText(template, columns[i / count], "Record", new Vector2(center, y),
                    new Vector2(width, step), size, anchor);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Math.Min(17, size);
                t.resizeTextMaxSize = size;
                t.verticalOverflow = VerticalWrapMode.Truncate;
                return t;
            }
            rows.Add((Cell(x - 116f, 410f, TextAnchor.MiddleLeft), Cell(x + 212f, 218f, TextAnchor.MiddleRight)));
        }
        content.gameObject.SetActive(false);
        return true;
    }

    internal bool DrawFallback(float width, Texture2D panel, GUIStyle title, GUIStyle row, GUIStyle cancel)
    {
        GUI.DrawTexture(new Rect(24f, 24f, width - 48f, 1032f), panel);
        GUI.Label(new Rect(0f, 36f, width, 66f), L.Get("HALL_SUMMARY"), title);
        int count = RowsPerColumn;
        float step = 830f / count, col = (width - 100f) / Columns;
        var left = new GUIStyle(row) { fontSize = Mathf.Min(23, (int)(step * 0.68f)), clipping = TextClipping.Clip };
        var right = new GUIStyle(left) { alignment = TextAnchor.MiddleRight };
        for (int i = 0; i < entries.Count; i++)
        {
            float x = 50f + (i / count) * col, y = 120f + (i % count) * step;
            GUI.Label(new Rect(x, y, col * 0.66f, step), entries[i].Name, left);
            GUI.Label(new Rect(x + col * 0.66f, y, col * 0.34f, step), Label(entries[i].Tier), right);
        }
        return GUI.Button(new Rect(width / 2f - 120f, 970f, 240f, 64f), L.Get("CH_CANCEL"), cancel);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

// 选中对象始终是对应形态的按钮。滚动只改变视口里的位置，不重绑定按钮或改变导航目标。
internal sealed class RecordGrid
{
    private const int Columns = 4;
    private const int Rows = 4;
    private const float Pitch = 198f;
    private const float Axis = -568f;
    private const float CenterY = -45f;
    private const float DetailX = 504f;
    private readonly MenuClone menu;
    private readonly Action<int> onSelected;
    private readonly Action cancel;
    private readonly RecordTile[] tiles;
    private readonly MenuButton back;
    private readonly RectTransform list;
    private readonly Image up;
    private readonly Image down;
    private readonly RectTransform cursor;
    private readonly RectTransform thumb;
    private readonly Image portrait;
    private readonly Text name;
    private readonly Text subtitle;
    private readonly Text count;
    private readonly Text summary;
    private readonly Text heading;
    private readonly Text wins;
    private readonly Text time;
    private readonly (Text Tier, Text Wins, Text Best)[] scores = new (Text, Text, Text)[3];
    private readonly MenuMotion.Part portraitMotion;
    private readonly MenuMotion.Part[] corners = new MenuMotion.Part[4];
    private int current;
    private int top;
    private float scrollOrigin;
    private float started;
    private int lastTickSound = -1;

    internal int Count => tiles.Length;
    internal Selectable Focus => tiles[current];

    private int LastRow => Math.Max(0, (tiles.Length - 1) / Columns + 1 - Rows);

    internal RecordGrid(MenuClone menu, GameObject root, MenuScreen screen, IReadOnlyList<BossDef> entries,
        Action<int> onSelected, Action cancel)
    {
        this.menu = menu;
        this.onSelected = onSelected;
        this.cancel = cancel;
        Transform content = root.transform.Find("Content");
        Text template = content.Find("NormalButton/DescriptionText").GetComponent<Text>();
        content.gameObject.SetActive(false);
        back = root.transform.Find("Controls/ApplyButton").GetComponent<MenuButton>();
        MenuClone.Hook(back, cancel, cancel);
        screen.backButton = back;
        menu.FirstSelect = () => Focus;

        Text Label(string id, float x, float y, float width, int size)
        {
            var t = MenuClone.CloneText(template, root.transform, id, new Vector2(x, y),
                new Vector2(width, size * 1.6f), size, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 28;
            t.resizeTextMaxSize = size;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        Image Art(string id, float x, float y, float w, float h, string atlas, string key, Color tint)
        {
            var image = MenuClone.AddImage(root.transform, id, new Vector2(x, y), new Vector2(w, h), root.layer);
            image.sprite = SanctumArt.Get(atlas, key);
            image.enabled = image.sprite != null;
            image.color = tint;
            return image;
        }

        Image Arrow(int direction)
        {
            var hit = MenuClone.AddImage(root.transform, direction > 0 ? "Down" : "Up",
                new Vector2(Axis, CenterY - direction * 434f), new Vector2(192f, 72f), root.layer);
            hit.raycastTarget = true;
            hit.color = Color.clear;
            hit.enabled = true;
            var arrow = MenuClone.AddImage(hit.transform, "Arrow", Vector2.zero, new Vector2(58f, 44f), root.layer);
            arrow.sprite = SanctumArt.Get("ui", "RT_LT_arrow");
            arrow.enabled = arrow.sprite != null;
            arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f * direction);
            var button = hit.gameObject.AddComponent<RecordArrow>();
            button.Page = () => Scroll(direction * Rows);
            button.Glyph = arrow;
            return hit;
        }

        Art("Rail", -84f, CenterY, 6f, 741f, "ui", "scrollbar_single", new Color(0.78f, 0.81f, 0.91f, 0.25f)).preserveAspect = false;
        thumb = Art("Progress", -84f, CenterY, 35f, 88f, "ui", "scrollbar_fleur_new", Color.white).rectTransform;
        up = Arrow(-1);
        down = Arrow(1);
        root.AddComponent<RecordScroll>().Move = Scroll;
        var view = new GameObject("Portraits", typeof(RectTransform), typeof(RectMask2D)) { layer = root.layer };
        var viewport = (RectTransform)view.transform;
        viewport.SetParent(root.transform, false);
        viewport.anchoredPosition = new Vector2(Axis, CenterY);
        viewport.sizeDelta = new Vector2(914f, Pitch * Rows);
        view.GetComponent<RectMask2D>().softness = new Vector2Int(0, 13);
        list = (RectTransform)new GameObject("Entries", typeof(RectTransform)) { layer = root.layer }.transform;
        list.SetParent(viewport, false);
        list.sizeDelta = viewport.sizeDelta;
        tiles = new RecordTile[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            Vector2 pos = new((i % Columns - 1.5f) * 218f, (1.5f - i / Columns) * Pitch);
            tiles[i] = RecordTile.Build(list, pos, this, i, entries[i], template);
        }
        for (int i = 0; i < tiles.Length; i++)
        {
            MenuClone.Link(tiles[i], i >= Columns ? tiles[i - Columns] : back,
                i + Columns < tiles.Length ? tiles[i + Columns] : back,
                i > 0 ? tiles[i - 1] : back, i + 1 < tiles.Length ? tiles[i + 1] : back);
        }
        cursor = (RectTransform)new GameObject("Selection", typeof(RectTransform)) { layer = root.layer }.transform;
        cursor.SetParent(list, false);
        for (int i = 0; i < corners.Length; i++)
        {
            int x = i % 2 == 0 ? -1 : 1;
            int y = i < 2 ? 1 : -1;
            var corner = MenuClone.AddImage(cursor, "Corner", new Vector2(x * 63f, y * 55f), new Vector2(66f, 66f), root.layer);
            corner.sprite = SanctumArt.Get("inventory", "Inv_0014_selection_cursor");
            corner.enabled = corner.sprite != null;
            corner.rectTransform.localScale = new Vector3(-x, y, 1f);
            corners[i] = menu.Motion.Add(corner.rectTransform, new Vector2(-16f, 12f), scale: 1.12f, initialAlpha: 0.75f);
        }
        count = Label("Position", Axis, -580f, 600f, 39);
        count.color = new Color(0.83f, 0.84f, 0.92f);

        Art("Aura", DetailX, 216f, 780f, 585f, "core_glows", "white_light", new Color(0.69f, 0.81f, 1f, 0.46f));
        portrait = MenuClone.AddImage(root.transform, "Effigy", new Vector2(DetailX, 225f), new Vector2(730f, 336f), root.layer);
        portraitMotion = menu.Motion.Add(portrait.rectTransform, Vector2.up * 18f, scale: 0.94f, initialAlpha: 0.55f);
        name = Label("Enemy", DetailX, -4f, 1120f, 54);
        subtitle = Label("Variant", DetailX, -76f, 1130f, 39);
        subtitle.color = new Color(0.94f, 0.84f, 0.68f);
        Art("Divider", DetailX, -139f, 821f, 3.5f, "ui", "Inv_0017_divider", new Color(1f, 1f, 1f, 0.57f)).preserveAspect = false;
        heading = Label("Difficulty", DetailX - 255f, -204f, 392f, 36);
        wins = Label("Victories", DetailX + 61f, -204f, 282f, 36);
        time = Label("Time", DetailX + 315f, -204f, 290f, 36);
        heading.color = wins.color = time.color = new Color(0.79f, 0.81f, 0.89f);
        for (int i = 0; i < scores.Length; i++)
        {
            float y = -284f - 86f * i;
            var tier = Label("Tier " + i, DetailX - 255f, y, 392f, 43);
            var victories = Label("Wins " + i, DetailX + 61f, y, 276f, 44);
            var best = Label("Best " + i, DetailX + 315f, y, 284f, 44);
            scores[i] = (tier, victories, best);
        }
        summary = Label("Total", DetailX, -580f, 790f, 39);
        summary.color = subtitle.color;
    }

    internal void Open(int index)
    {
        heading.text = L.Get("REC_TIER");
        wins.text = L.Get("REC_WON");
        time.text = L.Get("REC_BEST");
        int completed = 0;
        var records = GodhomePlugin.Instance.Records.Bosses;
        foreach (var tile in tiles)
            if (tile.Refresh(records))
                completed++;
        summary.text = L.F("REC_TOTAL", completed, tiles.Length);
        current = -1;
        top = Mathf.Clamp(index / Columns - 1, 0, LastRow);
        list.anchoredPosition = new Vector2(0f, top * Pitch);
        Show(index);
    }

    private void Show(int index)
    {
        if (current == index)
            return;
        if (current >= 0)
            tiles[current].Focus(false);
        current = index;
        onSelected(index);
        RecordTile tile = tiles[index];
        tile.Focus(true);
        BossDef boss = tile.Boss;
        name.text = L.IsChinese ? boss.NameZh : boss.NameEn;
        string? variant = L.IsChinese ? boss.VariantZh : boss.VariantEn;
        subtitle.text = string.IsNullOrEmpty(variant) ? boss.Region.Replace("<br>", "").Trim() : variant;
        count.text = $"{index + 1}   /   {tiles.Length}";
        thumb.anchoredPosition = new Vector2(-84f, CenterY + 333f - 666f * current / Math.Max(1, tiles.Length - 1));
        portrait.sprite = tile.Portrait;
        portrait.enabled = tile.Portrait != null;
        portraitMotion.Enter();
        cursor.anchoredPosition = tile.Position + Vector2.up * 9f;
        foreach (var corner in corners)
            corner.Enter();

        GodhomePlugin.Instance.Records.Bosses.TryGetValue(boss.Id, out BossRecord? record);
        for (int i = 0; i < scores.Length; i++)
        {
            var score = new TierScore(record, i);
            var row = scores[i];
            row.Tier.text = L.Get("TIER_" + i);
            row.Wins.text = score.Wins.ToString();
            row.Best.text = score.Best ?? "—";
            row.Tier.color = row.Wins.color = row.Best.color = score.Cleared ? TierRecordHint.Accent(i) : new Color(0.72f, 0.74f, 0.81f);
        }
        int rowIndex = index / Columns;
        SetTop(Mathf.Clamp(top, rowIndex - Rows + 1, rowIndex));
        MenuClone.Link(back, tile, tiles[0]);
    }

    private void SetTop(int first)
    {
        if (first != top)
        {
            top = first;
            scrollOrigin = list.anchoredPosition.y;
            started = Time.unscaledTime;
        }
        up.gameObject.SetActive(top > 0);
        down.gameObject.SetActive(top < LastRow);
    }

    internal void Tick()
    {
        var selected = EventSystem.current?.currentSelectedGameObject;
        bool showCursor = selected != back.gameObject;
        if (cursor.gameObject.activeSelf != showCursor)
            cursor.gameObject.SetActive(showCursor);
        float destination = top * Pitch;
        if (Mathf.Approximately(list.anchoredPosition.y, destination))
            return;
        float t = menu.Motion.Reduced ? 1f : Mathf.Clamp01((Time.unscaledTime - started) / 0.19f);
        list.anchoredPosition = Vector2.up * Mathf.Lerp(scrollOrigin, destination, 1f - (1f - t) * (1f - t));
    }

    internal void FocusTile(int index)
    {
        if (!menu.Open)
            return;
        if (current != index && lastTickSound != Time.frameCount)
        {
            MenuClone.Sound(0);
            lastTickSound = Time.frameCount;
        }
        Show(index);
    }

    internal void Cancel()
    {
        MenuClone.Sound(2);
        cancel();
    }

    private void Scroll(int direction)
    {
        if (menu.State != MenuClone.Phase.Open)
            return;
        int next = Mathf.Clamp(top + direction, 0, LastRow);
        int target = Math.Min(tiles.Length - 1, current + (next - top) * Columns);
        SetTop(next);
        tiles[target].Select();
    }
}

internal sealed class RecordArrow : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    internal Action Page = null!;
    internal Image Glyph = null!;
    public void OnPointerClick(PointerEventData eventData) => Page();
    public void OnPointerEnter(PointerEventData eventData) => Glyph.color = new Color(1f, 0.83f, 0.49f);
    public void OnPointerExit(PointerEventData eventData) => Glyph.color = Color.white;
}

internal sealed class RecordScroll : MonoBehaviour, IScrollHandler
{
    internal Action<int> Move = null!;
    public void OnScroll(PointerEventData eventData) => Move(Math.Sign(-eventData.scrollDelta.y));
}

internal sealed class RecordTile : Selectable, ICancelHandler, ISubmitHandler, IPointerClickHandler
{
    private readonly Image[] lights = new Image[3];
    private RecordGrid grid = null!;
    internal BossDef Boss { get; private set; } = null!;
    private int index;
    private Image halo = null!;
    private Image artwork = null!;
    internal Sprite? Portrait => artwork.sprite;
    internal Vector2 Position => ((RectTransform)transform).anchoredPosition;

    internal static RecordTile Build(RectTransform parent, Vector2 pos, RecordGrid grid, int index, BossDef boss, Text template)
    {
        int layer = parent.gameObject.layer;
        var hit = MenuClone.AddImage(parent, boss.Id, pos, new Vector2(214f, 197f), layer);
        hit.raycastTarget = true;
        hit.color = Color.clear;
        hit.enabled = true;
        var tile = hit.gameObject.AddComponent<RecordTile>();
        tile.grid = grid;
        tile.index = index;
        tile.Boss = boss;
        tile.transition = Transition.None;
        tile.halo = MenuClone.AddImage(hit.transform, "Glow", Vector2.up * 12f, new Vector2(232f, 220f), layer);
        tile.halo.sprite = SanctumArt.Get("core_glows", "white_light");
        Image art = tile.artwork = MenuClone.AddImage(hit.transform, "Portrait", Vector2.up * 12f, new Vector2(149f, 137f), layer);
        art.sprite = Sanctum.CarvedStatue(boss) ?? Sanctum.JournalSprite(boss);
        art.enabled = art.sprite != null;
        if (!art.enabled)
            MenuClone.CloneText(template, hit.transform, "Index", Vector2.zero, new Vector2(155f, 72f), 45, TextAnchor.MiddleCenter).text = (index + 1).ToString();
        for (int i = 0; i < tile.lights.Length; i++)
            tile.lights[i] = MenuClone.AddImage(hit.transform, "Mark " + i, new Vector2((i - 1) * 32f, -72f), new Vector2(29f, 29f), layer);
        return tile;
    }

    internal bool Refresh(IReadOnlyDictionary<string, BossRecord> records)
    {
        Focus(false);
        records.TryGetValue(Boss.Id, out BossRecord? record);
        bool any = false;
        for (int i = 0; i < lights.Length; i++)
        {
            bool lit = record != null && record.ClearsAt(i) > 0;
            any |= lit;
            Image light = lights[i];
            light.sprite = SanctumArt.Get("inventory", lit ? "quest_dot_full" : "quest_dot_empty");
            light.enabled = light.sprite != null;
            light.color = lit ? TierRecordHint.Accent(i) : new Color(0.58f, 0.62f, 0.72f);
        }
        return any;
    }

    internal void Focus(bool selected)
    {
        halo.enabled = halo.sprite != null;
        halo.color = new Color(0.63f, 0.82f, 1f, selected ? 0.52f : 0.17f);
        artwork.color = selected ? Color.white : new Color(0.96f, 0.98f, 1f);
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        grid.FocusTile(index);
    }

    public void OnCancel(BaseEventData eventData) => grid.Cancel();
    public void OnSubmit(BaseEventData eventData) => navigation.selectOnRight?.Select();
    public void OnPointerClick(PointerEventData eventData) => Select();
}

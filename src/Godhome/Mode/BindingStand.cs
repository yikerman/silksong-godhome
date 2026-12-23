using UnityEngine;

namespace Godhome;

internal sealed class BindingStand : InteractableBase
{
    private readonly SpriteRenderer?[] marks = new SpriteRenderer?[PantheonMenu.Order.Length];
    private readonly SpriteRenderer?[] seals = new SpriteRenderer?[PantheonMenu.Order.Length];
    private float top;

    public override string InteractLabelDisplay => "LOOM_BINDINGS";

    internal static void Prepare(Transform parent, float x, float floor)
    {
        var go = new GameObject("Godhome Binding Stand") { layer = Sanctum.InteractLayer };
        Transform t = go.transform;
        t.SetParent(parent, false);
        t.position = new Vector3(x, floor, 0f);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(3.2f, 4f);
        box.offset = Vector2.up * 2f;
        Transform marker = new GameObject("Prompt Marker").transform;
        marker.SetParent(t, false);
        marker.localPosition = Vector3.up * 5.2f;
        var stand = go.AddComponent<BindingStand>();
        stand.PromptMarker = marker;
        stand.InteractLabel = PromptLabels.Inspect;

        var plinth = SanctumLayout.PutBottom(t, "weave", "weaver_shrine_statues_0001_1", x, floor, 0.85f,
            4.4f / 9.73f, 0f, SanctumLayout.Stone);
        stand.top = plinth != null ? plinth.bounds.max.y : floor + 1.25f;
        SanctumLayout.Glow(t, x, floor + 2.8f, 1.55f, 8.4f, 10.2f, new Color(0.48f, 0.69f, 1f, 0.39f));
        SanctumLayout.Put(t, "weave", "weave_world_loom_runes_0004_5", x, floor + 2.56f, 1.12f, 1.04f, 0.77f, SanctumLayout.Silk(0.57f));
        for (int i = 0; i < stand.seals.Length; i++)
        {
            stand.seals[i] = stand.Icon(i, PantheonMenu.IconAtlas, PantheonMenu.SealSprite, 1f, 1.1f, 0.83f);
        }
        GodhomeConfig.ThirdBinding.SettingChanged += stand.OnThirdBindingChanged;
        stand.Refresh(ModeController.Instance?.WorkshopBindings ?? Binding.None);
    }

    private SpriteRenderer? Icon(int index, string atlas, string name, float width, float height, float z)
    {
        var sprite = SanctumArt.Get(atlas, name);
        if (sprite == null)
        {
            return null;
        }
        float scale = Mathf.Min(width / sprite.bounds.size.x, height / sprite.bounds.size.y);
        float x = transform.position.x + (index - 1.5f) * 1.05f;
        return SanctumLayout.PutBottom(transform, atlas, name, x, top + (1.3f - height) / 2f, z, scale);
    }

    private void OnThirdBindingChanged(object sender, System.EventArgs e) =>
        Refresh(ModeController.Instance?.WorkshopBindings ?? Binding.None);

    private void OnDestroy() => GodhomeConfig.ThirdBinding.SettingChanged -= OnThirdBindingChanged;

    internal void Refresh(Binding bindings)
    {
        var icons = PantheonMenu.Icons;
        for (int i = 0; i < marks.Length; i++)
        {
            bool on = (bindings & PantheonMenu.Order[i]) != 0;
            var (atlas, name) = icons[i];
            var mark = marks[i];
            if (mark != null && mark.sprite.name != name)
            {
                Destroy(mark.gameObject);
                mark = null;
            }
            if (mark == null)
            {
                marks[i] = mark = Icon(i, atlas, name, 0.95f, 1f, 0.84f);
            }
            if (mark != null)
            {
                mark.color = on ? SanctumLayout.Gold(1f) : Color.gray;
            }
            if (seals[i] != null)
            {
                seals[i]!.enabled = on;
            }
        }
    }

    public override void Interact()
    {
        var mode = ModeController.Instance;
        if (mode?.State != LoomState.Lobby || LoomUI.Instance == null || Sanctum.InteractionBlocked)
        {
            return;
        }
        DisableInteraction();
        RecordControlVersion();
        LoomUI.Instance.OpenWorkshopBindings(this, mode.WorkshopBindings);
    }

    internal void Release() => EnableInteraction();
}

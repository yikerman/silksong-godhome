using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>手办屋入口的束缚台。底座借第一尊雕像的石台，只复制画面。</summary>
internal sealed class Hk1BindingStand : InteractableBase
{
    private readonly SpriteRenderer?[] marks = new SpriteRenderer?[4];
    private readonly SpriteRenderer?[] seals = new SpriteRenderer?[4];

    public override string InteractLabelDisplay => Hk1Lobby.Active ? base.InteractLabelDisplay : "LOOM_BINDINGS";

    internal static void Prepare(GameObject entrance, SpriteRenderer plinth)
    {
        // left1 在 (2, 9)，门内地面 y=5。束缚台在原有记录牌与第一尊雕像之间。
        Vector3 pos = entrance.transform.position;
        Create(entrance.scene, new Vector3(pos.x + 18.5f, pos.y - 4f, 0f), plinth, null);
    }

    internal static void PrepareSanctum(Transform parent, float x, float floor) =>
        Create(parent.gameObject.scene, new Vector3(x, floor, 0f), null, parent);

    private static void Create(Scene scene, Vector3 at, SpriteRenderer? plinth, Transform? parent)
    {
        var go = new GameObject("Godhome Binding Stand") { layer = parent != null ? Sanctum.InteractLayer : (int)GlobalEnums.PhysLayers.HERO_DETECTOR };
        SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.SetParent(parent, false);
        go.transform.position = at;
        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(3.2f, 4f);
        box.offset = new Vector2(0f, 2f);
        var marker = new GameObject("Prompt Marker");
        marker.transform.SetParent(go.transform, false);
        Hk1BindingStand stand = go.AddComponent<Hk1BindingStand>();
        stand.PromptMarker = marker.transform;
        stand.InteractLabel = PromptLabels.Inspect;

        // 石台与束缚图标必须在主角（z ≈ 0.004）之后渲染，否则经过四锁台时大黄蜂会被底座挡住。
        float plinthZ = plinth != null ? Mathf.Max(0.1f, plinth.transform.position.z) : 0.85f;
        SpriteRenderer? stone = null;
        if (plinth != null && plinth.sprite != null)
        {
            stone = stand.Put(plinth.sprite, "Plinth", 0f, 0f, 4.4f, z: plinthZ);
            stone.sharedMaterial = plinth.sharedMaterial;
            stone.sortingLayerID = plinth.sortingLayerID;
            stone.sortingOrder = plinth.sortingOrder;
        }
        else if (SanctumArt.Get("weave", "weaver_shrine_statues_0001_1") is Sprite baseSprite)
        {
            stone = stand.Put(baseSprite, "Plinth", 0f, 0f, 4.4f, z: plinthZ);
            stone.color = SanctumLayout.Stone;
            SanctumLayout.Glow(go.transform, at.x, at.y + 2.8f, 1.55f, 8.4f, 10.2f, new Color(0.48f, 0.69f, 1f, 0.39f));
            SanctumLayout.Put(go.transform, "weave", "weave_world_loom_runes_0004_5", at.x, at.y + 2.56f,
                1.12f, 1.04f, 0.77f, SanctumLayout.Silk(0.57f));
        }
        float top = stone != null ? stone.bounds.max.y - go.transform.position.y : 1.25f;
        marker.transform.localPosition = new Vector3(0f, parent == null ? top + 2f : 5.2f, 0f);
        ModeController.Instance?.StartCoroutine(stand.LoadMarks(stone, top, plinthZ));
    }

    private SpriteRenderer Put(Sprite sprite, string name, float x, float bottom, float width, float height = float.PositiveInfinity, float z = 0.1f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        float bw = Mathf.Max(0.01f, sprite.bounds.size.x);
        float bh = Mathf.Max(0.01f, sprite.bounds.size.y);
        float scale = Mathf.Min(width / bw, height / bh);
        go.transform.localScale = Vector3.one * scale;
        go.transform.localPosition = new Vector3(x - sprite.bounds.center.x * scale, bottom - sprite.bounds.min.y * scale, z);
        if (!Hk1Lobby.Active)
            return Sanctum.Paint(go, sprite, Color.white);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        return sr;
    }

    private IEnumerator LoadMarks(SpriteRenderer? stone, float top, float plinthZ)
    {
        // 从远处的雕像回馆时，等玩家走回门口再借图集。
        while (Hk1Lobby.Active && stone != null && !stone.isVisible)
        {
            yield return null;
        }
        if (this == null)
        {
            yield break;
        }
        if (Hk1Lobby.Active)
        {
            Hk1WorkshopMenu.BeginLoad();
            yield return SanctumArt.Load(new[] { "inventory", "ui", "crest" }, () => this != null);
        }
        if (this == null)
        {
            yield break;
        }
        Sprite? seal = SanctumArt.Get(PantheonMenu.IconAtlas, PantheonMenu.SealSprite);
        markTop = top;
        markZ = plinthZ;
        markLayer = stone != null ? stone.sortingLayerID : 0;
        markOrder = stone != null ? stone.sortingOrder : 0;
        for (int i = 0; i < marks.Length; i++)
        {
            PutMark(i);
            if (seal != null)
            {
                SpriteRenderer lockMark = Put(seal, "Seal", MarkX(i), top + 0.1f, 1f, 1.1f, z: plinthZ - 0.02f);
                lockMark.sortingLayerID = markLayer;
                lockMark.sortingOrder = markOrder;
                seals[i] = lockMark;
            }
        }
        GodhomeConfig.ThirdBinding.SettingChanged += OnThirdBindingChanged;
        Refresh(ModeController.Instance?.WorkshopBindings ?? Binding.None);
    }

    private float markTop;
    private float markZ;
    private int markLayer;
    private int markOrder;

    private static float MarkX(int i) => (i - 1.5f) * 1.05f;

    /// <summary>按现在的 PantheonMenu.Icons 放第 i 个图标（已有的换掉；图集这个台子在就一直借着）。</summary>
    private void PutMark(int i)
    {
        var (atlas, name) = PantheonMenu.Icons[i];
        Sprite? sprite = SanctumArt.Get(atlas, name);
        if (sprite == null || (marks[i] != null && marks[i]!.sprite == sprite))
        {
            return;
        }
        if (marks[i] != null)
        {
            Destroy(marks[i]!.gameObject);
        }
        SpriteRenderer mark = Put(sprite, name, MarkX(i), markTop + 0.15f, 0.95f, 1f, z: markZ - 0.01f);
        mark.sortingLayerID = markLayer;
        mark.sortingOrder = markOrder;
        marks[i] = mark;
    }

    /// <summary>第三种束缚的图标跟着设置（工具包 / 纹章，0.14.0）：在大厅里从暂停菜单改了设置，台子上的图标当场换过来。</summary>
    private void OnThirdBindingChanged(object sender, System.EventArgs e)
    {
        if (this != null)
        {
            Refresh(ModeController.Instance?.WorkshopBindings ?? Binding.None);
        }
    }

    private void OnDestroy() => GodhomeConfig.ThirdBinding.SettingChanged -= OnThirdBindingChanged;

    internal void Refresh(Binding bindings)
    {
        for (int i = 0; i < marks.Length; i++)
        {
            bool on = (bindings & PantheonMenu.Order[i]) != 0;
            PutMark(i);
            if (marks[i] != null)
            {
                marks[i]!.color = on ? new Color(1f, 0.84f, 0.5f) : Color.gray;
            }
            if (seals[i] != null)
            {
                seals[i]!.enabled = on;
            }
        }
    }

    public override void Interact()
    {
        ModeController? mc = ModeController.Instance;
        if (mc?.State != LoomState.Lobby || LoomUI.Instance == null || Sanctum.InteractionBlocked)
        {
            return;
        }
        if (Hk1Lobby.Active)
            Hk1WorkshopMenu.BeginLoad();
        DisableInteraction();
        RecordControlVersion();
        LoomUI.Instance.OpenWorkshopBindings(this, mc.WorkshopBindings);
    }

    internal void Release() => EnableInteraction();
}

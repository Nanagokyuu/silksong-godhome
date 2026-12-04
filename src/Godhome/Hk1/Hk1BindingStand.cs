using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>手办屋入口的束缚台。底座借第一尊雕像的石台，只复制画面。</summary>
internal sealed class Hk1BindingStand : InteractableBase
{
    private readonly SpriteRenderer?[] marks = new SpriteRenderer?[4];
    private readonly SpriteRenderer?[] seals = new SpriteRenderer?[4];

    internal static void Prepare(GameObject entrance, SpriteRenderer plinth)
    {
        // left1 在 (2, 9)，门内地面 y=5。束缚台在原有记录牌与第一尊雕像之间。
        var go = new GameObject("Godhome Binding Stand") { layer = (int)GlobalEnums.PhysLayers.HERO_DETECTOR };
        SceneManager.MoveGameObjectToScene(go, entrance.scene);
        Vector3 pos = entrance.transform.position;
        go.transform.position = new Vector3(pos.x + 18.5f, pos.y - 4f, 0f);
        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(3.2f, 4f);
        box.offset = new Vector2(0f, 2f);
        var marker = new GameObject("Prompt Marker");
        marker.transform.SetParent(go.transform, false);
        Hk1BindingStand stand = go.AddComponent<Hk1BindingStand>();
        stand.PromptMarker = marker.transform;
        stand.InteractLabel = PromptLabels.Inspect;

        SpriteRenderer? stone = null;
        if (plinth.sprite != null)
        {
            stone = stand.Put(plinth.sprite, "Plinth", 0f, 0f, 4.4f);
            stone.sharedMaterial = plinth.sharedMaterial;
            stone.sortingLayerID = plinth.sortingLayerID;
            stone.sortingOrder = plinth.sortingOrder;
        }
        float top = stone != null ? stone.bounds.max.y - go.transform.position.y : 1.25f;
        marker.transform.localPosition = new Vector3(0f, top + 2f, 0f);
        ModeController.Instance?.StartCoroutine(stand.LoadMarks(stone, top));
    }

    private SpriteRenderer Put(Sprite sprite, string name, float x, float bottom, float width, float height = float.PositiveInfinity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        float scale = Mathf.Min(width / sprite.bounds.size.x, height / sprite.bounds.size.y);
        go.transform.localScale = Vector3.one * scale;
        go.transform.localPosition = new Vector3(x - sprite.bounds.center.x * scale, bottom - sprite.bounds.min.y * scale, -0.1f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        return sr;
    }

    private IEnumerator LoadMarks(SpriteRenderer? stone, float top)
    {
        // 从远处的雕像回馆时，等玩家走回门口再借图集。
        while (stone != null && !stone.isVisible)
        {
            yield return null;
        }
        if (this == null)
        {
            yield break;
        }
        Hk1WorkshopMenu.BeginLoad();
        yield return SanctumArt.Load(new[] { "inventory", "ui" }, () => this != null);
        if (this == null)
        {
            yield break;
        }
        Sprite? seal = SanctumArt.Get(PantheonMenu.IconAtlas, PantheonMenu.SealSprite);
        int layer = stone != null ? stone.sortingLayerID : 0;
        int order = stone != null ? stone.sortingOrder : 0;
        for (int i = 0; i < marks.Length; i++)
        {
            float x = (i - 1.5f) * 1.05f;
            var (atlas, name) = PantheonMenu.Icons[i];
            Sprite? sprite = SanctumArt.Get(atlas, name);
            if (sprite != null)
            {
                SpriteRenderer mark = Put(sprite, name, x, top + 0.15f, 0.95f, 1f);
                mark.sortingLayerID = layer;
                mark.sortingOrder = order + 1;
                marks[i] = mark;
            }
            if (seal != null)
            {
                SpriteRenderer lockMark = Put(seal, "Seal", x, top + 0.1f, 1f, 1.1f);
                lockMark.sortingLayerID = layer;
                lockMark.sortingOrder = order + 2;
                seals[i] = lockMark;
            }
        }
        Refresh(ModeController.Instance?.WorkshopBindings ?? Binding.None);
    }

    internal void Refresh(Binding bindings)
    {
        for (int i = 0; i < marks.Length; i++)
        {
            bool on = (bindings & PantheonMenu.Order[i]) != 0;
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
        Hk1WorkshopMenu.BeginLoad();
        DisableInteraction();
        RecordControlVersion();
        LoomUI.Instance.OpenWorkshopBindings(this, mc.WorkshopBindings);
    }

    internal void Release() => EnableInteraction();
}

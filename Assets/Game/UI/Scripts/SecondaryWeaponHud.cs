using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A screen canvas is created only for the local player's inventory. The world-space
// health and cooldown bars on the combat prefab remain separate.
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeaponInventory))]
public sealed class SecondaryWeaponHud : MonoBehaviour
{
    const float HudScale = 1.5f;
    const float FramePadding = 12f;

    [SerializeField] private WeaponSpawnCatalog catalog;
    [SerializeField] private TMP_FontAsset fontAsset;

    private PlayerWeaponInventory inventory;
    private GameObject canvasObject;
    private Image iconImage;
    private GameObject iconWell;
    private GameObject keyBadge;
    private TextMeshProUGUI slotLabel;
    private TextMeshProUGUI nameText;
    private PlayerBlink blink;
    private TextMeshProUGUI blinkStatus;
    private int shownBlinkState = int.MinValue;

    private static readonly Color OuterGold = new Color(0.52f, 0.42f, 0.25f, 0.9f);
    private static readonly Color InnerGold = new Color(0.31f, 0.27f, 0.20f, 0.8f);
    private static readonly Color Background = new Color(0.045f, 0.055f, 0.075f, 0.88f);
    private static readonly Color Ivory = new Color(0.94f, 0.91f, 0.84f, 1f);
    private static readonly Color Caption = new Color(0.68f, 0.61f, 0.47f, 1f);

    // Called by the owning NetworkBehaviour after its NetworkObject has spawned.
    public void ShowForLocalOwner()
    {
        if (canvasObject != null) return;
        inventory = GetComponent<PlayerWeaponInventory>();
        blink = GetComponent<PlayerBlink>();
        CreateCanvas();
        inventory.StoredWeaponChanged += Refresh;
        Refresh(inventory.StoredWeapon);
    }

    public void Hide()
    {
        if (inventory != null) inventory.StoredWeaponChanged -= Refresh;
        if (canvasObject != null) Destroy(canvasObject);
        canvasObject = null;
        blinkStatus = null;
        shownBlinkState = int.MinValue;
    }

    private void OnDisable() => Hide();

    private void CreateCanvas()
    {
        canvasObject = new GameObject("Secondary Weapon HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform root = canvasObject.GetComponent<RectTransform>();
        const float weaponWidth = 280f;
        const float blinkWidth = 112f;
        const float gap = 12f;
        float weaponCenter = blink != null ? -(blinkWidth + FramePadding + gap) * 0.5f : 0f;
        RectTransform weaponSlot = Card("Weapon card", root, weaponWidth, weaponCenter);
        iconWell = Block("Icon well", weaponSlot, new Color(0.18f, 0.21f, 0.25f, 0.9f), new Vector2(56, 56), new Vector2(-105, 0)).gameObject;
        Block("Icon edge", iconWell.transform, InnerGold, new Vector2(54, 54), Vector2.zero);
        RectTransform iconRect = Block("Weapon icon", iconWell.transform, Color.white, new Vector2(50, 50), Vector2.zero);
        iconImage = iconRect.GetComponent<Image>();
        iconImage.preserveAspect = true;

        slotLabel = Text("Slot label", weaponSlot, "무기 교체", 12, new Vector2(146, 18), new Vector2(3, 13), Caption);
        nameText = Text("Weapon name", weaponSlot, "", 18, new Vector2(146, 30), new Vector2(3, -10), Ivory);
        keyBadge = KeyBadge("Q", weaponSlot, new Vector2(29, 29), new Vector2(118, 0), 17);

        if (blink != null)
        {
            RectTransform blinkSlot = Card("Blink card", root, blinkWidth, (weaponWidth + FramePadding + gap) * 0.5f);
            var label = Text("Blink label", blinkSlot, "블링크", 12, new Vector2(96, 18), new Vector2(0, 13), Caption);
            label.alignment = TextAlignmentOptions.Center;
            blinkStatus = Text("Blink status", blinkSlot, "", 18, new Vector2(96, 30), new Vector2(0, -10), Ivory);
            blinkStatus.alignment = TextAlignmentOptions.Center;
        }
    }

    private static RectTransform Card(string name, Transform parent, float width, float center)
    {
        RectTransform frame = Block(name, parent, OuterGold, new Vector2(width + FramePadding, 76),
            new Vector2(center * HudScale, 16 + 38 * HudScale));
        frame.localScale = Vector3.one * HudScale;
        frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0f);
        RectTransform inset = Block("Panel", frame, Background, new Vector2(width + 10f, 74), Vector2.zero);
        Block("Inner border", inset, InnerGold, new Vector2(width + 2f, 66), Vector2.zero);
        RectTransform surface = Block("Surface", inset, Background, new Vector2(width, 64), Vector2.zero);
        Block("Top accent", surface, new Color(0.70f, 0.53f, 0.29f, 0.8f), new Vector2(48, 2), new Vector2(0, 31));
        return surface;
    }

    private GameObject KeyBadge(string value, Transform parent, Vector2 size, Vector2 position, float fontSize)
    {
        RectTransform edge = Block(value + " edge", parent, OuterGold, size, position);
        RectTransform face = Block(value + " face", edge, new Color(0.13f, 0.15f, 0.18f, 1f), size - Vector2.one * 2f, Vector2.zero);
        var key = Text(value, face, value, fontSize, size - Vector2.one * 4f, Vector2.zero, Ivory);
        key.alignment = TextAlignmentOptions.Center;
        return edge.gameObject;
    }

    private void LateUpdate()
    {
        if (blinkStatus == null) return;
        int state = !blink.CombatReady ? -1 : Mathf.CeilToInt(blink.CooldownRemaining * 10f);
        if (state == shownBlinkState) return;
        shownBlinkState = state;
        blinkStatus.color = state < 0 ? Caption : Ivory;
        if (state < 0) blinkStatus.text = "사용 불가";
        else if (state == 0) blinkStatus.text = "사용 가능";
        else blinkStatus.SetText("{0:1}초", state * 0.1f);
    }

    private void Refresh(WeaponBase storedWeapon)
    {
        if (canvasObject == null) return;

        bool filled = storedWeapon != null;
        WeaponDefinition entry = filled && catalog != null ? catalog.Find(storedWeapon.Id) : null;
        iconWell.SetActive(filled && entry != null && entry.icon != null);
        keyBadge.SetActive(filled);
        slotLabel.gameObject.SetActive(filled);
        nameText.rectTransform.sizeDelta = filled ? new Vector2(146, 30) : new Vector2(240, 30);
        nameText.rectTransform.anchoredPosition = filled ? new Vector2(3, -10) : Vector2.zero;
        nameText.alignment = filled ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
        iconImage.sprite = entry != null ? entry.icon : null;
        nameText.text = !filled ? "보조 무기 없음" : entry != null && !string.IsNullOrWhiteSpace(entry.hudDisplayName)
            ? entry.hudDisplayName : storedWeapon.name.Replace("(Clone)", "").Trim();
    }

    private static RectTransform Block(string name, Transform parent, Color color, Vector2 size, Vector2 position)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    private TextMeshProUGUI Text(string name, Transform parent, string value, float size, Vector2 dimensions,
        Vector2 position, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = dimensions;
        rect.anchoredPosition = position;

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        if (fontAsset != null) text.font = fontAsset;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12;
        text.fontSizeMax = size;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }
}

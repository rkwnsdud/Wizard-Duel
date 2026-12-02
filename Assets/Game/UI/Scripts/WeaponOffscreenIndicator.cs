using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 땅에 남은 무기가 화면 밖에 있으면, 그 방향의 화면 가장자리에 무기 아이콘이 든 말풍선을 띄운다.
// 풍선 꼬리가 무기 쪽을 가리킨다. 클라이언트 표시일 뿐이라 서버와 주고받는 것은 없다.
public sealed class WeaponOffscreenIndicator : MonoBehaviour
{
    // 캔버스 기준 해상도(1920x1080) 단위.
    const float BubbleSize = 64f;
    const float SideMargin = 60f;
    // 아래쪽에는 무기 HUD·쿨다운 바가 있어 더 띄운다.
    const float BottomMargin = 150f;

    sealed class Marker
    {
        public Sprite Icon;
        public Transform Target;
        public RectTransform Root;
        public RectTransform Tail;
    }

    static Sprite circleSprite;
    readonly Dictionary<uint, Marker> markers = new Dictionary<uint, Marker>();
    readonly List<uint> stale = new List<uint>();
    GameObject canvasObject;
    Canvas canvas;

    void Awake() => enabled = false;

    public void Track(uint id, Sprite icon, Transform target)
    {
        if (target == null) return;
        if (canvasObject == null) CreateCanvas();
        Untrack(id);
        markers[id] = CreateMarker(icon, target);
        enabled = true;
    }

    public void Untrack(uint id)
    {
        if (!markers.TryGetValue(id, out Marker marker)) return;
        if (marker.Root != null) Destroy(marker.Root.gameObject);
        markers.Remove(id);
        if (markers.Count == 0) enabled = false;
    }

    public void Clear()
    {
        foreach (Marker marker in markers.Values)
            if (marker.Root != null) Destroy(marker.Root.gameObject);
        markers.Clear();
        enabled = false;
    }

    void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        var size = new Vector2(Screen.width, Screen.height);
        stale.Clear();
        foreach (var pair in markers)
        {
            Marker marker = pair.Value;
            if (marker.Target == null) { stale.Add(pair.Key); continue; }
            bool show = false;
            if (cam != null)
            {
                Vector2 point = OffscreenMarker.ScreenPoint(cam, marker.Target.position, size);
                show = OffscreenMarker.TryPlaceOnEdge(point, size, SideMargin * scale, BottomMargin * scale,
                    out Vector2 position, out float angle);
                if (show)
                {
                    marker.Root.anchoredPosition = position / scale;
                    marker.Tail.localRotation = Quaternion.Euler(0f, 0f, angle);
                }
            }
            if (marker.Root.gameObject.activeSelf != show) marker.Root.gameObject.SetActive(show);
        }
        foreach (uint id in stale) Untrack(id);
    }

    void CreateCanvas()
    {
        canvasObject = new GameObject("Weapon Offscreen Indicator", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 등장 알림(110)보다 아래, 일반 HUD보다 위.
        canvas.sortingOrder = 109;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
    }

    Marker CreateMarker(Sprite icon, Transform target)
    {
        var root = NewImage("Weapon Marker", canvasObject.transform, Vector2.zero, null, Color.clear);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.GetComponent<Image>().enabled = false;

        // 꼬리 받침은 풍선 중심에 두고 무기 방향으로 돌린다. 그 안의 마름모가 풍선 가장자리 밖으로 삐져나와 꼬리가 된다.
        var tailPivot = NewImage("Tail Pivot", root, Vector2.zero, null, Color.clear);
        tailPivot.GetComponent<Image>().enabled = false;
        var tail = NewImage("Tail", tailPivot, new Vector2(24, 24), null, new Color(.70f, .53f, .29f, .95f));
        tail.anchoredPosition = new Vector2(BubbleSize * .5f + 2f, 0f);
        tail.localRotation = Quaternion.Euler(0f, 0f, 45f);

        NewImage("Border", root, new Vector2(BubbleSize, BubbleSize), Circle(), new Color(.70f, .53f, .29f, .95f));
        NewImage("Background", root, new Vector2(BubbleSize - 6f, BubbleSize - 6f), Circle(),
            new Color(.045f, .055f, .075f, .92f));
        RectTransform iconRect = NewImage("Icon", root, new Vector2(BubbleSize - 16f, BubbleSize - 16f), icon, Color.white);
        iconRect.GetComponent<Image>().enabled = icon != null;
        iconRect.GetComponent<Image>().preserveAspect = true;

        root.gameObject.SetActive(false);
        return new Marker { Icon = icon, Target = target, Root = root, Tail = tailPivot };
    }

    static RectTransform NewImage(string name, Transform parent, Vector2 size, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    // 가장자리가 부드러운 원. 따로 이미지 파일을 두지 않고 한 번만 만든다.
    static Sprite Circle()
    {
        if (circleSprite != null) return circleSprite;
        const int n = 128;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[n * n];
        float r = n * .5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(r, r));
                byte a = (byte)(Mathf.Clamp01(r - d) * 255f);
                pixels[y * n + x] = new Color32(255, 255, 255, a);
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        circleSprite = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f);
        return circleSprite;
    }
}

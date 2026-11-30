using UnityEngine;

public sealed class PlayerBlinkEffect : MonoBehaviour
{
    const int MoteCount = 10;
    const float Lifetime = 0.6f;
    static readonly Color IceBlue = new Color(0.54f, 0.85f, 1f);
    // 연출의 난수가 전투에 쓰는 UnityEngine.Random 순서에 영향을 주지 않게 한다.
    static readonly System.Random random = new System.Random();

    struct Mote
    {
        public SpriteRenderer Renderer;
        public Vector3 Start;
        public Vector3 Drift;
        public float Delay;
        public float Duration;
    }

    readonly Mote[] motes = new Mote[MoteCount];
    Texture2D texture;
    Sprite sprite;
    float elapsed;

    internal static void Play(Vector3 destination, bool showDeparture = true, bool showArrival = true)
    {
        if (showDeparture || showArrival) Sfx.Play(SfxId.Blink);
        if (!showArrival) return;

        if (Physics.Raycast(destination + Vector3.up * 0.15f, Vector3.down, out RaycastHit floor,
            0.4f, LayerMask.GetMask("Floor"), QueryTriggerInteraction.Ignore))
            destination.y = floor.point.y;

        var root = new GameObject("Blink Arrival Particles");
        root.transform.position = destination;
        root.AddComponent<PlayerBlinkEffect>().Initialize();
    }

    void Initialize()
    {
        const int size = 16;
        texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 offset = new Vector2(x + 0.5f, y + 0.5f) * (2f / size) - Vector2.one;
                float fade = Mathf.InverseLerp(0.35f, 1f, offset.magnitude);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * (1f - Mathf.SmoothStep(0f, 1f, fade))));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, size, 0, SpriteMeshType.FullRect);

        Camera camera = Camera.main;
        Quaternion facing = camera != null ? camera.transform.rotation : Quaternion.identity;
        for (int i = 0; i < MoteCount; i++)
        {
            // 발밑 가까운 점과 조금 떨어진 점을 섞어 도착점 가운데가 비지 않게 한다.
            float startRadius = i < 4 ? Range(0.045f, 0.19f) : Range(0.19f, 0.35f);
            Vector3 start = GroundDirection() * startRadius + Vector3.up * Range(0.018f, 0.055f);
            Vector3 drift = GroundDirection() * Range(0.025f, 0.14f) + Vector3.up * Range(0.26f, 0.51f);
            var mote = new GameObject("Mote");
            mote.transform.SetParent(transform, false);
            mote.transform.rotation = facing;
            float diameter = Mathf.Lerp(0.075f, 0.149f, (i + Range(0f, 1f)) / MoteCount);
            mote.transform.localScale = Vector3.one * diameter;
            var renderer = mote.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            motes[i] = new Mote
            {
                Renderer = renderer,
                Start = start,
                Drift = drift,
                Delay = i < 3 ? 0f : Range(0f, 0.08f),
                Duration = Range(0.36f, 0.52f)
            };
        }
        ShowMotes(0f);
    }

    static Vector3 GroundDirection()
    {
        float angle = Range(0f, Mathf.PI * 2f);
        return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
    }

    static float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= Lifetime) { Destroy(gameObject); return; }
        ShowMotes(elapsed);
    }

    void ShowMotes(float age)
    {
        foreach (Mote mote in motes)
        {
            float progress = (age - mote.Delay) / mote.Duration;
            mote.Renderer.enabled = progress >= 0f && progress < 1f;
            mote.Renderer.transform.localPosition = mote.Start + mote.Drift * Mathf.Clamp01(progress);
            Color color = IceBlue;
            color.a = 0.9f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.17f, 1f, progress)));
            mote.Renderer.color = color;
        }
    }

    void OnDestroy()
    {
        Destroy(sprite);
        Destroy(texture);
    }
}

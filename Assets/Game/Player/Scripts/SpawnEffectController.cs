using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 전투가 시작될 때 마법사가 등장하는 이 클라이언트 전용 연출. 네트워크 트랜스폼은 건드리지 않고, 몸체(Animator가 붙은 자식)만 움직인다.
/// 흐름: 마법진이 그려지고 빛기둥이 솟는다 → 기둥 속에 마법사가 나타나 돌며 내려온다 → 착지 충격파와 섬광 → 빛이 가라앉는다.
/// </summary>
public sealed class SpawnEffectController : MonoBehaviour
{
    /// <summary>등장 연출 전체 길이(초). 서버가 전투를 켜기까지 기다리는 시간도 이 값을 쓴다.</summary>
    public const float TotalDuration = 2.6f;

    // 전체 길이에 대한 비율로 나눈 장면 시점.
    const float RuneEnd = 0.16f;
    const float AppearAt = 0.34f;
    const float LandAt = 0.62f;
    const float PillarFadeEnd = 0.84f;
    const float DescentHeight = 2.4f;
    const float SpinDegrees = 300f;
    const float PillarHeight = 7f;

    static readonly Dictionary<int, SpawnEffectController> Active = new Dictionary<int, SpawnEffectController>();
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly int MainTex = Shader.PropertyToID("_MainTex");

    float duration;
    float radius;
    int effectSlot;
    Color effectColor;
    float elapsed;

    Transform player;
    // 내 캐릭터는 이펙트가 끝나면 PlayerAim이 마우스 쪽으로 즉시 돌려 세운다. 착지 방향을 거기에 미리 맞춘다.
    bool facesMouse;
    float landingYawOffset;
    Transform body;
    Vector3 bodyHomePosition;
    Quaternion bodyHomeRotation;
    Vector3 bodyHomeScale;
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    readonly List<bool> hiddenWasEnabled = new List<bool>();
    bool bodyShown;

    Transform outerRune;
    Transform innerRune;
    Transform pillar;
    Transform shockwave;
    Material runeMaterial;
    Material pillarMaterial;
    Material shockwaveMaterial;
    Material particleMaterial;
    Mesh outerMesh;
    Mesh innerMesh;
    Mesh pillarMesh;
    Mesh shockwaveMesh;
    Texture2D pillarTexture;
    Texture2D glowTexture;
    ParticleSystem motes;
    ParticleSystem landingBurst;
    ParticleSystem appearBurst;
    Light flash;

    public static void Play(Transform player, int slot, float requestedRadius, bool facesMouse, Color blueColor, Color redColor)
    {
        Stop(slot);
        GameObject root = new GameObject($"SpawnEffect_Player{slot + 1}");
        SpawnEffectController controller = root.AddComponent<SpawnEffectController>();
        controller.effectSlot = slot;
        controller.duration = TotalDuration;
        controller.radius = Mathf.Max(0.1f, requestedRadius);
        controller.facesMouse = facesMouse;
        controller.effectColor = slot == 0 ? blueColor : redColor;
        Active[slot] = controller;
        controller.Initialize(player);
    }

    public static void Stop(int slot)
    {
        if (!Active.TryGetValue(slot, out SpawnEffectController old) || old == null) return;
        Active.Remove(slot);
        Destroy(old.gameObject);
    }

    void Initialize(Transform owner)
    {
        player = owner;
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlit;
        if (unlit == null || particleShader == null)
        {
            Debug.LogWarning("Spawn effect could not find a compatible URP unlit shader.", this);
            Destroy(gameObject);
            return;
        }

        transform.position = owner.position + Vector3.up * 0.05f;
        BindBody(owner);

        glowTexture = CreateGlowTexture();
        pillarTexture = CreatePillarTexture();
        runeMaterial = CreateTransparentMaterial(unlit, "SpawnRune_RuntimeMaterial", null);
        pillarMaterial = CreateTransparentMaterial(unlit, "SpawnPillar_RuntimeMaterial", pillarTexture);
        shockwaveMaterial = CreateTransparentMaterial(unlit, "SpawnShockwave_RuntimeMaterial", null);
        particleMaterial = CreateTransparentMaterial(particleShader, "SpawnParticles_RuntimeMaterial", glowTexture);

        outerMesh = CreateOuterRuneMesh(radius);
        innerMesh = CreateInnerRuneMesh(radius);
        pillarMesh = CreatePillarMesh();
        shockwaveMesh = CreateShockwaveMesh();
        outerRune = CreateMeshObject("OuterRune", outerMesh, runeMaterial);
        innerRune = CreateMeshObject("InnerRune", innerMesh, runeMaterial);
        pillar = CreateMeshObject("LightPillar", pillarMesh, pillarMaterial);
        shockwave = CreateMeshObject("Shockwave", shockwaveMesh, shockwaveMaterial);
        pillar.localPosition = new Vector3(0f, 0.02f, 0f);

        motes = CreateMotes();
        appearBurst = CreateBurst("AppearBurst", AppearAt * duration, 26, 0.3f, 1.6f, 3.2f, 0f, 60f, 0.1f, 0.2f);
        landingBurst = CreateBurst("LandingBurst", LandAt * duration, 48, radius * 0.25f, 3.2f, 6.5f, 1.4f, 80f, 0.08f, 0.2f);
        flash = CreateFlash();

        SetMaterialColor(runeMaterial, Color.clear);
        SetMaterialColor(pillarMaterial, Color.clear);
        SetMaterialColor(shockwaveMaterial, Color.clear);
        // 첫 프레임에 마법사가 보였다가 사라지지 않도록 만들자마자 감춘다.
        HideBody();
    }

    // 몸체는 Animator가 붙은 자식이다. 루트는 네트워크 위치라 건드리지 않는다.
    void BindBody(Transform owner)
    {
        Animator animator = owner != null ? owner.GetComponentInChildren<Animator>() : null;
        if (animator == null || animator.transform == owner) return;
        body = animator.transform;
        bodyHomePosition = body.localPosition;
        bodyHomeRotation = body.localRotation;
        bodyHomeScale = body.localScale;
    }

    void HideBody()
    {
        if (body == null) return;
        foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
        {
            hiddenRenderers.Add(renderer);
            hiddenWasEnabled.Add(renderer.enabled);
            renderer.enabled = false;
        }
    }

    void ShowBody()
    {
        if (bodyShown) return;
        bodyShown = true;
        for (int i = 0; i < hiddenRenderers.Count; i++)
            if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = hiddenWasEnabled[i];
    }

    void RestoreBody()
    {
        ShowBody();
        if (body == null) return;
        body.localPosition = bodyHomePosition;
        body.localRotation = bodyHomeRotation;
        body.localScale = bodyHomeScale;
    }

    Transform CreateMeshObject(string objectName, Mesh mesh, Material material)
    {
        GameObject child = new GameObject(objectName);
        child.transform.SetParent(transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer meshRenderer = child.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        return child.transform;
    }

    // 마법진에서 계속 피어올라 빛기둥 둘레를 도는 빛 알갱이.
    ParticleSystem CreateMotes()
    {
        ParticleSystem system = NewParticleSystem("HolyMotes");
        var main = system.main;
        main.duration = duration;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, effectColor);
        main.maxParticles = 160;
        var emission = system.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(RuneEnd * duration * 0.5f, 6, 6, 18, 0.07f) });
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius * 0.85f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var orbit = system.velocityOverLifetime;
        orbit.enabled = true;
        orbit.space = ParticleSystemSimulationSpace.Local;
        orbit.orbitalY = new ParticleSystem.MinMaxCurve(1.4f);
        orbit.radial = new ParticleSystem.MinMaxCurve(-0.6f);
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.2f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0f)));
        ApplyFade(system);
        system.Play();
        return system;
    }

    ParticleSystem CreateBurst(string objectName, float at, int count, float shapeRadius, float minSpeed, float maxSpeed,
        float gravity, float coneAngle, float minSize, float maxSize)
    {
        ParticleSystem system = NewParticleSystem(objectName);
        var main = system.main;
        main.duration = duration;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, effectColor);
        main.gravityModifier = gravity;
        main.maxParticles = count * 2;
        var emission = system.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(at, (short)count) });
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = coneAngle;
        shape.radius = shapeRadius;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
        ApplyFade(system);
        system.Play();
        return system;
    }

    ParticleSystem NewParticleSystem(string objectName)
    {
        GameObject child = new GameObject(objectName);
        child.transform.SetParent(transform, false);
        ParticleSystem system = child.AddComponent<ParticleSystem>();
        // 새로 만든 시스템은 곧바로 재생을 시작하고, duration은 멈춰 있을 때만 바꿀 수 있다.
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystemRenderer particleRenderer = child.GetComponent<ParticleSystemRenderer>();
        particleRenderer.material = particleMaterial;
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        return system;
    }

    void ApplyFade(ParticleSystem system)
    {
        var colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(effectColor, 0.6f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);
    }

    Light CreateFlash()
    {
        GameObject lightObject = new GameObject("LandingFlash");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.localPosition = Vector3.up * 1.2f;
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(Mathf.Clamp01(effectColor.r), Mathf.Clamp01(effectColor.g), Mathf.Clamp01(effectColor.b));
        light.range = radius * 5f;
        light.intensity = 0f;
        light.shadows = LightShadows.None;
        return light;
    }

    void LateUpdate()
    {
        elapsed += Time.deltaTime;
        UpdateLandingYaw();
        float progress = Mathf.Clamp01(elapsed / duration);
        AnimateGround(progress);
        AnimatePillar(progress);
        AnimateShockwave(progress);
        AnimateBody(progress);
        AnimateFlash(progress);
        if (elapsed >= duration) Destroy(gameObject);
    }

    // 마법진: 바깥 고리는 한 방향, 안쪽 별은 반대로 돌며 그려진다. 착지에서 한 번 밝아졌다가 사라진다.
    void AnimateGround(float progress)
    {
        float draw = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / RuneEnd));
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PillarFadeEnd, 1f, progress));
        float landPulse = 1f + 0.9f * Pulse(progress, LandAt, 0.1f);
        float alpha = draw * fadeOut;
        SetMaterialColor(runeMaterial, WithAlpha(effectColor * landPulse, alpha));
        outerRune.localRotation = Quaternion.Euler(0f, elapsed * 70f, 0f);
        innerRune.localRotation = Quaternion.Euler(0f, -elapsed * 150f, 0f);
        float scale = Mathf.Lerp(0.55f, 1f, draw);
        outerRune.localScale = Vector3.one * scale;
        innerRune.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, draw);
    }

    // 빛기둥: 마법진이 그려진 뒤 하늘에서 내리꽂히듯 솟고, 착지 직후 가늘어지며 사라진다.
    void AnimatePillar(float progress)
    {
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RuneEnd * 0.5f, AppearAt, progress));
        float collapse = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LandAt, PillarFadeEnd, progress));
        float width = radius * 0.3f * Mathf.Lerp(1f, 0.12f, collapse) * (1f + 0.08f * Mathf.Sin(elapsed * 22f));
        pillar.localScale = new Vector3(width, PillarHeight * rise, width);
        // 기둥 속 마법사가 비쳐 보이도록 아주 옅게 둔다.
        float alpha = rise * (1f - collapse) * (0.2f + 0.1f * Pulse(progress, AppearAt, 0.12f));
        SetMaterialColor(pillarMaterial, WithAlpha(effectColor * 1.2f, alpha));
    }

    // 착지 충격파: 얇은 고리가 퍼져 나가며 사라진다.
    void AnimateShockwave(float progress)
    {
        float t = Mathf.Clamp01((progress - LandAt) / 0.2f);
        if (progress < LandAt) { SetMaterialColor(shockwaveMaterial, Color.clear); return; }
        float eased = 1f - (1f - t) * (1f - t);
        float size = Mathf.Lerp(0.3f, 1.9f, eased) * radius;
        shockwave.localScale = new Vector3(size, 1f, size);
        SetMaterialColor(shockwaveMaterial, WithAlpha(Color.Lerp(effectColor, Color.white, 0.4f) * 1.6f, 1f - t));
    }

    // 마법사: 기둥 속에서 나타나 돌며 내려오고, 착지에서 살짝 웅크렸다가 일어선다.
    void AnimateBody(float progress)
    {
        if (body == null) return;
        if (progress < AppearAt)
        {
            body.localPosition = bodyHomePosition + Vector3.up * DescentHeight;
            return;
        }
        ShowBody();
        float fall = Mathf.InverseLerp(AppearAt, LandAt, progress);
        float eased = 1f - Mathf.Pow(1f - fall, 3f);
        float height = (1f - eased) * DescentHeight;
        float pop = Mathf.SmoothStep(0.35f, 1f, Mathf.Clamp01((progress - AppearAt) / 0.06f));
        float stretch = 1f + 0.12f * (1f - eased);
        float crouch = Pulse(progress, LandAt + 0.025f, 0.05f);
        float scaleY = Mathf.Lerp(stretch, 0.84f, crouch);
        float scaleXZ = Mathf.Lerp(1f / Mathf.Sqrt(stretch), 1.1f, crouch);
        body.localPosition = bodyHomePosition + Vector3.up * height;
        body.localRotation = bodyHomeRotation * Quaternion.Euler(0f, landingYawOffset + SpinDegrees * (1f - eased), 0f);
        body.localScale = Vector3.Scale(bodyHomeScale, new Vector3(scaleXZ, scaleY, scaleXZ)) * pop;
    }

    // 이펙트가 끝난 뒤 캐릭터가 바라볼 방향(마우스 쪽)과 지금 루트 방향의 차이. 남의 캐릭터는 스폰 방향 그대로다.
    void UpdateLandingYaw()
    {
        if (!facesMouse || player == null || Mouse.current == null || Camera.main == null) return;
        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        Plane ground = new Plane(Vector3.up, player.position);
        if (!ground.Raycast(ray, out float enter)) return;
        Vector3 direction = ray.GetPoint(enter) - player.position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.001f) return;
        float targetYaw = Quaternion.LookRotation(direction).eulerAngles.y;
        landingYawOffset = Mathf.DeltaAngle(player.eulerAngles.y, targetYaw);
    }

    void AnimateFlash(float progress)
    {
        float intensity = 2.5f * Pulse(progress, AppearAt, 0.06f) + 9f * Pulse(progress, LandAt, 0.07f);
        flash.intensity = intensity;
    }

    // center에서 1, 양옆으로 halfWidth만큼 떨어지면 0이 되는 부드러운 봉우리.
    static float Pulse(float progress, float center, float halfWidth)
    {
        float distance = Mathf.Abs(progress - center) / halfWidth;
        if (distance >= 1f) return 0f;
        return 1f - Mathf.SmoothStep(0f, 1f, distance);
    }

    static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

    static void SetMaterialColor(Material material, Color color)
    {
        if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, color);
        if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
    }

    static Material CreateTransparentMaterial(Shader shader, string materialName, Texture texture)
    {
        Material material = new Material(shader) { name = materialName };
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (texture != null)
        {
            if (material.HasProperty(BaseMap)) material.SetTexture(BaseMap, texture);
            if (material.HasProperty(MainTex)) material.SetTexture(MainTex, texture);
        }
        return material;
    }

    // 가운데가 밝고 가장자리가 부드럽게 꺼지는 알갱이 모양.
    static Texture2D CreateGlowTexture()
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "SpawnGlow_RuntimeTexture",
            wrapMode = TextureWrapMode.Clamp
        };
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f;
            float dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            byte alpha = (byte)(Mathf.Pow(d, 1.8f) * 255f);
            pixels[y * size + x] = new Color32(255, 255, 255, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    // 세로(UV v)로 아래가 진하고 위로 갈수록 옅어지는 기둥 질감. 아래쪽 끝은 땅에 스며들게 살짝 줄인다.
    static Texture2D CreatePillarTexture()
    {
        const int height = 64;
        Texture2D texture = new Texture2D(2, height, TextureFormat.RGBA32, false)
        {
            name = "SpawnPillar_RuntimeTexture",
            wrapMode = TextureWrapMode.Clamp
        };
        Color32[] pixels = new Color32[2 * height];
        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height;
            float alpha = Mathf.Pow(1f - v, 1.4f) * Mathf.SmoothStep(0f, 0.08f, v) * 0.85f;
            Color32 pixel = new Color32(255, 255, 255, (byte)(alpha * 255f));
            pixels[y * 2] = pixel;
            pixels[y * 2 + 1] = pixel;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    // 반지름 1, 높이 1인 옆면만 있는 원기둥. 아래가 v=0이다.
    static Mesh CreatePillarMesh()
    {
        const int segments = 32;
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        Vector2[] uv = new Vector2[vertices.Length];
        List<int> triangles = new List<int>(segments * 6);
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            vertices[i * 2] = new Vector3(cos, 0f, sin);
            vertices[i * 2 + 1] = new Vector3(cos, 1f, sin);
            uv[i * 2] = new Vector2((float)i / segments, 0f);
            uv[i * 2 + 1] = new Vector2((float)i / segments, 1f);
            if (i == segments) continue;
            int a = i * 2;
            triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
        }
        Mesh mesh = new Mesh { name = "SpawnPillar_RuntimeMesh", vertices = vertices, uv = uv };
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // 바깥 고리 둘과 가장자리 눈금.
    static Mesh CreateOuterRuneMesh(float outerRadius)
    {
        const int segments = 96;
        List<Vector3> vertices = new List<Vector3>(segments * 8);
        List<int> triangles = new List<int>(segments * 12);
        AddRing(vertices, triangles, outerRadius, outerRadius - 0.095f, segments);
        AddRing(vertices, triangles, outerRadius * 0.91f, outerRadius * 0.91f - 0.035f, segments);
        AddRing(vertices, triangles, outerRadius * 0.68f, outerRadius * 0.68f - 0.045f, segments);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * Mathf.PI / 6f;
            AddSpoke(vertices, triangles, angle, outerRadius * 0.72f, outerRadius * 0.9f, 0.032f);
        }
        return BuildMesh("SpawnRuneOuter_RuntimeMesh", vertices, triangles);
    }

    // 안쪽 고리와 별 모양 살.
    static Mesh CreateInnerRuneMesh(float outerRadius)
    {
        const int segments = 64;
        List<Vector3> vertices = new List<Vector3>(segments * 4);
        List<int> triangles = new List<int>(segments * 6);
        AddRing(vertices, triangles, outerRadius * 0.27f, outerRadius * 0.27f - 0.035f, segments);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI / 4f + Mathf.PI / 8f;
            AddSpoke(vertices, triangles, angle, outerRadius * 0.31f, outerRadius * 0.66f, 0.022f);
        }
        return BuildMesh("SpawnRuneInner_RuntimeMesh", vertices, triangles);
    }

    // 착지 충격파용 얇은 고리. 반지름 1이고 크기는 스케일로 바꾼다.
    static Mesh CreateShockwaveMesh()
    {
        List<Vector3> vertices = new List<Vector3>(96 * 4);
        List<int> triangles = new List<int>(96 * 6);
        AddRing(vertices, triangles, 1f, 0.9f, 96);
        return BuildMesh("SpawnShockwave_RuntimeMesh", vertices, triangles);
    }

    static Mesh BuildMesh(string meshName, List<Vector3> vertices, List<int> triangles)
    {
        Mesh mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void AddSpoke(List<Vector3> vertices, List<int> triangles, float angle, float inner, float outer, float halfWidth)
    {
        Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        Vector3 side = new Vector3(-direction.z, 0f, direction.x) * halfWidth;
        AddQuad(vertices, triangles, direction * inner - side, direction * outer - side,
            direction * outer + side, direction * inner + side);
    }

    static void AddRing(List<Vector3> vertices, List<int> triangles, float outer, float inner, int segments)
    {
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments;
            float a1 = (i + 1) * Mathf.PI * 2f / segments;
            AddQuad(vertices, triangles,
                new Vector3(Mathf.Cos(a0) * inner, 0f, Mathf.Sin(a0) * inner),
                new Vector3(Mathf.Cos(a0) * outer, 0f, Mathf.Sin(a0) * outer),
                new Vector3(Mathf.Cos(a1) * outer, 0f, Mathf.Sin(a1) * outer),
                new Vector3(Mathf.Cos(a1) * inner, 0f, Mathf.Sin(a1) * inner));
        }
    }

    static void AddQuad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int index = vertices.Count;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        vertices.Add(d);
        triangles.Add(index);
        triangles.Add(index + 2);
        triangles.Add(index + 1);
        triangles.Add(index);
        triangles.Add(index + 3);
        triangles.Add(index + 2);
    }

    void OnDestroy()
    {
        if (Active.TryGetValue(effectSlot, out SpawnEffectController active) && active == this)
            Active.Remove(effectSlot);
        // 중간에 끊겨도(디스폰·로비 복귀) 몸체를 원래 자리와 크기로 돌려 놓는다.
        RestoreBody();
        DestroyIfAny(runeMaterial);
        DestroyIfAny(pillarMaterial);
        DestroyIfAny(shockwaveMaterial);
        DestroyIfAny(particleMaterial);
        DestroyIfAny(outerMesh);
        DestroyIfAny(innerMesh);
        DestroyIfAny(pillarMesh);
        DestroyIfAny(shockwaveMesh);
        DestroyIfAny(pillarTexture);
        DestroyIfAny(glowTexture);
    }

    static void DestroyIfAny(Object target)
    {
        if (target != null) Destroy(target);
    }
}

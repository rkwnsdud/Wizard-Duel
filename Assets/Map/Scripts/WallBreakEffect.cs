using UnityEngine;
using UnityEngine.Rendering;

// 파괴 가능한 벽이 부서질 때: 벽 재질의 돌 조각이 사방으로 튀어 바닥에 튕기고, 흙먼지가 피어올랐다 가라앉는다.
// 보이기만 하는 연출이라 서버·판정과 무관하다. 재질과 메시는 한 번 만들어 모든 벽이 같이 쓴다.
public static class WallBreakEffect
{
    const float WallHeight = 2f;
    const float Lifetime = 2.2f;

    static Mesh chunkMesh;
    static Material fallbackChunkMaterial;
    static Material dustMaterial;
    static Texture2D dustTexture;

    public static void Spawn(Vector3 position, Material stone)
    {
        var root = new GameObject("Wall Break");
        root.transform.position = position;
        SpawnChunks(root.transform, stone != null ? stone : FallbackChunkMaterial());
        SpawnDust(root.transform);
        Sfx.Play(SfxId.WallBreak);
        Object.Destroy(root, Lifetime);
    }

    static void SpawnChunks(Transform parent, Material material)
    {
        var particles = Create(parent, "Chunks");
        var main = particles.main;
        main.duration = .2f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5f);
        main.startSize3D = false;
        main.startSize = new ParticleSystem.MinMaxCurve(.12f, .32f);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = Color.white;
        main.gravityModifier = 1.4f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 22, 30) });

        // 벽 부피(1×2×1) 전체에서 바깥으로 터져 나간다. 위로 조금 더 솟게 한다.
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .5f;
        shape.position = new Vector3(0f, WallHeight * .5f, 0f);
        shape.scale = new Vector3(1f, 2f, 1f);
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.y = new ParticleSystem.MinMaxCurve(1f, 2.5f);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var rotation = particles.rotationOverLifetime;
        rotation.enabled = true;
        rotation.separateAxes = true;
        rotation.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rotation.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rotation.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

        // 바닥에 떨어져 몇 번 튀고 멈춘다.
        var collision = particles.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.bounce = new ParticleSystem.MinMaxCurve(.2f, .35f);
        collision.dampen = new ParticleSystem.MinMaxCurve(.35f, .55f);
        collision.radiusScale = .5f;

        // 끝무렵에 작아지며 사라진다.
        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.7f, 1f), new Keyframe(1f, 0f)));

        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = ChunkMesh();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        particles.Play();
    }

    static void SpawnDust(Transform parent)
    {
        var particles = Create(parent, "Dust");
        var main = particles.main;
        main.duration = .25f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.7f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.45f, 1.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(.55f, .95f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.58f, .52f, .45f, .75f), new Color(.42f, .38f, .33f, .75f));
        main.gravityModifier = -.03f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[]
        {
            new ParticleSystem.Burst(0f, 12, 16),
            new ParticleSystem.Burst(.1f, 5, 8)
        });

        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .45f;
        shape.position = new Vector3(0f, WallHeight * .4f, 0f);
        shape.scale = new Vector3(.9f, 1.6f, .9f);

        // 처음에 퍼지다가 공기 저항으로 금방 느려진다.
        var limit = particles.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = .25f;
        limit.dampen = .12f;

        var rotation = particles.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-.8f, .8f);

        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .6f), new Keyframe(.3f, 1.15f), new Keyframe(1f, 1.5f)));

        var color = particles.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .08f), new GradientAlphaKey(.6f, .5f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;

        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortingFudge = -10f;
        Material material = DustMaterial();
        if (material != null) renderer.sharedMaterial = material;
        particles.Play();
    }

    static ParticleSystem Create(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var particles = go.AddComponent<ParticleSystem>();
        // AddComponent 직후엔 기본 재생 중이라 설정 전에 멈춘다.
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return particles;
    }

    static Mesh ChunkMesh()
    {
        if (chunkMesh != null) return chunkMesh;
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chunkMesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(cube);
        return chunkMesh;
    }

    static Material FallbackChunkMaterial()
    {
        if (fallbackChunkMaterial != null) return fallbackChunkMaterial;
        fallbackChunkMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
        {
            name = "WallBreakChunk",
            color = new Color(.45f, .42f, .4f)
        };
        if (fallbackChunkMaterial.HasProperty("_BaseColor")) fallbackChunkMaterial.SetColor("_BaseColor", new Color(.45f, .42f, .4f));
        return fallbackChunkMaterial;
    }

    static Material DustMaterial()
    {
        if (dustMaterial != null) return dustMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
        if (shader == null) return null;
        dustMaterial = new Material(shader) { name = "WallBreakDust", mainTexture = DustTexture() };
        if (dustMaterial.HasProperty("_Surface")) dustMaterial.SetFloat("_Surface", 1f);
        if (dustMaterial.HasProperty("_Blend")) dustMaterial.SetFloat("_Blend", 0f);
        if (dustMaterial.HasProperty("_SrcBlend")) dustMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (dustMaterial.HasProperty("_DstBlend")) dustMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (dustMaterial.HasProperty("_ZWrite")) dustMaterial.SetFloat("_ZWrite", 0f);
        dustMaterial.SetOverrideTag("RenderType", "Transparent");
        dustMaterial.renderQueue = (int)RenderQueue.Transparent;
        dustMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        return dustMaterial;
    }

    // 가장자리가 부드럽게 흐려지는 둥근 연기 모양. 네모난 입자가 보이지 않게 한다.
    static Texture2D DustTexture()
    {
        if (dustTexture != null) return dustTexture;
        const int size = 64;
        dustTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "WallBreakDust", wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + .5f) / size * 2f - 1f;
                float dy = (y + .5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                // 둥근 덩어리 몇 개를 겹친 듯 가장자리를 살짝 울퉁불퉁하게 한다.
                float lumps = .08f * Mathf.Sin(Mathf.Atan2(dy, dx) * 5f) + .05f * Mathf.Sin(Mathf.Atan2(dy, dx) * 9f + 1.3f);
                float a = Mathf.Clamp01(1f - d / (.95f + lumps));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * (3f - 2f * a) * 255f));
            }
        dustTexture.SetPixels32(pixels);
        dustTexture.Apply(false, true);
        return dustTexture;
    }
}

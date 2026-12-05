using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 전장 바깥을 빙 둘러싸는 던전 배경. 벽은 쓰지 않는다.
[DisallowMultipleComponent]
public class ArenaBackgroundBuilderNew : MonoBehaviour
{
    [Tooltip("지정하면 무엇을 어떻게 채울지(프리팹 목록·회전·높이)를 그 배경에서 그대로 가져온다. 칸 수 범위(Rim/Deco Offset Cells)와 맵 연결은 각자 가진다.")]
    [SerializeField] ArenaBackgroundBuilderNew appearanceSource;
    [SerializeField] ProceduralMap map;
    [SerializeField] Transform backgroundRoot;
    [SerializeField] GameObject farGroundPrefab;
    [SerializeField] GameObject[] floorFillVariants;
    [SerializeField] float apronY = -0.02f;
    [SerializeField] GameObject[] pillarVariants;
    [SerializeField] GameObject[] torchVariants;
    [SerializeField] GameObject[] extraDecorVariants;
    [Tooltip("맵 한 칸의 월드 크기. ProceduralMap/GridMap의 cellSize(1m)와 같아야 배경이 맵 가장자리에 붙는다.")]
    [SerializeField] float cellSize = 1f;
    [Tooltip("맵 가장자리에서 몇 칸까지 바닥을 채울지. 바닥 타일 기준으로 세며 4~5칸을 권장한다.")]
    [SerializeField] int rimOffsetCells = 5;
    [Tooltip("맵 가장자리에서 몇 칸까지 장식을 둘지. 장식은 바닥이 깔린 칸 위에만 놓이므로 바닥 범위(Rim)보다 넓게 잡아도 그 밖에는 놓이지 않는다.")]
    [SerializeField] int decoOffsetCells = 7;
    [SerializeField] float farGroundY = -0.15f;
    [SerializeField] float farGroundSize = 240f;
    // CreatePrimitive 평면의 빌트인 머티리얼은 URP 빌드에서 마젠타로 보일 수 있어, URP Lit으로 직접 만든다.
    static Material sharedGroundMaterial;
    static bool groundShaderMissing;
    // 이번 Rebuild로 깐 바닥 타일과 장식. 맵이 블록과 함께 내놓아(ProceduralMap.Pieces) 물결로 같이 움직인다.
    // FarGround는 조각들이 가라앉아 사라지는 바닥이라 넣지 않는다.
    // 렌더러를 합쳐 만든 배경(전투 맵)에서는 합쳐진 조각은 오브젝트가 없어 여기에 들어가지 않는다.
    readonly List<Transform> pieces = new List<Transform>();
    // 렌더러를 합쳐 만든 배경에서만 쓴다. 합친 오브젝트와 런타임 메시를 들고 있다가 다시 만들 때 지운다.
    MapRendererCombiner combiner;
    bool combining;
    // 마지막으로 배경을 만든 레이아웃. Start에서 같은 맵의 배경을 다시 만들지 않으려고 기억한다.
    MapLayout builtLayout;
    bool built;
    public IReadOnlyList<Transform> Pieces => pieces;
    public enum BackgroundYawMode { Fixed, Random90, Random360 }
    [System.Serializable]
    public struct BackgroundRotationSettings
    {
        public BackgroundYawMode yawMode;
        [Tooltip("구버전 호환용. 현재는 무시된다. 원본 보정(수동 배치 자세)을 항상 유지한다.")]
        public bool forceUpright;
        [Tooltip("Yaw*원본 뒤에 곱해지는 미세조정. X에 -90/90을 넣어 눕힘/세움을 조정한다.")]
        public Vector3 eulerOffset;
        public float yOffset;
    }
    [System.Serializable]
    public class BackgroundRotationOverride
    {
        public GameObject prefab;
        public BackgroundYawMode yawMode;
        public bool forceUpright;
        public Vector3 eulerOffset;
        public float yOffset;
    }
    [Header("Rotation / Grounding")]
    [SerializeField] BackgroundRotationSettings floorRotation = new BackgroundRotationSettings { yawMode = BackgroundYawMode.Random90, forceUpright = true, eulerOffset = new Vector3(0f, 0f, 0f), yOffset = 0f };
    [SerializeField] BackgroundRotationSettings pillarRotation = new BackgroundRotationSettings { yawMode = BackgroundYawMode.Random90, forceUpright = true, eulerOffset = new Vector3(0f, 0f, 0f), yOffset = 0f };
    [SerializeField] BackgroundRotationSettings torchRotation = new BackgroundRotationSettings { yawMode = BackgroundYawMode.Random90, forceUpright = false, eulerOffset = new Vector3(0f, 0f, 0f), yOffset = 0f };
    [SerializeField] BackgroundRotationSettings extraRotation = new BackgroundRotationSettings { yawMode = BackgroundYawMode.Random90, forceUpright = true, eulerOffset = new Vector3(0f, 0f, 0f), yOffset = 0f };
    [SerializeField] float decoGroundY = 0f;
    [Tooltip("특정 프리팹만 따로 회전시키고 싶을 때 여기에 추가한다. 같은 프리팹 항목이 있으면 카테고리 설정보다 우선한다.")]
    [SerializeField] List<BackgroundRotationOverride> rotationOverrides;
    [Header("Edge Fog")]
    [Tooltip("배경(바닥·장식) 바깥 가장자리를 안개로 한 바퀴 둘러, 배경이 끝나는 경계가 또렷하게 보이지 않게 한다.")]
    [SerializeField] bool edgeFog = true;
    [Tooltip("안개 색. 바깥 먼 바닥이 보이는 색과 비슷하게 맞추면 안개가 옅어지는 쪽이 자연스럽게 이어진다.")]
    [SerializeField] Color edgeFogColor = new Color(0.40f, 0.39f, 0.36f, 1f);
    [Tooltip("배경 바깥 가장자리에서 안쪽으로 몇 칸부터 안개가 끼기 시작할지.")]
    [SerializeField, Min(0.5f)] float edgeFogInsetCells = 3f;
    [Tooltip("가장 짙은 곳에서 바깥으로 몇 칸에 걸쳐 안개가 옅어질지.")]
    [SerializeField, Min(1f)] float edgeFogFadeCells = 9f;
    [Tooltip("가장 짙은 곳의 진하기(0~1).")]
    [SerializeField, Range(0f, 1f)] float edgeFogDensity = 0.95f;

    void Start()
    {
        // 씬에 맵이 하나뿐인 경우: 부모에서 먼저 찾고, 그래도 없으면 하나일 때만 자동 연결한다.
        // Main처럼 맵이 둘(타이틀/전투)이면 자동 연결하지 않는다. 인스펙터에서 map을 직접 지정해야 한다.
        if (map == null) map = GetComponentInParent<ProceduralMap>();
        if (map == null) map = FindSingleMap();
        if (backgroundRoot == null) backgroundRoot = transform;
        // 맵이 먼저 생성되며 이미 이 배경을 깔았으면 다시 만들지 않는다. 다시 만들면
        // TitleBackdrop이 물결로 붙잡은 조각이 사라지고, 새 조각이 맵보다 먼저 제자리에 선다.
        if (built && builtLayout == (map != null ? map.GeneratedLayout : null)) return;
        Rebuild();
    }
#if UNITY_EDITOR
    // 인스펙터에서 회전값 바꿀 때마다 Play 재시작 없이 확인용. 실배치는 Start/Generate에서 Rebuild.
    [ContextMenu("Rebuild Background (Editor)")]
    void RebuildEditor()
    {
        Rebuild();
    }
#endif

    public void Rebuild() => Rebuild(false);

    // combineRenderers를 켜면 바닥 타일과 정적 장식을 오브젝트로 만들지 않고 청크·머티리얼별 메시로 합친다(MapRendererCombiner).
    // 자리와 종류는 칸마다 따로 굴리므로 합쳐도, 깔 범위가 달라도 같은 칸은 같다. 조각을 움직이는 미리보기 맵에서는 켜지 않는다.
    public void Rebuild(bool combineRenderers)
    {
        CopyAppearance();
        if (map == null) map = GetComponentInParent<ProceduralMap>();
        if (map == null) map = FindSingleMap();
        if (backgroundRoot == null) backgroundRoot = transform;
        combiner?.Clear();
        DestroyFogMesh();
        combining = combineRenderers;
        if (combining && combiner == null) combiner = new MapRendererCombiner();
        for (int i = backgroundRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = backgroundRoot.GetChild(i).gameObject;
            child.SetActive(false);
            if (Application.isPlaying) Destroy(child);
            else DestroyImmediate(child);
        }
        pieces.Clear();
        built = true;
        builtLayout = map != null ? map.GeneratedLayout : null;
        EnsureFarGround();
        if (map == null || map.GeneratedLayout == null) return;
        MapLayout layout = map.GeneratedLayout;
        int seed = 12345 ^ (layout.Width * 390451) ^ (layout.Height * 606347);
        seed = seed ^ (layout.SpawnA.x * 73856093) ^ (layout.SpawnB.y * 297121507);
        // 플레이 영역 근처 빈칸은 바깥/안쪽(도넛 구멍 등) 구분 없이 전부 채운다.
        // 예전에는 맵 바깥에서 닿는 칸만 골라서 일부 모양에서 한쪽이 비어 보였다.
        // 바닥(rim)은 360도 전체를 빠짐없이 두르고, 장식(deco)은 대칭으로만 놓는다.
        List<Vector2Int> rimCells = CollectRimCells(layout, rimOffsetCells);
        List<Vector2Int> decoCells = CollectRimCells(layout, decoOffsetCells);
        bool hasFloor = floorFillVariants != null && floorFillVariants.Length > 0;
        foreach (Vector2Int c in rimCells)
        {
            var rng = new CellRandom(seed, c, FloorChannel);
            GameObject prefab = null;
            if (hasFloor)
            {
                prefab = floorFillVariants[rng.Next(floorFillVariants.Length)];
                if (prefab == null) continue;
            }
            BackgroundRotationSettings placement = ApplyOverride(prefab, floorRotation);
            float yaw = RollYaw(ref rng, placement.yawMode);
            PlaceApronAt(c, layout, yaw, prefab, hasFloor, placement);
        }
        // 장식은 바닥이 깔린 칸 위에만 둔다. 바닥 밖에 놓으면 아무것도 받치지 않아 허공에 떠 보인다.
        var floorCells = new HashSet<Vector2Int>(rimCells);
        foreach (Vector2Int c in decoCells)
            if (floorCells.Contains(c)) PlaceDeco(c, layout, seed);
        if (combining) combiner.Build(backgroundRoot);
        BuildEdgeFog(layout);
    }

    // appearanceSource가 있으면 모양에 관한 값을 그쪽 것으로 덮는다. 직렬화된 값이 바뀌어도 되도록 매번 가져온다.
    void CopyAppearance()
    {
        ArenaBackgroundBuilderNew source = appearanceSource;
        if (source == null || source == this) return;
        farGroundPrefab = source.farGroundPrefab;
        floorFillVariants = source.floorFillVariants;
        pillarVariants = source.pillarVariants;
        torchVariants = source.torchVariants;
        extraDecorVariants = source.extraDecorVariants;
        apronY = source.apronY;
        cellSize = source.cellSize;
        farGroundY = source.farGroundY;
        farGroundSize = source.farGroundSize;
        floorRotation = source.floorRotation;
        pillarRotation = source.pillarRotation;
        torchRotation = source.torchRotation;
        extraRotation = source.extraRotation;
        decoGroundY = source.decoGroundY;
        rotationOverrides = source.rotationOverrides;
        edgeFog = source.edgeFog;
        edgeFogColor = source.edgeFogColor;
        edgeFogInsetCells = source.edgeFogInsetCells;
        edgeFogFadeCells = source.edgeFogFadeCells;
        edgeFogDensity = source.edgeFogDensity;
    }

    void OnDestroy()
    {
        // 런타임에 만든 메시는 오브젝트가 사라져도 남으므로 직접 지운다.
        combiner?.Clear();
        DestroyFogMesh();
    }

    // Instantiate(prefab, position, rotation, backgroundRoot)로 만든 오브젝트의 backgroundRoot 기준 행렬. 스케일은 프리팹 그대로다.
    Matrix4x4 LocalMatrix(GameObject prefab, Vector3 position, Quaternion rotation, float scale = 1f)
    {
        return Matrix4x4.TRS(backgroundRoot.InverseTransformPoint(position),
            Quaternion.Inverse(backgroundRoot.rotation) * rotation, prefab.transform.localScale * scale);
    }

    // 칸마다 따로 만드는 난수. seed·칸 좌표·용도로만 정해져서 깔 범위가 달라도 같은 칸은 같은 값을 낸다.
    // 로비 화면 미리보기 배경(5/7)과 전투 배경(7/10)은 범위가 달라도 겹치는 칸이 같아야 맵을 바꿔 끼울 때 배경이 바뀌어 보이지 않는다.
    // 할당 없이 정수 연산만 쓰므로 클라이언트마다 같은 결과가 나온다.
    struct CellRandom
    {
        uint state;

        public CellRandom(int seed, Vector2Int cell, uint channel)
        {
            unchecked
            {
                state = Mix((uint)seed * 0x9E3779B1u);
                // 맵 바깥 칸은 좌표가 음수다. 비트를 그대로 섞는다.
                state = Mix(state ^ (uint)cell.x);
                state = Mix(state ^ (uint)cell.y);
                state = Mix(state ^ channel);
            }
        }

        // murmur3 fmix32
        static uint Mix(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return h;
            }
        }

        uint NextUInt()
        {
            unchecked
            {
                state += 0x9E3779B9u;
                return Mix(state);
            }
        }

        public int Next(int max) => (int)(NextUInt() % (uint)max);
        public double NextDouble() => NextUInt() / 4294967296.0;
    }
    // 같은 칸이라도 바닥과 장식은 다른 난수를 쓴다.
    const uint FloorChannel = 1;
    const uint DecoChannel = 2;

    static Vector2Int MirrorCell(Vector2Int c, MapLayout layout)
    {
        return new Vector2Int(layout.Width - 1 - c.x, layout.Height - 1 - c.y);
    }
    void PlaceApronAt(Vector2Int c, MapLayout layout, float yaw, GameObject prefab, bool hasFloor, BackgroundRotationSettings settings)
    {
        Vector3 pos = CellToWorld(c, layout);
        pos.y = apronY + settings.yOffset;
        GameObject go = null;
        if (hasFloor)
        {
            if (prefab == null) return;
            Quaternion rot = ResolveRotation(prefab.transform.rotation, yaw, settings);
            // 합칠 수 있으면 오브젝트를 만들지 않는다. 만들자마자 지우던 콜라이더도 생기지 않는다.
            if (combining && combiner.Add(prefab, LocalMatrix(prefab, pos, rot))) return;
            go = Instantiate(prefab, pos, rot, backgroundRoot);
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.transform.SetParent(backgroundRoot, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            float s = cellSize / 10f;
            go.transform.localScale = new Vector3(s, 1f, s);
            var r2 = go.GetComponent<Renderer>();
            if (r2 != null) r2.sharedMaterial = GroundMaterial();
        }
        go.name = "Apron_" + c.x + "_" + c.y;
        StripColliders(go);
        pieces.Add(go.transform);
    }
    // 장식이 놓일 확률의 기준값과, 맵에서 멀어질수록 얼마나 성겨지는지(칸 수 기준, 범위와 무관한 고정값).
    const double DecoBaseChance = 0.6;
    const float DecoFalloffCells = 9f;
    const float DecoMinDensity = 0.3f;
    // 장식이 덩어리로 모이게 하는 노이즈의 크기. 작을수록 잘게 뭉친다.
    const float DecoClusterScale = 0.3f;
    // 칸 안에서 장식이 흐트러지는 최대 거리(칸 크기 비율)와 크기 변화 폭.
    const float DecoJitter = 0.32f;

    void PlaceDeco(Vector2Int c, MapLayout layout, int seed)
    {
        // 미러쌍당 장식 유무/종류/방향을 1회만 굴린다. 양쪽이 다르면 공정성이 깨진다.
        // 쌍의 두 칸은 행 우선으로 앞선 칸(대표)의 난수를 같이 쓰고, 대표가 아닌 칸은 반대 방향(+180°)으로 둔다.
        // 미러 칸이 깔 범위 안에 있는지와 관계없이 대표가 정해져서, 대칭이 없는 맵에서도 같은 칸은 범위와 관계없이 같다.
        Vector2Int m = MirrorCell(c, layout);
        bool mirrored = m.y < c.y || (m.y == c.y && m.x < c.x);
        Vector2Int rep = mirrored ? m : c;
        var rng = new CellRandom(seed, rep, DecoChannel);
        // 자연스럽게: 맵 가까이는 빽빽하고 멀수록 성기며, 노이즈로 덩어리지게 모인다.
        // 거리는 대표 칸 기준으로 재서 대칭이 없는 맵에서도 쌍의 두 칸이 같은 밀도를 쓴다.
        // 성김이 멈추는 거리(DecoFalloffCells)까지만 재므로 깔 범위가 달라도 같은 칸은 같은 값이다.
        float distance = PlayableDistance(layout, rep.x, rep.y, Mathf.CeilToInt(DecoFalloffCells));
        float falloff = Mathf.Lerp(1f, DecoMinDensity, Mathf.Clamp01(distance / DecoFalloffCells));
        float cluster = Mathf.PerlinNoise(rep.x * DecoClusterScale + 31.7f + (seed & 0xFF) * 0.37f,
            rep.y * DecoClusterScale + 17.3f);
        double chance = DecoBaseChance * falloff * Mathf.Lerp(0.25f, 1.6f, cluster);
        double r = rng.NextDouble();
        double kind = rng.NextDouble();
        GameObject prefab = null;
        BackgroundRotationSettings settings = pillarRotation;
        bool hasPillar = pillarVariants != null && pillarVariants.Length > 0;
        bool hasTorch = torchVariants != null && torchVariants.Length > 0;
        bool hasExtra = extraDecorVariants != null && extraDecorVariants.Length > 0;
        if (r < chance && (hasPillar || hasTorch))
        {
            // 횃불은 드물게, 나머지는 소품(덤불·통·통나무 등).
            if (hasTorch && (!hasPillar || kind < 0.2))
            {
                prefab = torchVariants[rng.Next(torchVariants.Length)];
                settings = torchRotation;
            }
            else
            {
                prefab = pillarVariants[rng.Next(pillarVariants.Length)];
                settings = pillarRotation;
            }
        }
        else if (hasExtra && r < chance + 0.15)
        {
            prefab = extraDecorVariants[rng.Next(extraDecorVariants.Length)];
            settings = extraRotation;
        }
        if (prefab == null) return;
        settings = ApplyOverride(prefab, settings);
        float yaw = RollYaw(ref rng, settings.yawMode);
        if (mirrored) yaw = (yaw + 180f) % 360f;
        // 칸 가운데에 줄 맞춰 서 있지 않도록 흐트러뜨리고 크기를 조금씩 바꾼다. 미러 칸은 같은 값을 반대로 쓴다.
        float jitterX = ((float)rng.NextDouble() * 2f - 1f) * DecoJitter * cellSize;
        float jitterZ = ((float)rng.NextDouble() * 2f - 1f) * DecoJitter * cellSize;
        float scale = 0.85f + 0.35f * (float)rng.NextDouble();
        Vector3 offset = new Vector3(jitterX, 0f, jitterZ);
        if (mirrored) offset = -offset;
        SpawnDecoAt(c, layout, prefab, yaw, settings, offset, scale);
    }
    void SpawnDecoAt(Vector2Int c, MapLayout layout, GameObject prefab, float yaw, BackgroundRotationSettings settings,
        Vector3 offset, float scale)
    {
        Vector3 pos = CellToWorld(c, layout) + offset;
        // 예외없이 원본 보정대로: 수동 드래그 자세(X-90 같은 축 보정 포함)를 살리고 Yaw만 곱한다.
        Quaternion rot = ResolveRotation(prefab.transform.rotation, yaw, settings);
        // 애니메이터·파티클·조명·스크립트가 없는 정적 장식은 만들지 않고 합친다. GroundSnap과 같은 계산으로 바닥에 맞춘다.
        if (combining && combiner.TryGetFirstRendererMinY(prefab,
                backgroundRoot.localToWorldMatrix * LocalMatrix(prefab, pos, rot, scale), out float minY))
        {
            Vector3 snapped = pos;
            snapped.y += decoGroundY + settings.yOffset - minY;
            // 뒤집힌 스케일처럼 합치지 못하는 자리면 아래에서 원래대로 만든다.
            if (combiner.Add(prefab, LocalMatrix(prefab, snapped, rot, scale))) return;
        }
        var go = Instantiate(prefab, pos, rot, backgroundRoot);
        go.transform.localScale *= scale;
        go.name = "Deco_" + c.x + "_" + c.y;
        StripColliders(go);
        GroundSnap(go, decoGroundY + settings.yOffset);
        // 땅에 맞춘 뒤의 위치가 물결이 돌아올 제자리다.
        pieces.Add(go.transform);
    }
    static float RollYaw(ref CellRandom rng, BackgroundYawMode mode)
    {
        switch (mode)
        {
            case BackgroundYawMode.Random360: return (float)(rng.NextDouble() * 360.0);
            case BackgroundYawMode.Random90: return rng.Next(4) * 90f;
            default: return 0f;
        }
    }
    static Quaternion ResolveRotation(Quaternion prefabRotation, float yaw, BackgroundRotationSettings settings)
    {
        // 수동 배치 자세를 최우선으로 살린다: Yaw(월드Y) * 프리팹원본. 원본을 버리지 않는다.
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        q *= prefabRotation; // auto-correct
        if (settings.eulerOffset != Vector3.zero) q *= Quaternion.Euler(settings.eulerOffset);
        return q;
    }
    BackgroundRotationSettings ApplyOverride(GameObject prefab, BackgroundRotationSettings settings)
    {
        if (prefab == null || rotationOverrides == null) return settings;
        for (int i = 0; i < rotationOverrides.Count; i++)
        {
            BackgroundRotationOverride o = rotationOverrides[i];
            if (o == null || o.prefab != prefab) continue;
            settings.yawMode = o.yawMode;
            settings.forceUpright = o.forceUpright;
            settings.eulerOffset = o.eulerOffset;
            settings.yOffset = o.yOffset;
            return settings;
        }
        return settings;
    }
    List<Vector2Int> CollectRimCells(MapLayout layout, int offset)
    {
        var list = new List<Vector2Int>();
        // 맵 바깥까지 확장해서 둘러싼다. 예전에는 0~Width 안에서만 골라서
        // 전장 가장자리에서 잘렸다. 바깥 좌표도 CellToWorld로 배치된다.
        for (int y = -offset; y < layout.Height + offset; y++)
            for (int x = -offset; x < layout.Width + offset; x++)
            {
                if (x >= 0 && y >= 0 && x < layout.Width && y < layout.Height
                    && layout[x, y] != MapCell.Void) continue;
                if (IsNearPlayable(layout, x, y, offset)) list.Add(new Vector2Int(x, y));
            }
        return list;
    }
    // (x, y)에서 가장 가까운 플레이 칸까지의 체비셰프 거리. limit 안에 없으면 limit + 1.
    // 맵 바깥이든 안쪽 구멍이든 같은 방식으로 잰다. IsNearPlayable(limit)이 참이면 결과는 limit 이하다.
    static int PlayableDistance(MapLayout layout, int x, int y, int limit)
    {
        for (int ring = 0; ring <= limit; ring++)
            for (int dy = -ring; dy <= ring; dy++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                    int nx = x + dx; int ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= layout.Width || ny >= layout.Height) continue;
                    if (layout[nx, ny] != MapCell.Void) return ring;
                }
        return limit + 1;
    }
    bool IsNearPlayable(MapLayout layout, int x, int y, int offset)
    {
        // (x, y)는 맵 바깥일 수 있다. 주변 offset 안에 플레이 영역이 있으면 true.
        for (int dy = -offset; dy <= offset; dy++)
            for (int dx = -offset; dx <= offset; dx++)
            {
                int nx = x + dx; int ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= layout.Width || ny >= layout.Height) continue;
                if (layout[nx, ny] != MapCell.Void) return true;
            }
        return false;
    }
    Vector3 CellToWorld(Vector2Int c, MapLayout layout)
    {
        float wx = (c.x - (layout.Width - 1) * 0.5f) * cellSize;
        float wz = ((layout.Height - 1) * 0.5f - c.y) * cellSize;
        return new Vector3(wx, 0f, wz);
    }
    void GroundSnap(GameObject go, float groundY)
    {
        if (go == null) return;
        Renderer rend = go.GetComponentInChildren<Renderer>();
        if (rend == null) return;
        float minY = rend.bounds.min.y;
        Vector3 p = go.transform.position;
        // 회전 적용 후 bounds 기준으로 바닥(groundY)에 정확히 맞춘다. 눕거나 기울어도 파묻히지 않는다.
        p.y += (groundY - minY);
        go.transform.position = p;
    }
    void EnsureFarGround()
    {
        if (farGroundPrefab != null)
        {
            var go = Instantiate(farGroundPrefab, new Vector3(0f, farGroundY, 0f), Quaternion.identity, backgroundRoot);
            go.name = "FarGround";
            StripColliders(go);
            return;
        }
        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.transform.SetParent(backgroundRoot, false);
        plane.transform.position = new Vector3(0f, farGroundY, 0f);
        float s = farGroundSize / 10f;
        plane.transform.localScale = new Vector3(s, 1f, s);
        plane.name = "FarGround (Auto)";
        var col = plane.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
        var rend = plane.GetComponent<Renderer>();
        if (rend != null) rend.sharedMaterial = GroundMaterial();
    }

    // URP Lit 머티리얼을 코드로 만든다. CreatePrimitive 기본 머티리얼은 URP 빌드에서
    // 셰이더가 걷혀 마젠타(보라색)로 보이는 원인이 된다. 카메라 배경색/포그색과 맞춤.
    // 전용 서버 빌드(Dedicated Server Optimizations)에는 셰이더가 없어 null을 돌려준다. 그리지 않으니 머티리얼 없이 둔다.
    static Material GroundMaterial()
    {
        if (sharedGroundMaterial != null || groundShaderMissing) return sharedGroundMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            // 맵을 만들 때마다 같은 셰이더를 다시 찾지 않는다.
            groundShaderMissing = true;
            return null;
        }
        sharedGroundMaterial = new Material(shader);
        sharedGroundMaterial.color = new Color(0.05490196f, 0.07450981f, 0.12156863f);
        return sharedGroundMaterial;
    }
    static void StripColliders(GameObject go)
    {
        foreach (Collider col in go.GetComponentsInChildren<Collider>())
        {
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }
    }

    // 안개는 낮은 층(바닥과 장식 밑동)과 높은 층(장식 윗부분) 두 겹이다. 높은 층은 옅게 깔아 두께가 있어 보이게 한다.
    const float FogLowY = 0.3f;
    const float FogHighY = 1.4f;
    const float FogHighAlpha = 0.55f;
    // 알파가 이보다 작은 네 꼭짓점으로 된 칸은 그리지 않는다.
    const float FogMinAlpha = 0.004f;
    public const string EdgeFogName = "EdgeFog";
    static Material sharedFogMaterial;
    static bool fogShaderMissing;
    static readonly int FogColorId = Shader.PropertyToID("_Color");
    Mesh fogMesh;
    Transform fogTransform;
    MaterialPropertyBlock fogProperties;
    // 안개 격자 한 층의 꼭짓점 자리(fogTransform 기준)와 진하기. 두 층은 같은 순서로 이어 붙어 있다(낮은 층, 높은 층).
    Vector3[] fogPoints;
    float[] fogBaseAlpha;
    Color[] fogColors;

    // 안개 격자 한 층의 꼭짓점 수. 안개가 없으면 0이다.
    public int FogPointCount => fogMesh != null && fogPoints != null ? fogPoints.Length : 0;

    // 안개 꼭짓점 i의 월드 위치. 물결(TitleBackdrop)이 조각과 같은 출발 시간을 매기는 데 쓴다.
    public Vector3 FogPointPosition(int i) => fogTransform.TransformPoint(fogPoints[i]);

    // 안개 꼭짓점마다 얼마나 보일지(0은 안 보임, 1은 원래 진하기). 길이는 FogPointCount다.
    // 물결로 조각이 가라앉고 솟는 동안 그 자리의 안개도 같이 옅어지고 짙어지게 한다.
    public void SetFogLevels(float[] levels)
    {
        int count = FogPointCount;
        if (count == 0 || levels == null || levels.Length != count) return;
        for (int i = 0; i < count; i++)
        {
            float level = Mathf.Clamp01(levels[i]);
            fogColors[i].a = fogBaseAlpha[i] * level;
            fogColors[count + i].a = fogBaseAlpha[i] * FogHighAlpha * level;
        }
        fogMesh.colors = fogColors;
    }

    // 배경 바깥 가장자리를 따라 안개 고리를 깐다. 맵 조각이 아니라 물결(Pieces)에 넣지 않고 합치지도 않는다.
    // 진하기는 가장 가까운 플레이 칸까지의 체비셰프 거리(배경을 까는 기준과 같다)로 정한다.
    void BuildEdgeFog(MapLayout layout)
    {
        if (!edgeFog || edgeFogDensity <= 0f) return;
        // 전용 서버처럼 그리지 않는 곳에서는 만들지 않는다.
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        Material material = FogMaterial();
        if (material == null) return;

        // 배경 바깥 끝(마지막 바닥 칸의 바깥 모서리)까지의 칸 거리.
        float edge = rimOffsetCells + 0.5f;
        int pad = rimOffsetCells + Mathf.CeilToInt(edgeFogFadeCells) + 2;
        int gw = layout.Width + pad * 2;
        int gh = layout.Height + pad * 2;
        float[] alpha = new float[gw * gh];
        int[] distance = ChebyshevDistances(layout, pad, gw, gh);
        bool any = false;
        for (int i = 0; i < alpha.Length; i++)
        {
            float d = distance[i];
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge - edgeFogInsetCells, edge, d));
            float fall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge + 1f, edge + edgeFogFadeCells, d));
            alpha[i] = rise * fall * edgeFogDensity;
            any |= alpha[i] > FogMinAlpha;
        }
        if (!any) return;

        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        // 낮은 층을 먼저 그려야 위에서 볼 때 높은 층이 그 위에 덮인다.
        AddFogLayer(layout, pad, gw, gh, alpha, FogLowY, 1f, 0f, vertices, colors, uvs, triangles);
        AddFogLayer(layout, pad, gw, gh, alpha, FogHighY, FogHighAlpha, 1f, vertices, colors, uvs, triangles);

        int count = gw * gh;
        fogPoints = new Vector3[count];
        for (int i = 0; i < count; i++) fogPoints[i] = vertices[i];
        fogBaseAlpha = alpha;
        fogColors = colors.ToArray();

        fogMesh = new Mesh { name = EdgeFogName };
        if (vertices.Count > 65000) fogMesh.indexFormat = IndexFormat.UInt32;
        fogMesh.SetVertices(vertices);
        fogMesh.SetColors(colors);
        fogMesh.SetUVs(0, uvs);
        fogMesh.SetTriangles(triangles, 0);
        fogMesh.RecalculateBounds();

        var go = new GameObject(EdgeFogName);
        go.transform.SetParent(backgroundRoot, false);
        fogTransform = go.transform;
        go.AddComponent<MeshFilter>().sharedMesh = fogMesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        if (fogProperties == null) fogProperties = new MaterialPropertyBlock();
        fogProperties.SetColor(FogColorId, edgeFogColor);
        renderer.SetPropertyBlock(fogProperties);
    }

    // 맵을 pad칸 넓힌 격자에서 칸마다 가장 가까운 플레이 칸까지의 체비셰프 거리. 두 번 훑어 구한다.
    static int[] ChebyshevDistances(MapLayout layout, int pad, int gw, int gh)
    {
        const int Far = 1 << 20;
        var d = new int[gw * gh];
        for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                int x = gx - pad, y = gy - pad;
                bool playable = x >= 0 && y >= 0 && x < layout.Width && y < layout.Height && layout[x, y] != MapCell.Void;
                d[gy * gw + gx] = playable ? 0 : Far;
            }
        for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                int i = gy * gw + gx;
                int v = d[i];
                if (gx > 0) v = Mathf.Min(v, d[i - 1] + 1);
                if (gy > 0)
                {
                    v = Mathf.Min(v, d[i - gw] + 1);
                    if (gx > 0) v = Mathf.Min(v, d[i - gw - 1] + 1);
                    if (gx < gw - 1) v = Mathf.Min(v, d[i - gw + 1] + 1);
                }
                d[i] = v;
            }
        for (int gy = gh - 1; gy >= 0; gy--)
            for (int gx = gw - 1; gx >= 0; gx--)
            {
                int i = gy * gw + gx;
                int v = d[i];
                if (gx < gw - 1) v = Mathf.Min(v, d[i + 1] + 1);
                if (gy < gh - 1)
                {
                    v = Mathf.Min(v, d[i + gw] + 1);
                    if (gx < gw - 1) v = Mathf.Min(v, d[i + gw + 1] + 1);
                    if (gx > 0) v = Mathf.Min(v, d[i + gw - 1] + 1);
                }
                d[i] = v;
            }
        return d;
    }

    // 칸 가운데를 꼭짓점으로 하는 격자 한 층. 네 꼭짓점이 모두 거의 투명한 칸은 뺀다.
    void AddFogLayer(MapLayout layout, int pad, int gw, int gh, float[] alpha, float y, float alphaScale, float layer,
        List<Vector3> vertices, List<Color> colors, List<Vector2> uvs, List<int> triangles)
    {
        int start = vertices.Count;
        for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                Vector3 world = CellToWorld(new Vector2Int(gx - pad, gy - pad), layout);
                world.y = y;
                vertices.Add(backgroundRoot.InverseTransformPoint(world));
                colors.Add(new Color(1f, 1f, 1f, alpha[gy * gw + gx] * alphaScale));
                uvs.Add(new Vector2(layer, 0f));
            }
        for (int gy = 0; gy < gh - 1; gy++)
            for (int gx = 0; gx < gw - 1; gx++)
            {
                int a = gy * gw + gx, b = a + 1, c = a + gw, e = c + 1;
                if (alpha[a] <= FogMinAlpha && alpha[b] <= FogMinAlpha && alpha[c] <= FogMinAlpha && alpha[e] <= FogMinAlpha)
                    continue;
                triangles.Add(start + a); triangles.Add(start + b); triangles.Add(start + c);
                triangles.Add(start + b); triangles.Add(start + e); triangles.Add(start + c);
            }
    }

    // 전용 서버 빌드처럼 셰이더가 없으면 null이다.
    static Material FogMaterial()
    {
        if (sharedFogMaterial != null || fogShaderMissing) return sharedFogMaterial;
        Shader shader = Resources.Load<Shader>("MapEdgeFog");
        if (shader == null || !shader.isSupported)
        {
            fogShaderMissing = true;
            return null;
        }
        sharedFogMaterial = new Material(shader) { name = "MapEdgeFog (Runtime)" };
        return sharedFogMaterial;
    }

    void DestroyFogMesh()
    {
        fogPoints = null;
        fogBaseAlpha = null;
        fogColors = null;
        fogTransform = null;
        if (fogMesh == null) return;
        if (Application.isPlaying) Destroy(fogMesh);
        else DestroyImmediate(fogMesh);
        fogMesh = null;
    }

    // 맵이 하나뿐인 씬용. Main처럼 맵이 둘이면 null을 돌려준다.
    static ProceduralMap FindSingleMap()
    {
#if UNITY_2022_2_OR_NEWER
        ProceduralMap[] maps = FindObjectsByType<ProceduralMap>(FindObjectsSortMode.None);
#else
        ProceduralMap[] maps = FindObjectsOfType<ProceduralMap>();
#endif
        return maps != null && maps.Length == 1 ? maps[0] : null;
    }
}

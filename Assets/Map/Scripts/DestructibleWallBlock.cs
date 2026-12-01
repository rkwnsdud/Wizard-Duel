using System.Collections.Generic;
using UnityEngine;

public sealed class DestructibleWallBlock : MonoBehaviour, IEnvironmentDestructible
{
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int Smoothness = Shader.PropertyToID("_Smoothness");

    // 벽 블록 크기: 바닥 1×1, 높이 2, 원점은 바닥 가운데. 돌 메시는 표면이 거칠어 ±0.51, 높이 2.02까지 나온다.
    const float HalfWidth = .5f;
    const float Height = 2f;
    // 균열 띠가 표면 안팎으로 걸치는 두께. 바깥쪽을 거친 돌 표면보다 조금 더 내밀어 묻히지 않게 한다.
    const float InnerDepth = .015f;
    const float OuterDepth = .04f;

    // 균열 모양은 모든 파괴 가능한 벽이 같이 쓴다. 블록마다 90° 단위로 돌려 깔리므로 벽마다 보이는 면이 다르다.
    static Mesh sharedMesh;
    static Material sharedCrackMaterial;

    public int CellX { get; private set; }
    public int CellZ { get; private set; }
    public bool IsDestroyed { get; private set; }

    void Awake() => AddCrackMarks();
    public void SetCell(int x, int z) { CellX = x; CellZ = z; }

    void AddCrackMarks()
    {
        // 잔해 조각은 벽 자신의 돌 재질을 쓴다. 균열을 붙이기 전에 읽어 둔다.
        MeshRenderer wallRenderer = GetComponentInChildren<MeshRenderer>();
        Material stone = wallRenderer != null ? wallRenderer.sharedMaterial : null;

        var cracks = new GameObject("Cracks");
        cracks.transform.SetParent(transform, false);
        cracks.AddComponent<MeshFilter>().sharedMesh = SharedMesh();
        var renderer = cracks.AddComponent<MeshRenderer>();
        Material crack = SharedCrackMaterial();
        renderer.sharedMaterials = new[] { crack, stone != null ? stone : crack };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static Material SharedCrackMaterial()
    {
        if (sharedCrackMaterial != null) return sharedCrackMaterial;
        // 조명을 받아도 틈으로 읽히도록 거의 검정에 광택 없이 둔다.
        sharedCrackMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
        {
            name = "DestructibleWallCrack",
            hideFlags = HideFlags.DontSave
        };
        if (sharedCrackMaterial.HasProperty(BaseColor)) sharedCrackMaterial.SetColor(BaseColor, new Color(.025f, .02f, .018f));
        else sharedCrackMaterial.color = new Color(.025f, .02f, .018f);
        if (sharedCrackMaterial.HasProperty(Smoothness)) sharedCrackMaterial.SetFloat(Smoothness, 0f);
        return sharedCrackMaterial;
    }

    static Mesh SharedMesh()
    {
        if (sharedMesh != null) return sharedMesh;
        var builder = new CrackMeshBuilder();
        BuildCracks(builder, new System.Random(20261201));
        sharedMesh = builder.ToMesh("DestructibleWallCracks");
        sharedMesh.hideFlags = HideFlags.DontSave;
        return sharedMesh;
    }

    // 윗면 가운데 근처에서 네 모서리로 갈라진 금이 옆면 위 가장자리로 넘어가 아래로 길게 내려간다.
    // 끊김 없이 이어진 큰 균열 + 잔가지 + 모서리 이 빠짐 + 발치의 돌 부스러기로 "곧 무너질 벽"처럼 보이게 한다.
    static void BuildCracks(CrackMeshBuilder builder, System.Random random)
    {
        var topCenter = new Vector2(Range(random, -.12f, .12f), Range(random, -.12f, .12f));
        Vector3 topCenter3 = new Vector3(topCenter.x, Height, topCenter.y);

        for (int faceIndex = 0; faceIndex < 4; faceIndex++)
        {
            Face face = Face.Side(faceIndex);
            float startU = Range(random, -.28f, .28f);

            // 윗면: 가운데에서 이 면의 위 모서리까지.
            Vector3 edge = face.Point(startU, Height);
            AddJagged(builder, random, Face.Top, topCenter3, edge, .085f, .065f, 4);

            // 옆면: 위 모서리에서 아래로 내려가는 큰 균열.
            List<Vector3> main = Walk(random, face, startU, Height, down: true, steps: 9, stepLength: .2f, wobble: .38f);
            AddPath(builder, face, main, .09f, .04f);

            // 큰 균열에서 갈라지는 가지 3개.
            for (int b = 0; b < 3; b++)
            {
                int at = Mathf.Min(main.Count - 1, 1 + random.Next(Mathf.Max(1, main.Count - 3)));
                Vector2 origin = face.ToUv(main[at]);
                float side = random.Next(2) == 0 ? -1f : 1f;
                List<Vector3> branch = WalkFrom(random, face, origin, new Vector2(side, -.55f).normalized,
                    steps: 3 + random.Next(2), stepLength: .14f, wobble: .45f);
                AddPath(builder, face, branch, .055f, .025f);
            }

            // 아래 모서리에서 위로 올라오는 두 번째 큰 금. 위에서 내려온 금과 반대쪽 절반을 맡는다.
            float bottomU = startU < 0f ? Range(random, .1f, .38f) : Range(random, -.38f, -.1f);
            List<Vector3> rising = WalkFrom(random, face, new Vector2(bottomU, .12f), new Vector2(-Mathf.Sign(bottomU) * .25f, 1f).normalized,
                steps: 5, stepLength: .18f, wobble: .4f);
            AddPath(builder, face, rising, .075f, .035f);

            // 양 옆 모서리에서 안쪽으로 들어오는 짧은 금. 한쪽은 아래 절반, 다른 쪽은 위 절반에 둔다.
            float edgeSide = random.Next(2) == 0 ? -1f : 1f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? edgeSide : -edgeSide;
                var edgeOrigin = new Vector2(s * HalfWidth, e == 0 ? Range(random, .35f, .95f) : Range(random, 1.1f, 1.75f));
                AddPath(builder, face, WalkFrom(random, face, edgeOrigin, new Vector2(-s, Range(random, -.4f, .4f)).normalized,
                    steps: 3, stepLength: .13f, wobble: .4f), .06f, .03f);
            }

            // 면을 2열×4행으로 나눠 칸마다 잔금을 하나씩 둔다. 금이 한쪽에 몰리지 않고 면 전체에 퍼진다.
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 2; col++)
                {
                    var origin = new Vector2(Range(random, col == 0 ? -.4f : .05f, col == 0 ? -.05f : .4f),
                        Range(random, .2f + row * .45f, .55f + row * .45f));
                    float angle = Range(random, 0f, Mathf.PI * 2f);
                    AddPath(builder, face, WalkFrom(random, face, origin, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                        steps: 2 + random.Next(2), stepLength: .11f, wobble: .55f), .045f, .022f);
                }

            // 위 모서리가 떨어져 나간 듯한 어두운 이 빠짐.
            float chipU = Mathf.Clamp(startU + (random.Next(2) == 0 ? -1f : 1f) * Range(random, .14f, .22f), -.4f, .4f);
            builder.AddChip(face.Point(chipU, Height), face.Normal, Range(random, .13f, .18f), Range(random, .09f, .13f));

            // 발치에 떨어진 돌 부스러기.
            for (int r = 0; r < 3; r++)
            {
                float u = Range(random, -.42f, .42f);
                float size = Range(random, .05f, .1f);
                Vector3 p = face.Point(u, size * .45f) + face.Normal * Range(random, .06f, .2f);
                builder.AddRubble(p, size, Quaternion.Euler(Range(random, 0f, 40f), Range(random, 0f, 360f), Range(random, 0f, 40f)));
            }
        }

        // 윗면 네 귀퉁이마다 사이 금 하나.
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -1f : 1f;
            float sz = (i & 2) == 0 ? -1f : 1f;
            Vector3 from = topCenter3 + new Vector3(sx * Range(random, .04f, .12f), 0f, sz * Range(random, .04f, .12f));
            Vector3 to = new Vector3(sx * Range(random, .28f, .44f), Height, sz * Range(random, .28f, .44f));
            AddJagged(builder, random, Face.Top, from, to, .05f, .025f, 3);
        }
        // 윗면에 들뜬 돌조각 하나.
        builder.AddRubble(new Vector3(Range(random, -.25f, .25f), Height + .03f, Range(random, -.25f, .25f)), .12f,
            Quaternion.Euler(Range(random, 8f, 18f), Range(random, 0f, 360f), Range(random, -15f, 15f)));
    }

    static List<Vector3> Walk(System.Random random, Face face, float u, float v, bool down, int steps, float stepLength, float wobble)
        => WalkFrom(random, face, new Vector2(u, v), down ? Vector2.down : Vector2.up, steps, stepLength, wobble);

    // 방향을 조금씩 틀며 지그재그로 나아간다. 면 밖으로 나가면 멈춘다.
    static List<Vector3> WalkFrom(System.Random random, Face face, Vector2 start, Vector2 direction, int steps, float stepLength, float wobble)
    {
        var points = new List<Vector3> { face.Point(start.x, start.y) };
        Vector2 p = start;
        Vector2 heading = direction;
        for (int i = 0; i < steps; i++)
        {
            float angle = Range(random, -wobble, wobble) * Mathf.Rad2Deg;
            Vector2 step = (Vector2)(Quaternion.Euler(0f, 0f, angle) * heading) * stepLength * Range(random, .7f, 1.2f);
            // 본 방향에서 너무 벗어나지 않게 원래 방향 쪽으로 당긴다.
            heading = Vector2.Lerp(step.normalized, direction, .45f).normalized;
            p += step;
            p.x = Mathf.Clamp(p.x, -HalfWidth + .04f, HalfWidth - .04f);
            if (p.y < .12f || p.y > Height) break;
            points.Add(face.Point(p.x, p.y));
        }
        return points;
    }

    static void AddJagged(CrackMeshBuilder builder, System.Random random, Face face, Vector3 from, Vector3 to,
        float startWidth, float endWidth, int segments)
    {
        var points = new List<Vector3> { from };
        Vector3 along = to - from;
        Vector3 across = Vector3.Cross(face.Normal, along).normalized;
        for (int i = 1; i < segments; i++)
            points.Add(from + along * (i / (float)segments) + across * Range(random, -.07f, .07f));
        points.Add(to);
        AddPath(builder, face, points, startWidth, endWidth);
    }

    static void AddPath(CrackMeshBuilder builder, Face face, List<Vector3> points, float startWidth, float endWidth)
    {
        for (int i = 0; i + 1 < points.Count; i++)
        {
            float t = points.Count <= 2 ? 0f : i / (float)(points.Count - 2);
            builder.AddSegment(points[i], points[i + 1], face.Normal, Mathf.Lerp(startWidth, endWidth, t), InnerDepth, OuterDepth);
        }
    }

    static float Range(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

    readonly struct Face
    {
        public readonly Vector3 Normal;
        readonly Vector3 tangent;
        readonly Vector3 up;
        readonly Vector3 origin;

        Face(Vector3 origin, Vector3 normal, Vector3 tangent, Vector3 up)
        {
            this.origin = origin;
            Normal = normal;
            this.tangent = tangent;
            this.up = up;
        }

        public static Face Top => new Face(new Vector3(0f, Height, 0f), Vector3.up, Vector3.right, Vector3.forward);

        public static Face Side(int index)
        {
            Vector3 normal = Quaternion.Euler(0f, index * 90f, 0f) * Vector3.forward;
            return new Face(normal * HalfWidth, normal, Vector3.Cross(Vector3.up, normal), Vector3.up);
        }

        public Vector3 Point(float u, float v) => origin + tangent * u + up * v;
        public Vector2 ToUv(Vector3 point) => new Vector2(Vector3.Dot(point - origin, tangent), Vector3.Dot(point - origin, up));
    }

    // 상자 여러 개를 한 메시로 모은다. 하위 메시 0 = 균열(검정), 1 = 돌 부스러기(벽 재질).
    sealed class CrackMeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> crackTriangles = new List<int>();
        readonly List<int> rubbleTriangles = new List<int>();

        // 면 위의 두 점을 잇는 띠. 양 끝을 폭의 절반만큼 늘려 이어지는 마디 사이에 틈이 안 생기게 한다.
        public void AddSegment(Vector3 a, Vector3 b, Vector3 normal, float width, float inner, float outer)
        {
            Vector3 along = b - a;
            float length = along.magnitude;
            if (length < 1e-4f) return;
            Vector3 dir = along / length;
            Vector3 side = Vector3.Cross(normal, dir).normalized;
            Vector3 center = (a + b) * .5f + normal * ((outer - inner) * .5f);
            AddBox(center, dir * (length * .5f + width * .5f), side * (width * .5f), normal * ((outer + inner) * .5f), crackTriangles);
        }

        // 모서리에 걸친 어두운 쐐기. 위 모서리가 깨져 나간 자리처럼 보인다.
        public void AddChip(Vector3 edgePoint, Vector3 normal, float width, float depth)
        {
            Vector3 side = Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 center = edgePoint + Vector3.up * (OuterDepth * .5f) + normal * (OuterDepth * .5f) - Vector3.up * (depth * .5f);
            Quaternion tilt = Quaternion.AngleAxis(12f, side);
            AddBox(center, tilt * side * (width * .5f), tilt * Vector3.up * (depth * .5f + OuterDepth * .5f),
                tilt * normal * (OuterDepth + InnerDepth), crackTriangles);
        }

        public void AddRubble(Vector3 center, float size, Quaternion rotation)
        {
            float h = size * .5f;
            AddBox(center, rotation * Vector3.right * h, rotation * Vector3.up * (h * .7f), rotation * Vector3.forward * (h * .85f), rubbleTriangles);
        }

        // 세 반축(ax, ay, az)으로 정한 상자. 면마다 정점을 따로 두어 각진 음영을 낸다.
        void AddBox(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, List<int> triangles)
        {
            AddQuad(c + ax, ay, az, triangles);
            AddQuad(c - ax, az, ay, triangles);
            AddQuad(c + ay, az, ax, triangles);
            AddQuad(c - ay, ax, az, triangles);
            AddQuad(c + az, ax, ay, triangles);
            AddQuad(c - az, ay, ax, triangles);
        }

        void AddQuad(Vector3 center, Vector3 u, Vector3 v, List<int> triangles)
        {
            Vector3 normal = Vector3.Cross(u, v).normalized;
            int start = vertices.Count;
            vertices.Add(center - u - v);
            vertices.Add(center - u + v);
            vertices.Add(center + u + v);
            vertices.Add(center + u - v);
            for (int i = 0; i < 4; i++) normals.Add(normal);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(1f, 0f));
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
            triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(crackTriangles, 0);
            mesh.SetTriangles(rubbleTriangles, 1);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public void ApplyDestroyed(bool burning)
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        if (burning) EnvironmentBurnEffect.Spawn(transform.position);
        else if (Application.isPlaying && !Application.isBatchMode)
        {
            MeshRenderer wallRenderer = GetComponentInChildren<MeshRenderer>();
            WallBreakEffect.Spawn(transform.position, wallRenderer != null ? wallRenderer.sharedMaterial : null);
        }
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
        else DestroyImmediate(gameObject);
    }
}

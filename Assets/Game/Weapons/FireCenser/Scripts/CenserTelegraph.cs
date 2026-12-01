using UnityEngine;

// Shows the censer fan on the ground while an attack is winding up.
// The fan is rebuilt every frame from the weapon's range/angle and the walls in the aim direction,
// so the preview matches the hit test: a target whose body touches the red area is hit unless a wall hides it.
// Local-only visual: authority, damage and networking stay in FireCenserWeapon / PlayerAttack.
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public sealed class CenserTelegraph : MonoBehaviour
{
    [SerializeField, Min(0f), Tooltip("Height of the preview above the ground in meters.")]
    private float height = 0.05f;
    [SerializeField, Tooltip("Red fill used while the attack is winding up.")]
    private Material telegraphMaterial;

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private FireCenserWeapon weapon;
    private Transform ownerRoot;
    private Mesh fanMesh;
    private GameObject fanObject;
    private MeshFilter fanFilter;
    private MeshRenderer fanRenderer;

    void Awake()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        // The preview must not move the weapon itself, so the fan lives on a
        // separate runtime object. Keep any root mesh disabled.
        if (meshRenderer != null) meshRenderer.enabled = false;
        if (meshFilter != null) meshFilter.sharedMesh = null;
        weapon = GetComponentInParent<FireCenserWeapon>();
        EnsureFanObject();
    }

    void OnDestroy()
    {
        if (fanMesh != null) Destroy(fanMesh);
        if (fanObject != null) Destroy(fanObject);
    }

    void LateUpdate()
    {
        if (fanRenderer == null || !fanRenderer.enabled) return;
        if (fanObject == null || !fanObject.activeSelf) return;
        Refresh();
    }

    /// <summary>Builds the fan from live weapon values and shows it.</summary>
    public void Show()
    {
        if (weapon == null) weapon = GetComponentInParent<FireCenserWeapon>();
        if (weapon == null || weapon.AttackRange <= 0f) return;
        ownerRoot = weapon.transform.root;
        EnsureFanObject();
        Refresh();
        if (fanRenderer != null)
        {
            fanRenderer.material = telegraphMaterial;
            fanRenderer.enabled = telegraphMaterial != null;
        }
        if (fanObject != null) fanObject.SetActive(telegraphMaterial != null);
    }

    /// <summary>Hides the preview at swing time. Safe to call when already hidden.</summary>
    public void Hide()
    {
        if (fanRenderer != null) fanRenderer.enabled = false;
        if (fanObject != null) fanObject.SetActive(false);
    }

    // Keeps the fan flat on the ground under the owner, following aim yaw only, and cuts it at walls.
    private void Refresh()
    {
        if (fanObject == null || weapon == null) return;
        if (ownerRoot == null) ownerRoot = weapon.transform.root;
        Transform owner = ownerRoot;
        if (owner == null) return;
        // The fan is a separate scene object, so the weapon never moves.
        Vector3 aim = owner.forward;
        aim.y = 0f;
        if (aim.sqrMagnitude < 0.0001f) aim = Vector3.forward;
        aim.Normalize();
        fanObject.transform.SetPositionAndRotation(owner.position + Vector3.up * height, Quaternion.LookRotation(aim));
        fanObject.transform.localScale = Vector3.one;

        // 판정과 화염 연출처럼 발밑에서 1m 높이로 벽까지 잰다.
        FireCenserFanReach fan = FireCenserFanReach.Measure(
            owner.position, aim, weapon.AttackRange, weapon.AttackAngle * 0.5f, weapon.BlockerMask);
        if (fanMesh == null)
        {
            fanMesh = new Mesh { name = "Censer telegraph fan", hideFlags = HideFlags.DontSave };
            fanMesh.MarkDynamic();
        }
        Fill(fanMesh, fan);
        if (fanFilter != null) fanFilter.sharedMesh = fanMesh;
    }

    // 부채꼴 메시를 방향마다 fan이 잰 거리로 채운다. 꼭짓점은 부채꼴 기준 공간(앞 = +Z)이다.
    public static void Fill(Mesh mesh, FireCenserFanReach fan)
    {
        float[] reach = fan.Samples;
        int count = reach.Length;
        if (count < 2)
        {
            // 각도가 0인 부채꼴은 선이라 그릴 면이 없다.
            mesh.Clear();
            return;
        }
        // 구간(이웃한 두 표본 사이)마다 FireCenserFanReach.At처럼 짧은 쪽 거리를 쓴다.
        // 두 거리를 직선으로 이으면 벽 모서리에서 빨간 면이 벽 너머로 삐져나온다.
        int segments = count - 1;
        var vertices = new Vector3[segments * 2 + 1];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[segments * 3];
        float range = Mathf.Max(fan.Range, 0.0001f);
        vertices[0] = Vector3.zero;
        uv[0] = new Vector2(0.5f, 0.5f);
        for (int i = 0; i < segments; i++)
        {
            float distance = Mathf.Min(reach[i], reach[i + 1]);
            for (int end = 0; end < 2; end++)
            {
                float yaw = Mathf.Lerp(-fan.HalfAngle, fan.HalfAngle, (float)(i + end) / segments);
                Vector3 edge = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance;
                int vertex = i * 2 + 1 + end;
                vertices[vertex] = edge;
                uv[vertex] = new Vector2(0.5f + edge.x / (range * 2f), 0.5f + edge.z / (range * 2f));
            }
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i * 2 + 1;
            triangles[i * 3 + 2] = i * 2 + 2;
        }
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    private void EnsureFanObject()
    {
        if (fanObject != null && fanFilter != null && fanRenderer != null) return;
        fanObject = new GameObject("CenserTelegraphFan");
        fanObject.hideFlags = HideFlags.DontSave;
        fanObject.SetActive(false);
        fanFilter = fanObject.AddComponent<MeshFilter>();
        fanRenderer = fanObject.AddComponent<MeshRenderer>();
        fanRenderer.enabled = false;
        fanRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fanRenderer.receiveShadows = false;
        if (fanMesh != null && fanFilter != null) fanFilter.sharedMesh = fanMesh;
    }
}

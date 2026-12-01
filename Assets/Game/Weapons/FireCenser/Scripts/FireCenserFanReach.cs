using UnityEngine;

// 화염 부채가 방향마다 닿는 거리. 휘두르는 순간 발밑에서 벽까지 재 두고, 연출이 벽 너머로 그려지지 않게 한다.
// 피해 판정(FireCenserWeapon.HasFanLineOfSight)처럼 발밑에서 1m 높이로 blockerMask(벽, 장애물)를 잰다.
public sealed class FireCenserFanReach
{
    // 부채꼴을 나누는 각도 간격. 사거리 4m에서 약 14cm라 1m 블록의 모서리를 충분히 따라간다.
    const float SampleStepDegrees = 2f;
    const float EyeHeight = 1f;
    // 불꽃 중심을 벽면에서 이만큼 앞에 둔다. 불꽃이 벽 속에 박혀 보이지 않게 한다.
    public const float WallInset = 0.12f;

    readonly float[] reach;

    FireCenserFanReach(float range, float halfAngle, float[] reach)
    {
        Range = range;
        HalfAngle = halfAngle;
        this.reach = reach;
    }

    public float Range { get; }
    // 도 단위.
    public float HalfAngle { get; }
    // -HalfAngle부터 HalfAngle까지 같은 간격으로 잰 거리.
    public float[] Samples => reach;

    // blockerMask가 0이면 벽을 보지 않고 모든 방향을 range로 둔다.
    public static FireCenserFanReach Measure(Vector3 origin, Vector3 forward, float range, float halfAngle, int blockerMask)
    {
        halfAngle = Mathf.Clamp(halfAngle, 0f, 180f);
        int count = halfAngle <= 0f ? 1 : Mathf.CeilToInt(halfAngle * 2f / SampleStepDegrees) + 1;
        var reach = new float[count];
        Vector3 eye = origin + Vector3.up * EyeHeight;
        for (int i = 0; i < count; i++)
        {
            float yaw = count == 1 ? 0f : Mathf.Lerp(-halfAngle, halfAngle, (float)i / (count - 1));
            Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * forward;
            reach[i] = blockerMask != 0 &&
                       Physics.Raycast(eye, direction, out RaycastHit hit, range, blockerMask, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0f, hit.distance - WallInset)
                : range;
        }
        return new FireCenserFanReach(range, halfAngle, reach);
    }

    // yaw(도) 방향으로 불길이 닿는 거리. 두 표본 사이에서는 짧은 쪽을 써서 벽 모서리 너머로 새지 않게 한다.
    public float At(float yaw) => At(reach, HalfAngle * Mathf.Deg2Rad, yaw * Mathf.Deg2Rad);

    // FireCenserFanBounds의 잡도 같은 규칙을 쓴다(그쪽은 NativeArray라 같은 계산을 따로 둔다).
    static float At(float[] reach, float halfAngleRadians, float yawRadians)
    {
        int count = reach.Length;
        if (count == 1) return reach[0];
        float t = halfAngleRadians <= 0f ? 0f : (yawRadians + halfAngleRadians) / (2f * halfAngleRadians) * (count - 1);
        int index = Mathf.Clamp(Mathf.FloorToInt(t), 0, count - 2);
        return Mathf.Min(reach[index], reach[index + 1]);
    }
}

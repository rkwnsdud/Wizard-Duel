using Unity.Collections;
using UnityEngine;
using UnityEngine.ParticleSystemJobs;

// 화염 부채의 입자를 공격 범위 안에 묶는다. 같은 오브젝트의 ParticleSystem이 매 프레임 시뮬레이션을 마친 뒤,
// 그리기 전에 부채꼴(각도) 밖이나 그 방향의 도달 거리(사거리 또는 벽까지) 밖으로 나간 입자를 경계로 되돌린다.
// FireCenserFlameWave가 속도를 범위 안에 머물도록 정해도, Unity가 위치를 적분하면서 입자가 옆으로 조금씩 밀리기 때문이다.
[RequireComponent(typeof(ParticleSystem))]
public sealed class FireCenserFanBounds : MonoBehaviour
{
    ParticleSystem particles;
    Vector3 origin;
    Vector3 forward;
    Vector3 right;
    float halfAngle;
    NativeArray<float> reach;

    public void Set(Vector3 origin, Vector3 forward, FireCenserFanReach fan)
    {
        particles = GetComponent<ParticleSystem>();
        this.origin = origin;
        this.forward = forward;
        // AngleAxis(+yaw, up) * forward가 도는 쪽. FireCenserFlameWave의 yaw 부호와 같다.
        right = Vector3.Cross(Vector3.up, forward);
        halfAngle = fan.HalfAngle * Mathf.Deg2Rad;
        if (reach.IsCreated) reach.Dispose();
        reach = new NativeArray<float>(fan.Samples, Allocator.Persistent);
    }

    void OnParticleUpdateJobScheduled()
    {
        if (particles == null || !reach.IsCreated) return;
        new ClampJob { Origin = origin, Forward = forward, Right = right, HalfAngle = halfAngle, Reach = reach }
            .Schedule(particles);
    }

    void OnDestroy()
    {
        if (!reach.IsCreated) return;
        // 아직 도는 잡이 이 배열을 읽고 있을 수 있으므로 시스템의 잡을 끝낸 뒤 놓는다.
        if (particles != null) particles.GetParticles(new ParticleSystem.Particle[0]);
        reach.Dispose();
    }

    struct ClampJob : IJobParticleSystem
    {
        public Vector3 Origin, Forward, Right;
        public float HalfAngle;
        [ReadOnly] public NativeArray<float> Reach;

        public void Execute(ParticleSystemJobData data)
        {
            var x = data.positions.x;
            var z = data.positions.z;
            for (int i = 0; i < data.count; i++)
            {
                float dx = x[i] - Origin.x;
                float dz = z[i] - Origin.z;
                // 부채꼴 기준의 앞(a)과 오른쪽(b) 성분.
                float a = dx * Forward.x + dz * Forward.z;
                float b = dx * Right.x + dz * Right.z;
                float radius = Mathf.Sqrt(a * a + b * b);
                if (radius < 0.0001f) continue;
                float yaw = Mathf.Atan2(b, a);
                float clampedYaw = Mathf.Clamp(yaw, -HalfAngle, HalfAngle);
                float clampedRadius = Mathf.Min(radius, ReachAt(clampedYaw));
                if (clampedYaw == yaw && clampedRadius == radius) continue;
                float na = clampedRadius * Mathf.Cos(clampedYaw);
                float nb = clampedRadius * Mathf.Sin(clampedYaw);
                x[i] = Origin.x + Forward.x * na + Right.x * nb;
                z[i] = Origin.z + Forward.z * na + Right.z * nb;
            }
        }

        // FireCenserFanReach.At과 같은 규칙: 두 표본 사이에서는 짧은 쪽.
        float ReachAt(float yaw)
        {
            int count = Reach.Length;
            if (count == 1) return Reach[0];
            float t = HalfAngle <= 0f ? 0f : (yaw + HalfAngle) / (2f * HalfAngle) * (count - 1);
            int index = Mathf.Clamp(Mathf.FloorToInt(t), 0, count - 2);
            return Mathf.Min(Reach[index], Reach[index + 1]);
        }
    }
}

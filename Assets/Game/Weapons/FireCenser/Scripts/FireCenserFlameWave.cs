using UnityEngine;

// 향로 화염 부채가 발밑에서 바깥으로 퍼져 나가게 입자를 뿌린다. FireCenserAttackEffect.Spawn이 붙인다.
// 고리마다 퍼지는 시간을 나눠서 피우고, 각 입자의 수평 속도는 수명이 끝날 때까지 부채꼴(반경, 각도)을 넘지 않게 제한한다.
// 그래서 화면에 보이는 불길이 실제 공격 범위와 같다. 적분 중에 옆으로 조금 밀리는 입자는 FireCenserFanBounds가 경계로 되돌린다.
public sealed class FireCenserFlameWave : MonoBehaviour
{
    // 앞머리가 발밑에서 범위 끝까지 가는 시간.
    public const float SweepTime = 0.16f;
    public const float FlameLifetime = 0.5f;
    public const float SparkLifetime = 0.34f;
    const float FrontLifetime = 0.26f;
    const float FlashLifetime = 0.16f;
    const int Rings = 10;
    const float MinimumRadiusFactor = 0.14f;
    const float FlamesPerMeter = 12f;
    const int MinimumFlamesPerRing = 6;
    const int MaximumFlamesPerRing = 96;
    const float OutwardDrift = 2.6f;
    const float SwirlSpeed = 0.9f;
    const float SpawnHeight = 0.25f;
    const int SparksPerRing = 5;
    const int FlashCount = 9;
    // 경계 계산의 여유. 수치 오차로 경계를 넘지 않게 조금 안쪽으로 잡는다.
    const float Margin = 0.97f;

    ParticleSystem flames;
    ParticleSystem sparks;
    FireCenserFanReach fan;
    Vector3 ground;
    Vector3 forward;
    float startTime;
    int ringsEmitted;

    public Vector3 Origin { get; private set; }
    public Vector3 Direction => forward;
    public float Range { get; private set; }
    public float HalfAngle { get; private set; }
    // 모든 고리를 피운 뒤 마지막 불꽃이 꺼질 때까지의 시간.
    public static float Duration => SweepTime + FlameLifetime;

    // fan은 방향마다 불길이 닿는 거리(사거리 또는 벽까지)다.
    public void Begin(ParticleSystem flames, ParticleSystem sparks, Vector3 origin, Vector3 direction,
        FireCenserFanReach fan)
    {
        this.flames = flames;
        this.sparks = sparks;
        this.fan = fan;
        Origin = origin;
        ground = origin + Vector3.up * SpawnHeight;
        forward = direction;
        Range = fan.Range;
        HalfAngle = fan.HalfAngle;
        startTime = Time.time;
        EmitFlash();
        EmitDue();
    }

    void Update() => EmitDue();

    void EmitDue()
    {
        float elapsed = Time.time - startTime;
        int due = Mathf.Min(Rings, Mathf.FloorToInt(elapsed / SweepTime * (Rings - 1)) + 1);
        while (ringsEmitted < due) EmitRing(ringsEmitted++);
        if (ringsEmitted >= Rings) enabled = false;
    }

    static float RingRadius(float range, int ring) =>
        range * Mathf.Lerp(MinimumRadiusFactor, 1f, (float)ring / (Rings - 1));

    void EmitRing(int ring)
    {
        float ringT = (float)ring / (Rings - 1);
        float radius = RingRadius(Range, ring);
        float previous = ring > 0 ? RingRadius(Range, ring - 1) : 0f;
        int count = HalfAngle <= 0f
            ? 1
            : Mathf.Clamp(Mathf.CeilToInt(radius * HalfAngle * 2f * Mathf.Deg2Rad * FlamesPerMeter),
                MinimumFlamesPerRing, MaximumFlamesPerRing);
        for (int i = 0; i < count; i++)
        {
            float t = count == 1 ? 0.5f : (float)i / (count - 1);
            float yaw = Mathf.Lerp(-HalfAngle, HalfAngle, t);
            float reach = fan.At(yaw);
            if (radius <= reach)
            {
                float swirl = Mathf.Sin(t * Mathf.PI * 6f + ringT * Mathf.PI * 2f) * SwirlSpeed;
                Emit(flames, yaw, radius, OutwardDrift, swirl, Mathf.Lerp(.8f, 2.2f, ringT),
                    FlameLifetime, Random.Range(.45f, .7f) * Mathf.Lerp(1f, 1.45f, ringT), Color.white);
            }
            else if (previous < reach)
            {
                // 이 고리에서 처음 벽에 닿았다: 벽 앞에 불길이 부딪혀 크게 솟는다. 그 뒤 고리는 이 방향에 피우지 않는다.
                Emit(flames, yaw, reach, 0f, 0f, 2.4f, FlameLifetime, Random.Range(.8f, 1.1f), new Color(1f, .95f, .8f));
            }
        }

        // 앞머리: 지금 막 닿은 고리에 크고 밝은 불길을 짧게 피운다. 벽 너머에는 피우지 않는다.
        int front = Mathf.Max(3, count / 3);
        for (int i = 0; i < front; i++)
        {
            float yaw = HalfAngle <= 0f ? 0f : Random.Range(-HalfAngle, HalfAngle);
            if (radius > fan.At(yaw)) continue;
            Emit(flames, yaw, radius, OutwardDrift * 0.5f, 0f, 1.6f, FrontLifetime,
                Random.Range(1f, 1.35f), new Color(1f, .97f, .85f));
        }

        // 불똥: 발 앞에서 출발해 수명 안에 그 방향의 끝(사거리 또는 벽) 근처까지 날아간다.
        for (int i = 0; i < SparksPerRing; i++)
        {
            float yaw = HalfAngle <= 0f ? 0f : Random.Range(-HalfAngle, HalfAngle) * 0.92f;
            float reach = fan.At(yaw);
            float start = Range * Random.Range(.08f, .2f);
            if (start >= reach) continue;
            float speed = (reach * Random.Range(.8f, 1f) - start) / SparkLifetime;
            Emit(sparks, yaw, start, speed, 0f, Random.Range(.3f, 1.2f), SparkLifetime,
                Random.Range(.06f, .11f), new Color(1f, .9f, .55f));
        }
    }

    // 휘두르는 순간 발 앞에서 하얗게 터지는 섬광.
    void EmitFlash()
    {
        for (int i = 0; i < FlashCount; i++)
        {
            float yaw = HalfAngle * Random.Range(-.6f, .6f);
            float radius = Mathf.Min(fan.At(yaw), Mathf.Max(.35f, Range * Random.Range(.1f, .22f)));
            Emit(flames, yaw, radius, 0f, 0f, .4f, FlashLifetime, Random.Range(1.3f, 1.8f), new Color(1f, .96f, .8f));
        }
    }

    // radius·yaw 자리에 입자 하나를 놓는다. outward·swirl은 원하는 수평 속도이고, 수명 동안 그 방향의 도달 거리와
    // 부채꼴 각도를 넘지 않게 줄인다. 남는 적분 오차는 FireCenserFanBounds가 되돌린다.
    void Emit(ParticleSystem system, float yaw, float radius, float outward, float swirl, float rise,
        float lifetime, float size, Color color)
    {
        if (system == null || Range <= 0f) return;
        yaw = Mathf.Clamp(yaw, -HalfAngle, HalfAngle);
        float reach = fan.At(yaw);
        radius = Mathf.Clamp(radius, 0f, reach);
        Vector3 radial = Quaternion.AngleAxis(yaw, Vector3.up) * forward;
        // 양의 접선 속도는 yaw를 키운다(위에서 볼 때 시계 방향).
        Vector3 tangent = Vector3.Cross(Vector3.up, radial);

        // 바깥 속도: 수명 끝에도 반경 안에 남는다.
        float radialSpeed = Mathf.Clamp(outward, 0f, Mathf.Max(0f, reach * Margin - radius) / lifetime);
        float radialEnd = radius + radialSpeed * lifetime;
        // 접선 속도: 수명 끝의 각도 변화(atan(접선 이동 / 반경))가 남은 각도를 넘지 않고, 반경도 넘지 않는다.
        float room = swirl >= 0f ? HalfAngle - yaw : HalfAngle + yaw;
        float angleLimit = radius > 0.0001f
            ? radius * Mathf.Tan(Mathf.Min(room, 80f) * Mathf.Deg2Rad) * Margin / lifetime
            : 0f;
        float rangeLimit = Mathf.Sqrt(Mathf.Max(0f, reach * reach * Margin * Margin - radialEnd * radialEnd)) / lifetime;
        float tangentSpeed = Mathf.Sign(swirl) * Mathf.Min(Mathf.Abs(swirl), angleLimit, rangeLimit);

        system.Emit(new ParticleSystem.EmitParams
        {
            position = ground + radial * radius,
            velocity = radial * radialSpeed + tangent * tangentSpeed + Vector3.up * rise,
            startLifetime = lifetime,
            startSize = size,
            startColor = color,
            rotation = Random.Range(0f, 360f),
            applyShapeToPosition = false,
        }, 1);
    }
}

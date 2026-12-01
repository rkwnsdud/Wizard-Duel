#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// 향로 화염 부채 연출. 불길이 발밑에서 범위 끝까지 퍼지는 동안 모든 입자가 공격 범위(반경, 각도) 안에 있는지,
// 그리고 범위 끝과 부채꼴 양 끝까지 실제로 닿는지 프레임마다 잰다.
public class FireCenserAttackEffectTests : PlayModeTestFixture
{
    // 원점에서 너무 멀면 float 정밀도(23000 근처는 약 2mm 단위) 때문에 발밑 가까운 입자의 각도가 0.1°씩 틀어진다.
    // 테스트는 빈 씬에서 돌므로 실제 맵처럼 원점 가까이에 둔다.
    static readonly Vector3 Origin = new Vector3(40f, 1f, -25f);
    const string PrefabPath = "Assets/Game/Weapons/FireCenser/Art/Effects/AttackFire.prefab";
    // FireCenserFanBounds가 매 프레임 입자를 부채꼴 안으로 되돌리므로 경계는 수치 오차만큼만 허용한다.
    const float RadiusTolerance = 0.01f;
    const float AngleTolerance = 0.01f;

    sealed class Watch
    {
        public string Label;
        public GameObject Effect;
        public Vector3 Direction;
        public float Range, HalfAngle;
        public float MaxRadius, MaxAbsYaw, MinYaw = float.PositiveInfinity, MaxYaw = float.NegativeInfinity;
        public float FirstFrameRadius;
        public int Particles;
        // 가장 크게 벗어난 입자. 실패 메시지로 어느 입자가 넘었는지 보여 준다.
        public string Worst = "";
    }

    static GameObject Prefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Assert.That(prefab, Is.Not.Null, PrefabPath);
        return prefab;
    }

    static Watch Spawn(string label, Vector3 direction, float range, float attackAngle)
    {
        GameObject effect = FireCenserAttackEffect.Spawn(Prefab(), Origin, direction, range, attackAngle);
        Assert.That(effect, Is.Not.Null, label);
        Vector3 expected = direction;
        expected.y = 0f;
        expected = expected.sqrMagnitude < 0.0001f ? Vector3.forward : expected.normalized;
        return new Watch
        {
            Label = label, Effect = effect, Direction = expected, Range = range, HalfAngle = attackAngle * 0.5f
        };
    }

    static void Measure(Watch watch, ParticleSystem.Particle[] buffer, bool firstFrame)
    {
        foreach (ParticleSystem system in watch.Effect.GetComponentsInChildren<ParticleSystem>())
        {
            int count = system.GetParticles(buffer);
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = buffer[i].position - Origin;
                offset.y = 0f;
                float radius = offset.magnitude;
                watch.MaxRadius = Mathf.Max(watch.MaxRadius, radius);
                if (firstFrame) watch.FirstFrameRadius = Mathf.Max(watch.FirstFrameRadius, radius);
                watch.Particles++;
                if (radius < 0.05f) continue;
                float yaw = Vector3.SignedAngle(watch.Direction, offset, Vector3.up);
                if (Mathf.Abs(yaw) > watch.MaxAbsYaw)
                {
                    ParticleSystem.Particle particle = buffer[i];
                    watch.Worst = $"{system.name} yaw={yaw:F2} radius={radius:F3} velocity={particle.velocity:F3} " +
                        $"life={particle.remainingLifetime:F3}/{particle.startLifetime:F3}";
                }
                watch.MaxAbsYaw = Mathf.Max(watch.MaxAbsYaw, Mathf.Abs(yaw));
                watch.MinYaw = Mathf.Min(watch.MinYaw, yaw);
                watch.MaxYaw = Mathf.Max(watch.MaxYaw, yaw);
            }
        }
    }

    // 모든 연출이 스스로 사라질 때까지 매 프레임 잰다. 첫 측정은 Spawn 직후 같은 프레임이다.
    static IEnumerator WatchUntilGone(List<Watch> watches)
    {
        var buffer = new ParticleSystem.Particle[4096];
        float deadline = Time.realtimeSinceStartup + 5f;
        bool firstFrame = true;
        while (watches.Exists(watch => watch.Effect != null) && Time.realtimeSinceStartup < deadline)
        {
            foreach (Watch watch in watches)
                if (watch.Effect != null) Measure(watch, buffer, firstFrame);
            firstFrame = false;
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator Flames_StayInsideTheAttackFan_AndReachItsEdges()
    {
        var watches = new List<Watch>();
        Vector3[] directions =
        {
            Vector3.forward, Vector3.right, Vector3.back, Vector3.left,
            (Vector3.forward + Vector3.right).normalized, (Vector3.back + Vector3.right).normalized,
            (Vector3.back + Vector3.left).normalized, (Vector3.forward + Vector3.left).normalized,
        };
        foreach (Vector3 direction in directions) watches.Add(Spawn("dir " + direction, direction, 4f, 100f));
        watches.Add(Spawn("zero direction", Vector3.zero, 4f, 100f));
        watches.Add(Spawn("short narrow", Vector3.right, 2.5f, 60f));
        watches.Add(Spawn("long wide", (Vector3.back + Vector3.left).normalized, 6f, 140f));

        yield return WatchUntilGone(watches);

        foreach (Watch watch in watches)
        {
            Assert.That(watch.Effect == null, Is.True, watch.Label + ": the effect removes itself.");
            Assert.That(watch.Particles, Is.GreaterThan(0), watch.Label);
            Assert.That(watch.MaxRadius, Is.LessThanOrEqualTo(watch.Range + RadiusTolerance), watch.Label + ": radius");
            Assert.That(watch.MaxAbsYaw, Is.LessThanOrEqualTo(watch.HalfAngle + AngleTolerance),
                watch.Label + ": angle, worst " + watch.Worst);
            Assert.That(watch.MaxRadius, Is.GreaterThanOrEqualTo(watch.Range * 0.9f), watch.Label + ": reaches the range");
            Assert.That(watch.MinYaw, Is.LessThanOrEqualTo(-watch.HalfAngle * 0.85f), watch.Label + ": left edge");
            Assert.That(watch.MaxYaw, Is.GreaterThanOrEqualTo(watch.HalfAngle * 0.85f), watch.Label + ": right edge");
            Assert.That(watch.FirstFrameRadius, Is.LessThanOrEqualTo(watch.Range * 0.6f),
                watch.Label + ": the fire starts at the feet and spreads outward");
        }
    }

    // 피해 판정처럼 불길도 벽에서 멈춘다. 정면 2m에 폭 1.2m 벽을 세우면 벽 뒤 방향은 벽면 앞에서 멈추고,
    // 벽이 가리지 않는 양옆은 사거리 끝까지 닿는다.
    [UnityTest]
    public IEnumerator Flames_StopAtWalls_AndStillReachTheOpenSides()
    {
        const float range = 4f;
        const float wallFace = 1.9f;
        var wall = new GameObject("Censer effect test wall") { layer = LayerMask.NameToLayer("Wall") };
        wall.transform.position = Origin + new Vector3(0f, 1f, wallFace + 0.1f);
        wall.AddComponent<BoxCollider>().size = new Vector3(1.2f, 3f, 0.2f);
        Physics.SyncTransforms();
        int blockers = LayerMask.GetMask("Wall", "Obstacle");

        GameObject effect = FireCenserAttackEffect.Spawn(Prefab(), Origin, Vector3.forward, range, 100f, blockers);
        Assert.That(effect, Is.Not.Null);
        var buffer = new ParticleSystem.Particle[4096];
        float behindWall = 0f, openSides = 0f;
        int nearWall = 0;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (effect != null && Time.realtimeSinceStartup < deadline)
        {
            foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>())
            {
                int count = system.GetParticles(buffer);
                for (int i = 0; i < count; i++)
                {
                    Vector3 offset = buffer[i].position - Origin;
                    offset.y = 0f;
                    float radius = offset.magnitude;
                    if (radius < 0.05f) continue;
                    float yaw = Mathf.Abs(Vector3.SignedAngle(Vector3.forward, offset, Vector3.up));
                    if (yaw <= 12f)
                    {
                        behindWall = Mathf.Max(behindWall, radius);
                        if (radius >= wallFace - 0.4f) nearWall++;
                    }
                    else if (yaw >= 30f) openSides = Mathf.Max(openSides, radius);
                }
            }
            yield return null;
        }
        Object.Destroy(wall);

        Assert.That(effect == null, Is.True, "The effect removes itself.");
        Assert.That(behindWall, Is.LessThanOrEqualTo(wallFace + RadiusTolerance), "No flame passes the wall.");
        Assert.That(nearWall, Is.GreaterThan(0), "Flames reach the wall and burst against it.");
        Assert.That(openSides, Is.GreaterThanOrEqualTo(range * 0.9f), "Open sides still reach the range.");
    }

    [UnityTest]
    public IEnumerator Spawn_LeavesThePrefabUntouched_AndSkipsAnEmptyRange()
    {
        GameObject prefab = Prefab();
        ParticleSystem.MainModule main = prefab.GetComponent<ParticleSystem>().main;
        float lifetime = main.startLifetime.constant;
        int childCount = prefab.transform.childCount;

        GameObject effect = FireCenserAttackEffect.Spawn(prefab, Origin, Vector3.forward, 4f, 100f);
        Assert.That(effect, Is.Not.Null);
        Assert.That(effect.GetComponent<FireCenserFlameWave>(), Is.Not.Null);
        Assert.That(prefab.GetComponent<ParticleSystem>().main.startLifetime.constant, Is.EqualTo(lifetime));
        Assert.That(prefab.transform.childCount, Is.EqualTo(childCount), "Sparks are added to the instance only.");
        Assert.That(prefab.GetComponent<FireCenserFlameWave>(), Is.Null);
        Assert.That(FireCenserAttackEffect.Spawn(prefab, Origin, Vector3.forward, 0f, 100f), Is.Null);
        Object.Destroy(effect);
        yield return null;
    }
}
#endif

#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

// 향로 부채꼴의 기하. 판정은 상대 몸(바닥에 투영한 원)이 부채꼴에 걸치면 맞고,
// 빨간 부채꼴은 방향마다 벽까지만 그린다. 둘 다 플레이 모드 없이 본다.
public class CenserFanGeometryTests
{
    const float Range = 4f;
    const float HalfAngle = 50f;
    const float BodyRadius = 0.5f;

    readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object item in created)
            if (item != null) Object.DestroyImmediate(item);
        created.Clear();
    }

    static bool Touches(float yaw, float distance) =>
        FireCenserWeapon.FanTouchesCircle(Vector3.zero, Vector3.forward, Range, HalfAngle,
            Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance, BodyRadius);

    [Test]
    public void BodyTouchingTheFarEdge_IsHit_ButABodyPastIt_IsNot()
    {
        Assert.That(Touches(0f, Range + BodyRadius * 0.6f), Is.True, "Center past the arc, body still on it.");
        Assert.That(Touches(0f, Range + BodyRadius * 1.2f), Is.False);
    }

    [Test]
    public void BodyTouchingASideEdge_IsHit_ButABodyBesideIt_IsNot()
    {
        // 가장자리(50도)에서 5도 밖, 거리 2m: 가장자리까지 약 0.17m라 몸(0.5m)이 걸친다.
        Assert.That(Touches(55f, 2f), Is.True);
        Assert.That(Touches(-55f, 2f), Is.True);
        // 20도 밖이면 가장자리까지 약 0.68m라 닿지 않는다.
        Assert.That(Touches(70f, 2f), Is.False);
        Assert.That(Touches(-70f, 2f), Is.False);
    }

    [Test]
    public void CentersInsideTheFan_AreHit_AndBodiesBehindTheAttacker_AreNot()
    {
        Assert.That(Touches(0f, 2f), Is.True);
        Assert.That(Touches(49f, 3.9f), Is.True);
        Assert.That(Touches(0f, 0.2f), Is.True, "A body over the attacker's feet is hit.");
        Assert.That(Touches(180f, 2f), Is.False);
        Assert.That(Touches(120f, 1f), Is.False);
    }

    [Test]
    public void TelegraphFan_StopsAtWalls_AndKeepsTheFullRangeElsewhere()
    {
        // 정면 2m에 폭 1.2m 벽. 빨간 부채꼴은 정면에서 벽면 앞까지만, 양옆은 사거리 끝까지 그린다.
        var wall = new GameObject("Telegraph test wall") { layer = LayerMask.NameToLayer("Wall") };
        created.Add(wall);
        wall.transform.position = new Vector3(0f, 1f, 2f);
        wall.AddComponent<BoxCollider>().size = new Vector3(1.2f, 3f, 0.2f);
        Physics.SyncTransforms();

        FireCenserFanReach fan = FireCenserFanReach.Measure(
            Vector3.zero, Vector3.forward, Range, HalfAngle, LayerMask.GetMask("Wall", "Obstacle"));
        var mesh = new Mesh();
        created.Add(mesh);
        CenserTelegraph.Fill(mesh, fan);

        Vector3[] vertices = mesh.vertices;
        Assert.That(vertices.Length, Is.EqualTo((fan.Samples.Length - 1) * 2 + 1));

        // 바깥 가장자리는 어느 각도에서도 화염 연출이 닿는 거리(At)를 넘지 않는다. 벽 모서리 구간도 포함한다.
        int[] triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i + 1]], b = vertices[triangles[i + 2]];
            for (int step = 1; step < 10; step++)
            {
                Vector3 point = Vector3.Lerp(a, b, step / 10f);
                float yaw = Vector3.SignedAngle(Vector3.forward, point, Vector3.up);
                Assert.That(point.magnitude, Is.LessThanOrEqualTo(fan.At(yaw) + 0.001f), $"yaw={yaw}");
            }
        }

        float front = 0f, sides = 0f;
        for (int i = 1; i < vertices.Length; i++)
        {
            float yaw = Mathf.Abs(Vector3.SignedAngle(Vector3.forward, vertices[i], Vector3.up));
            Assert.That(yaw, Is.LessThanOrEqualTo(HalfAngle + 0.01f));
            Assert.That(vertices[i].y, Is.EqualTo(0f), "The object carries the height once.");
            if (yaw <= 10f) front = Mathf.Max(front, vertices[i].magnitude);
            if (yaw >= 30f) sides = Mathf.Max(sides, vertices[i].magnitude);
        }
        Assert.That(front, Is.LessThanOrEqualTo(1.9f), "The fan stops in front of the wall face.");
        Assert.That(front, Is.GreaterThan(1.5f));
        Assert.That(sides, Is.EqualTo(Range).Within(0.001f));
    }
}
#endif

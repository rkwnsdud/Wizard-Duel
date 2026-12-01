#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// 향로는 상대 몸이 빨간 부채꼴에 걸치면 맞힌다. 실제 플레이어처럼 Hitbox 레이어의 세로 캡슐(반지름 0.5)을 단 대상으로
// 부채꼴 끝과 양옆 경계 바로 바깥의 명중과 빗나감을 본다.
public class FireCenserBodyHitTests : PlayModeTestFixture
{
    static readonly Vector3 Origin = new Vector3(60f, 1f, -40f);

    FireCenserWeapon weapon;

    sealed class Sink : IShotSink
    {
        public readonly List<PlayerHealth> Targets = new List<PlayerHealth>();
        public void Broadcast(ShotEvent shot) { }
        public void Hit(AttackInfo attack, int index, PlayerHealth target, float damage) => Targets.Add(target);
    }

    protected override IEnumerator SetUpInPlayMode()
    {
        var root = new GameObject("Censer body hit owner");
        root.SetActive(false);
        root.transform.SetPositionAndRotation(Origin, Quaternion.LookRotation(Vector3.forward));
        root.AddComponent<PlayerHealth>();
        var holder = new GameObject("FireCenserWeapon");
        holder.transform.SetParent(root.transform, false);
        weapon = holder.AddComponent<FireCenserWeapon>();
        typeof(WeaponBase).GetField("attackAnimation", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(weapon, null);
        root.SetActive(true);
        yield break;
    }

    // 실제 플레이어(DuelWizard)의 피격 범위와 같은 캡슐.
    static PlayerHealth Body(float yaw, float distance)
    {
        var target = new GameObject("Censer body hit target");
        target.transform.position = Origin + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance;
        var hitbox = new GameObject("Hitbox");
        hitbox.transform.SetParent(target.transform, false);
        hitbox.layer = LayerMask.NameToLayer("Hitbox");
        var capsule = hitbox.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.radius = 0.5f;
        capsule.height = 2.2f;
        capsule.center = new Vector3(0f, 1.1f, 0f);
        return target.AddComponent<PlayerHealth>();
    }

    [UnityTest]
    public IEnumerator BodiesTouchingTheFanEdges_AreHit_AndBodiesJustOutside_AreNot()
    {
        float range = weapon.AttackRange;
        float half = weapon.AttackAngle * 0.5f;
        PlayerHealth farTouching = Body(0f, range + 0.3f);
        PlayerHealth farOutside = Body(0f, range + 0.65f);
        PlayerHealth sideTouching = Body(half + 5f, 2f);
        PlayerHealth otherSideTouching = Body(-(half + 5f), 2.5f);
        PlayerHealth sideOutside = Body(half + 20f, 2f);
        yield return null;
        Physics.SyncTransforms();

        var sink = new Sink();
        ((IWeapon)weapon).Fire(new AttackInfo(21, weapon.Id), Vector3.forward, 0f, sink);

        Assert.That(sink.Targets, Is.EquivalentTo(new[] { farTouching, sideTouching, otherSideTouching }));
        Assert.That(sink.Targets, Has.No.Member(farOutside));
        Assert.That(sink.Targets, Has.No.Member(sideOutside));
    }
}
#endif

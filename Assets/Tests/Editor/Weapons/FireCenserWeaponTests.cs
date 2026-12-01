#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class FireCenserWeaponTests : PlayModeTestFixture
{
    static readonly Vector3 Origin = new Vector3(20000f, 1f, 20000f);
    GameObject root;
    PlayerHealth owner;
    FireCenserWeapon weapon;
    Transform firePoint;

    sealed class ShotSink : IShotSink
    {
        public readonly List<string> Order = new List<string>();
        public ShotEvent BroadcastShot;
        public readonly List<(uint id, int index, PlayerHealth target, float damage)> Hits =
            new List<(uint, int, PlayerHealth, float)>();
        public void Broadcast(ShotEvent shot)
        {
            BroadcastShot = shot;
            Order.Add("present");
        }
        public void Hit(AttackInfo attack, int index, PlayerHealth target, float damage)
        {
            Hits.Add((attack.Id, index, target, damage));
            Order.Add("hit");
        }
    }

    protected override IEnumerator SetUpInPlayMode()
    {
        root = new GameObject("Fire censer test owner");
        root.SetActive(false);
        root.transform.position = Origin;
        root.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        owner = root.AddComponent<PlayerHealth>();
        root.AddComponent<BoxCollider>();
        var holder = new GameObject("FireCenserWeapon");
        holder.transform.SetParent(root.transform, false);
        weapon = holder.AddComponent<FireCenserWeapon>();
        var point = new GameObject("FirePoint");
        point.transform.SetParent(holder.transform, false);
        point.transform.localPosition = new Vector3(0f, 1f, 0.5f);
        firePoint = point.transform;
        typeof(FireCenserWeapon).GetField("firePoint", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(weapon, firePoint);
        typeof(WeaponBase).GetField("attackCooldown", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(weapon, 1.5f);
        typeof(WeaponBase).GetField("attackAnimation", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(weapon, null);
        root.SetActive(true);
        yield break;
    }

    // 무기는 Hitbox 레이어의 트리거만 피격 범위로 본다(#137). 실제 플레이어처럼 자식 트리거를 단다.
    static PlayerHealth Target(Vector3 offset)
    {
        var target = new GameObject("Fire censer test target");
        target.transform.position = Origin + offset;
        var hitbox = new GameObject("Hitbox");
        hitbox.transform.SetParent(target.transform, false);
        hitbox.layer = LayerMask.NameToLayer("Hitbox");
        hitbox.AddComponent<BoxCollider>().isTrigger = true;
        return target.AddComponent<PlayerHealth>();
    }

    [UnityTest]
    public IEnumerator OnlineFire_HitsOnlyTargetsInsideRangeAndAngle_OnceEach()
    {
        var front = Target(new Vector3(0f, 0f, 2f));
        var side = Target(new Vector3(3f, 0f, 0.5f));
        var behind = Target(new Vector3(0f, 0f, -2f));
        var far = Target(new Vector3(0f, 0f, 6f));
        yield return null;

        var sink = new ShotSink();
        ((IWeapon)weapon).Fire(new AttackInfo(7, weapon.Id), Vector3.forward, 0f, sink);

        Assert.That(sink.Hits.Count, Is.EqualTo(1));
        Assert.That(sink.Hits[0].target, Is.SameAs(front));
        Assert.That(sink.Hits[0].damage, Is.EqualTo(20f));
        Assert.That(sink.Hits[0].id, Is.EqualTo(7u));
        Assert.That(sink.Hits[0].index, Is.EqualTo(0));
        Assert.That(sink.Order, Is.EqualTo(new[] { "present", "hit" }));
    }

    [UnityTest]
    public IEnumerator OnlineFire_ReportsEachVictimWithIncreasingHitIndex()
    {
        var left = Target(new Vector3(-1f, 0f, 2f));
        var right = Target(new Vector3(1f, 0f, 2f));
        yield return null;

        var sink = new ShotSink();
        ((IWeapon)weapon).Fire(new AttackInfo(9, weapon.Id), Vector3.forward, 0f, sink);

        Assert.That(sink.Hits.Count, Is.EqualTo(2));
        Assert.That(sink.Hits[0].index, Is.EqualTo(0));
        Assert.That(sink.Hits[1].index, Is.EqualTo(1));
        Assert.That(sink.Hits[0].id, Is.EqualTo(9u));
        Assert.That(sink.Hits[1].id, Is.EqualTo(9u));
    }

    [UnityTest]
    public IEnumerator OnlineFire_WallBlocksTargetButExposedFanEdgeStillHits()
    {
        var blocked = Target(new Vector3(0f, 0f, 3f));
        var wall = new GameObject("Censer test wall");
        wall.layer = LayerMask.NameToLayer("Wall");
        wall.transform.position = Origin + new Vector3(0f, 1f, 1.5f);
        wall.transform.localScale = new Vector3(2f, 3f, 0.2f);
        wall.AddComponent<BoxCollider>();
        yield return null;

        var sink = new ShotSink();
        ((IWeapon)weapon).Fire(new AttackInfo(10, weapon.Id), Vector3.forward, 0f, sink);
        Assert.That(sink.Hits.Exists(hit => hit.target == blocked), Is.False,
            "A wall across all sampled target lines should block the hit.");

        // Shift the wall sideways: the target remains in the fan and a ray to
        // its exposed collider edge should pass, preserving partial exposure.
        wall.transform.position += Vector3.right * 1.5f;
        Physics.SyncTransforms();
        sink = new ShotSink();
        ((IWeapon)weapon).Fire(new AttackInfo(11, weapon.Id), Vector3.forward, 0f, sink);
        Assert.That(sink.Hits.Exists(hit => hit.target == blocked), Is.True,
            "A target with an exposed part should still be hit by the area fan.");
        Object.Destroy(blocked.gameObject);
        Object.Destroy(wall);
    }

    // 연출 자체(퍼지는 모양과 범위 경계)는 FireCenserAttackEffectTests가 본다. 여기서는 무기가 넘기는 값만 본다.
    [UnityTest]
    public IEnumerator Present_StartsTheFanAtTheOwnerFeetWithTheWeaponRange()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Game/Weapons/FireCenser/Art/Effects/AttackFire.prefab");
        Assert.That(prefab, Is.Not.Null);
        typeof(FireCenserWeapon).GetField("attackEffectPrefab", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(weapon, prefab);

        float[] configuredRanges = { 2.5f, 6f };
        foreach (float configuredRange in configuredRanges)
        {
            typeof(FireCenserWeapon).GetField("attackRange", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(weapon, configuredRange);
            var sink = new ShotSink();
            ((IWeapon)weapon).Fire(new AttackInfo(11, weapon.Id), Vector3.forward, 0f, sink);
            weapon.Present(sink.BroadcastShot);

            GameObject effect = GameObject.Find("AttackFire(Clone)");
            Assert.That(effect, Is.Not.Null);
            Assert.That((effect.transform.position - Origin).magnitude, Is.LessThan(0.001f));
            FireCenserFlameWave wave = effect.GetComponent<FireCenserFlameWave>();
            Assert.That(wave, Is.Not.Null);
            Assert.That(Vector3.Distance(wave.Origin, Origin), Is.LessThan(0.001f));
            Assert.That(wave.Range, Is.EqualTo(configuredRange).Within(0.001f));
            Assert.That(wave.HalfAngle, Is.EqualTo(weapon.AttackAngle * 0.5f).Within(0.001f));
            Assert.That(Vector3.Dot(wave.Direction, Vector3.forward), Is.GreaterThan(0.999f));

            Object.Destroy(effect);
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator EquipPassive_AppliesMoveSpeedOnceAndRemovesOnUnequip()
    {
        var statsObject = new GameObject("Fire censer stats owner");
        var stats = statsObject.AddComponent<PlayerCombatStats>();
        var passive = weapon.gameObject.AddComponent<CenserMoveSpeedPassive>();
        yield return null;

        Assert.That(stats.MoveSpeedMultiplier, Is.EqualTo(1f));
        passive.OnEquipped(stats);
        passive.OnEquipped(stats);
        Assert.That(stats.MoveSpeedMultiplier, Is.EqualTo(1.1f).Within(0.0001f));
        passive.OnUnequipped(stats);
        Assert.That(stats.MoveSpeedMultiplier, Is.EqualTo(1f));
    }
}
#endif

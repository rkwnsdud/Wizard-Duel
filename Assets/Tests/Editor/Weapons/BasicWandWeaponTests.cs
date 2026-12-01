#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class BasicWandWeaponTests : PlayModeTestFixture
{
    sealed class Sink : IShotSink
    {
        public BasicWandWeapon Weapon;
        public int Hits;
        public PlayerHealth Target;
        public void Broadcast(ShotEvent shot) => Weapon.Present(shot);
        public void Hit(AttackInfo attack, int index, PlayerHealth target, float damage)
        {
            Hits++;
            Target = target;
        }
    }

    static BasicWandWeapon CreateWand(out PlayerHealth owner)
    {
        var root = new GameObject("Wand test owner");
        root.transform.position = new Vector3(10000f, 2f, 10000f);
        root.transform.rotation = Quaternion.LookRotation(Vector3.right);
        owner = root.AddComponent<PlayerHealth>();
        return Object.Instantiate(AssetDatabase.LoadAssetAtPath<BasicWandWeapon>(
            "Assets/Game/Weapons/BasicWand/Prefabs/BasicWand.prefab"), root.transform, false);
    }

    [Test]
    public void Fire_UsesSuppliedAimDespiteTiltedFirePoint()
    {
        var wand = CreateWand(out _);
        wand.transform.localRotation = Quaternion.Euler(70f, 25f, 40f);
        ((IWeapon)wand).Fire(new AttackInfo(1, wand.Id), Vector3.right, 0f, new LocalShotSink(wand));
        var bolts = Object.FindObjectsByType<ArcaneBoltProjectile>(FindObjectsSortMode.None);
        Assert.That(bolts.Length, Is.EqualTo(1));
        Assert.That(Vector3.Dot(bolts[0].transform.forward, Vector3.right), Is.GreaterThan(0.999f));
    }

    [UnityTest]
    public IEnumerator Fire_OnlineCreatesOneBoltAndHitsDefaultLayerWithoutLocalDamage()
    {
        var wand = CreateWand(out _);
        Transform muzzle = (Transform)typeof(BasicWandWeapon).GetField("firePoint",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(wand);
        var target = new GameObject("Default layer duel target");
        target.transform.position = muzzle.position + Vector3.right * 2f;
        // 루트는 Default 레이어 그대로 두고, 무기가 보는 피격 범위는 Hitbox 레이어 자식 트리거로 단다(#137).
        var hitbox = new GameObject("Hitbox");
        hitbox.transform.SetParent(target.transform, false);
        hitbox.layer = LayerMask.NameToLayer("Hitbox");
        hitbox.AddComponent<BoxCollider>().isTrigger = true;
        var health = target.AddComponent<PlayerHealth>();
        Physics.SyncTransforms();
        var sink = new Sink { Weapon = wand };
        ((IWeapon)wand).Fire(new AttackInfo(1, wand.Id), Vector3.right, 0f, sink);
        Assert.That(Object.FindObjectsByType<ArcaneBoltProjectile>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        for (int frame = 0; frame < 120 && sink.Hits == 0; frame++) yield return null;
        Assert.That(sink.Hits, Is.EqualTo(1));
        Assert.That(sink.Target, Is.SameAs(health));
        Assert.That(health.CurrentHealth, Is.EqualTo(100f));
    }
}
#endif

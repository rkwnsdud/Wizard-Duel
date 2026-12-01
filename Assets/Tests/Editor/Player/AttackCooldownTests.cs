#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// 공격 쿨타임이 공격 시작 시점의 무기 값으로 고정되고, 쿨타임 중 다음 공격을 막는지 본다.
// 편집 모드에서는 Time.time이 움직이지 않으므로 남은 시간 값이 결정적으로 나온다.
public class AttackCooldownTests
{
    const byte LongCooldownId = 4;
    const byte ShortCooldownId = 5;
    const float LongCooldown = 1.0f;
    const float ShortCooldown = 0.1f;

    readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object item in created)
            if (item != null) Object.DestroyImmediate(item);
        created.Clear();
    }

    T AddWeapon<T>(Transform socket, byte id, float cooldown) where T : WeaponBase
    {
        var definition = ScriptableObject.CreateInstance<WeaponDefinition>();
        definition.id = id;
        created.Add(definition);

        var holder = new GameObject(typeof(T).Name);
        holder.transform.SetParent(socket, false);
        T weapon = holder.AddComponent<T>();
        var serialized = new SerializedObject(weapon);
        serialized.FindProperty("definition").objectReferenceValue = definition;
        serialized.FindProperty("attackCooldown").floatValue = cooldown;
        serialized.FindProperty("attackAnimation").objectReferenceValue = null;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return weapon;
    }

    PlayerAttack Player(out Transform socket)
    {
        var root = new GameObject("Cooldown owner");
        root.SetActive(false);
        created.Add(root);
        var wizard = new GameObject("Wizard");
        wizard.transform.SetParent(root.transform, false);
        wizard.AddComponent<Animator>();
        socket = new GameObject("WeaponSocket").transform;
        socket.SetParent(wizard.transform, false);
        return root.AddComponent<PlayerAttack>();
    }

    static void Awake(PlayerAttack attack) => typeof(PlayerAttack)
        .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(attack, null);

    [Test]
    public void CooldownStartedByAttack_KeepsItsDuration_WhenWeaponIsSwappedMidCooldown()
    {
        PlayerAttack attack = Player(out Transform socket);
        var longWeapon = AddWeapon<ExplosionMagicWeapon>(socket, LongCooldownId, LongCooldown);
        var shortWeapon = AddWeapon<FireCenserWeapon>(socket, ShortCooldownId, ShortCooldown);
        shortWeapon.gameObject.SetActive(false);
        Awake(attack);
        Assert.That(attack.TryEquipWeapon(longWeapon), Is.True);

        Assert.That(attack.TryStartAttack(0f), Is.True);
        attack.EndAttack();
        Assert.That(attack.TryEquipWeapon(shortWeapon), Is.True,
            "Swapping after the attack ends must be allowed even during cooldown.");

        Assert.That(attack.CooldownRemaining, Is.GreaterThan(LongCooldown - 0.05f),
            "The in-progress cooldown keeps the attack-start duration, not the new weapon's 0.1s.");
        Assert.That(attack.CooldownRemainingFraction, Is.GreaterThan(0.95f));
    }

    [Test]
    public void CooldownBlocksNextAttack_EvenAfterSwappingToAWeaponWithShorterCooldown()
    {
        PlayerAttack attack = Player(out Transform socket);
        var longWeapon = AddWeapon<ExplosionMagicWeapon>(socket, LongCooldownId, LongCooldown);
        var shortWeapon = AddWeapon<FireCenserWeapon>(socket, ShortCooldownId, ShortCooldown);
        shortWeapon.gameObject.SetActive(false);
        Awake(attack);
        Assert.That(attack.TryEquipWeapon(longWeapon), Is.True);
        Assert.That(attack.TryStartAttack(0f), Is.True);
        attack.EndAttack();
        Assert.That(attack.TryEquipWeapon(shortWeapon), Is.True);

        Assert.That(attack.IsOnCooldown, Is.True);
        Assert.That(attack.TryStartAttack(0f), Is.False,
            "A new attack must wait for the cooldown started by the previous weapon.");
        Assert.That(attack.IsAttacking, Is.False);
    }

    [Test]
    public void ZeroCooldownWeapon_DoesNotBlockTheNextAttack()
    {
        PlayerAttack attack = Player(out Transform socket);
        var weapon = AddWeapon<ExplosionMagicWeapon>(socket, LongCooldownId, 0f);
        Awake(attack);
        Assert.That(attack.TryEquipWeapon(weapon), Is.True);

        Assert.That(attack.TryStartAttack(0f), Is.True);
        attack.EndAttack();

        Assert.That(attack.IsOnCooldown, Is.False);
        Assert.That(attack.CooldownRemainingFraction, Is.Zero, "No cooldown line is drawn for a zero cooldown.");
    }
}
#endif

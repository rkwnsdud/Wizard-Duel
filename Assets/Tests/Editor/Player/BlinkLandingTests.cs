#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public class BlinkLandingTests
{
    GameObject root;
    CharacterController controller;
    object solver;
    MethodInfo find;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Blink test");
        var body = new GameObject("Owner");
        body.transform.SetParent(root.transform, false);
        controller = body.AddComponent<CharacterController>();
        controller.radius = 0.35f;
        controller.height = 2f;
        controller.center = Vector3.up;
        controller.skinWidth = 0.01f;
        Type type = typeof(PlayerBlink).Assembly.GetType("BlinkLanding", true);
        solver = Activator.CreateInstance(type, nonPublic: true);
        find = type.GetMethod("TryFind", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(root);

    GameObject Box(int layer, Vector3 position, Vector3 size)
    {
        var go = new GameObject("Box") { layer = layer };
        go.transform.SetParent(root.transform, false);
        go.transform.position = position;
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }

    void Floor(float x = 0, float z = 0, float width = 10, float depth = 10) =>
        Box(LayerMask.NameToLayer("Floor"), new Vector3(x, -0.1f, z), new Vector3(width, 0.2f, depth));

    GameObject Wall(float x, float z = 0) =>
        Box(LayerMask.NameToLayer("Wall"), new Vector3(x, 1, z), new Vector3(1, 2, 1));

    bool TryLand(Vector3 direction, float range, out Vector3 to)
    {
        Physics.SyncTransforms();
        object[] args = { controller, controller.transform.position, direction, range, null };
        bool result = (bool)find.Invoke(solver, args);
        to = (Vector3)args[4];
        return result;
    }

    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(1, 0)]
    [TestCase(1, -1)]
    [TestCase(0, -1)]
    [TestCase(-1, -1)]
    [TestCase(-1, 0)]
    [TestCase(-1, 1)]
    public void EightDirectionsUseTheSameRange(int x, int z)
    {
        Floor();
        Vector3 direction = new Vector3(x, 0, z);
        Assert.That(TryLand(direction, 1.8f, out Vector3 landing), Is.True);
        Assert.That(Vector3.Distance(landing, direction.normalized * 1.8f), Is.LessThan(0.0001f));
    }

    [Test]
    public void OneMetreWallCanBeCrossedWhenCapsuleFitsBeyondIt()
    {
        Floor();
        Wall(0.9f);
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 across), Is.True);
        Assert.That(across.x, Is.EqualTo(1.8f));
        Assert.That(TryLand(Vector3.right, 1.7f, out Vector3 before), Is.True);
        Assert.That(before.x, Is.InRange(0.038f, 0.041f));
    }

    [TestCase("Wall-1", 0)]
    [TestCase("Wall-2", 90)]
    [TestCase("Wall-3", 180)]
    [TestCase("Wall-4", 270)]
    public void WalkingIntoAnArenaWallLeavesRoomToBlinkAcross(string wallName, int yaw)
    {
        Vector3 cell = new Vector3(180f, 0f, 180f);
        var floor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Map/Blocks/Floors/Floor-1.prefab");
        var wall = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Map/Blocks/Walls/{wallName}.prefab");
        for (int x = -2; x <= 2; x++)
            Object.Instantiate(floor, cell + Vector3.right * x, Quaternion.identity, root.transform);
        Object.Instantiate(wall, cell, Quaternion.Euler(0f, yaw, 0f), root.transform);

        controller.transform.position = cell + Vector3.left * 1.6f + Vector3.up * 0.02f;
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 before), Is.True);
        Assert.That(before.x, Is.LessThan(cell.x - 0.5f));

        Physics.SyncTransforms();
        Assert.That(controller.Move(Vector3.right * 1.5f).HasFlag(CollisionFlags.Sides), Is.True);
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 across), Is.True);
        Assert.That(across.x, Is.GreaterThan(cell.x + 0.85f));
    }

    [Test]
    public void DiagonalLandingRespectsRadialClearanceAtWallCorner()
    {
        Floor();
        Wall(1.6f, 1.6f);
        Assert.That(TryLand(new Vector3(1, 0, 1), 1.8f, out Vector3 landing), Is.True);
        float boundary = Mathf.Sqrt(2) * 1.1f - 0.36f;
        Assert.That(landing.magnitude, Is.InRange(boundary - 0.002f, boundary + 0.001f));
    }

    [Test]
    public void LandingRequiresFloorUnderTheCapsuleAtMapEdgeAndInternalHole()
    {
        Floor(width: 2, depth: 6);
        Floor(x: 2.75f, width: 1, depth: 6);
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 landing), Is.True);
        Assert.That(landing.x, Is.InRange(0.638f, 0.641f));
        controller.transform.position = new Vector3(0.64f, 0f, 0f);
        Assert.That(TryLand(Vector3.right, 1.8f, out _), Is.False);
        controller.transform.position = new Vector3(0, 0, 2.4f);
        Assert.That(TryLand(Vector3.forward, 1.8f, out Vector3 edge), Is.True);
        Assert.That(edge.z, Is.InRange(2.638f, 2.641f));
    }

    [Test]
    public void DestructionImmediatelyMakesTheWallCellAvailable()
    {
        Floor();
        GameObject wall = Wall(1.5f);
        var destructible = wall.AddComponent<DestructibleWallBlock>();
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 before), Is.True);
        Assert.That(before.x, Is.InRange(0.638f, 0.641f));
        destructible.ApplyDestroyed(false);
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 after), Is.True);
        Assert.That(after.x, Is.EqualTo(1.8f));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OpponentCapsuleBlocksLandingEvenWithDisabledController(bool enabled)
    {
        Floor();
        var opponent = new GameObject("Opponent");
        opponent.transform.SetParent(root.transform, false);
        opponent.transform.position = new Vector3(1.5f, 0, 0);
        var otherBody = opponent.AddComponent<CharacterController>();
        otherBody.radius = 0.35f;
        otherBody.center = Vector3.up;
        otherBody.enabled = enabled;
        var hitbox = new GameObject("Hitbox") { layer = LayerMask.NameToLayer("Hitbox") };
        hitbox.transform.SetParent(opponent.transform, false);
        var trigger = hitbox.AddComponent<CapsuleCollider>();
        trigger.radius = 0.5f;
        trigger.center = Vector3.up;
        trigger.isTrigger = true;
        Assert.That(TryLand(Vector3.right, 1.8f, out Vector3 landing), Is.True);
        Assert.That(landing.x, Is.InRange(0.788f, 0.801f));
    }
}
#endif

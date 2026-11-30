#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class BlinkOnlineTests : PlayModeTestFixture
{
    protected override bool UseEmptyScene => false;
    NetworkManager server;
    NetworkManager blinkerClient;
    NetworkManager attackerClient;
    BlinkTestInput input;
    GameObject blue;
    GameObject red;

    protected override IEnumerator SetUpInPlayMode()
    {
        EditorApplication.isPaused = false;
        if (NetworkManager.Singleton != null) UnityEngine.Object.DestroyImmediate(NetworkManager.Singleton.gameObject);
        Scene scene = SceneManager.CreateScene("BlinkNetworkTestScene");
        SceneManager.SetActiveScene(scene);
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            Scene other = SceneManager.GetSceneAt(i);
            if (other != scene && other.isLoaded) yield return SceneManager.UnloadSceneAsync(other);
        }
        blue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Player/Prefabs/DuelWizard-1.prefab");
        red = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Player/Prefabs/DuelWizard-2.prefab");
        ushort port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            port = (ushort)((IPEndPoint)probe.Client.LocalEndPoint).Port;
        server = CreateNetwork("Dedicated Server", port);
        blinkerClient = CreateNetwork("Blink Owner", port);
        attackerClient = CreateNetwork("Opponent", port);
        Assert.That(server.StartServer(), Is.True);
        Assert.That(blinkerClient.StartClient(), Is.True);
        Assert.That(attackerClient.StartClient(), Is.True);
        yield return Until(() => blinkerClient.IsConnectedClient && attackerClient.IsConnectedClient);
        input = new BlinkTestInput();

        var camera = new GameObject("Camera") { tag = "MainCamera" };
        camera.AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(new Vector3(0, 7, -7), Quaternion.Euler(45, 0, 0));
        var floor = new GameObject("Floor") { layer = LayerMask.NameToLayer("Floor") };
        floor.transform.position = Vector3.down * 0.1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(20, 0.2f, 20);
        var wall = new GameObject("Wall") { layer = LayerMask.NameToLayer("Wall") };
        wall.transform.position = new Vector3(0.9f, 1f, 0);
        wall.AddComponent<BoxCollider>().size = new Vector3(1, 2, 1);
    }

    NetworkManager CreateNetwork(string name, ushort port)
    {
        var network = new GameObject(name).AddComponent<NetworkManager>();
        var transport = network.gameObject.AddComponent<UnityTransport>();
        transport.SetConnectionData(true, "127.0.0.1", port, "127.0.0.1");
        network.NetworkConfig ??= new NetworkConfig();
        network.NetworkConfig.NetworkTransport = transport;
        network.NetworkConfig.EnableSceneManagement = false;
        network.AddNetworkPrefab(blue);
        network.AddNetworkPrefab(red);
        return network;
    }

    [UnityTearDown]
    public IEnumerator ShutdownNetworks()
    {
        input?.Dispose();
        if (attackerClient != null) attackerClient.Shutdown();
        if (blinkerClient != null) blinkerClient.Shutdown();
        if (server != null) server.Shutdown();
        yield return Until(() => (attackerClient == null || !attackerClient.ShutdownInProgress) &&
            (blinkerClient == null || !blinkerClient.ShutdownInProgress) &&
            (server == null || !server.ShutdownInProgress));
        if (attackerClient != null) UnityEngine.Object.DestroyImmediate(attackerClient.gameObject);
        if (blinkerClient != null) UnityEngine.Object.DestroyImmediate(blinkerClient.gameObject);
        if (server != null) UnityEngine.Object.DestroyImmediate(server.gameObject);
    }

    [UnityTest]
    public IEnumerator DedicatedServer_RelaysTeleportAndBlocksNewDamageAndStun()
    {
        var serverBlinker = NetworkObject.InstantiateAndSpawn(blue, server, blinkerClient.LocalClientId,
            position: Vector3.zero, rotation: Quaternion.identity);
        var serverAttacker = NetworkObject.InstantiateAndSpawn(red, server, attackerClient.LocalClientId,
            position: Vector3.forward * 4f, rotation: Quaternion.identity);
        ulong blinkId = serverBlinker.NetworkObjectId;
        ulong attackerId = serverAttacker.NetworkObjectId;
        yield return Until(() => blinkerClient.SpawnManager.SpawnedObjects.ContainsKey(blinkId) &&
            attackerClient.SpawnManager.SpawnedObjects.ContainsKey(attackerId) &&
            attackerClient.SpawnManager.SpawnedObjects.ContainsKey(blinkId));
        var owner = Lookup(blinkerClient, blinkId);
        var attacker = Lookup(attackerClient, attackerId);
        var remote = Lookup(attackerClient, blinkId);
        var serverTarget = serverBlinker.GetComponent<DuelPlayer>();
        var serverSource = serverAttacker.GetComponent<DuelPlayer>();
        var serverHealth = serverBlinker.GetComponent<PlayerHealth>();
        var serverStatus = serverBlinker.GetComponent<PlayerStatusEffects>();
        var serverWeapon = serverAttacker.GetComponent<PlayerAttack>().CurrentWeapon;
        serverWeapon.gameObject.AddComponent<StunOnHitPassive>();
        var attack = new AttackInfo(531, serverWeapon.Id);

        serverTarget.ServerEnableCombat();
        serverSource.ServerEnableCombat();
        yield return Until(() => owner.CanUseInventory && attacker.CanUseInventory);
        attacker.GetComponent<PlayerBlink>().enabled = false;
        // 이 테스트에서는 한 프로세스 안의 복제본이 같은 물리 씬을 공유한다.
        remote.GetComponent<CharacterController>().enabled = false;
        owner.GetComponent<PlayerAim>().SetLookTarget(Vector3.right * 10f);
        ((IAttackAuthority)attacker).StartAttack(attack, 1f);
        yield return null;

        InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Space));
        float before = remote.transform.position.x;
        yield return Until(() => owner.GetComponent<PlayerBlink>().CooldownRemaining > 0f);
        ((IShotSink)attacker).Hit(attack, 0, remote.GetComponent<PlayerHealth>(), 10f);
        yield return Until(() => remote.transform.position.x > before + 0.1f);
        Assert.That(remote.transform.position.x, Is.EqualTo(1.8f).Within(0.03f));
        Assert.That(serverTarget.transform.position.x, Is.EqualTo(1.8f).Within(0.03f));
        yield return new WaitForSecondsRealtime(0.3f);
        Assert.That(serverHealth.CurrentHealth, Is.EqualTo(serverHealth.MaxHealth));
        Assert.That(serverStatus.StunActiveNet, Is.False);
        Assert.That(remote.transform.position.x, Is.EqualTo(1.8f).Within(0.03f));

        // 무적이 끝나면 같은 공격의 다른 타격은 피해와 스턴을 적용한다.
        ((IShotSink)attacker).Hit(attack, 1, remote.GetComponent<PlayerHealth>(), 10f);
        yield return Until(() => serverHealth.CurrentHealth < serverHealth.MaxHealth);
        Assert.That(serverHealth.CurrentHealth, Is.EqualTo(serverHealth.MaxHealth - 10f));
        Assert.That(serverStatus.StunActiveNet, Is.True);
    }

    static DuelPlayer Lookup(NetworkManager network, ulong id) =>
        network.SpawnManager.SpawnedObjects[id].GetComponent<DuelPlayer>();

    static IEnumerator Until(Func<bool> ready, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        BlinkPlayModeTests.Until(ready, () => $"Network state did not arrive at line {line}");
}
#endif

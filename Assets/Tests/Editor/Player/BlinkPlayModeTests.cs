#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class BlinkPlayModeTests : PlayModeTestFixture
{
    const string ScenePath = "Assets/Scenes/DuelOfflineTest.unity";
    protected override bool UseEmptyScene => false;
    BlinkTestInput input;

    protected override IEnumerator SetUpInPlayMode()
    {
        EditorApplication.isPaused = false;
        if (NetworkManager.Singleton != null) Object.DestroyImmediate(NetworkManager.Singleton.gameObject);
        input = new BlinkTestInput(withMouse: true);
        EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        yield return Until(() => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost &&
            NetworkManager.Singleton.LocalClient.PlayerObject != null);
    }

    [UnityTearDown]
    public IEnumerator RemoveTestScene()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.Shutdown();
            yield return null;
        }
        input?.Dispose();
    }

    [UnityTest]
    public IEnumerator OfflineBlink_PreservesChargeAndCast_AndObeysCombatAndRoundState()
    {
        DuelPlayer player = LocalPlayer();
        var blink = player.GetComponent<PlayerBlink>();
        var aim = player.GetComponent<PlayerAim>();
        var attack = player.GetComponent<PlayerAttack>();
        var status = player.GetComponent<PlayerStatusEffects>();
        Assert.That(blink.CombatReady, Is.False);
        yield return Keys(Key.Space);
        Assert.That(blink.CooldownRemaining, Is.Zero);
        yield return Keys();
        yield return Until(() => blink.CombatReady);
        Assert.That(blink.CooldownRemaining, Is.Zero);
        var hud = GameObject.Find("Blink status").GetComponent<TextMeshProUGUI>();
        yield return Until(() => hud.text == "사용 가능");
        var blinkLabel = GameObject.Find("Blink label").GetComponent<TextMeshProUGUI>();
        Assert.That(blinkLabel.text, Is.EqualTo("블링크"));
        var weaponCard = GameObject.Find("Weapon card").GetComponent<RectTransform>();
        var blinkCard = GameObject.Find("Blink card").GetComponent<RectTransform>();
        Assert.That(weaponCard.parent, Is.SameAs(blinkCard.parent));
        Assert.That(hud.transform.IsChildOf(blinkCard), Is.True);
        Assert.That(weaponCard.anchoredPosition.y, Is.EqualTo(blinkCard.anchoredPosition.y));
        Assert.That(weaponCard.rect.height, Is.EqualTo(blinkCard.rect.height));
        Assert.That(weaponCard.anchoredPosition.x + weaponCard.rect.xMax * weaponCard.localScale.x,
            Is.LessThan(blinkCard.anchoredPosition.x + blinkCard.rect.xMin * blinkCard.localScale.x));
        Assert.That(blinkLabel.transform.IsChildOf(blinkCard), Is.True);
        Assert.That(blinkCard.GetComponentsInChildren<TextMeshProUGUI>().Length, Is.EqualTo(2));
        Assert.That(blinkLabel.alignment, Is.EqualTo(TextAlignmentOptions.Center));
        Assert.That(hud.alignment, Is.EqualTo(TextAlignmentOptions.Center));

        status.ServerApplyStun(0.3f);
        yield return Keys(Key.Space);
        Assert.That(blink.CooldownRemaining, Is.Zero);
        yield return Keys();
        yield return Until(() => !status.StunActiveNet);

        // 실제 GridMap의 스폰 바닥에서 방향 입력 없이 시전 중 발동한다.
        var wand = attack.CurrentWeapon;
        aim.SetLookTarget(player.transform.position + Vector3.forward * 10f);
        yield return Until(() => Vector3.Dot(player.transform.forward, Vector3.forward) > 0.999f);
        Vector3 from = player.transform.position;
        Assert.That(attack.TryStartAttack(0f), Is.True);
        AttackInfo attackInfo = attack.CurrentAttack;
        yield return Keys(Key.Space);
        yield return Until(() => blink.CooldownRemaining > 0f,
            () => $"Blink did not fire from {from} in direction {player.transform.forward}, Space={input.Keyboard.spaceKey.isPressed}");
        Assert.That(blink.CooldownRemaining, Is.InRange(4.7f, 5f));
        Assert.That(player.transform.position.z - from.z, Is.EqualTo(1.8f).Within(0.03f));
        var arrival = Object.FindAnyObjectByType<PlayerBlinkEffect>();
        Assert.That(arrival, Is.Not.Null);
        Assert.That(arrival.transform.position.x, Is.EqualTo(player.transform.position.x).Within(0.03f));
        Assert.That(arrival.transform.position.z, Is.EqualTo(player.transform.position.z).Within(0.03f));
        Assert.That(arrival.GetComponentInChildren<MeshRenderer>(), Is.Null);
        SpriteRenderer[] motes = arrival.GetComponentsInChildren<SpriteRenderer>();
        Assert.That(motes.Length, Is.EqualTo(10));
        var sizes = new System.Collections.Generic.HashSet<float>();
        foreach (SpriteRenderer mote in motes) sizes.Add(mote.transform.localScale.x);
        Assert.That(sizes.Count, Is.EqualTo(motes.Length));
        Assert.That(attack.IsAttacking, Is.True);
        Assert.That(attack.CurrentAttack, Is.EqualTo(attackInfo));
        yield return Until(() => hud.text.EndsWith("초"));
        yield return Until(() => (bool)Field(typeof(PlayerAttack), "hasFired").GetValue(attack));
        // 누른 채로 만료 후까지 두어도 같은 입력으로 다시 이동하지 않는다.
        from = player.transform.position;
        yield return Until(() => blink.CooldownRemaining == 0f);
        yield return null;
        Assert.That(Vector3.Distance(player.transform.position, from), Is.LessThan(0.03f));
        yield return Keys();

        // 차징 도중에도 이동한다. 버튼을 떼면 점멸 뒤의 공격이 시작된다.
        WeaponBase chargeWeapon = System.Array.Find(player.GetComponentsInChildren<WeaponBase>(true), w => w is IChargeableWeapon);
        Assert.That(attack.TryEquipWeapon(chargeWeapon), Is.True);
        InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = new Vector2(800, 300) }.WithButton(MouseButton.Left));
        yield return Until(() => (bool)Field(typeof(PlayerAttack), "isCharging").GetValue(attack));
        yield return Keys(Key.Space, Key.S);
        yield return Until(() => blink.CooldownRemaining > 0f);
        Assert.That((bool)Field(typeof(PlayerAttack), "isCharging").GetValue(attack), Is.True);
        InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = new Vector2(800, 300) });
        yield return Keys();
        yield return Until(() => attack.IsAttacking);
        Assert.That(attack.CurrentAttack.WeaponId, Is.EqualTo(chargeWeapon.Id));
        Assert.That(attack.CurrentAttack.WeaponId, Is.Not.EqualTo(wand.Id));

        // 새 판과 실제 텔레포트 타일을 사용한다.
        yield return Keys(Key.R);
        yield return Until(() => LocalPlayer() != player);
        player = LocalPlayer();
        blink = player.GetComponent<PlayerBlink>();
        Assert.That(blink.CooldownRemaining, Is.Zero);
        yield return Keys();
        yield return Until(() => blink.CombatReady);
        var tiles = TeleporterField.Active;
        Vector3 entry = tiles.CenterOf(0, 0);
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        player.transform.position = entry + Vector3.back * 1.8f + Vector3.up * 0.02f;
        controller.enabled = true;
        player.GetComponent<PlayerAim>().SetLookTarget(entry + Vector3.forward * 5f);
        yield return Until(() => Vector3.Dot(player.transform.forward, Vector3.forward) > 0.999f);
        yield return Keys(Key.Space);
        Vector3 exit = tiles.CenterOf(0, 1);
        yield return Until(() => Vector2.Distance(new Vector2(player.transform.position.x, player.transform.position.z),
            new Vector2(exit.x, exit.z)) < 0.03f,
            () => $"Tile destination {exit}, player {player.transform.position}, Blink cooldown={blink.CooldownRemaining}");
        Assert.That(blink.CooldownRemaining, Is.GreaterThan(4.5f));
        Assert.That(player.GetComponent<PlayerTeleporter>().Armed, Is.False);
        yield return Keys();
        yield return Until(() => blink.CooldownRemaining == 0f);

        player.ServerDisableCombat();
        yield return Keys(Key.Space);
        Assert.That(blink.CooldownRemaining, Is.Zero);
        yield return Keys();
        // 전투 입력이 남아 있는 경우에도 사망 자체로 점멸을 막는다.
        player.ServerEnableCombat();
        player.GetComponent<PlayerHealth>().ApplyServerHealth(0f);
        yield return Keys(Key.Space);
        Assert.That(blink.CooldownRemaining, Is.Zero);
    }

    static DuelPlayer LocalPlayer() =>
        NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<DuelPlayer>();

    static FieldInfo Field(System.Type type, string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

    internal static IEnumerator Until(System.Func<bool> ready, System.Func<string> message = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        float timeout = Time.realtimeSinceStartup + 7f;
        int frame = Time.frameCount;
        while (!ready() && Time.realtimeSinceStartup < timeout)
        {
            EditorApplication.QueuePlayerLoopUpdate();
            yield return null;
        }
        Assert.That(ready(), Is.True,
            (message?.Invoke() ?? $"Blink state did not arrive at line {line}") +
            $" (frames={Time.frameCount - frame}, paused={EditorApplication.isPaused})");
    }

    IEnumerator Keys(params Key[] keys)
    {
        int frame = Time.frameCount;
        InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(keys));
        yield return Until(() => Time.frameCount >= frame + 2);
    }
}

public class BlinkAiPlayModeTests : PlayModeTestFixture
{
    protected override bool UseEmptyScene => false;
    AiDuel duel;
    BlinkTestInput input;

    protected override IEnumerator SetUpInPlayMode()
    {
        EditorApplication.isPaused = false;
        if (NetworkManager.Singleton != null) Object.DestroyImmediate(NetworkManager.Singleton.gameObject);
        input = new BlinkTestInput();
        EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return BlinkPlayModeTests.Until(() => (duel = Object.FindAnyObjectByType<AiDuel>()) != null &&
            NetworkManager.Singleton != null);
        Object.FindAnyObjectByType<MainFlow>().enabled = false;
    }

    [UnityTearDown]
    public IEnumerator EndDuel()
    {
        if (duel != null && duel.IsRunning)
        {
            duel.Stop();
            yield return BlinkPlayModeTests.Until(() => !duel.IsRunning);
        }
        input?.Dispose();
    }

    [UnityTest]
    public IEnumerator AiMatch_OnlyTheHumanActivatesBlink()
    {
        var settings = new MapGenerationSettings
        {
            Shape = MapShape.Rectangle, Size = new Vector2Int(25, 25), ObstacleDensity = 0f,
            BushDensity = 0f, NoiseStrength = 0f, TeleporterPairs = 0
        };
        Assert.That(duel.Begin(settings, NetworkDuelConfig.DefaultAiOptions()), Is.True);
        // MainFlow도 전투 맵을 세운 직후 미리보기 맵을 숨긴다.
        Object.FindAnyObjectByType<TitleBackdrop>().HideMap();
        var player = NetworkManager.Singleton.LocalClient.PlayerObject;
        var blink = player.GetComponent<PlayerBlink>();
        var bot = Object.FindAnyObjectByType<DuelBot>();
        Assert.That(bot, Is.Not.Null);
        Vector3 direction = Vector3.ProjectOnPlane(bot.transform.position - player.transform.position, Vector3.up).normalized;
        player.GetComponent<PlayerAim>().SetLookTarget(bot.transform.position);
        yield return BlinkPlayModeTests.Until(() => blink.CombatReady &&
            Vector3.Dot(player.transform.forward, direction) > 0.999f);
        Vector3 from = player.transform.position;
        InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Space));
        yield return BlinkPlayModeTests.Until(() => blink.CooldownRemaining > 0f);
        Assert.That(Vector3.Dot(player.transform.position - from, direction), Is.EqualTo(1.8f).Within(0.03f));
        Assert.That(bot.GetComponent<PlayerBlink>().CooldownRemaining, Is.Zero);
    }
}

// 가상 장치의 입력을 에디터 포커스와 무관하게 처리하고 테스트 뒤 프로젝트 설정을 복원한다.
internal sealed class BlinkTestInput : System.IDisposable
{
    readonly InputSettings original = InputSystem.settings;
    readonly HideFlags originalFlags;
    readonly InputSettings settings;
    public Keyboard Keyboard { get; }
    public Mouse Mouse { get; }

    public BlinkTestInput(bool withMouse = false)
    {
        originalFlags = original.hideFlags;
        if (originalFlags == HideFlags.HideAndDontSave) original.hideFlags = HideFlags.DontSave;
        settings = Object.Instantiate(original);
        settings.hideFlags = HideFlags.DontSave;
        settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings = settings;
        Keyboard = InputSystem.AddDevice<Keyboard>();
        Keyboard.MakeCurrent();
        if (withMouse)
        {
            Mouse = InputSystem.AddDevice<Mouse>();
            Mouse.MakeCurrent();
        }
    }

    public void Dispose()
    {
        if (Keyboard.added) InputSystem.RemoveDevice(Keyboard);
        if (Mouse != null && Mouse.added) InputSystem.RemoveDevice(Mouse);
        InputSystem.settings = original;
        original.hideFlags = originalFlags;
        Object.DestroyImmediate(settings);
    }
}
#endif

using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// 소유자가 착지를 찾아 즉시 이동하고, 서버가 발동을 승인해 쿨타임과 무적을 기록한다.
[DefaultExecutionOrder(15)]
[DisallowMultipleComponent]
public sealed class PlayerBlink : MonoBehaviour
{
    [SerializeField, Min(0f)] float distance = 1.8f;
    [SerializeField, Min(0f)] float cooldown = 5f;
    [SerializeField, Min(0f)] float invulnerability = 0.15f;

    internal const double MaxEventAge = 0.5;
    // 서로 다른 연결에서 온 점멸과 명중 보고가 전송 중 순서를 바꿀 수 있다.
    internal const float HitReportGrace = 0.15f;

    readonly List<(double Begin, double End)> windows = new List<(double, double)>();
    BlinkLanding landing;
    DuelPlayer player;
    DuelMoveSync moveSync;
    PlayerMovement movement;
    PlayerMotor motor;
    PlayerStatusEffects status;
    PlayerTeleporter teleporter;
    CharacterController controller;
    PlayerInputActions inputs;
    InputAction blinkAction;
    bool pressed;
    bool tileMovedWhilePending;
    Vector3 predictedFrom;
    double readyAt = double.NegativeInfinity;

    internal bool Pending { get; private set; }
    public bool CombatReady => player.CanUseInventory && (status == null || !status.StunActiveNet);
    public float CooldownRemaining => player.IsSpawned ? (float)Math.Max(0, readyAt - CombatTime(player.NetworkManager)) : 0f;

    void Awake()
    {
        player = GetComponent<DuelPlayer>();
        moveSync = GetComponent<DuelMoveSync>();
        movement = GetComponent<PlayerMovement>();
        motor = GetComponent<PlayerMotor>();
        status = GetComponent<PlayerStatusEffects>();
        teleporter = GetComponent<PlayerTeleporter>();
        controller = GetComponent<CharacterController>();
        landing = new BlinkLanding();
    }

    internal void ResetRound()
    {
        readyAt = double.NegativeInfinity;
        Pending = false;
        windows.Clear();
        SetInput(false);
    }

    internal void SetInput(bool active)
    {
        active &= isActiveAndEnabled;
        pressed = false;
        if (active && blinkAction == null)
        {
            inputs = new PlayerInputActions();
            blinkAction = inputs.Player.Blink;
            blinkAction.performed += OnPressed;
        }
        if (active) blinkAction.Enable();
        else blinkAction?.Disable();
    }

    void OnEnable()
    {
        if (teleporter != null) teleporter.Teleported += OnTileTeleport;
        if (player != null && player.IsSpawned && player.IsOwner && !player.IsBot)
            SetInput(player.CanUseInventory);
    }

    void OnDisable()
    {
        if (teleporter != null) teleporter.Teleported -= OnTileTeleport;
        SetInput(false);
    }

    void OnDestroy() => inputs?.Dispose();
    void OnPressed(InputAction.CallbackContext context) => pressed = !PlayerInputGate.Blocked;
    void OnTileTeleport(PlayerTeleporter source, Vector3 from) => tileMovedWhilePending |= Pending;

    void Update()
    {
        if (!pressed) return;
        pressed = false;
        if (!player.IsOwner || !CombatReady || Pending || CooldownRemaining > 0f || !motor.CanMove) return;

        Vector3 from = transform.position;
        Vector3 direction = movement.ReadMoveDirection();
        if (direction.sqrMagnitude < 0.001f) direction = transform.forward;
        Physics.SyncTransforms();
        if (!landing.TryFind(controller, from, direction, distance, out Vector3 to)) return;

        double activatedAt = CombatTime(player.NetworkManager);
        Pending = true;
        predictedFrom = from;
        tileMovedWhilePending = false;
        if (!player.IsServer) readyAt = activatedAt + cooldown;
        motor.Teleport(to);
        moveSync.SubmitBlink(from, activatedAt);
        if (!player.IsServer) PlayerBlinkEffect.Play(to);
    }

    internal void ResolvePrediction(bool accepted, double serverReadyAt)
    {
        if (!Pending) return;
        Pending = false;
        readyAt = serverReadyAt;
        if (!accepted && !tileMovedWhilePending) motor.Teleport(predictedFrom);
    }

    internal bool TryApprove(Vector3 from, Vector3 to, double activatedAt, out double serverReadyAt)
    {
        double now = CombatTime(player.NetworkManager);
        double begin = ClampEventTime(activatedAt, now);
        serverReadyAt = readyAt;
        Vector3 delta = to - from;
        float maximum = distance + 0.0001f;
        if (!CombatReady || player.IsServerCombatEnded || player.IsServerDefeated || begin < readyAt ||
            double.IsNaN(activatedAt) || double.IsInfinity(activatedAt) ||
            float.IsNaN(delta.sqrMagnitude) || delta.sqrMagnitude > maximum * maximum ||
            delta.sqrMagnitude <= BlinkLanding.MinDistance * BlinkLanding.MinDistance - 1e-7f ||
            Mathf.Abs(delta.y) > 0.001f) return false;

        windows.RemoveAll(window => window.End < now - MaxEventAge - HitReportGrace);
        windows.Add((begin, begin + invulnerability));
        serverReadyAt = readyAt = begin + cooldown;
        if (player.IsOwner) PlayerBlinkEffect.Play(to);
        return true;
    }

    internal bool WasInvulnerable(double hitTime)
    {
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            var window = windows[i];
            if (hitTime >= window.Begin && hitTime < window.End) return true;
        }
        return false;
    }

    internal void PresentRemote(Vector3 from, Vector3 to)
    {
        BushField field = BushField.Active;
        NetworkObject viewer = player.NetworkManager.LocalClient?.PlayerObject;
        if (field == null || viewer == null)
        {
            PlayerBlinkEffect.Play(to);
            return;
        }

        int viewerBush = field.BushAt(viewer.transform.position);
        bool revealed = TryGetComponent(out PlayerBushVisibility visibility) && visibility.IsRevealed;
        bool showFrom = BushVisibilityRules.Evaluate(viewerBush, field.BushAt(from), revealed).Opponent != BushLook.Hidden;
        bool showTo = BushVisibilityRules.Evaluate(viewerBush, field.BushAt(to), revealed).Opponent != BushLook.Hidden;
        PlayerBlinkEffect.Play(to, showFrom, showTo);
    }

    // NGO의 LocalTime은 추정 서버 시각에 송신 버퍼를 더한 값이다.
    internal static double CombatTime(NetworkManager network) => network.LocalTime.Time - network.NetworkTimeSystem.LocalBufferSec;

    internal static double ClampEventTime(double timestamp, double receivedAt) =>
        double.IsNaN(timestamp) ? receivedAt : Math.Clamp(timestamp, receivedAt - MaxEventAge, receivedAt);
}

internal sealed class BlinkLanding
{
    internal const float MinDistance = 0.01f;
    const float SearchStep = 0.02f;
    const float GroundProbeUp = 0.08f;
    const float GroundProbeDown = 0.16f;
    const int FootprintSamples = 16;
    Collider[] overlaps = new Collider[16];
    static readonly int FloorMask = LayerMask.GetMask("Floor");
    static readonly int HitboxLayer = LayerMask.NameToLayer("Hitbox");

    internal bool TryFind(CharacterController controller, Vector3 from, Vector3 direction, float range, out Vector3 to)
    {
        to = from;
        direction.y = 0f;
        if (range < MinDistance || direction.sqrMagnitude < 0.001f) return false;
        direction.Normalize();
        PhysicsScene scene = controller.gameObject.scene.GetPhysicsScene();
        Capsule(controller, from, controller.skinWidth, out Vector3 bottom, out Vector3 top, out float radius);

        // 바깥쪽부터 검사한다. 벽 너머가 안전하면 그곳을 고르고, 막혀 있으면 벽 앞까지 되돌아온다.
        float previous = range;
        for (float step = range; ; step = Mathf.Max(MinDistance, step - SearchStep))
        {
            if (IsSafe(scene, controller, bottom, top, radius, direction * step))
            {
                // 마지막 실패 위치와 사이에서 1mm보다 작은 오차로 착지 경계를 찾는다.
                for (int i = 0; i < 5 && previous > step; i++)
                {
                    float middle = (step + previous) * 0.5f;
                    if (IsSafe(scene, controller, bottom, top, radius, direction * middle)) step = middle;
                    else previous = middle;
                }
                to = from + direction * step;
                return true;
            }
            if (step <= MinDistance) return false;
            previous = step;
        }
    }

    bool IsSafe(PhysicsScene scene, CharacterController controller, Vector3 bottom, Vector3 top, float radius, Vector3 shift)
    {
        bottom += shift;
        top += shift;
        Vector3 foot = bottom - Vector3.up * radius;
        if (!HasFloor(scene, foot)) return false;
        int count;
        while ((count = scene.OverlapCapsule(bottom, top, radius, overlaps, Physics.AllLayers,
                   QueryTriggerInteraction.Collide)) == overlaps.Length)
            Array.Resize(ref overlaps, overlaps.Length * 2);
        for (int i = 0; i < count; i++)
        {
            Collider other = overlaps[i];
            if (other.transform.IsChildOf(controller.transform)) continue;
            CharacterController body = other as CharacterController;
            if (body == null && other.isTrigger && other.gameObject.layer == HitboxLayer)
                body = other.GetComponentInParent<CharacterController>();
            if (body != null)
            {
                // 물리 쿼리에서 축소될 수 있는 컨트롤러나 꺼진 더미도 Inspector의 몸체 크기로 검사한다.
                Capsule(body, body.transform.position, 0f, out Vector3 otherBottom, out Vector3 otherTop, out float otherRadius);
                Vector3 gap = bottom - otherBottom;
                gap.y = Mathf.Max(0f, Mathf.Max(bottom.y - otherTop.y, otherBottom.y - top.y));
                if (gap.sqrMagnitude < (radius + otherRadius) * (radius + otherRadius)) return false;
                continue;
            }
            bool supportingFloor = (FloorMask & (1 << other.gameObject.layer)) != 0 &&
                other.bounds.max.y <= foot.y + GroundProbeUp;
            if (!other.isTrigger && !supportingFloor) return false;
        }
        for (int i = 0; i < FootprintSamples; i++)
        {
            float angle = i * (2f * Mathf.PI / FootprintSamples);
            if (!HasFloor(scene, foot + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius))
                return false;
        }
        return true;
    }

    static bool HasFloor(PhysicsScene scene, Vector3 foot) =>
        scene.Raycast(foot + Vector3.up * GroundProbeUp, Vector3.down, out RaycastHit hit,
            GroundProbeUp + GroundProbeDown, FloorMask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.9f;

    static void Capsule(CharacterController controller, Vector3 position, float margin,
        out Vector3 bottom, out Vector3 top, out float radius)
    {
        Vector3 scale = controller.transform.lossyScale;
        float horizontalScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        radius = controller.radius * horizontalScale;
        float halfSegment = Mathf.Max(0f, controller.height * Mathf.Abs(scale.y) * 0.5f - radius);
        Vector3 center = position + controller.transform.TransformVector(controller.center);
        bottom = center - Vector3.up * halfSegment;
        top = center + Vector3.up * halfSegment;
        radius += margin * horizontalScale;
    }
}

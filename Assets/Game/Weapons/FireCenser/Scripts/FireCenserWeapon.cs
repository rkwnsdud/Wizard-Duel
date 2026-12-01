using System.Collections.Generic;
using UnityEngine;

// IWeapon reports each hit through the supplied sink.
// Melee fan attack. Reports each victim once per swing with an increasing hitIndex.
public sealed class FireCenserWeapon : WeaponBase, IWeapon, IWeaponReach
{
    [SerializeField, Tooltip("Direct damage applied to each victim in the fan.")]
    private float attackDamage = 20f;
    [SerializeField, Min(0f), Tooltip("Fan radius in meters from the fire point.")]
    private float attackRange = 4f;
    [SerializeField, Range(0f, 180f), Tooltip("Full fan angle in degrees centered on the aim direction.")]
    private float attackAngle = 100f;
    [SerializeField, Tooltip("Layers that block the censer fan (Wall and Obstacle).")]
    private LayerMask blockerMask = (1 << 9) | (1 << 10);
    [SerializeField, Tooltip("Reference point used to orient the fire visual. The attack fan starts at the owner ground position.")]
    private Transform firePoint;
    [SerializeField, Tooltip("One-shot attack visual spawned through WeaponHitEffect.")]
    private GameObject attackEffectPrefab;

    public float AttackRange => attackRange;
    public float AttackAngle => attackAngle;
    // 부채꼴을 막는 레이어. 빨간 부채꼴(CenserTelegraph)과 화염 연출도 같은 벽에서 멈춘다.
    public int BlockerMask => blockerMask;

    // The fan lands the moment it is swung, out to attackRange.
    public float ReachAt(float charge) => attackRange;
    public float ShotSpeed => 0f;

    // Owner resolution mirrors DuelLightningWeapon: aim comes from the parent player.
    Vector3 AimDirection
    {
        get
        {
            PlayerAim aim = GetComponentInParent<PlayerAim>(true);
            if (aim == null) return transform.forward;
            Vector3 forward = aim.transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        }
    }

    void IWeapon.Fire(AttackInfo attack, Vector3 direction, float charge, IShotSink sink)
    {
        if (sink == null) return;
        if (direction.sqrMagnitude < 0.0001f) direction = AimDirection;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
        direction.Normalize();

        List<PlayerHealth> victims = Trace(direction);
        Vector3 start = OwnerGroundPosition();
        // A lethal hit may despawn players, so send the visual first.
        sink.Broadcast(new ShotEvent(attack, 0, start, start + direction * attackRange, charge));
        for (int i = 0; i < victims.Count; i++)
            sink.Hit(attack, i, victims[i], attackDamage);
        BurnBushes(attack, direction, sink);
    }

    void BurnBushes(AttackInfo attack, Vector3 direction, IShotSink sink)
    {
        if (!(sink is IEnvironmentShotSink environmentSink)) return;
        Vector3 origin = OwnerGroundPosition() + Vector3.up;
        List<BushBlock> targets = new List<BushBlock>();
        DuelArena arena = FindFirstObjectByType<DuelArena>();
        IEnumerable<IEnvironmentDestructible> blocks = arena != null
            ? arena.EnvironmentBlocks : EnvironmentDestruction.AllBlocks();
        foreach (IEnvironmentDestructible block in blocks)
        {
            if (!(block is BushBlock bush) || bush.IsDestroyed) continue;
            Vector3 point = bush.transform.position + Vector3.up * .7f;
            Vector3 delta = point - origin;
            delta.y = 0f;
            if (delta.sqrMagnitude > attackRange * attackRange ||
                (delta.sqrMagnitude > .0001f && Vector3.Angle(direction, delta.normalized) > attackAngle * .5f)) continue;
            if (Physics.Raycast(origin, (point - origin).normalized, Vector3.Distance(origin, point),
                    blockerMask, QueryTriggerInteraction.Ignore)) continue;
            targets.Add(bush);
        }
        foreach (BushBlock bush in targets) environmentSink.EnvironmentHit(attack, bush, true);
    }

    public void Present(ShotEvent shot)
    {
        if (shot.Kind != 0) return;
        Sfx.Play(SfxId.CenserFire);
        Vector3 direction = shot.Point - shot.Start;
        direction.y = 0f;
        float range = direction.magnitude;
        if (range < 0.0001f)
        {
            direction = AimDirection;
            range = attackRange;
        }
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.forward;
        direction.Normalize();
        // 판정처럼 벽에서 불길이 멈추게 같은 blockerMask를 넘긴다.
        FireCenserAttackEffect.Spawn(
            attackEffectPrefab, shot.Start, direction, range, attackAngle, blockerMask);
        HideTelegraph();
        Debug.Log($"[Censer] Present {shot.Attack} origin={shot.Start} range={attackRange} angle={attackAngle}.");
    }

    List<PlayerHealth> Trace(Vector3 direction)
    {
        List<PlayerHealth> victims = new List<PlayerHealth>();
        if (attackRange <= 0f) return victims;
        // The preview fan starts at the owner's feet, so the hit test uses the
        // same ground origin. The hand-held firePoint only feeds visuals.
        Vector3 ownerPos = OwnerGroundPosition();
        Vector3 sphereCenter = ownerPos + Vector3.up * 1f;
        float sphereRadius = attackRange + 2f;
        PlayerHealth owner = GetComponentInParent<PlayerHealth>();
        foreach (Collider hit in Physics.OverlapSphere(sphereCenter, sphereRadius, LayerMask.GetMask("Hitbox"), QueryTriggerInteraction.Collide))
        {
            PlayerHealth candidate = hit.GetComponentInParent<PlayerHealth>();
            if (candidate == null || candidate == owner || candidate.IsDead) continue;
            if (victims.Contains(candidate)) continue;
            if (!FanTouches(ownerPos, direction, candidate)) continue;
            if (!HasFanLineOfSight(ownerPos, candidate)) continue;
            victims.Add(candidate);
        }
        return victims;
    }

    // 상대의 피격 범위(Hitbox 레이어 콜라이더)가 부채꼴에 조금이라도 걸치면 맞는다.
    // 빨간 부채꼴에 몸이 닿으면 맞는다는 것과 같다. 발밑 중심만 보면 몸이 반쯤 걸쳐도 빗나갔다.
    bool FanTouches(Vector3 origin, Vector3 direction, PlayerHealth target)
    {
        int hitboxLayer = LayerMask.NameToLayer("Hitbox");
        foreach (Collider collider in target.GetComponentsInChildren<Collider>())
        {
            if (collider == null || !collider.enabled || collider.gameObject.layer != hitboxLayer) continue;
            if (FanTouchesCircle(origin, direction, attackRange, attackAngle * 0.5f,
                    collider.bounds.center, FootprintRadius(collider)))
                return true;
        }
        return false;
    }

    // 콜라이더를 바닥에 투영한 원의 반지름. 플레이어 피격 범위는 세로 캡슐이라 캡슐 반지름이다.
    static float FootprintRadius(Collider collider)
    {
        Vector3 scale = collider.transform.lossyScale;
        float horizontal = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        switch (collider)
        {
            case CapsuleCollider capsule when capsule.direction == 1:
                return capsule.radius * horizontal;
            case SphereCollider sphere:
                return sphere.radius * Mathf.Max(horizontal, Mathf.Abs(scale.y));
            default:
                // 상자 등은 안쪽에 들어가는 원으로 본다. 판정이 실제보다 넓어지지 않게 작은 쪽을 쓴다.
                Bounds bounds = collider.bounds;
                return Mathf.Min(bounds.extents.x, bounds.extents.z);
        }
    }

    // 수평면에서 원(center, radius)이 부채꼴(origin, direction, range, halfAngle도)과 겹치는지.
    public static bool FanTouchesCircle(Vector3 origin, Vector3 direction, float range, float halfAngle,
        Vector3 center, float radius)
    {
        var offset = new Vector2(center.x - origin.x, center.z - origin.z);
        var forward = new Vector2(direction.x, direction.z);
        if (forward.sqrMagnitude < 0.0001f) return false;
        forward.Normalize();
        float distance = offset.magnitude;
        if (distance > range + radius) return false;
        // 원이 공격자 발밑을 덮는다.
        if (distance <= radius) return true;
        if (range <= 0f) return false;
        // 원 중심이 부채꼴 각도 안이면 중심 쪽으로 radius만큼 들어온 점이 부채꼴 안에 있다.
        if (Vector2.Angle(forward, offset) <= halfAngle) return true;
        // 중심이 각도 밖이면 양쪽 가장자리 선분 중 하나에 radius 안으로 닿아야 한다.
        for (int side = -1; side <= 1; side += 2)
        {
            float yaw = side * halfAngle * Mathf.Deg2Rad;
            var edge = new Vector2(
                forward.x * Mathf.Cos(yaw) - forward.y * Mathf.Sin(yaw),
                forward.x * Mathf.Sin(yaw) + forward.y * Mathf.Cos(yaw)) * range;
            float t = Mathf.Clamp01(Vector2.Dot(offset, edge) / edge.sqrMagnitude);
            if ((offset - edge * t).magnitude <= radius) return true;
        }
        return false;
    }

    // A fan is an area attack: sample several points on each target's colliders
    // so a target partly exposed around a wall edge can still be hit. A target
    // is shielded only when every sampled line is blocked.
    bool HasFanLineOfSight(Vector3 origin, PlayerHealth target)
    {
        Collider[] colliders = target.GetComponentsInChildren<Collider>();
        Vector3 eyeOrigin = origin + Vector3.up;
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null || collider.gameObject.layer != LayerMask.NameToLayer("Hitbox") || !collider.enabled) continue;
            Bounds bounds = collider.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            Vector3[] samples =
            {
                center,
                center + Vector3.up * extents.y,
                center - Vector3.up * extents.y,
                center + Vector3.right * extents.x,
                center - Vector3.right * extents.x,
                center + Vector3.forward * extents.z,
                center - Vector3.forward * extents.z
            };
            for (int j = 0; j < samples.Length; j++)
            {
                Vector3 sample = samples[j];
                Vector3 delta = sample - eyeOrigin;
                float distance = delta.magnitude;
                if (distance <= 0.001f || !Physics.Raycast(eyeOrigin, delta / distance,
                    distance, blockerMask, QueryTriggerInteraction.Ignore))
                    return true;
            }
        }
        return false;
    }

    Vector3 OwnerGroundPosition()
    {
        PlayerHealth owner = GetComponentInParent<PlayerHealth>();
        if (owner != null) return owner.transform.position;
        DuelPlayer player = GetComponentInParent<DuelPlayer>();
        if (player != null) return player.transform.position;
        return transform.position;
    }

    /// <summary>Shows the ground fan while the swing is winding up.</summary>
    public override void OnAttackStarted() => ShowTelegraph();
    public override void OnAttackFinished() => HideTelegraph();

    public void ShowTelegraph()
    {
        CenserTelegraph telegraph = GetComponentInChildren<CenserTelegraph>(true);
        if (telegraph != null) telegraph.Show();
    }

    /// <summary>Hides the ground fan at swing time or on cancel.</summary>
    public void HideTelegraph()
    {
        CenserTelegraph telegraph = GetComponentInChildren<CenserTelegraph>(true);
        if (telegraph != null) telegraph.Hide();
    }

    void OnDrawGizmosSelected()
    {
        Vector3 origin = OwnerGroundPosition();
        Gizmos.color = new Color(1f, 0.45f, 0f, 0.35f);
        Vector3 forward = Application.isPlaying ? AimDirection : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();
        int segments = 24;
        Vector3 previous = origin + Quaternion.Euler(0f, -attackAngle * 0.5f, 0f) * forward * attackRange;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            Vector3 next = origin + Quaternion.Euler(0f, -attackAngle * 0.5f + attackAngle * t, 0f) * forward * attackRange;
            Gizmos.DrawLine(origin, next);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }
}

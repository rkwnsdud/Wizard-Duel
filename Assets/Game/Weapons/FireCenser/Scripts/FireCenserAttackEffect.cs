using UnityEngine;

// 향로 휘두르기의 화염 부채 연출. 프리팹의 루트 ParticleSystem을 복제해 설정하고, 불똥용 자식 시스템을 더한 뒤
// FireCenserFlameWave가 발밑에서 범위 끝까지 불길을 퍼뜨린다. 보이는 불길은 공격 범위(반경, 각도)를 넘지 않는다.
public static class FireCenserAttackEffect
{
    const string SparksName = "Sparks";

    public static GameObject Spawn(GameObject prefab, Vector3 origin, Vector3 direction, float range, float attackAngle) =>
        Spawn(prefab, origin, direction, range, attackAngle, 0);

    // blockerMask는 불길을 막는 레이어(향로 판정과 같은 벽·장애물)다. 0이면 벽을 보지 않는다.
    public static GameObject Spawn(
        GameObject prefab,
        Vector3 origin,
        Vector3 direction,
        float range,
        float attackAngle,
        int blockerMask)
    {
        if (prefab == null || range <= 0f) return null;

        if (prefab.GetComponent<ParticleSystem>() == null)
        {
            Debug.LogError("[FireCenserAttackEffect] The fire effect prefab needs a root ParticleSystem.", prefab);
            return null;
        }

        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.forward;
        else
            direction.Normalize();

        GameObject effect = Object.Instantiate(prefab, origin, Quaternion.identity);
        ParticleSystem flames = effect.GetComponent<ParticleSystem>();
        ConfigureFlames(flames);
        ParticleSystem sparks = CreateSparks(effect.transform, flames.GetComponent<ParticleSystemRenderer>());

        FireCenserFanReach fan = FireCenserFanReach.Measure(
            origin, direction, range, Mathf.Clamp(attackAngle, 0f, 180f) * 0.5f, blockerMask);
        effect.AddComponent<FireCenserFanBounds>().Set(origin, direction, fan);
        sparks.gameObject.AddComponent<FireCenserFanBounds>().Set(origin, direction, fan);
        effect.AddComponent<FireCenserFlameWave>().Begin(flames, sparks, origin, direction, fan);
        Object.Destroy(effect, FireCenserFlameWave.Duration + 0.25f);
        return effect;
    }

    static void ConfigureFlames(ParticleSystem particles)
    {
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = FireCenserFlameWave.Duration;
        main.startDelay = 0f;
        main.startLifetime = FireCenserFlameWave.FlameLifetime;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        main.maxParticles = Mathf.Max(main.maxParticles, 2048);
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        // 흰 노랑 심지에서 주황, 진홍을 거쳐 그을음으로 식는다.
        var colorOverLifetime = particles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = MakeGradient(
            new[]
            {
                new GradientColorKey(new Color(1f, 1f, .82f), 0f),
                new GradientColorKey(new Color(1f, .78f, .18f), .2f),
                new GradientColorKey(new Color(1f, .32f, .04f), .55f),
                new GradientColorKey(new Color(.55f, .06f, .02f), .82f),
                new GradientColorKey(new Color(.16f, .03f, .01f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, .06f),
                new GradientAlphaKey(.95f, .6f),
                new GradientAlphaKey(0f, 1f)
            });

        var textureSheet = particles.textureSheetAnimation;
        textureSheet.enabled = true;
        textureSheet.mode = ParticleSystemAnimationMode.Grid;
        textureSheet.numTilesX = 3;
        textureSheet.numTilesY = 3;
        textureSheet.animation = ParticleSystemAnimationType.WholeSheet;
        textureSheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
        textureSheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        textureSheet.cycleCount = 1;

        // 피어오를 때 한 번 부풀었다가 사그라든다.
        var sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .55f), new Keyframe(.18f, 1.15f), new Keyframe(.6f, .85f), new Keyframe(1f, 0f)));

        var rotation = particles.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-200f * Mathf.Deg2Rad, 200f * Mathf.Deg2Rad);

        DisableUncontrolledMotion(particles);

        // 일렁임은 세로로만 준다. 수평 이동은 FireCenserFlameWave가 정한 속도뿐이라 부채꼴 밖으로 밀려나지 않는다.
        var noise = particles.noise;
        noise.enabled = true;
        noise.separateAxes = true;
        noise.strengthX = 0f;
        noise.strengthY = new ParticleSystem.MinMaxCurve(.25f, .6f);
        noise.strengthZ = 0f;
        noise.frequency = .6f;
        noise.scrollSpeed = 1f;
        noise.damping = true;

        var shape = particles.shape;
        shape.enabled = false;
        var emission = particles.emission;
        emission.enabled = false;

        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.velocityScale = 0.06f;
        renderer.lengthScale = 2.6f;

        particles.Play(false);
    }

    // 발 앞에서 범위 끝으로 날아가는 불똥 줄기. 화염과 같은 머티리얼을 늘여 그린다.
    static ParticleSystem CreateSparks(Transform parent, ParticleSystemRenderer flameRenderer)
    {
        var holder = new GameObject(SparksName);
        holder.transform.SetParent(parent, false);
        ParticleSystem particles = holder.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = FireCenserFlameWave.Duration;
        main.startLifetime = FireCenserFlameWave.SparkLifetime;
        main.startSpeed = 0f;
        main.gravityModifier = -.15f;
        main.maxParticles = 256;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var colorOverLifetime = particles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = MakeGradient(
            new[]
            {
                new GradientColorKey(new Color(1f, 1f, .9f), 0f),
                new GradientColorKey(new Color(1f, .75f, .2f), .4f),
                new GradientColorKey(new Color(1f, .3f, .05f), 1f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.9f, .7f), new GradientAlphaKey(0f, 1f) });

        var sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, .3f));

        DisableUncontrolledMotion(particles);
        var shape = particles.shape;
        shape.enabled = false;
        var emission = particles.emission;
        emission.enabled = false;

        ParticleSystemRenderer renderer = holder.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.07f;
        renderer.lengthScale = 2f;
        if (flameRenderer != null) renderer.sharedMaterial = flameRenderer.sharedMaterial;

        particles.Play(false);
        return particles;
    }

    // 프리팹에 켜져 있을 수 있는 이동 모듈을 끈다. 켜져 있으면 입자가 계산한 범위 밖으로 밀려날 수 있다.
    static void DisableUncontrolledMotion(ParticleSystem particles)
    {
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = false;
        var limitVelocity = particles.limitVelocityOverLifetime;
        limitVelocity.enabled = false;
        var force = particles.forceOverLifetime;
        force.enabled = false;
        var external = particles.externalForces;
        external.enabled = false;
        var inherit = particles.inheritVelocity;
        inherit.enabled = false;
        var collision = particles.collision;
        collision.enabled = false;
        var noise = particles.noise;
        noise.enabled = false;
    }

    static Gradient MakeGradient(GradientColorKey[] colors, GradientAlphaKey[] alphas)
    {
        var gradient = new Gradient();
        gradient.SetKeys(colors, alphas);
        return gradient;
    }
}

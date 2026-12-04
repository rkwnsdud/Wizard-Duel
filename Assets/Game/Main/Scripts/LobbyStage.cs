using System;
using UnityEngine;

// 로비 화면의 3D 쪽을 맡는다. 지금 설정의 미리보기 맵을 띄우고, 스폰 지점 위에 명패를 붙인다.
// 마법사는 로비 화면에 세우지 않는다. 전투가 시작될 때 실제 플레이어가 등장 연출(SpawnEffectController)과 함께 처음 나타난다.
[DefaultExecutionOrder(100)] // 명패는 TitleBackdrop이 카메라를 옮긴 뒤에 놓아야 밀리지 않는다.
public class LobbyStage : MonoBehaviour
{
    public event Action PreviewFailed;

    [SerializeField] TitleBackdrop backdrop;
    [SerializeField] Camera viewCamera;
    [Tooltip("예전에 로비 화면에 세우던 모형 마법사(0은 파랑, 1은 빨강). 지금은 항상 꺼 둔다.")]
    [SerializeField] Transform[] wizards;
    [SerializeField] RectTransform[] plates;
    [Tooltip("명패가 뜨는 높이. 스폰 지점에서 위로 잰다.")]
    [SerializeField] float plateHeight = 3.3f;
    [Tooltip("설정을 연달아 바꿀 때 마지막 변경 뒤 이만큼 기다렸다가 맵을 다시 만든다.")]
    [SerializeField] float regenerateDelay = 0.25f;

    MapGenerationSettings pending;
    float regenerateAt;
    // 들어올 때 배경 맵이 설정과 달라서 Reveal에서 새로 만들 맵. 그대로 쓰면 null이다.
    MapGenerationSettings revealMap;

    // 배경 맵을 이어받아 카메라를 로비 화면 자리로 옮기기 시작한다.
    public void Show(DuelSettings settings)
    {
        MapGenerationSettings current = backdrop.Current;
        pending = null;
        foreach (Transform wizard in wizards) wizard.gameObject.SetActive(false);
        backdrop.HoldPreview();
        MapGenerationSettings wanted = settings.ToMapSettings();
        revealMap = SameMap(current, wanted) ? null : wanted;
    }

    // 로비 화면 UI가 올라오기 시작할 때 부른다. 들어올 때 배경 맵이 설정과 달랐다면 맵을 다시 솟게 한다.
    public void Reveal()
    {
        if (revealMap == null) return;
        if (!backdrop.ShowPreview(revealMap)) PreviewFailed?.Invoke();
        revealMap = null;
    }

    // 로비 화면을 나갈 때 부른다. 기다리던 재생성을 버린다.
    public void Hide()
    {
        pending = null;
        revealMap = null;
    }

    // 전투 준비가 시작되면 부른다. 같은 자리에 전투 맵이 서므로 기다리던 미리보기 재생성을 버린다.
    public void StopPreview()
    {
        pending = null;
        revealMap = null;
    }

    // 바뀐 설정으로 미리보기를 다시 만든다. 슬라이더를 끄는 동안 매번 만들지 않도록 잠깐 모았다가 한 번만 만든다.
    public void Preview(DuelSettings settings)
    {
        pending = settings.ToMapSettings();
        if (SameMap(backdrop.Current, pending))
        {
            pending = null;
            return;
        }
        regenerateAt = Time.unscaledTime + regenerateDelay;
    }

    static bool SameMap(MapGenerationSettings a, MapGenerationSettings b) =>
        a.Seed == b.Seed && a.Size == b.Size && a.Shape == b.Shape && a.ObstacleDensity == b.ObstacleDensity &&
        a.BushDensity == b.BushDensity && a.Symmetry == b.Symmetry && a.NoiseStrength == b.NoiseStrength && a.NoiseScale == b.NoiseScale;

    void OnDisable()
    {
        pending = null;
    }

    void Update()
    {
        if (pending == null || Time.unscaledTime < regenerateAt) return;
        MapGenerationSettings settings = pending;
        pending = null;
        if (!backdrop.ShowPreview(settings)) PreviewFailed?.Invoke();
    }

    void LateUpdate()
    {
        Transform[] spawns = backdrop.SpawnPoints;
        if (spawns == null) return;
        for (int slot = 0; slot < plates.Length; slot++)
        {
            // 맵을 다시 만드는 프레임에는 이전 스폰 지점이 이미 사라졌을 수 있다.
            if (spawns[slot] == null) continue;
            // 스폰 블록이 물결을 타고 올라오는 동안 명패도 함께 올라온다.
            Vector3 position = spawns[slot].position;
            // Overlay 캔버스에서는 화면 픽셀 좌표가 곧 위치다.
            Vector3 screen = viewCamera.WorldToScreenPoint(position + Vector3.up * plateHeight);
            plates[slot].position = new Vector3(screen.x, screen.y, 0f);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

// 체력바 프레임 아래 금테를 따라 남은 공격 쿨타임만큼 빛 선을 그린다.
// 쏜 직후 가득 찼다가 오른쪽 끝부터 짧아지고, 선 끝의 빛(tip)이 그 끝을 따라가며 광원처럼 은은하게 번진다.
public sealed class PlayerAttackCooldownBar : MonoBehaviour
{
    [SerializeField] private PlayerAttack playerAttack;
    [Tooltip("쿨타임 중에만 켜는 선과 빛 전체.")]
    [SerializeField] private GameObject visual;
    [Tooltip("남은 쿨타임만큼 왼쪽부터 채우는 선 이미지(번지는 빛, 심지).")]
    [SerializeField] private Image[] fills;
    [Tooltip("선의 오른쪽 끝을 따라가는 빛. 가로 앵커를 남은 비율에 맞춘다.")]
    [SerializeField] private RectTransform tip;

    private void Awake()
    {
        if (playerAttack == null)
            playerAttack = GetComponentInParent<PlayerAttack>();

        foreach (Image fill in fills)
        {
            if (fill == null) continue;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        }

        Show(false, 0f);
    }

    private void LateUpdate()
    {
        if (playerAttack == null)
            return;

        bool coolingDown = playerAttack.IsOnCooldown;
        Show(coolingDown, coolingDown ? playerAttack.CooldownRemainingFraction : 0f);
    }

    // 쿨타임 중이면 remaining(1은 막 쏜 때, 0은 다시 쏠 수 있을 때)만큼 선을 채운다.
    public void Show(bool coolingDown, float remaining)
    {
        if (visual != null && visual.activeSelf != coolingDown)
            visual.SetActive(coolingDown);
        if (!coolingDown)
            return;

        remaining = Mathf.Clamp01(remaining);
        foreach (Image fill in fills)
        {
            if (fill != null)
                fill.fillAmount = remaining;
        }

        if (tip != null)
            tip.anchorMin = tip.anchorMax = new Vector2(remaining, 0.5f);
    }
}

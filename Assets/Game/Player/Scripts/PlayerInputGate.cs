using UnityEngine;

// 전투 중 메뉴처럼 화면을 덮는 창이 떠 있는 동안 내 캐릭터의 키보드·마우스 입력을 막는다.
// 이동·조준·공격·줍기·무기 교체·점멸이 각자 입력을 읽으므로 모두 여기를 본다. 봇과 상대 캐릭터는 입력 컴포넌트가 꺼져 있어 영향이 없다.
// 막는 동안 모으던 차징은 취소하고, 이미 시작한 공격은 그대로 끝낸다.
public static class PlayerInputGate
{
    public static bool Blocked { get; set; }

    // 도메인을 다시 불러오지 않고 플레이를 시작해도 막힌 채로 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => Blocked = false;
}

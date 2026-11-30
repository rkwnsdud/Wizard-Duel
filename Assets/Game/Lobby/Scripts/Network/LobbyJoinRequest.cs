using System;
using Unity.Netcode;

[Serializable]
public struct LobbyJoinRequest : INetworkSerializable
{
    // 3: 스냅샷에 방 단계를 넣고 전투 시작·맵 준비 메시지를 추가했다.
    // 4: 전투 플레이어에 공격 요청·승인 RPC와 서버 체력을 추가했다.
    // 5: 장애물을 구조물 단위로 배치하고 스폰 안전 구역을 넓혀 같은 시드의 맵이 달라졌다.
    // 6: 스냅샷에 판 번호와 승자, 결과 단계를 넣어 전투가 끝나면 로비로 돌아간다.
    // 7: 맵 설정에 부시 밀도를 넣고 벽·엄폐물 다음에 부시 덩어리를 여러 모양으로 배치해 같은 시드의 맵이 달라졌다.
    // 8: 전투 플레이어의 이동 동기화를 NetworkTransform에서 DuelMoveSync의 RPC로 바꿨다.
    // 9: 공격 RPC에 공격 번호·무기 id를 싣고, 로비 거절 사유를 enum 코드로 보낸다.
    // 10: Random map layouts now include seed-derived destructible walls.
    // 11: Destructible walls exclude all void-adjacent arena boundary cells.
    // 12: 맵 설정에 텔레포트 타일 쌍 수를 넣고 맵에 타일을 두며, 텔레포트 요청·상태 메시지를 추가했다.
    // 13: 전투 플레이어 상태이상에 동기화되는 스턴 상태를 추가했다.
    // 14: 점멸 승인·순간이동 RPC, 이동 구간 번호와 명중 보고 시각을 추가했다.
    public const int CurrentVersion = 14;

    public int Version;
    public bool CreateRoom;
    public string Code;
    public NetworkMapSettings Settings;

    public LobbyJoinRequest(bool createRoom, string code, DuelSettings settings)
    {
        Version = CurrentVersion;
        CreateRoom = createRoom;
        Code = code ?? string.Empty;
        Settings = settings == null ? default : new NetworkMapSettings(settings.Map);
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        if (serializer.IsWriter && Code == null) Code = string.Empty;
        serializer.SerializeValue(ref Version);
        serializer.SerializeValue(ref CreateRoom);
        serializer.SerializeValue(ref Code);
        serializer.SerializeValue(ref Settings);
    }
}

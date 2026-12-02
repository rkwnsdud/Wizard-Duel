# Weapon spawn notification

Main's `WeaponSpawnClient` (the client half of `ArenaWeaponSpawner`) presents one
notice when a new server-confirmed drop ID is first materialized on a client
(`ReconcileVisuals`). It uses the existing reliable, validated snapshots; no client
timer, prediction, or additional network message is involved. Pickup/swap
snapshots reuse existing IDs, so they do not repeat the notice. The AI duel's
local host uses the same client path. Dedicated servers are not clients, so they
never create this presentation. Only actual successful spawns produce a notice;
a full/blocked map does not.

`Assets/Game/UI/Scripts/WeaponSpawnNotification.cs` creates one reusable local overlay:

- Top centre, 440 x 58 at reference resolution 1920 x 1080, 38-unit top margin.
- DoHyeon font, dark translucent background, restrained gold border.
- Fixed text: **마법 무기가 등장했습니다!** No weapon or location details. 위치와 종류는 아래 화면 밖 표시기가 알려 준다.
- 0.12-second fade-in, 2-second hold, 0.45-second smooth fade-out (unscaled time).
- No raycast/input blocking, no event system or additional audio listener.
- The same 2D chime at every spawn (`SfxId.WeaponSpawnChime`). A new notice
  restarts the chime instead of stacking it.
- Round end, disconnect and destruction hide the notice and stop its audio.

The font is serialized on `Assets/Game/Battle/WeaponSpawnCatalog.asset`
(`notificationFont`, `DoHyeon-Regular SDF`). The chime clip and its volume (0.25)
are entry `WeaponSpawnChime` in `Assets/Audio/Resources/SfxLibrary.asset`, edited in
**Tools > Wizard Duel > 효과음 패널**. Timing and layout are in the notification
component. Neither the scene nor the combat/spawn schedule needs additional setup.

## 화면 밖 무기 표시기

땅에 남은 무기가 화면 밖에 있으면 그 방향의 화면 가장자리에 무기 아이콘이 든 말풍선이 뜬다. 풍선 꼬리가 무기 쪽을 가리키고, 무기를 줍거나 라운드가 끝나면 사라진다. 화면 안으로 들어오면 숨는다.

- `Assets/Game/UI/Scripts/WeaponOffscreenIndicator.cs`: 무기마다 풍선을 하나씩 관리하는 오버레이 캔버스(정렬 순서 109, 입력 차단 없음). `WeaponSpawnClient.ReconcileVisuals`가 새 드롭을 만들 때 `Track`, 사라질 때 `Untrack`, 라운드 정리 때 `Clear`를 부른다.
- `Assets/Game/UI/Scripts/OffscreenMarker.cs`: 화면 좌표에서 가장자리 위치와 방향을 구하는 순수 계산. 좌우·위는 60, 아래는 하단 HUD를 피해 150(기준 해상도 1920×1080 단위)만큼 들인다.
- 아이콘은 `WeaponDefinition.icon`이다. 풍선 모양은 코드로 그리므로 따로 이미지 파일이 없다.
- 서버 스냅샷으로 이미 알고 있는 위치만 쓰므로 새 네트워크 메시지나 프로토콜 버전 변경은 없다.
- 테스트: `Assets/Tests/Editor/Battle/OffscreenMarkerTests.cs`

## Sound provenance and regeneration

`Assets/Audio/Clips/Notifications/WeaponSpawnChime.wav` is original additive synthesis:
soft sine resonances with a fifth and octave, gradual attack and a short echo
tail. No external samples or recordings were used. The sound and generator are
licensed under **0BSD**, allowing commercial use, modification and redistribution
without attribution. Full terms: `Assets/Audio/Clips/Notifications/LICENSE.txt`.

Format: mono 48 kHz, 16-bit PCM, 1.8 seconds; first and last samples are zero.
The generator writes a peak of 0.35. When the sound effects were gathered into the
library, the file's level was matched to the other effects (gain only), so the
committed file now peaks at about 0.58 (RMS about 0.114). Unity import
normalization is disabled.

Regenerate from the repository root with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Docs/WeaponSpawnNotification/GenerateChime.ps1
```

A regenerated file is quieter than the committed one; adjust its level or the
library volume afterwards.

For interactive review, listen alongside combat audio and check the top-centre
banner at the intended resolution.

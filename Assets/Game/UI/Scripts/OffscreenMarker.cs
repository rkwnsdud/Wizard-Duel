using UnityEngine;

// 화면 밖 대상을 화면 가장자리의 어느 점에 어느 방향으로 표시할지 정하는 계산. 화면 좌표(픽셀, 왼쪽 아래가 원점)만 쓴다.
public static class OffscreenMarker
{
    // 월드 위치의 화면 좌표(픽셀). 직교 카메라는 평행 투영이라 카메라 뒤쪽 평면 너머(z < 0)여도 x·y가 그대로 맞다.
    // 원근 카메라에서만 뒤쪽에 있는 대상의 방향이 뒤집혀 나오므로 화면 중심을 기준으로 되돌린다.
    public static Vector2 ScreenPoint(Camera cam, Vector3 world, Vector2 screenSize)
    {
        Vector3 screen = cam.WorldToScreenPoint(world);
        Vector2 point = screen;
        if (!cam.orthographic && screen.z < 0f) point = screenSize - point;
        return point;
    }

    // target이 안쪽 사각형(가장자리에서 side, 아래에서 bottom만큼 들여 둔 영역) 밖이면 true.
    // position은 화면 중심에서 target 쪽으로 쏜 선이 그 사각형과 만나는 점, angleDegrees는 그 방향(오른쪽이 0도, 위쪽이 90도)이다.
    public static bool TryPlaceOnEdge(Vector2 target, Vector2 screenSize, float side, float bottom,
        out Vector2 position, out float angleDegrees)
    {
        position = target;
        angleDegrees = 0f;
        float xMin = side, xMax = screenSize.x - side;
        float yMin = bottom, yMax = screenSize.y - side;
        if (xMax <= xMin || yMax <= yMin) return false;
        if (target.x >= xMin && target.x <= xMax && target.y >= yMin && target.y <= yMax) return false;

        Vector2 center = screenSize * 0.5f;
        Vector2 direction = target - center;
        if (direction.sqrMagnitude < 1e-6f) return false;
        float tx = direction.x > 0f ? (xMax - center.x) / direction.x
            : direction.x < 0f ? (xMin - center.x) / direction.x : float.PositiveInfinity;
        float ty = direction.y > 0f ? (yMax - center.y) / direction.y
            : direction.y < 0f ? (yMin - center.y) / direction.y : float.PositiveInfinity;
        float t = Mathf.Min(tx, ty);
        position = center + direction * t;
        angleDegrees = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        return true;
    }
}

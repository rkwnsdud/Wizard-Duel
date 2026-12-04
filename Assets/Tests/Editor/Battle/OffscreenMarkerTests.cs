#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

// 화면 밖 무기 표시기가 놓일 가장자리 위치와 방향 계산을 확인하는 EditMode 테스트.
public class OffscreenMarkerTests
{
    static readonly Vector2 Screen = new Vector2(1920f, 1080f);
    const float Side = 60f;
    const float Bottom = 150f;

    [Test]
    public void InsideTheSafeRectangle_ShowsNothing()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(960f, 540f), Screen, Side, Bottom, out _, out _), Is.False);
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(70f, 160f), Screen, Side, Bottom, out _, out _), Is.False);
    }

    [Test]
    public void Right_PlacesOnTheRightEdgeAndPointsRight()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(3000f, 540f), Screen, Side, Bottom, out Vector2 p, out float angle), Is.True);
        Assert.That(p.x, Is.EqualTo(Screen.x - Side).Within(0.01f));
        Assert.That(p.y, Is.EqualTo(540f).Within(0.01f));
        Assert.That(angle, Is.EqualTo(0f).Within(0.01f));
    }

    [Test]
    public void Up_PlacesOnTheTopEdgeAndPointsUp()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(960f, 2000f), Screen, Side, Bottom, out Vector2 p, out float angle), Is.True);
        Assert.That(p.x, Is.EqualTo(960f).Within(0.01f));
        Assert.That(p.y, Is.EqualTo(Screen.y - Side).Within(0.01f));
        Assert.That(angle, Is.EqualTo(90f).Within(0.01f));
    }

    [Test]
    public void Down_StopsAboveTheBottomHud()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(960f, -900f), Screen, Side, Bottom, out Vector2 p, out float angle), Is.True);
        Assert.That(p.y, Is.EqualTo(Bottom).Within(0.01f));
        Assert.That(angle, Is.EqualTo(-90f).Within(0.01f));
    }

    [Test]
    public void Left_PlacesOnTheLeftEdgeAndPointsLeft()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(-500f, 540f), Screen, Side, Bottom, out Vector2 p, out float angle), Is.True);
        Assert.That(p.x, Is.EqualTo(Side).Within(0.01f));
        Assert.That(Mathf.Abs(angle), Is.EqualTo(180f).Within(0.01f));
    }

    [Test]
    public void Corner_StaysInsideTheSafeRectangle()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(5000f, 5000f), Screen, Side, Bottom, out Vector2 p, out float angle), Is.True);
        Assert.That(p.x, Is.InRange(Side - 0.01f, Screen.x - Side + 0.01f));
        Assert.That(p.y, Is.InRange(Bottom - 0.01f, Screen.y - Side + 0.01f));
        Assert.That(angle, Is.InRange(0f, 90f));
    }

    [Test]
    public void TheMarkerLiesOnTheLineToTheTarget()
    {
        var target = new Vector2(2600f, 1500f);
        Assert.That(OffscreenMarker.TryPlaceOnEdge(target, Screen, Side, Bottom, out Vector2 p, out _), Is.True);
        Vector2 center = Screen * 0.5f;
        Vector2 toTarget = (target - center).normalized;
        Vector2 toMarker = (p - center).normalized;
        Assert.That(Vector2.Dot(toTarget, toMarker), Is.EqualTo(1f).Within(0.0001f));
    }

    // 전투 카메라처럼 위·뒤에서 내려다보는 직교 카메라. 카메라 쪽으로 멀리 떨어진 대상은 깊이가 음수여도 방향이 맞아야 한다.
    [Test]
    public void OrthographicCamera_KeepsDirectionForTargetsBehindTheCameraPlane()
    {
        var go = new GameObject("Offscreen Test Camera");
        var texture = new RenderTexture(1920, 1080, 16);
        try
        {
            Camera cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 9f;
            cam.targetTexture = texture;
            go.transform.SetPositionAndRotation(new Vector3(0f, 10f, -8f), Quaternion.Euler(48f, 0f, 0f));

            Vector3 near = new Vector3(0f, 0f, -4f);
            Vector3 far = new Vector3(0f, 0f, -30f);
            Assert.That(cam.WorldToScreenPoint(far).z, Is.LessThan(0f), "target is behind the camera plane");

            Vector2 size = new Vector2(1920f, 1080f);
            Vector2 center = size * 0.5f;
            Vector2 nearPoint = OffscreenMarker.ScreenPoint(cam, near, size);
            Vector2 farPoint = OffscreenMarker.ScreenPoint(cam, far, size);
            // 카메라 쪽(월드 -Z)은 화면 아래다. 뒤집히면 위로 나온다.
            Assert.That(nearPoint.y, Is.LessThan(center.y));
            Assert.That(farPoint.y, Is.LessThan(nearPoint.y));
            Assert.That(OffscreenMarker.TryPlaceOnEdge(farPoint, size, Side, Bottom, out _, out float angle), Is.True);
            Assert.That(angle, Is.InRange(-135f, -45f));
        }
        finally
        {
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void ScreenTooSmallForTheMargins_ShowsNothing()
    {
        Assert.That(OffscreenMarker.TryPlaceOnEdge(new Vector2(900f, 900f), new Vector2(100f, 100f), Side, Bottom, out _, out _), Is.False);
    }
}
#endif

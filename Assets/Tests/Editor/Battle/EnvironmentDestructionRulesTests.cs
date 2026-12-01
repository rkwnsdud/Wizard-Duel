#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

// 전용 서버는 판을 준비한 뒤 맵 오브젝트를 지운다. 그래도 지형 파괴 보고를 판정할 수 있도록
// DuelMatch가 레이아웃만으로 부시 태우기와 파괴 가능한 벽 부수기를 받는지 본다.
public class EnvironmentDestructionRulesTests
{
    // MapRendererCombineTests와 같은 맵. 부시와 파괴 가능한 벽이 모두 있다.
    static readonly MapGenerationSettings Settings = new MapGenerationSettings
    {
        Seed = 7301, Size = new Vector2Int(25, 25), Shape = MapShape.Rectangle
    };

    static DuelMatch Match(out MapLayout layout)
    {
        layout = MapLayoutGenerator.Generate(Settings);
        return new DuelMatch("test", new Pose[0], new Vector3[0], layout, Matrix4x4.identity);
    }

    static Vector2Int Find(MapLayout layout, System.Func<int, int, bool> predicate)
    {
        for (int y = 0; y < layout.Height; y++)
            for (int x = 0; x < layout.Width; x++)
                if (predicate(x, y)) return new Vector2Int(x, y);
        Assert.Fail("The test map has no such cell.");
        return default;
    }

    [Test]
    public void BurningABushCell_IsAcceptedOnceWithoutAMapObject()
    {
        DuelMatch match = Match(out MapLayout layout);
        Vector2Int bush = Find(layout, (x, y) => layout[x, y] == MapCell.Bush);

        Assert.That(match.TryDestroyEnvironment(bush.x, bush.y, true), Is.True);
        Assert.That(match.TryDestroyEnvironment(bush.x, bush.y, true), Is.False, "A burnt bush cannot burn again.");
    }

    [Test]
    public void BreakingADestructibleWallCell_IsAcceptedOnce()
    {
        DuelMatch match = Match(out MapLayout layout);
        Vector2Int wall = Find(layout, (x, y) => layout[x, y] == MapCell.Wall && layout.IsDestructibleWall(x, y));

        Assert.That(match.TryDestroyEnvironment(wall.x, wall.y, true), Is.False, "Fire does not break walls.");
        Assert.That(match.TryDestroyEnvironment(wall.x, wall.y, false), Is.True);
        Assert.That(match.TryDestroyEnvironment(wall.x, wall.y, false), Is.False, "A broken wall cannot break again.");
    }

    [Test]
    public void OtherCells_AreNeverDestroyed()
    {
        DuelMatch match = Match(out MapLayout layout);
        Vector2Int bush = Find(layout, (x, y) => layout[x, y] == MapCell.Bush);
        Vector2Int floor = Find(layout, (x, y) => layout[x, y] == MapCell.Floor);
        Vector2Int wall = Find(layout, (x, y) => layout[x, y] == MapCell.Wall && !layout.IsDestructibleWall(x, y));

        Assert.That(match.TryDestroyEnvironment(bush.x, bush.y, false), Is.False, "Only fire removes bushes.");
        Assert.That(match.TryDestroyEnvironment(floor.x, floor.y, true), Is.False);
        Assert.That(match.TryDestroyEnvironment(floor.x, floor.y, false), Is.False);
        Assert.That(match.TryDestroyEnvironment(wall.x, wall.y, false), Is.False, "Plain walls stay standing.");
        Assert.That(match.TryDestroyEnvironment(-1, 0, true), Is.False);
        Assert.That(match.TryDestroyEnvironment(layout.Width, layout.Height, false), Is.False);
    }

    [Test]
    public void EachMatchKeepsItsOwnDestroyedCells()
    {
        DuelMatch first = Match(out MapLayout layout);
        DuelMatch second = Match(out _);
        Vector2Int bush = Find(layout, (x, y) => layout[x, y] == MapCell.Bush);

        Assert.That(first.TryDestroyEnvironment(bush.x, bush.y, true), Is.True);
        Assert.That(second.TryDestroyEnvironment(bush.x, bush.y, true), Is.True, "Another room's map is untouched.");
    }
}
#endif

#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// 전투 메뉴가 열려 있는 동안만 내 캐릭터 입력을 막고, Esc는 설정 → 메뉴 → 닫기 순서로 한 단계씩 물러나며,
// 나가기는 한 번만 알리는지 본다. 그래픽·소리 패널은 이 테스트에서 열지 않는다.
public class BattleMenuTests
{
    GameObject root;
    BattleMenu menu;
    GameObject menuBox, optionsBox;

    [SetUp]
    public void Build()
    {
        PlayerInputGate.Blocked = false;
        root = new GameObject("Battle Menu Test");
        root.SetActive(false);
        menu = root.AddComponent<BattleMenu>();
        menuBox = new GameObject("Menu");
        menuBox.transform.SetParent(root.transform);
        optionsBox = new GameObject("Options");
        optionsBox.transform.SetParent(root.transform);
        var note = new GameObject("Note").AddComponent<TextMeshProUGUI>();
        note.transform.SetParent(root.transform);
        var button = new GameObject("Options Button").AddComponent<Button>();
        button.transform.SetParent(root.transform);

        var so = new SerializedObject(menu);
        so.FindProperty("menuBox").objectReferenceValue = menuBox;
        so.FindProperty("optionsBox").objectReferenceValue = optionsBox;
        so.FindProperty("leaveNote").objectReferenceValue = note;
        so.FindProperty("optionsButton").objectReferenceValue = button;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    [TearDown]
    public void Clean()
    {
        Object.DestroyImmediate(root);
        PlayerInputGate.Blocked = false;
    }

    [Test]
    public void Open_BlocksInput_AndCloseReleasesIt()
    {
        menu.Open("note");
        Assert.That(menu.IsOpen, Is.True);
        Assert.That(menuBox.activeSelf, Is.True);
        Assert.That(optionsBox.activeSelf, Is.False);
        Assert.That(PlayerInputGate.Blocked, Is.True);

        menu.Close();
        Assert.That(menu.IsOpen, Is.False);
        Assert.That(PlayerInputGate.Blocked, Is.False);
    }

    [Test]
    public void Back_ClosesOptionsFirst_ThenTheMenu()
    {
        menu.Open("note");
        menuBox.SetActive(false);
        optionsBox.SetActive(true);

        menu.Back();
        Assert.That(menu.IsOpen, Is.True, "Esc in the options must return to the menu, not leave it.");
        Assert.That(menuBox.activeSelf, Is.True);
        Assert.That(optionsBox.activeSelf, Is.False);
        Assert.That(PlayerInputGate.Blocked, Is.True);

        menu.Back();
        Assert.That(menu.IsOpen, Is.False);
        Assert.That(PlayerInputGate.Blocked, Is.False);
    }

    [Test]
    public void Leave_ClosesAndRequestsOnce()
    {
        int leaves = 0;
        menu.LeaveRequested += () => leaves++;
        menu.Open("note");

        menu.Leave();
        Assert.That(leaves, Is.EqualTo(1));
        Assert.That(menu.IsOpen, Is.False);
        Assert.That(PlayerInputGate.Blocked, Is.False);
    }
}
#endif

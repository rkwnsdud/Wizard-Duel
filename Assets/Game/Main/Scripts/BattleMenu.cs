using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 전투 중 Esc로 여는 메뉴. 계속하기, 설정(그래픽·소리), 나가기를 고른다.
// 온라인 전투는 멈추지 않고, AI 대전도 그대로 흐른다. 대신 메뉴가 떠 있는 동안 내 캐릭터 입력을 막는다(PlayerInputGate).
// Esc를 읽고 나가기를 실제로 처리하는 것은 MainFlow다. 이 메뉴는 Esc를 직접 읽지 않아서 한 번 누른 Esc가 두 번 처리되지 않는다.
public class BattleMenu : MonoBehaviour
{
    public event Action LeaveRequested;

    [Tooltip("계속하기·설정·나가기 버튼이 있는 창.")]
    [SerializeField] GameObject menuBox;
    [Tooltip("시작 화면 설정 모달과 같은 모양의 설정 창.")]
    [SerializeField] GameObject optionsBox;
    [SerializeField] GraphicsOptionsPanel graphicsOptions;
    [SerializeField] AudioOptionsPanel audioOptions;
    [Tooltip("나가면 어떻게 되는지 알려 주는 글. 온라인과 AI 대전에서 다르다.")]
    [SerializeField] TMP_Text leaveNote;
    [Tooltip("설정 창에서 돌아오면 이 버튼을 골라 둔다.")]
    [SerializeField] Button optionsButton;

    public bool IsOpen => gameObject.activeSelf;

    // 메뉴를 띄우고 내 캐릭터 입력을 막는다.
    public void Open(string leaveNotice)
    {
        gameObject.SetActive(true);
        menuBox.SetActive(true);
        optionsBox.SetActive(false);
        leaveNote.text = leaveNotice;
        PlayerInputGate.Blocked = true;
        Select(null);
    }

    // "계속하기" 버튼이 부른다. 전투가 끝나 메뉴를 걷을 때도 MainFlow가 부른다.
    public void Close()
    {
        PlayerInputGate.Blocked = false;
        if (!gameObject.activeSelf) return;
        optionsBox.SetActive(false);
        gameObject.SetActive(false);
        Select(null);
    }

    // Esc를 눌렀다. 설정 창이면 메뉴로 한 단계 물러나고, 메뉴면 닫는다.
    public void Back()
    {
        if (optionsBox.activeSelf) CloseOptions();
        else Close();
    }

    // "설정" 버튼이 부른다.
    public void OpenOptions()
    {
        menuBox.SetActive(false);
        optionsBox.SetActive(true);
        graphicsOptions.Open();
        audioOptions.Open();
    }

    // 설정 창의 닫기 버튼과 바깥 어두운 부분이 부른다. 메뉴로 돌아간다.
    public void CloseOptions()
    {
        optionsBox.SetActive(false);
        menuBox.SetActive(true);
        Select(optionsButton);
    }

    // "나가기" 버튼이 부른다. 메뉴 자체가 한 번 더 묻는 단계라서 따로 확인 창을 띄우지 않는다.
    public void Leave()
    {
        Close();
        LeaveRequested?.Invoke();
    }

    void OnDisable() => PlayerInputGate.Blocked = false;

    static void Select(Button button)
    {
        EventSystem events = EventSystem.current;
        if (events != null) events.SetSelectedGameObject(button != null ? button.gameObject : null);
    }
}

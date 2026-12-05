using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 시작 화면 "설정" 모달의 소리 항목. 배경음악과 효과음 크기를 0~100으로 고르고, 바꾸면 바로 적용한다.
// 값은 AudioVolume이 저장하고, 배경음악(MainFlow)과 효과음(Sfx)이 거기서 읽는다.
public class AudioOptionsPanel : MonoBehaviour
{
    const float Steps = 100f;

    [Tooltip("0~100 정수 슬라이더.")]
    [SerializeField] Slider music;
    [SerializeField] TMP_Text musicValue;
    [Tooltip("0~100 정수 슬라이더.")]
    [SerializeField] Slider effects;
    [SerializeField] TMP_Text effectsValue;

    bool ready;

    // 모달을 열 때 저장된 값을 보여 준다. 모달을 켠 뒤에 부른다.
    public void Open()
    {
        Setup();
        music.SetValueWithoutNotify(ToSlider(AudioVolume.Music));
        effects.SetValueWithoutNotify(ToSlider(AudioVolume.Effects));
        ShowValues();
    }

    // 처음 열 때 한 번 슬라이더를 구독한다. 이 모달은 꺼진 채로 시작해서 Awake에 두지 않는다.
    void Setup()
    {
        if (ready) return;
        ready = true;
        music.onValueChanged.AddListener(value =>
        {
            AudioVolume.SetMusic(value / Steps);
            ShowValues();
        });
        effects.onValueChanged.AddListener(value =>
        {
            AudioVolume.SetEffects(value / Steps);
            ShowValues();
        });
    }

    void ShowValues()
    {
        musicValue.text = Mathf.RoundToInt(music.value).ToString();
        effectsValue.text = Mathf.RoundToInt(effects.value).ToString();
    }

    static float ToSlider(float volume) => Mathf.Round(volume * Steps);
}

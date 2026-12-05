using System;
using UnityEngine;

// 설정 화면의 배경음악·효과음 크기(0~1). 바꾸면 PlayerPrefs에 저장해 다음에 켤 때도 그대로 쓴다.
// 효과음은 SfxLibrary 표의 크기에, 배경음악은 원래 크기(1)에 이 값을 곱한다. 기본값 1은 이 설정을 넣기 전 소리 크기와 같다.
public static class AudioVolume
{
    public const float Default = 1f;
    const string MusicKey = "Audio.Music";
    const string EffectsKey = "Audio.Effects";

    // 배경음악 크기가 바뀌었다. 재생 중인 배경음악에 바로 반영한다.
    public static event Action MusicChanged;

    static float? music, effects;

    public static float Music => music ??= Clamp(PlayerPrefs.GetFloat(MusicKey, Default));
    public static float Effects => effects ??= Clamp(PlayerPrefs.GetFloat(EffectsKey, Default));

    public static void SetMusic(float value)
    {
        music = Clamp(value);
        PlayerPrefs.SetFloat(MusicKey, music.Value);
        PlayerPrefs.Save();
        MusicChanged?.Invoke();
    }

    public static void SetEffects(float value)
    {
        effects = Clamp(value);
        PlayerPrefs.SetFloat(EffectsKey, effects.Value);
        PlayerPrefs.Save();
        Sfx.ApplyVolume();
    }

    // 손으로 고쳤거나 깨진 값(NaN 포함)은 0~1 안으로 돌린다.
    public static float Clamp(float value) => float.IsNaN(value) ? Default : Mathf.Clamp01(value);

    // 도메인을 다시 불러오지 않고 플레이를 시작해도 저장된 값을 다시 읽는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        music = effects = null;
        MusicChanged = null;
    }
}

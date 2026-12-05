#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

// 설정의 배경음악·효과음 크기가 0~1 안으로 저장되고 알림이 가는지 본다. 테스트 전 저장값은 끝나면 되돌린다.
public class AudioVolumeTests
{
    float music, effects;

    [SetUp]
    public void Remember()
    {
        music = AudioVolume.Music;
        effects = AudioVolume.Effects;
    }

    [TearDown]
    public void Restore()
    {
        AudioVolume.SetMusic(music);
        AudioVolume.SetEffects(effects);
    }

    [Test]
    public void Clamp_KeepsValuesBetweenZeroAndOne()
    {
        Assert.That(AudioVolume.Clamp(-0.5f), Is.EqualTo(0f));
        Assert.That(AudioVolume.Clamp(1.5f), Is.EqualTo(1f));
        Assert.That(AudioVolume.Clamp(0.3f), Is.EqualTo(0.3f));
        Assert.That(AudioVolume.Clamp(float.NaN), Is.EqualTo(AudioVolume.Default));
    }

    [Test]
    public void Set_SavesClampedValueAndNotifiesMusic()
    {
        int notified = 0;
        void Count() => notified++;
        AudioVolume.MusicChanged += Count;
        try
        {
            AudioVolume.SetMusic(0.25f);
            AudioVolume.SetEffects(2f);
        }
        finally
        {
            AudioVolume.MusicChanged -= Count;
        }
        Assert.That(AudioVolume.Music, Is.EqualTo(0.25f));
        Assert.That(PlayerPrefs.GetFloat("Audio.Music"), Is.EqualTo(0.25f));
        Assert.That(AudioVolume.Effects, Is.EqualTo(1f));
        Assert.That(notified, Is.EqualTo(1));
    }
}
#endif

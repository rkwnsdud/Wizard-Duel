"""파괴 가능한 벽이 부서지는 소리(WallBreak.wav)를 만든다.

외부 음원 없이 시드를 고정한 노이즈와 사인파만으로 합성하므로 몇 번을 돌려도 같은 파일이 나온다.
표준 라이브러리만 쓴다.

    python Docs/WallBreakAudio/generate_wall_break.py

구성
- 금 가는 소리: 아주 짧고 날카로운 고음 노이즈 두 번
- 쿵: 90Hz에서 45Hz로 떨어지는 낮은 사인
- 무너지는 울림: 낮게 거른 노이즈가 0.6초쯤 이어지다 가라앉음
- 돌 부스러기: 크기와 음 높이가 다른 짧은 "탁" 소리가 처음엔 촘촘하게, 갈수록 드문드문 떨어짐
"""
import math
import os
import random
import struct
import wave

RATE = 48000
LENGTH = 1.15
SEED = 20261201
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Audio", "Clips", "Environment", "WallBreak.wav")

rng = random.Random(SEED)
n = int(RATE * LENGTH)
out = [0.0] * n


def add(start, samples):
    i0 = int(start * RATE)
    for k, s in enumerate(samples):
        if 0 <= i0 + k < n:
            out[i0 + k] += s


def lowpass(samples, cutoff):
    a = 1.0 - math.exp(-2.0 * math.pi * cutoff / RATE)
    y, result = 0.0, []
    for x in samples:
        y += a * (x - y)
        result.append(y)
    return result


def highpass(samples, cutoff):
    low = lowpass(samples, cutoff)
    return [x - l for x, l in zip(samples, low)]


def bandpass(samples, freq, q):
    # RBJ 바이쿼드 밴드패스(피크 이득 0dB)
    w = 2.0 * math.pi * freq / RATE
    alpha = math.sin(w) / (2.0 * q)
    b0, b2 = alpha, -alpha
    a0, a1, a2 = 1.0 + alpha, -2.0 * math.cos(w), 1.0 - alpha
    x1 = x2 = y1 = y2 = 0.0
    result = []
    for x in samples:
        y = (b0 * x + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1, y2, y1 = x1, x, y1, y
        result.append(y)
    return result


def noise(seconds):
    return [rng.uniform(-1.0, 1.0) for _ in range(int(seconds * RATE))]


def envelope(samples, attack, decay):
    result = []
    for k, s in enumerate(samples):
        t = k / RATE
        gain = t / attack if t < attack else math.exp(-(t - attack) / decay)
        result.append(s * gain)
    return result


# 금 가는 소리: 날카로운 딱 두 번
for start, gain in ((0.0, 0.9), (0.018, 0.6)):
    add(start, [s * gain for s in envelope(highpass(noise(0.03), 2500), 0.0008, 0.006)])

# 쿵
thump = []
phase = 0.0
for k in range(int(0.45 * RATE)):
    t = k / RATE
    freq = 45 + 45 * math.exp(-t / 0.08)
    phase += 2 * math.pi * freq / RATE
    thump.append(math.sin(phase))
add(0.004, [s * 0.85 for s in envelope(thump, 0.003, 0.13)])

# 무너지는 울림: 두 번 거른 낮은 노이즈
rumble = lowpass(lowpass(noise(0.95), 380), 380)
add(0.0, [s * 3.2 for s in envelope(rumble, 0.012, 0.28)])

# 중간 대역 부서짐(돌이 쪼개지는 질감)
crunch = bandpass(noise(0.5), 900, 0.8)
add(0.006, [s * 0.9 for s in envelope(crunch, 0.004, 0.09)])

# 돌 부스러기: 시간이 지날수록 드문드문, 작게
t = 0.04
while t < 0.95:
    progress = t / 0.95
    gain = (0.55 - 0.42 * progress) * rng.uniform(0.5, 1.0)
    freq = rng.uniform(1300, 4200)
    tick = bandpass(noise(0.05), freq, rng.uniform(3, 7))
    add(t, [s * gain * 2.2 for s in envelope(tick, 0.0006, rng.uniform(0.008, 0.02))])
    # 가끔 큰 돌이 떨어지는 낮은 "툭"
    if rng.random() < 0.22:
        knock = bandpass(noise(0.08), rng.uniform(250, 500), 4)
        add(t + 0.003, [s * gain * 2.5 for s in envelope(knock, 0.001, 0.025)])
    t += rng.uniform(0.012, 0.035) + progress * rng.uniform(0.03, 0.09)

# 끝 50ms 페이드, -1dBFS 정규화
fade = int(0.05 * RATE)
for k in range(fade):
    out[n - fade + k] *= 1 - k / fade
peak = max(abs(s) for s in out)
scale = 10 ** (-1 / 20) / peak

os.makedirs(os.path.dirname(OUT), exist_ok=True)
with wave.open(OUT, "wb") as f:
    f.setnchannels(1)
    f.setsampwidth(2)
    f.setframerate(RATE)
    f.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s * scale)) * 32767)) for s in out))
print(os.path.normpath(OUT))

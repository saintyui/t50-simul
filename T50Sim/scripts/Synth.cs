using System;

namespace T50Sim;

// 효과음 파형 합성 (-1..1). Godot에 의존하지 않는다.
public static class Synth
{
    public const int Rate = 22050;
    private const float Tau = 2 * MathF.PI;

    private static float[] Make(float seconds, Func<float, int, float> sample)
    {
        var data = new float[(int)(seconds * Rate)];
        for (int i = 0; i < data.Length; i++) data[i] = sample((float)i / Rate, i);
        return data;
    }

    // 저역 통과한 잡음. cutoff(t)가 낮을수록 둔탁하다
    private static float[] Noise(float seconds, Func<float, float> cutoff, int seed)
    {
        var random = new Random(seed);
        float low = 0;
        return Make(seconds, (t, _) =>
        {
            float a = 1 - MathF.Exp(-Tau * cutoff(t) / Rate);
            low += a * ((float)random.NextDouble() * 2 - 1 - low);
            return low;
        });
    }

    private static float[] Normalize(float[] data, float peak)
    {
        float max = 1e-6f;
        foreach (var v in data) max = MathF.Max(max, MathF.Abs(v));
        for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
        return data;
    }

    // 끝부분을 앞부분에 겹쳐 이어 붙여도 튀지 않게 만든다
    private static float[] Loop(float[] data, float overlap = 0.25f)
    {
        int n = (int)(overlap * Rate);
        var result = new float[data.Length - n];
        Array.Copy(data, result, result.Length);
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            result[i] = data[i] * MathF.Sqrt(k) + data[result.Length + i] * MathF.Sqrt(1 - k);
        }
        return result;
    }

    // 음 길이(2초) 안에 정수 번 진동하므로 반복해도 매끄럽다
    public static float[] Engine()
    {
        var rumble = Loop(Noise(2.25f, _ => 320, 1));
        Normalize(rumble, 0.55f);
        for (int i = 0; i < rumble.Length; i++)
        {
            float t = (float)i / Rate;
            rumble[i] += 0.16f * MathF.Sin(Tau * 92 * t) + 0.07f * MathF.Sin(Tau * 1460 * t) * (0.8f + 0.2f * MathF.Sin(Tau * 7 * t));
        }
        return Normalize(rumble, 0.8f);
    }

    public static float[] Afterburner()
    {
        var roar = Loop(Noise(2.25f, _ => 180, 2));
        for (int i = 0; i < roar.Length; i++) roar[i] *= 0.85f + 0.15f * MathF.Sin(Tau * 23 * i / Rate);
        return Normalize(roar, 0.9f);
    }

    public static float[] Wind() => Normalize(Loop(Noise(2.25f, _ => 1400, 3)), 0.7f);

    public static float[] Launch()
    {
        var data = Noise(1.4f, t => 3200 * MathF.Exp(-t * 1.6f) + 300, 4);
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / Rate;
            data[i] *= MathF.Min(1, t * 40) * MathF.Exp(-t * 2.2f);
        }
        return Normalize(data, 0.85f);
    }

    public static float[] Explosion()
    {
        var data = Noise(2.4f, t => 900 * MathF.Exp(-t * 2.5f) + 70, 5);
        Normalize(data, 1);
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / Rate;
            data[i] = (data[i] + 0.5f * MathF.Sin(Tau * (55 * t - 8 * t * t)) * MathF.Exp(-t * 3))
                * MathF.Min(1, t * 200) * MathF.Exp(-t * 1.7f) * MathF.Min(1, (2.4f - t) * 4);
        }
        return Normalize(data, 0.95f);
    }

    // 삑삑거리는 경고음: on초 울리고 period초마다 반복
    private static float[] Beep(float period, float on, float frequency, float peak) => Make(period, (t, _) =>
        t < on ? peak * MathF.Sin(Tau * frequency * t) * MathF.Min(1, t * 200) * MathF.Min(1, (on - t) * 200) : 0);

    public static float[] Seek() => Beep(0.25f, 0.07f, 900, 0.5f);       // 록온 시도
    public static float[] Locked() => Beep(0.1f, 0.075f, 1500, 0.5f);    // 록온 완료
    public static float[] Stall() => Make(0.6f, (t, _) =>
        0.45f * MathF.Sign(MathF.Sin(Tau * (t < 0.3f ? 520 : 390) * t)) * MathF.Min(1, MathF.Min(t, 0.6f - t) * 100));

    // 기총: 초당 50번 터지는 소리. 0.5초에 정수 번이라 반복해도 매끄럽다
    public static float[] Gun()
    {
        var data = Noise(0.5f, _ => 2200, 6);
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / Rate, phase = t * 50 % 1;
            data[i] = data[i] * MathF.Exp(-phase * 5) + 0.25f * MathF.Sin(Tau * 100 * t) * MathF.Exp(-phase * 3);
        }
        return Normalize(data, 0.8f);
    }

    // 미션 완료: 네 음 팡파르
    public static float[] Fanfare() => Make(1.6f, (t, _) =>
    {
        int note = Math.Min(3, (int)(t / 0.18f));
        float f = note switch { 0 => 523.25f, 1 => 659.25f, 2 => 783.99f, _ => 1046.5f };
        float since = t - note * 0.18f;
        return 0.35f * (MathF.Sin(Tau * f * t) + 0.3f * MathF.Sin(Tau * 2 * f * t))
            * MathF.Min(1, since * 150) * MathF.Exp(-since * (note < 3 ? 6 : 2.2f));
    });

    // 링 통과: 올라가는 두 음
    public static float[] Chime() => Make(0.55f, (t, _) =>
        0.5f * MathF.Sin(Tau * (t < 0.12f ? 880 : 1320) * t) * MathF.Min(1, t * 200) * MathF.Exp(-t * 5));
}

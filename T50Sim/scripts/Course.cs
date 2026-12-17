using System;
using System.Numerics;

namespace T50Sim;

// 링 코스 규칙: 순서대로 통과, 첫 링부터 시간 측정, 최고 기록
public sealed class Course
{
    public const float PassRadius = 62;
    public static readonly Vector3[] Rings =
    {
        new(0, 180, -2600), new(-600, 380, -4300), new(-2300, 560, -4200), new(-3300, 700, -2200),
        new(-3000, 620, 600), new(-1900, 480, 2800), new(-500, 320, 3400), new(0, 160, 2000),
    };

    public int Next;            // 다음에 통과할 링 (Rings.Length면 완주)
    public float Elapsed;
    public float? Best;

    // 미션: 점수 목표를 채우면 완료
    public const int Goal = 15000;
    public bool Complete;
    public float MissionTime, BannerTime;
    public int FinalScore;

    public bool Done => Next >= Rings.Length;
    public Vector3 Target => Rings[Math.Min(Next, Rings.Length - 1)];

    // 링이 코스를 따라 서도록 앞뒤 링을 잇는 방향
    public static Vector3 Direction(int i)
    {
        var d = Rings[(i + 1) % Rings.Length] - Rings[(i + Rings.Length - 1) % Rings.Length];
        return Vector3.Normalize(new Vector3(d.X, 0, d.Z));
    }

    // 링 1000, 공중 표적 2000, 지상 표적 1500, 완주 시 시간 보너스
    public int Score(int airKills, int groundKills) =>
        Next * 1000 + (Done ? Math.Max(0, (int)MathF.Round((300 - Elapsed) * 20)) : 0) + airKills * 2000 + groundKills * 1500;

    public void Track(int score, float dt)
    {
        BannerTime = MathF.Max(0, BannerTime - dt);
        if (Complete) return;
        MissionTime += dt;
        if (score < Goal) return;
        Complete = true; FinalScore = score; BannerTime = 8;
    }

    // 기록은 남기고 다시 시작
    public void Reset()
    {
        Next = 0; Elapsed = MissionTime = BannerTime = 0;
        Complete = false; FinalScore = 0;
    }

    public void Update(Vector3 position, float dt)
    {
        if (!Done && Vector3.Distance(position, Target) < PassRadius)
        {
            if (Next == 0) Elapsed = 0;
            Next++;
            if (Done) Best = Best is float b ? MathF.Min(b, Elapsed) : Elapsed;
        }
        if (Next > 0 && !Done) Elapsed += dt;
    }
}

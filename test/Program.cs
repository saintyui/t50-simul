// 화면 없이 이륙 → 선회 → 착륙을 자동으로 돌려 보는 시험.  실행: dotnet run
using System;
using System.Numerics;
using T50Sim;

var m = new FlightModel();
int fails = 0;
void Fly(float seconds, float pitch = 0, float roll = 0, float throttle = 0, bool brake = false)
{
    var c = new Controls { Pitch = pitch, Roll = roll, Throttle = throttle, Brake = brake };
    for (int i = 0; i < seconds * 30; i++) m.Update(c, 1f / 30);
}
void Check(string name, bool ok)
{
    if (!ok) fails++;
    Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name,-10} 고도 {m.Position.Y,7:F1}  속도 {m.Knots,4:F0}kt  G {m.GLoad,4:F1}  지상 {m.OnGround}  {m.CrashReason}");
}

Fly(8, throttle: 1); Check("가속", !m.Crashed && m.OnGround && m.Knots > 80);
while (m.Knots < 158 && !m.Crashed) Fly(2, throttle: 1);
Fly(2.5f, pitch: 1); Check("이륙", !m.Crashed && !m.OnGround);
Fly(4); m.ToggleGear(); Fly(5); Check("상승", !m.Crashed && m.Position.Y > 150 && !m.Gear);
Fly(0.4f, roll: 1); Fly(0.5f); Fly(1.5f, pitch: 1); Check("선회", !m.Crashed && m.GLoad > 2);

m.Reset(true); Fly(10); Check("수평비행", !m.Crashed && MathF.Abs(m.Velocity.Y) < 15);

m.Reset(true);
m.Position = new Vector3(0, 45, 1900); m.Velocity = new Vector3(0, -3, -80); m.Gear = true; m.Throttle = 0.35f;
for (int i = 0; i < 14 && !m.OnGround && !m.Crashed; i++) Fly(1);
Check("접지", m.OnGround && !m.Crashed);
Fly(12, throttle: -1, brake: true); Check("정지", !m.Crashed && m.Knots < 30);

m.Reset(true); m.Position = new Vector3(3800, 30, 0); m.Velocity = new Vector3(0, -60, -160); Fly(2);
Check("바다", m.Crashed);

Console.WriteLine(fails == 0 ? "모두 통과" : $"{fails}개 실패");
return fails;

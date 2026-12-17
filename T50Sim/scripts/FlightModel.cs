// 비행 물리와 지형 높이. Godot에 의존하지 않는 순수 C#이라 test 폴더에서 따로 시험할 수 있다.
// 좌표: +X 오른쪽, +Y 위, -Z 전방 (Godot과 같음). 단위 m, 초.
using System;
using System.Numerics;

namespace T50Sim;

public static class Land
{
    public const float Sea = -2f, RunwayLength = 2400f, RunwayWidth = 45f;

    public static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    public static float Coast(float z) =>
        2600 + 650 * MathF.Sin(z * 0.00045f) + 320 * MathF.Sin(z * 0.0013f + 2) + 130 * MathF.Sin(z * 0.0037f);

    // 활주로 주변은 평지, 바깥은 산, 동쪽은 바다
    public static float Height(float x, float z)
    {
        float inland = Coast(z) - x;
        if (inland < 0) return Sea;
        float d = MathF.Sqrt(x * x + z * 0.45f * z * 0.45f);
        float k = Smooth(1800, 5200, d) * Smooth(100, 1700, inland);
        float n = MathF.Sin(x * 0.0011f) * MathF.Cos(z * 0.0009f)
                  + 0.5f * MathF.Sin(x * 0.0027f + 1.7f) * MathF.Sin(z * 0.0023f)
                  + 0.25f * MathF.Cos((x + z) * 0.0061f);
        return k * MathF.Max(0, n + 0.35f) * 420;
    }
}

public struct Controls
{
    public float Pitch;     // +1 기수 올림
    public float Roll;      // +1 오른쪽
    public float Yaw;       // +1 오른쪽
    public float Throttle;  // +1 올림, -1 내림
    public bool Brake;
}

public sealed class FlightModel
{
    public const float G = 9.81f, Mass = 9000, Area = 23.7f, ThrustMil = 53000, ThrustAb = 79000, GearHeight = 1.85f;
    private const float Step = 1f / 120f, Deg = MathF.PI / 180f;

    public Vector3 Position, Velocity;
    public Quaternion Attitude = Quaternion.Identity;
    public float Throttle, Alpha, GLoad;
    public float StickPitch, StickRoll, StickYaw;
    public bool Gear, Brake, OnGround, Crashed;
    public string CrashReason = "";
    private float _accumulator;

    public Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Attitude);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Attitude);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Attitude);
    public float Knots => Velocity.Length() * 1.94384f;
    public float Feet => MathF.Max(0, Position.Y - GearHeight) * 3.28084f;
    public float Heading => (MathF.Atan2(Forward.X, -Forward.Z) / Deg + 360) % 360;
    public bool Stalled => !OnGround && (Alpha > 24 * Deg || Velocity.Length() < 62);

    public FlightModel() => Reset(false);

    public void Reset(bool inAir)
    {
        Attitude = Quaternion.Identity;
        Crashed = Brake = false;
        CrashReason = "";
        StickPitch = StickRoll = StickYaw = _accumulator = Alpha = 0;
        GLoad = 0;
        if (inAir)
        {
            Position = new Vector3(0, 600, 1400); Velocity = new Vector3(0, 0, -180);
            Throttle = 0.65f; Gear = false; OnGround = false;
        }
        else
        {
            Position = new Vector3(0, GearHeight, Land.RunwayLength / 2 - 60); Velocity = Vector3.Zero;
            Throttle = 0; Gear = true; OnGround = true;
        }
    }

    public void ToggleGear() { if (!OnGround) Gear = !Gear; }

    public void Update(in Controls input, float dt)
    {
        if (Crashed) return;
        StickPitch = Approach(StickPitch, Math.Clamp(input.Pitch, -1, 1), 5 * dt);
        StickRoll = Approach(StickRoll, Math.Clamp(input.Roll, -1, 1), 5 * dt);
        StickYaw = Approach(StickYaw, Math.Clamp(input.Yaw, -1, 1), 5 * dt);
        Throttle = Math.Clamp(Throttle + input.Throttle * 0.45f * dt, 0, 1);
        Brake = input.Brake;
        _accumulator += dt;
        while (_accumulator >= Step && !Crashed) { Integrate(Step); _accumulator -= Step; }
    }

    private static float Approach(float v, float target, float max) => v + Math.Clamp(target - v, -max, max);

    private void Rotate(Vector3 axis, float angle) =>
        Attitude = Quaternion.Normalize(Attitude * Quaternion.CreateFromAxisAngle(axis, angle));

    internal void Crash(string why) { Crashed = true; CrashReason = why; }

    private void Integrate(float dt)
    {
        Vector3 fwd = Forward, up = Up, right = Right;
        float speed = Velocity.Length();
        float rho = 1.225f * MathF.Exp(-Position.Y / 8500), qbar = 0.5f * rho * speed * speed;
        float vf = Vector3.Dot(Velocity, fwd), vu = Vector3.Dot(Velocity, up), vr = Vector3.Dot(Velocity, right);
        Alpha = speed > 3 ? MathF.Atan2(-vu, vf) : 0;
        float beta = speed > 3 ? MathF.Asin(Math.Clamp(vr / speed, -1, 1)) : 0;
        float a = Alpha, absA = MathF.Abs(a);
        float cl = Math.Clamp(0.08f + 4.4f * a, -1.0f, 1.75f);
        if (absA > 25 * Deg) cl *= MathF.Max(0.35f, 1 - (absA - 25 * Deg) * 2.2f);
        float cd = 0.022f + 0.11f * cl * cl + (Gear ? 0.025f : 0) + (Brake && !OnGround ? 0.07f : 0)
                   + (absA > 0.3f ? (absA - 0.3f) * 1.2f : 0);
        float thrust = (Throttle <= 0.9f ? ThrustMil * Throttle / 0.9f
                        : ThrustMil + (ThrustAb - ThrustMil) * (Throttle - 0.9f) / 0.1f)
                       * MathF.Pow(rho / 1.225f, 0.6f);
        float lift = qbar * Area * cl / Mass;

        Vector3 acc = new Vector3(0, -G, 0) + fwd * (thrust / Mass);
        if (speed > 1)
        {
            Vector3 vhat = Velocity / speed, liftDir = Vector3.Normalize(Vector3.Cross(right, vhat));
            acc += liftDir * lift - vhat * (qbar * Area * cd / Mass) - right * (qbar * Area * 1.1f * beta / Mass);
        }
        GLoad = lift / G;

        float eff = Math.Clamp(speed / 110, 0, 1);
        if (!OnGround)
        {
            // 플라이바이와이어: 조종간은 받음각을 명령하고 9G에서 제한한다
            float press = MathF.Max(qbar * Area, 1);
            float trim = Math.Clamp((Mass * G * Math.Clamp(up.Y, -1, 1) / press - 0.08f) / 4.4f, -0.06f, 0.2f);
            float limit = Math.Clamp((9 * G * Mass / press - 0.08f) / 4.4f, 0.05f, 0.42f);
            float cmd = Math.Clamp(trim + StickPitch * (StickPitch > 0 ? 0.34f : 0.18f), -0.14f, limit);
            float pitch = speed > 40 ? (lift - G * up.Y) / speed + 3.5f * (cmd - a) * eff : StickPitch * 0.3f;
            pitch = Math.Clamp(pitch, -1.2f, 1.2f);
            if (speed < 60) pitch -= (1 - speed / 60) * 0.5f * up.Y;   // 느리면 기수가 떨어진다
            Rotate(Vector3.UnitX, pitch * dt);
            Rotate(-Vector3.UnitZ, StickRoll * 3.4f * eff * dt);
            Rotate(Vector3.UnitY, (-StickYaw * 0.35f * eff - 2.5f * beta * eff) * dt);
        }
        Velocity += acc * dt;

        if (OnGround)
        {
            float heading = MathF.Atan2(-fwd.X, -fwd.Z), pitch = MathF.Asin(Math.Clamp(fwd.Y, -1, 1));
            float ground = MathF.Sqrt(Velocity.X * Velocity.X + Velocity.Z * Velocity.Z);
            ground = MathF.Max(0, ground - (Brake ? 7 : 0.25f) * dt);
            heading -= (StickYaw + StickRoll * 0.6f) * Math.Clamp(ground / 8, 0, 1)
                       * Math.Clamp(40 / MathF.Max(ground, 40), 0.2f, 1) * 0.55f * dt;
            pitch = speed > 65
                ? Math.Clamp(pitch + StickPitch * 0.22f * dt - (StickPitch <= 0 ? 0.08f * dt : 0), 0, 14 * Deg)
                : MathF.Max(0, pitch - 0.2f * dt);
            Attitude = Quaternion.CreateFromYawPitchRoll(heading, pitch, 0);
            Velocity = new Vector3(-MathF.Sin(heading) * ground, MathF.Max(0, Velocity.Y), -MathF.Cos(heading) * ground);
            if (Velocity.Y > 0.6f) OnGround = false;
        }
        Position += Velocity * dt;

        float floor = Land.Height(Position.X, Position.Z) + GearHeight;
        if (floor < GearHeight - 1 && Position.Y <= floor + 0.3f) { Position.Y = floor; Crash("바다에 추락했습니다."); return; }
        if (OnGround)
        {
            Position.Y = floor; Velocity.Y = MathF.Max(0, Velocity.Y);
            if (floor > GearHeight + 3) Crash("지형에 충돌했습니다.");
        }
        else if (Position.Y <= (Gear ? floor : floor - 0.9f))
        {
            Vector3 f = Forward, r = Right, u = Up;
            float pitch = MathF.Asin(Math.Clamp(f.Y, -1, 1)), bank = MathF.Atan2(r.Y, u.Y);
            if (floor > GearHeight + 3) Crash("산에 충돌했습니다.");
            else if (!Gear) Crash("랜딩기어를 내리지 않고 접지했습니다.");
            else if (Velocity.Y < -7) Crash("강하율이 너무 커서 기체가 파손됐습니다.");
            else if (MathF.Abs(bank) > 15 * Deg || pitch < -4 * Deg || pitch > 18 * Deg) Crash("접지 자세가 좋지 않았습니다.");
            else { OnGround = true; Position.Y = floor; Velocity.Y = 0; }
        }
        if (MathF.Abs(Position.X) > 23000 || MathF.Abs(Position.Z) > 23000) { Position.X *= -0.95f; Position.Z *= -0.95f; }
    }
}

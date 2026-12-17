using System;
using System.Collections.Generic;
using System.Numerics;

namespace T50Sim;

// 공중 표적기, 지상 표적, 미사일, 록온 규칙. 화면 표시는 CombatView가 맡는다.
public enum TargetKind { Air, Tank, Truck, Radar }

// 표적 하나. 지상 표적은 움직이지 않는다.
public sealed class Drone
{
    public readonly TargetKind Kind;
    public bool Ground => Kind != TargetKind.Air;

    public readonly float CentreX, CentreZ, Radius, Altitude, Rate, Start;
    public Vector3 Position, Velocity;
    public bool Alive = true;
    public int Health = Combat.GunHits;      // 기총은 여러 발을 맞아야 격파

    public Drone(float cx, float cz, float radius, float altitude, float rate, float start) =>
        (CentreX, CentreZ, Radius, Altitude, Rate, Start) = (cx, cz, radius, altitude, rate, start);

    public Drone(TargetKind kind, float x, float z)
    {
        Kind = kind;
        Position = new Vector3(x, Land.Height(x, z) + 1.5f, z);
    }

    public void Move(float time)
    {
        if (Ground) return;
        float a = Start + Rate * time;
        Position = new Vector3(CentreX + Radius * MathF.Cos(a), Altitude + 25 * MathF.Sin(a * 2), CentreZ + Radius * MathF.Sin(a));
        Velocity = new Vector3(-Radius * Rate * MathF.Sin(a), 50 * Rate * MathF.Cos(a * 2), Radius * Rate * MathF.Cos(a));
    }
}

public sealed class Missile
{
    public Vector3 Position, Velocity, Trail;
    public float Age;
    public Drone? Target;
}

public sealed class Round
{
    public Vector3 Position, Velocity;
    public float Age;
}

public readonly record struct Boom(Vector3 Position, Vector3 Carry, float Size);

public sealed class Combat
{
    public const int MaxAmmo = 8;
    public const float LockRange = 4500, LockCone = 25 * MathF.PI / 180, LockTime = 1, KillRadius = 18;

    public readonly Drone[] Drones =
    {
        new(250, -700, 350, 600, 0.22f, 1.2f), new(-1800, -2200, 700, 760, -0.14f, 0), new(1500, -3000, 600, 520, 0.17f, 2),
        new(-900, 1200, 900, 900, 0.11f, 4), new(1900, 500, 700, 430, -0.16f, 1), new(-2600, -500, 600, 1050, 0.18f, 3),
        new(TargetKind.Tank, -450, -2200), new(TargetKind.Truck, 550, -2900), new(TargetKind.Radar, -1200, -900),
        new(TargetKind.Tank, 900, -600), new(TargetKind.Truck, -700, 1500), new(TargetKind.Radar, 1100, 1900),
    };
    public readonly List<Missile> Missiles = new();
    // 화면 쪽에서 가져가 비우는 효과 목록
    public readonly List<Boom> Booms = new();
    public readonly List<Vector3> Smoke = new();
    public readonly List<Vector3> Sparks = new();   // 기총탄이 표적에 맞은 곳
    public readonly List<Vector3> Dust = new();     // 기총탄이 땅에 떨어진 곳

    // 20mm 기총
    public const int MaxRounds = 500, GunHits = 5;
    public const float MuzzleSpeed = 1000, RoundInterval = 0.05f, RoundLife = 1.8f, GunHitRadius = 9;
    // 총구: 뒷좌석 아래 동체 왼쪽 확장부의 구멍
    public static readonly Vector3 Muzzle = new(-0.7f, 0.21f, -2.1f);
    public readonly List<Round> Rounds = new();
    public bool Trigger, Firing;
    public int GunAmmo;
    private float _gunCool, _gunRearm;
    private bool _wasTrigger;
    private readonly Random _spread = new(20);

    public int Ammo, AirKills, GroundKills, Selected;
    public int Kills => AirKills + GroundKills;
    public float LockTimer, Rearm, Wave, MessageTime;
    public string Message = "";
    public readonly float[] RailWait = new float[2];   // 0 오른쪽, 1 왼쪽 날개 끝

    private readonly FlightModel _m;
    private float _clock, _cool;
    private int _shots;
    private bool _manual;

    public Combat(FlightModel model) { _m = model; Reset(); }

    public Drone Target => Drones[Selected];
    public bool Locked => LockTimer >= LockTime && Target.Alive;
    public int Count(bool ground) { int n = 0; foreach (var d in Drones) if (d.Ground == ground) n++; return n; }
    public int Destroyed(bool ground) { int n = 0; foreach (var d in Drones) if (d.Ground == ground && !d.Alive) n++; return n; }
    private bool AllDestroyed { get { foreach (var d in Drones) if (d.Alive) return false; return true; } }

    public void Reset()
    {
        Ammo = MaxAmmo; AirKills = GroundKills = Selected = _shots = 0;
        LockTimer = Rearm = Wave = MessageTime = _clock = _cool = 0;
        RailWait[0] = RailWait[1] = 0;
        _manual = false;
        Missiles.Clear(); Booms.Clear(); Smoke.Clear(); Rounds.Clear(); Sparks.Clear(); Dust.Clear();
        GunAmmo = MaxRounds; _gunCool = _gunRearm = 0; Trigger = Firing = _wasTrigger = false;
        foreach (var d in Drones) { d.Alive = true; d.Health = GunHits; d.Move(0); }
    }

    private void Say(string text, float time = 2) { Message = text; MessageTime = time; }

    private float OffNose(Drone d)
    {
        var to = d.Position - _m.Position;
        return MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(to), _m.Forward), -1, 1));
    }

    public void NextTarget()
    {
        for (int k = 1; k <= Drones.Length; k++)
        {
            int i = (Selected + k) % Drones.Length;
            if (!Drones[i].Alive) continue;
            Selected = i; _manual = true; LockTimer = 0;
            return;
        }
    }

    public void Fire()
    {
        if (_m.Crashed) return;
        if (_m.OnGround) { Say("지상에서는 발사할 수 없습니다"); return; }
        if (_cool > 0) return;
        if (Ammo <= 0) { Say($"재장전 중 {MathF.Ceiling(Rearm):0}초"); return; }
        int rail = _shots++ % 2;
        float side = rail == 0 ? 1 : -1;
        var missile = new Missile
        {
            Position = Vector3.Transform(new Vector3(4.75f * side, -0.25f, 0.8f), _m.Attitude) + _m.Position,
            Velocity = _m.Velocity + _m.Forward * 30 - _m.Up * 4,
            Target = Locked ? Target : null,
        };
        missile.Trail = missile.Position;
        Missiles.Add(missile);
        Ammo--; _cool = 0.5f; RailWait[rail] = 1.2f;
        if (Ammo == 0) Rearm = 10;
        Say(missile.Target != null ? "FOX 2 · 유도 발사" : "무유도 발사", 1.2f);
    }

    public void Update(float dt)
    {
        _clock += dt;
        foreach (var d in Drones) d.Move(_clock);
        _cool = MathF.Max(0, _cool - dt);
        MessageTime = MathF.Max(0, MessageTime - dt);
        for (int i = 0; i < 2; i++) RailWait[i] = MathF.Max(0, RailWait[i] - dt);
        if (Ammo <= 0 && (Rearm -= dt) <= 0) { Ammo = MaxAmmo; Say("재장전 완료"); }

        SelectTarget();
        bool inCone = !_m.OnGround && Target.Alive && Vector3.Distance(Target.Position, _m.Position) < LockRange && OffNose(Target) < LockCone;
        LockTimer = Math.Clamp(LockTimer + (inCone ? dt : -2 * dt), 0, LockTime + 0.2f);
        foreach (var d in Drones)
            if (d.Alive && Vector3.Distance(d.Position, _m.Position) < 8) _m.Crash("표적기와 충돌했습니다.");

        UpdateGun(dt);
        for (int i = Missiles.Count - 1; i >= 0; i--)
            if (Fly(Missiles[i], dt)) Missiles.RemoveAt(i);

        if (Wave > 0 && (Wave -= dt) <= 0)
        {
            Wave = 0;
            foreach (var d in Drones) { d.Alive = true; d.Health = GunHits; }
            Ammo = MaxAmmo;
            GunAmmo = MaxRounds;
            Say("새 표적 출현", 3);
        }
    }

    // 직접 고르지 않았으면 기수에 가깝고 가까운 표적을 고른다
    private void SelectTarget()
    {
        if (!Target.Alive) _manual = false;
        if (_manual) return;
        int best = Selected;
        float score = float.MaxValue;
        for (int i = 0; i < Drones.Length; i++)
        {
            var d = Drones[i];
            if (!d.Alive) continue;
            float distance = Vector3.Distance(d.Position, _m.Position), angle = OffNose(d);
            float v = angle + distance / 9000 + (angle > LockCone || distance > LockRange ? 10 : 0) - (i == Selected ? 0.12f : 0);
            if (v < score) { score = v; best = i; }
        }
        if (best != Selected) { Selected = best; LockTimer = 0; }
    }

    private void Destroy(Drone d)
    {
        d.Alive = false; LockTimer = 0; _manual = false;
        if (d.Ground) GroundKills++; else AirKills++;
        Booms.Add(new Boom(d.Position, d.Velocity, 1.8f));
        if (AllDestroyed) { Say("모든 표적 파괴!", 4); Wave = 6; }
        else Say(d.Ground ? "지상 표적 파괴!" : "격추!");
    }

    private static float Distance(Vector3 from, Vector3 to, Vector3 point)
    {
        var path = to - from;
        float along = Math.Clamp(Vector3.Dot(point - from, path) / MathF.Max(1e-6f, path.LengthSquared()), 0, 1);
        return Vector3.Distance(from + path * along, point);
    }

    private void UpdateGun(float dt)
    {
        if (Trigger && !_wasTrigger)
        {
            if (_m.OnGround) Say("지상에서는 발사할 수 없습니다");
            else if (GunAmmo <= 0) Say($"기총 재장전 중 {MathF.Ceiling(_gunRearm):0}초");
        }
        _wasTrigger = Trigger;
        if (GunAmmo <= 0 && (_gunRearm -= dt) <= 0) { GunAmmo = MaxRounds; Say("기총 재장전 완료"); }

        Firing = Trigger && !_m.OnGround && GunAmmo > 0;
        _gunCool = Firing ? _gunCool - dt : MathF.Max(0, _gunCool - dt);
        while (Firing && _gunCool <= 0 && GunAmmo > 0)
        {
            var scatter = new Vector3((float)_spread.NextDouble() - 0.5f, (float)_spread.NextDouble() - 0.5f, (float)_spread.NextDouble() - 0.5f);
            Rounds.Add(new Round
            {
                Position = Vector3.Transform(Muzzle, _m.Attitude) + _m.Position,
                Velocity = _m.Velocity + _m.Forward * MuzzleSpeed + scatter * 5,
            });
            _gunCool += RoundInterval;
            if (--GunAmmo == 0) _gunRearm = 8;
        }

        for (int i = Rounds.Count - 1; i >= 0; i--)
        {
            var r = Rounds[i];
            r.Age += dt;
            var previous = r.Position;
            r.Velocity.Y -= FlightModel.G * dt;
            r.Position += r.Velocity * dt;
            bool gone = r.Age > RoundLife;
            foreach (var d in Drones)
            {
                if (!d.Alive) continue;
                // 표적도 이번 프레임에 움직였으므로 상대 운동으로 판정한다
                if (Distance(previous + d.Velocity * dt, r.Position, d.Position) >= GunHitRadius) continue;
                Sparks.Add(d.Position);
                if (--d.Health <= 0) Destroy(d);
                gone = true;
                break;
            }
            if (!gone && r.Position.Y < Land.Height(r.Position.X, r.Position.Z)) { Dust.Add(r.Position); gone = true; }
            if (gone) Rounds.RemoveAt(i);
        }
    }

    // 조준점: 여기에 표적을 겹치면 명중한다. 표적 이동과 탄의 낙하를 미리 반영한다.
    public Vector3 Pipper(out bool onTarget)
    {
        var start = Vector3.Transform(Muzzle, _m.Attitude) + _m.Position;
        var velocity = _m.Velocity + _m.Forward * MuzzleSpeed;
        float range = Vector3.Distance(Target.Position, _m.Position);
        bool inRange = Target.Alive && range < 1600;
        float t = (inRange ? range : 800) / velocity.Length();
        var point = start + velocity * t - new Vector3(0, 0.5f * FlightModel.G * t * t, 0);
        if (inRange) point -= Target.Velocity * t;
        onTarget = inRange && Distance(start, start + Vector3.Normalize(point - start) * 2000, Target.Position) < GunHitRadius;
        return point;
    }

    // 사라져야 하면 true
    private bool Fly(Missile m, float dt)
    {
        m.Age += dt;
        float speed = m.Velocity.Length();
        var direction = m.Velocity / speed;
        speed = MathF.Min(speed + (m.Age < 3 ? 260 : -30) * dt, 640);
        if (m.Target is { Alive: true } t && m.Age > 0.25f)
        {
            float lead = Vector3.Distance(t.Position, m.Position) / speed;
            var want = Vector3.Normalize(t.Position + t.Velocity * lead - m.Position);
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(direction, want), -1, 1));
            if (angle > 1e-4f) direction = Vector3.Normalize(Vector3.Lerp(direction, want, MathF.Min(1, 1.5f * dt / angle)));
        }
        m.Velocity = direction * speed;
        var previous = m.Position;
        m.Position += m.Velocity * dt;

        if (m.Age <= 0.12f) m.Trail = m.Position;
        else
            while (Vector3.Distance(m.Trail, m.Position) > 7)
            {
                m.Trail = Vector3.Lerp(m.Trail, m.Position, 7 / Vector3.Distance(m.Trail, m.Position));
                Smoke.Add(m.Trail);
            }

        bool hit = false;
        var path = m.Position - previous;
        foreach (var d in Drones)
        {
            if (!d.Alive) continue;
            float along = Math.Clamp(Vector3.Dot(d.Position - previous, path) / MathF.Max(1e-6f, path.LengthSquared()), 0, 1);
            if (Vector3.Distance(previous + path * along, d.Position) >= KillRadius) continue;
            hit = true;
            Destroy(d);
            break;
        }
        bool ground = m.Position.Y < Land.Height(m.Position.X, m.Position.Z);
        if (ground) Booms.Add(new Boom(m.Position, Vector3.Zero, 0.6f));
        return hit || ground || m.Age > 9;
    }
}

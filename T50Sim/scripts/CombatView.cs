using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// 표적기, 미사일, 연기와 폭발, 파편을 3D로 그린다
public partial class CombatView : Node3D
{
    public Combat Combat = null!;

    private sealed class Puff
    {
        public MeshInstance3D Node = null!;
        public StandardMaterial3D Material = null!;
        public Vector3 Velocity;
        public float Age, Life, From, To, Opacity;
    }

    private sealed class Debris
    {
        public MeshInstance3D Node = null!;
        public Vector3 Velocity;
        public float Age;
    }

    private Node3D[] _drones = null!;
    private readonly Dictionary<Missile, Node3D> _missiles = new();
    private readonly Puff[] _puffs = new Puff[500];
    private readonly List<Debris> _debris = new();
    private Texture2D _smoke = null!, _fire = null!;
    private StandardMaterial3D _orange = null!, _dark = null!, _white = null!, _flare = null!;
    private int _next;
    private readonly MeshInstance3D[] _tracers = new MeshInstance3D[48];

    private static StandardMaterial3D Paint(string colour, float glow = 0) => new()
    {
        AlbedoColor = new Color(colour), Roughness = 0.7f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        EmissionEnabled = glow > 0, Emission = new Color(colour), EmissionEnergyMultiplier = glow,
    };

    private static Texture2D Dot(float[] stops, Color[] colours) => new GradientTexture2D
    {
        Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = stops, Colors = colours },
    };

    private static StandardMaterial3D Sprite(Texture2D texture, Color colour, bool additive) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
        AlbedoTexture = texture, AlbedoColor = colour,
    };

    public override void _Ready()
    {
        _smoke = Dot(new[] { 0f, 0.55f, 1f }, new[] { new Color(1, 1, 1, 0.95f), new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0) });
        _fire = Dot(new[] { 0f, 0.3f, 0.7f, 1f }, new[]
        {
            new Color(1, 1, 0.9f, 1), new Color(1, 0.75f, 0.27f, 0.9f), new Color(1, 0.31f, 0.04f, 0.45f), new Color(1, 0.16f, 0, 0),
        });
        _orange = Paint("ff5a1f", 0.35f);
        _dark = Paint("2b2f36");
        _white = Paint("f0f0ea", 0.15f);
        _flare = Sprite(_fire, new Color(1, 1, 1), true);

        _drones = new Node3D[Combat.Drones.Length];
        for (int i = 0; i < _drones.Length; i++)
        {
            var target = Combat.Drones[i];
            AddChild(_drones[i] = target.Ground ? MakeGroundTarget(target.Kind) : MakeDrone());
            // 지상 표적은 한 번만 놓는다
            if (target.Ground)
                _drones[i].Transform = new Transform3D(new Basis(Vector3.Up, i * 1.3f).Scaled(Vector3.One * 2),
                    target.Position.ToGodot() - new Vector3(0, 1.5f, 0));
        }
        var quad = new QuadMesh { Size = Vector2.One };
        var glow = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoColor = new Color(1, 0.8f, 0.3f, 0.9f),
        };
        var streak = new BoxMesh { Size = new Vector3(0.22f, 0.22f, 7) };
        for (int i = 0; i < _tracers.Length; i++)
            AddChild(_tracers[i] = new MeshInstance3D
            {
                Mesh = streak, MaterialOverride = glow, Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        for (int i = 0; i < _puffs.Length; i++)
        {
            var material = Sprite(_smoke, new Color(1, 1, 1), false);
            var node = new MeshInstance3D
            {
                Mesh = quad, MaterialOverride = material, Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(node);
            _puffs[i] = new Puff { Node = node, Material = material };
        }
    }

    private static MeshInstance3D Part(Mesh mesh, Material material, Vector3 at, Vector3 degrees) =>
        new() { Mesh = mesh, MaterialOverride = material, Position = at, RotationDegrees = degrees };

    // 평평한 날개 윤곽: (x, z) 점, 기수는 +Z
    private static Mesh Plate(params Vector2[] outline)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (int i in Geometry2D.TriangulatePolygon(outline))
        {
            tool.SetNormal(Vector3.Up);
            tool.AddVertex(new Vector3(outline[i].X, 0, outline[i].Y));
        }
        return tool.Commit();
    }

    private Node3D MakeDrone()
    {
        var d = new Node3D();
        d.AddChild(Part(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.42f, Height = 6.4f }, _orange, Vector3.Zero, new Vector3(90, 0, 0)));
        d.AddChild(Part(new CylinderMesh { TopRadius = 0, BottomRadius = 0.5f, Height = 1.8f }, _dark, new Vector3(0, 0, 4.1f), new Vector3(90, 0, 0)));
        d.AddChild(Part(Plate(new(0.3f, 1.4f), new(3.6f, -1.6f), new(3.6f, -2.4f), new(0.3f, -2), new(-0.3f, -2), new(-3.6f, -2.4f), new(-3.6f, -1.6f), new(-0.3f, 1.4f)), _orange, Vector3.Zero, Vector3.Zero));
        d.AddChild(Part(Plate(new(0.2f, -2.2f), new(1.6f, -3.3f), new(1.6f, -3.8f), new(0.2f, -3.4f), new(-0.2f, -3.4f), new(-1.6f, -3.8f), new(-1.6f, -3.3f), new(-0.2f, -2.2f)), _dark, Vector3.Zero, Vector3.Zero));
        d.AddChild(Part(Plate(new(0, -1.9f), new(1.5f, -3.3f), new(1.5f, -3.9f), new(0, -3.4f)), _orange, Vector3.Zero, new Vector3(0, 0, 90)));
        return d;
    }

    // 지상 표적: 바닥이 y=0
    private Node3D MakeGroundTarget(TargetKind kind)
    {
        var g = new Node3D();
        var olive = Paint("8a7a3a", 0.12f);
        var red = Paint("c8321e", 0.4f);
        MeshInstance3D Box(float w, float h, float l, Material m, float x, float y, float z) =>
            Part(new BoxMesh { Size = new Vector3(w, h, l) }, m, new Vector3(x, y, z), Vector3.Zero);
        MeshInstance3D Tube(float radius, float length, Material m, Vector3 at, Vector3 degrees) =>
            Part(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length }, m, at, degrees);

        if (kind == TargetKind.Tank)
        {
            foreach (float x in new[] { -1.5f, 1.5f }) g.AddChild(Box(0.8f, 0.8f, 6, _dark, x, 0.4f, 0));
            g.AddChild(Box(2.6f, 0.9f, 5.4f, olive, 0, 1.1f, 0));
            g.AddChild(Box(2, 0.8f, 2.4f, olive, 0, 1.95f, -0.3f));
            g.AddChild(Tube(0.16f, 3.6f, _dark, new Vector3(0, 2, 2.6f), new Vector3(90, 0, 0)));
            g.AddChild(Box(0.7f, 0.2f, 0.7f, red, 0, 2.45f, -0.5f));
        }
        else if (kind == TargetKind.Truck)
        {
            foreach (float x in new[] { -1.15f, 1.15f })
                foreach (float z in new[] { -2f, -0.6f, 2f }) g.AddChild(Tube(0.55f, 0.4f, _dark, new Vector3(x, 0.55f, z), new Vector3(0, 0, 90)));
            g.AddChild(Box(2.3f, 0.3f, 6, _dark, 0, 0.9f, 0));
            g.AddChild(Box(2.4f, 1.7f, 1.7f, olive, 0, 1.9f, 2.1f));
            g.AddChild(Box(2.5f, 1.9f, 3.8f, olive, 0, 2, -1));
            g.AddChild(Box(2.55f, 0.1f, 1, red, 0, 3, -1));
        }
        else
        {
            g.AddChild(Box(4, 1.4f, 4, olive, 0, 0.7f, 0));
            g.AddChild(Tube(0.3f, 3, _dark, new Vector3(0, 2.9f, 0), Vector3.Zero));
            g.AddChild(Part(new CylinderMesh { TopRadius = 2.2f, BottomRadius = 0.5f, Height = 0.8f }, _white, new Vector3(0, 4.6f, 0.3f), new Vector3(70, 0, 0)));
            g.AddChild(Box(0.6f, 0.6f, 0.6f, red, 0, 1.7f, 1.4f));
        }
        return g;
    }

    private Node3D MakeMissile()
    {
        var m = new Node3D();
        m.AddChild(Part(new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.1f, Height = 2.9f }, _white, Vector3.Zero, new Vector3(90, 0, 0)));
        var fin = new BoxMesh { Size = new Vector3(0.62f, 0.03f, 0.3f) };
        foreach (float z in new[] { -1.2f, 0.8f })
            foreach (float roll in new[] { 0f, 90f }) m.AddChild(Part(fin, _white, new Vector3(0, 0, z), new Vector3(0, 0, roll)));
        var flare = Part(new QuadMesh { Size = new Vector2(2.6f, 2.6f) }, _flare, new Vector3(0, 0, 1.9f), Vector3.Zero);
        m.AddChild(flare);
        AddChild(m);
        return m;
    }

    private static Vector3 Jitter(float k) => new((GD.Randf() - 0.5f) * k, (GD.Randf() - 0.5f) * k, (GD.Randf() - 0.5f) * k);

    private void Emit(Vector3 at, float life, float from, float to, Color colour, float opacity, bool fire, Vector3 velocity)
    {
        var p = _puffs[_next++ % _puffs.Length];
        p.Age = 0; p.Life = life; p.From = from; p.To = to; p.Opacity = opacity; p.Velocity = velocity;
        p.Material.AlbedoTexture = fire ? _fire : _smoke;
        p.Material.BlendMode = fire ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix;
        p.Material.AlbedoColor = new Color(colour.R, colour.G, colour.B, 0);
        p.Node.Position = at;
        p.Node.Scale = Vector3.One * from;
        p.Node.Visible = true;
    }

    private void Explode(Vector3 at, Vector3 carry, float size)
    {
        var white = new Color(1, 1, 1);
        Emit(at, 0.18f, 40 * size, 80 * size, white, 1, true, Vector3.Zero);
        for (int i = 0; i < 16; i++)
            Emit(at + Jitter(10 * size), 0.5f + GD.Randf() * 0.6f, 6 * size, (18 + GD.Randf() * 14) * size, white, 1, true, Jitter(40 * size) + carry * 0.35f);
        for (int i = 0; i < 18; i++)
            Emit(at + Jitter(14 * size), 2.2f + GD.Randf() * 1.8f, 5 * size, (20 + GD.Randf() * 18) * size, new Color("4a4a50"), 0.7f, false, Jitter(16 * size) + carry * 0.15f);
        var shard = new BoxMesh { Size = new Vector3(1.1f, 0.3f, 0.8f) };
        for (int i = 0; i < 12 * size; i++)
        {
            var node = new MeshInstance3D { Mesh = shard, MaterialOverride = i % 2 == 0 ? _orange : _dark, Position = at };
            AddChild(node);
            _debris.Add(new Debris { Node = node, Velocity = Jitter(90) + carry * 0.6f });
        }
    }

    public void Clear()
    {
        foreach (var p in _puffs) p.Node.Visible = false;
        foreach (var t in _tracers) t.Visible = false;
        foreach (var d in _debris) d.Node.QueueFree();
        _debris.Clear();
        foreach (var node in _missiles.Values) node.QueueFree();
        _missiles.Clear();
    }

    // dt가 0이면 멈춘 상태(일시정지)
    public void Sync(float dt, Vector3 eye)
    {
        for (int i = 0; i < _drones.Length; i++)
        {
            var d = Combat.Drones[i];
            _drones[i].Visible = d.Alive;
            if (d.Ground) continue;
            var facing = Basis.LookingAt(d.Velocity.ToGodot(), Vector3.Up, true) * new Basis(Vector3.Back, MathF.Sign(d.Rate) * 0.45f);
            _drones[i].Transform = new Transform3D(facing.Scaled(Vector3.One * 1.8f), d.Position.ToGodot());
        }

        var gone = new List<Missile>();
        foreach (var m in _missiles.Keys) if (!Combat.Missiles.Contains(m)) gone.Add(m);
        foreach (var m in gone) { _missiles[m].QueueFree(); _missiles.Remove(m); }
        foreach (var m in Combat.Missiles)
        {
            if (!_missiles.TryGetValue(m, out var node)) _missiles[m] = node = MakeMissile();
            node.Transform = new Transform3D(Basis.LookingAt(m.Velocity.ToGodot(), Vector3.Up), m.Position.ToGodot());
        }

        for (int i = 0; i < _tracers.Length; i++)
        {
            bool live = i < Combat.Rounds.Count;
            _tracers[i].Visible = live;
            if (!live) continue;
            var round = Combat.Rounds[i];
            _tracers[i].Transform = new Transform3D(Basis.LookingAt(round.Velocity.ToGodot(), Vector3.Up), round.Position.ToGodot());
        }
        foreach (var at in Combat.Sparks)
            Emit(at.ToGodot() + Jitter(4), 0.18f, 1.5f, 6, new Color(1, 1, 1), 1, true, Vector3.Zero);
        Combat.Sparks.Clear();
        foreach (var at in Combat.Dust)
            Emit(at.ToGodot() + new Vector3(0, 0.8f, 0), 0.9f, 1, 6, new Color("b8a888"), 0.7f, false, new Vector3(0, 3, 0));
        Combat.Dust.Clear();

        foreach (var at in Combat.Smoke) Emit(at.ToGodot(), 2.2f, 0.9f, 7, new Color("f2f4f8"), 0.6f, false, Vector3.Zero);
        Combat.Smoke.Clear();
        foreach (var boom in Combat.Booms) Explode(boom.Position.ToGodot(), boom.Carry.ToGodot(), boom.Size);
        Combat.Booms.Clear();

        foreach (var p in _puffs)
        {
            if (!p.Node.Visible) continue;
            p.Age += dt;
            float k = p.Age / p.Life;
            if (k >= 1) { p.Node.Visible = false; continue; }
            p.Node.Position += p.Velocity * dt;
            p.Velocity *= MathF.Max(0, 1 - 1.8f * dt);
            p.Node.Scale = Vector3.One * (p.From + (p.To - p.From) * MathF.Sqrt(k));
            // 눈앞의 연기가 화면을 하얗게 덮지 않게 한다
            float near = Math.Clamp((p.Node.Position.DistanceTo(eye) - 4) / 18, 0, 1);
            var c = p.Material.AlbedoColor;
            p.Material.AlbedoColor = new Color(c.R, c.G, c.B, p.Opacity * (1 - k) * near);
        }

        for (int i = _debris.Count - 1; i >= 0; i--)
        {
            var d = _debris[i];
            d.Age += dt;
            d.Velocity.Y -= FlightModel.G * dt;
            d.Velocity *= 1 - 0.5f * dt;
            d.Node.Position += d.Velocity * dt;
            var at = d.Node.Position;
            float floor = Land.Height(at.X, at.Z);
            if (at.Y < floor) { d.Node.Position = new Vector3(at.X, floor, at.Z); d.Velocity = Vector3.Zero; }
            d.Node.Rotation += new Vector3(7, 5, 0) * dt;
            if (d.Age > 3.5f) { d.Node.QueueFree(); _debris.RemoveAt(i); }
            else if (d.Age < 1.6f && GD.Randf() < dt * 14)
                Emit(d.Node.Position, 1, 1, 5, new Color("55555c"), 0.5f, false, Vector3.Zero);
        }
    }
}

using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// T50.glb 표시: 조종면, 랜딩기어, 애프터버너
public partial class Aircraft : Node3D
{
    private readonly Dictionary<string, (Node3D Node, Transform3D Base)> _parts = new();
    private Node3D? _gear, _missileRight, _missileLeft;
    private readonly List<Node3D> _hiddenInside = new();
    private MeshInstance3D _flame = null!, _gunFlash = null!;
    private float _surfacePitch, _surfaceRoll, _surfaceYaw;

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>("res://assets/T50.glb").Instantiate<Node3D>();
        model.RotateY(Mathf.Pi);          // 모델의 기수는 +Z, 게임의 전방은 -Z
        AddChild(model);

        foreach (var name in new[] { "Flaperon_L", "Flaperon_R", "Stabilator_L", "Stabilator_R", "Rudder" })
            if (model.FindChild(name, true, false) is Node3D part) _parts[name] = (part, part.Transform);
        _gear = model.FindChild("LandingGear", true, false) as Node3D;
        foreach (var name in new[] { "Canopy", "Helmet_1", "PilotBody_1", "Seat_1" })
            if (model.FindChild(name, true, false) is Node3D part) _hiddenInside.Add(part);
        MakeCanopyTransparent(model);
        _missileRight = model.FindChild("Missile_R", true, false) as Node3D;
        _missileLeft = model.FindChild("Missile_L", true, false) as Node3D;

        AddGunPort();

        var cone = new CylinderMesh { TopRadius = 0, BottomRadius = 0.36f, Height = 2.6f };
        var glow = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(1f, 0.55f, 0.15f, 0.75f),
        };
        _flame = new MeshInstance3D { Mesh = cone, MaterialOverride = glow, Visible = false };
        _flame.Position = new Vector3(0, -0.01f, 6.3f);
        _flame.RotationDegrees = new Vector3(90, 0, 0);       // 원뿔 끝이 뒤(+Z)를 향한다
        AddChild(_flame);
    }

    // 기총구: 테두리와 어두운 구멍을 동체 윗면 기울기에 맞춰 붙이고, 발사 화염을 준비한다
    private void AddGunPort()
    {
        var at = new Vector3(Combat.Muzzle.X, Combat.Muzzle.Y - 0.015f, Combat.Muzzle.Z);
        void Panel(Vector3 size, Color colour, float lift)
        {
            AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.8f },
                Position = at + new Vector3(0, lift, 0),
                RotationDegrees = new Vector3(0, 0, 27),
            });
        }
        Panel(new Vector3(0.18f, 0.03f, 0.62f), new Color("40474c"), 0);
        Panel(new Vector3(0.11f, 0.03f, 0.5f), new Color("050505"), 0.012f);

        _gunFlash = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = 0.15f, Height = 1 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(1, 0.75f, 0.3f, 0.9f),
            },
            Position = new Vector3(Combat.Muzzle.X, Combat.Muzzle.Y + 0.03f, Combat.Muzzle.Z - 0.7f),
            RotationDegrees = new Vector3(-90, 0, 0),       // 끝이 앞(-Z)을 향한다
            Visible = false,
        };
        AddChild(_gunFlash);
    }

    public void SetGunFlash(bool firing)
    {
        _gunFlash.Visible = firing && GD.Randf() > 0.25f;
        _gunFlash.Scale = new Vector3(1, 0.6f + GD.Randf() * 0.8f, 1);
    }

    public void SetMissiles(bool right, bool left)
    {
        if (_missileRight != null) _missileRight.Visible = right;
        if (_missileLeft != null) _missileLeft.Visible = left;
    }

    public void SetCockpitView(bool inside)
    {
        foreach (var part in _hiddenInside) part.Visible = !inside;
    }

    private static void MakeCanopyTransparent(Node model)
    {
        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not StandardMaterial3D m || m.ResourceName != "CanopyGlass") continue;
                var glass = (StandardMaterial3D)m.Duplicate();
                glass.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                glass.AlbedoColor = new Color(glass.AlbedoColor.R, glass.AlbedoColor.G, glass.AlbedoColor.B, 0.38f);
                mesh.SetSurfaceOverrideMaterial(i, glass);
            }
        }
    }

    private void Deflect(string name, float degrees)
    {
        if (!_parts.TryGetValue(name, out var p)) return;
        // 각 조종면의 로컬 X축이 힌지. + 각도 = 뒷전이 올라감(러더는 오른쪽)
        p.Node.Transform = p.Base * new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(degrees)), Vector3.Zero);
    }

    public void Apply(FlightModel m, float dt)
    {
        Transform = new Transform3D(new Basis(m.Attitude.ToGodot().Normalized()), m.Position.ToGodot());

        float k = MathF.Min(1, dt * 14);
        _surfacePitch += (m.StickPitch - _surfacePitch) * k;
        _surfaceRoll += (m.StickRoll - _surfaceRoll) * k;
        _surfaceYaw += (m.StickYaw - _surfaceYaw) * k;
        float flaps = m.Gear ? 10 : 0;
        Deflect("Stabilator_L", _surfacePitch * 16 - _surfaceRoll * 4);
        Deflect("Stabilator_R", _surfacePitch * 16 + _surfaceRoll * 4);
        Deflect("Flaperon_L", -_surfaceRoll * 22 - flaps);
        Deflect("Flaperon_R", _surfaceRoll * 22 - flaps);
        Deflect("Rudder", _surfaceYaw * 25);
        if (_gear != null) _gear.Visible = m.Gear;

        _flame.Visible = m.Throttle > 0.9f;
        _flame.Scale = new Vector3(1, 0.85f + GD.Randf() * 0.3f, 1);
    }
}

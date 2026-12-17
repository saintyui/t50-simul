using System;
using Godot;

namespace T50Sim;

// 링 표시: 다음 링은 진한 주황, 지난 링은 초록
public partial class CourseView : Node3D
{
    public Course Course = null!;
    private static readonly int Count = T50Sim.Course.Rings.Length;
    private StandardMaterial3D[] _materials = null!;

    public override void _Ready()
    {
        _materials = new StandardMaterial3D[Count];
        var torus = new TorusMesh { InnerRadius = 56, OuterRadius = 64, Rings = 48, RingSegments = 10 };
        for (int i = 0; i < Count; i++)
        {
            _materials[i] = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color("ffa21f"),
            };
            // TorusMesh는 축이 Y이므로 코스 방향으로 눕힌다
            var facing = Basis.LookingAt(T50Sim.Course.Direction(i).ToGodot(), Vector3.Up) * new Basis(Vector3.Right, MathF.PI / 2);
            AddChild(new MeshInstance3D
            {
                Mesh = torus, MaterialOverride = _materials[i],
                Transform = new Transform3D(facing, T50Sim.Course.Rings[i].ToGodot()),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    public void Sync()
    {
        for (int i = 0; i < Count; i++)
        {
            var colour = new Color(i < Course.Next ? "35d07f" : "ffa21f");
            _materials[i].AlbedoColor = new Color(colour, i == Course.Next ? 0.9f : 0.25f);
        }
    }
}

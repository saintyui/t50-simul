using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// 날개 끝 비행운: 하중(G)이나 받음각이 클 때 생기는 띠
public partial class Vapor : Node3D
{
    private const float Life = 1.6f;
    private const int MaxPoints = 160;

    private readonly record struct Sample(Vector3 Position, float Strength, float Born);

    private sealed class Trail
    {
        public System.Numerics.Vector3 Tip;
        public readonly List<Sample> Points = new();
        public readonly ImmediateMesh Mesh = new();
    }

    private readonly Trail[] _trails =
    {
        new() { Tip = new System.Numerics.Vector3(-4.62f, 0.05f, 1.8f) },
        new() { Tip = new System.Numerics.Vector3(4.62f, 0.05f, 1.8f) },
    };
    private float _clock;

    public override void _Ready()
    {
        var soft = new GradientTexture2D
        {
            Width = 64, Height = 4, FillFrom = Vector2.Zero, FillTo = new Vector2(1, 0),
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.3f, 0.5f, 0.7f, 1f },
                Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.9f), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.9f), new Color(1, 1, 1, 0) },
            },
        };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = soft,
        };
        foreach (var t in _trails)
            AddChild(new MeshInstance3D { Mesh = t.Mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Clear()
    {
        foreach (var t in _trails) { t.Points.Clear(); t.Mesh.ClearSurfaces(); }
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Sync(FlightModel m, float dt, Vector3 eye)
    {
        _clock += dt;
        float deg = MathF.PI / 180;
        float strength = m.OnGround || m.Velocity.Length() < 80 ? 0
            : MathF.Max(Smooth(2.5f, 5, MathF.Abs(m.GLoad)), Smooth(12 * deg, 22 * deg, MathF.Abs(m.Alpha)));

        foreach (var t in _trails)
        {
            var points = t.Points;
            if (!m.Crashed)
            {
                var p = (System.Numerics.Vector3.Transform(t.Tip, m.Attitude) + m.Position).ToGodot();
                if (points.Count > 0 && points[0].Position.DistanceTo(p) > 60) points.Clear();
                points.Insert(0, new Sample(p, strength, _clock));
            }
            while (points.Count > MaxPoints || (points.Count > 0 && _clock - points[^1].Born > Life)) points.RemoveAt(points.Count - 1);
            Draw(t, eye);
        }
    }

    // 카메라를 향하는 띠를 다시 만든다
    private void Draw(Trail trail, Vector3 eye)
    {
        var points = trail.Points;
        trail.Mesh.ClearSurfaces();
        int n = points.Count;
        bool visible = false;
        foreach (var s in points)
            if (s.Strength > 0.01f) { visible = true; break; }
        if (n < 2 || !visible) return;

        trail.Mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < n; i++)
        {
            var s = points[i];
            float age = (_clock - s.Born) / Life;
            var along = points[Math.Max(i - 1, 0)].Position - points[Math.Min(i + 1, n - 1)].Position;
            var toEye = eye - s.Position;
            var side = along.Cross(toEye).Normalized();
            float puffy = 0.6f * MathF.Sin(s.Born * 41) + 0.4f * MathF.Sin(s.Born * 97 + 1.3f);
            float width = (0.14f + age * 0.55f) * (1 + 0.45f * puffy * MathF.Min(1, age * 4));
            float alpha = s.Strength * MathF.Max(0, 1 - age) * (0.95f + 0.15f * puffy) * MathF.Min(1, i / 2f + 0.6f)
                * (0.2f + 0.8f * Smooth(14, 70, toEye.Length()));
            var colour = new Color(1, 1, 1, Math.Clamp(alpha, 0, 1));
            trail.Mesh.SurfaceSetColor(colour);
            trail.Mesh.SurfaceSetUV(new Vector2(0, 0));
            trail.Mesh.SurfaceAddVertex(s.Position + side * width);
            trail.Mesh.SurfaceSetColor(colour);
            trail.Mesh.SurfaceSetUV(new Vector2(1, 0));
            trail.Mesh.SurfaceAddVertex(s.Position - side * width);
        }
        trail.Mesh.SurfaceEnd();
    }
}

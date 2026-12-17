using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// 조종석. 기체가 수만 m 밖에 있어도 떨리지 않도록 원점에 둔 별도 3D 세계를 겹쳐 그린다.
public partial class Cockpit : Control
{
    public FlightModel Model = null!;
    public Combat Combat = null!;
    public Course Course = null!;
    public float LookYaw, LookPitch = Mathf.DegToRad(-15), Zoom = 1;

    private SubViewport _view = null!;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sun = null!;
    private CockpitHud _hud = null!;
    private Instruments _instruments = null!;
    private StandardMaterial3D _lamp = null!;
    private readonly Dictionary<string, (Node3D Node, Transform3D Base)> _parts = new();
    private readonly List<(SubViewport View, InstrumentScreen Canvas)> _screens = new();
    private float _clock;

    public Basis Look => Basis.FromEuler(new Vector3(LookPitch, LookYaw, 0));

    public void ResetLook() { LookYaw = 0; LookPitch = Mathf.DegToRad(-15); Zoom = 1; }

    public void Turn(Vector2 drag)
    {
        LookYaw = Math.Clamp(LookYaw + drag.X * 0.004f, -2.6f, 2.6f);
        LookPitch = Math.Clamp(LookPitch + drag.Y * 0.004f, -1.2f, 1.2f);
    }

    public void ZoomBy(float factor) => Zoom = Math.Clamp(Zoom * factor, 0.55f, 1.2f);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var container = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
        _view = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X };
        container.AddChild(_view);
        AddChild(container);
        container.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("5b86bd"), SkyHorizonColor = new Color("cfe0f2"),
            GroundHorizonColor = new Color("8a8577"), GroundBottomColor = new Color("2a2622"),
        };
        _view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0, 0, 0, 0),
                Sky = new Sky { SkyMaterial = sky },
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("cfe0ff"),
                AmbientLightEnergy = 0.6f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            },
        });
        _sun = new DirectionalLight3D { LightColor = new Color("ffe9c4"), LightEnergy = 1.0f };
        _view.AddChild(_sun);
        _camera = new Camera3D { Near = 0.02f, Far = 20, Fov = 74, Current = true };
        _view.AddChild(_camera);

        _instruments = new Instruments(Model, Combat, Course);
        var model = GD.Load<PackedScene>("res://assets/T50_cockpit.glb").Instantiate<Node3D>();
        _view.AddChild(model);
        Dress(model);

        _hud = new CockpitHud { Model = Model, Combat = Combat, Course = Course };
        AddChild(_hud);
    }

    private InstrumentScreen AddScreen(int width, int height, Action<InstrumentScreen> painter)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(width, height), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        var canvas = new InstrumentScreen { Painter = painter, Size = new Vector2(width, height) };
        view.AddChild(canvas);
        AddChild(view);
        _screens.Add((view, canvas));
        return canvas;
    }

    private static StandardMaterial3D Unshaded(Texture2D? texture, Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoTexture = texture, AlbedoColor = color,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    // 모델의 재질을 화면, 램프, HUD 유리, 음영으로 바꾸고 움직이는 부품을 찾는다
    private void Dress(Node3D model)
    {
        var painters = new Dictionary<string, (int W, int H, Action<InstrumentScreen> Paint)>
        {
            ["Scr_MFDL"] = (384, 384, _instruments.Attitude),
            ["Scr_MFDR"] = (384, 384, _instruments.Navigation),
            ["Scr_ADI"] = (192, 192, _instruments.Standby),
            ["Scr_ENG"] = (256, 196, _instruments.Engine),
            ["Scr_UFC"] = (400, 120, _instruments.UpFront),
        };
        var ao = GD.Load<Texture2D>("res://assets/cockpit_ao.jpg");
        _lamp = Unshaded(null, new Color("33e070"));

        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            string name = mesh.Name.ToString();
            if (painters.TryGetValue(name, out var p))
            {
                AddScreen(p.W, p.H, p.Paint);
                mesh.MaterialOverride = Unshaded(_screens[^1].View.GetTexture(), new Color(1, 1, 1));
            }
            else if (name == "Lamp_GEAR") mesh.MaterialOverride = _lamp;
            else if (name == "HudGlass")
                mesh.MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.44f, 0.85f, 0.69f, 0.09f), Roughness = 0.04f, Metallic = 0.6f,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                };
            else if (name == "Labels" && mesh.GetActiveMaterial(0) is StandardMaterial3D label)
            {
                var lit = Unshaded(label.AlbedoTexture, new Color(1, 1, 1));
                lit.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                mesh.MaterialOverride = lit;
            }
            else if (name == "Static")
            {
                for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                {
                    if (mesh.GetActiveMaterial(i) is not StandardMaterial3D source) continue;
                    var shaded = (StandardMaterial3D)source.Duplicate();
                    shaded.AOEnabled = true;
                    shaded.AOTexture = ao;
                    shaded.AOTextureChannel = BaseMaterial3D.TextureChannel.Red;
                    shaded.AOLightAffect = 0.6f;
                    mesh.SetSurfaceOverrideMaterial(i, shaded);
                }
            }
        }
        foreach (var name in new[] { "Needle_SPD", "Needle_ALT", "Needle_VSI", "Stick", "Throttle" })
            if (model.FindChild(name, true, false) is Node3D part) _parts[name] = (part, part.Transform);
    }

    private void Pose(string name, Basis turn)
    {
        if (_parts.TryGetValue(name, out var p)) p.Node.Transform = p.Base * new Transform3D(turn, Vector3.Zero);
    }

    private void Needle(string name, float fraction) => Pose(name, new Basis(Vector3.Back, -fraction * Mathf.Tau));

    public void Tick(Basis attitude, Basis worldSun, float dt)
    {
        _camera.Transform = new Transform3D(Look, Vector3.Zero);
        _camera.Fov = 74 * Zoom;
        _sun.Transform = new Transform3D(attitude.Inverse() * worldSun, Vector3.Zero);

        float feet = Model.Feet, fpm = Model.Velocity.Y * 196.85f;
        Needle("Needle_SPD", Math.Clamp(Model.Knots, 0, 599) / 600);
        Needle("Needle_ALT", feet % 10000 / 10000);
        Needle("Needle_VSI", Math.Clamp(fpm / 1000, -6, 6) / 24);
        Pose("Stick", new Basis(Vector3.Right, Model.StickPitch * 0.2f) * new Basis(Vector3.Back, -Model.StickRoll * 0.2f));
        Pose("Throttle", new Basis(Vector3.Right, -(Model.Throttle - 0.45f) * 0.6f));
        _lamp.AlbedoColor = Model.Gear ? new Color("33e070") : new Color("14301f");

        _clock += dt;
        if (_clock > 0.05f)
        {
            _clock = 0;
            foreach (var (view, canvas) in _screens)
            {
                canvas.QueueRedraw();
                view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            }
        }
        _hud.Follow(_camera);
    }
}

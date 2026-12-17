using System;
using Godot;

namespace T50Sim;

// 하늘, 햇빛, 지형, 바다, 활주로, 구름을 코드로 만든다
public static class WorldBuilder
{
    private static readonly Random Rnd = new(7);
    private static float Next(float min, float max) => min + (float)Rnd.NextDouble() * (max - min);

    private static readonly Vector3 SunAngles = new(-55, 55, 0);
    public static Basis SunBasis => Basis.FromEuler(SunAngles * (MathF.PI / 180));

    public static Node3D Build()
    {
        var root = new Node3D { Name = "World" };
        AddSky(root);
        AddTerrain(root);
        AddSea(root);
        AddRunway(root);
        AddClouds(root);
        return root;
    }

    private static void AddSky(Node3D root)
    {
        var horizon = new Color("b4d0e8");
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color("14427a"), SkyHorizonColor = horizon,
            GroundHorizonColor = horizon, GroundBottomColor = new Color("5a6b45"),
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogDepthBegin = 3500, FogDepthEnd = 25000,
            FogLightColor = horizon, FogSkyAffect = 0,
        };
        root.AddChild(new WorldEnvironment { Environment = env });
        root.AddChild(new DirectionalLight3D
        {
            RotationDegrees = SunAngles, LightColor = new Color("fff2dd"), LightEnergy = 1.1f,
            ShadowEnabled = true, DirectionalShadowMaxDistance = 150,
        });
    }

    private static ImageTexture FieldTexture()
    {
        var img = Image.CreateEmpty(512, 512, false, Image.Format.Rgba8);
        img.Fill(new Color("6f8b4c"));
        string[] colors = { "7c9a52", "65823f", "8a9a5b", "9a9060", "5c7a45", "748f57" };
        for (int i = 0; i < 260; i++)
            img.FillRect(new Rect2I(Rnd.Next(16) * 32, Rnd.Next(16) * 32, 32 * (1 + Rnd.Next(3)) - 2, 32 * (1 + Rnd.Next(2)) - 2),
                new Color(colors[Rnd.Next(colors.Length)]));
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static MeshInstance3D Triangles(Vector3[] vertices, Vector3[] normals, Vector2[] uvs, Color[] colors, int[] indices, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = material };
    }

    private static void AddTerrain(Node3D root)
    {
        const int nx = 320, nz = 240;
        const float size = 48000;
        var v = new Vector3[(nx + 1) * (nz + 1)];
        var n = new Vector3[v.Length];
        var uv = new Vector2[v.Length];
        var c = new Color[v.Length];
        var idx = new int[nx * nz * 6];
        for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
            {
                int k = j * (nx + 1) + i;
                float x = -size / 2 + size * i / nx, z = -size / 2 + size * j / nz;
                float h = Land.Height(x, z);
                v[k] = new Vector3(x, h == Land.Sea ? -40 : h, z);
                float dx = Land.Height(x + 40, z) - Land.Height(x - 40, z), dz = Land.Height(x, z + 40) - Land.Height(x, z - 40);
                n[k] = new Vector3(-dx, 80, -dz).Normalized();
                uv[k] = new Vector2(x, z) / 1600;
                c[k] = new Color(1, 1, 1).Lerp(new Color(0.75f, 0.68f, 0.58f), Land.Smooth(60, 480, h));
            }
        int t = 0;
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                int a = j * (nx + 1) + i, b = a + 1, d = a + nx + 1, e = d + 1;
                idx[t++] = a; idx[t++] = b; idx[t++] = d;
                idx[t++] = b; idx[t++] = e; idx[t++] = d;
            }
        var material = new StandardMaterial3D
        {
            AlbedoTexture = FieldTexture(), VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1,
        };
        root.AddChild(Triangles(v, n, uv, c, idx, material));
    }

    private static void AddSea(Node3D root)
    {
        var water = new StandardMaterial3D { AlbedoColor = new Color("124a6e"), Roughness = 0.45f };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(48000, 48000) },
            MaterialOverride = water, Position = new Vector3(0, Land.Sea, 0),
        });
        AddCoastStrip(root, -220, -8, 0.4f, new Color("c9b98a"));   // 모래사장
        AddCoastStrip(root, -8, 24, -1.3f, new Color("e8f4f4"));    // 파도 선
    }

    private static void AddCoastStrip(Node3D root, float from, float to, float height, Color color)
    {
        const int count = 1600;
        var v = new Vector3[(count + 1) * 2];
        var n = new Vector3[v.Length];
        var uv = new Vector2[v.Length];
        var c = new Color[v.Length];
        var idx = new int[count * 6];
        for (int i = 0; i <= count; i++)
        {
            float z = -24000 + i * 30, x = Land.Coast(z);
            v[i * 2] = new Vector3(x + from, height, z);
            v[i * 2 + 1] = new Vector3(x + to, height, z);
            n[i * 2] = n[i * 2 + 1] = Vector3.Up;
            c[i * 2] = c[i * 2 + 1] = color;
            if (i == count) continue;
            int a = i * 2, t = i * 6;
            idx[t] = a; idx[t + 1] = a + 1; idx[t + 2] = a + 2;
            idx[t + 3] = a + 1; idx[t + 4] = a + 3; idx[t + 5] = a + 2;
        }
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        root.AddChild(Triangles(v, n, uv, c, idx, material));
    }

    private static void Flat(Node3D root, float width, float length, Color color, float x, float y, float z) =>
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(width, length) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.95f },
            Position = new Vector3(x, y, z),
        });

    private static void AddRunway(Node3D root)
    {
        var white = new Color("e6e6e6");
        Flat(root, Land.RunwayWidth, Land.RunwayLength, new Color("45484c"), 0, 0.05f, 0);
        for (float z = -Land.RunwayLength / 2 + 100; z < Land.RunwayLength / 2 - 100; z += 60)
            Flat(root, 0.9f, 30, white, 0, 0.09f, z);
        foreach (float end in new[] { -1f, 1f })
            for (int i = -5; i <= 5; i++)
                if (i != 0) Flat(root, 2, 30, white, i * 3.6f, 0.09f, end * (Land.RunwayLength / 2 - 25));
        Flat(root, 0.6f, Land.RunwayLength, white, -Land.RunwayWidth / 2 + 1, 0.09f, 0);
        Flat(root, 0.6f, Land.RunwayLength, white, Land.RunwayWidth / 2 - 1, 0.09f, 0);
    }

    private static ImageTexture CloudTexture()
    {
        const int w = 128, h = 96;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        var alpha = new float[w, h];
        for (int b = 0; b < 40; b++)
        {
            float u = Next(-0.5f, 0.5f), radius = 9 + Next(0, 15) * (1 - MathF.Abs(u));
            float cx = 64 + u * 85, cy = 60 - Next(0, 31) * (1 - 2 * MathF.Abs(u));
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    float d = MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / radius;
                    float a = 0.55f * (1 - Land.Smooth(0.3f, 1, d));
                    alpha[x, y] = alpha[x, y] + a * (1 - alpha[x, y]);
                }
        }
        var light = new Color(1, 0.98f, 0.95f);
        var shade = new Color(0.62f, 0.69f, 0.8f);
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                var color = light.Lerp(shade, Land.Smooth(24, 82, y));
                img.SetPixel(x, y, new Color(color.R, color.G, color.B, alpha[x, y]));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static void AddClouds(Node3D root)
    {
        const int groups = 55, perGroup = 5;
        var material = new StandardMaterial3D
        {
            AlbedoTexture = CloudTexture(),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            BillboardKeepScale = true,
        };
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D };
        mm.Mesh = new QuadMesh { Size = new Vector2(1, 0.75f), Material = material };
        mm.InstanceCount = groups * perGroup;
        int i = 0;
        for (int g = 0; g < groups; g++)
        {
            var centre = new Vector3(Next(-11000, 11000), Next(1150, 2150), Next(-11000, 11000));
            for (int j = 0; j < perGroup; j++)
            {
                float s = 700 * Next(0.6f, 1.3f);
                var offset = new Vector3(Next(-350, 350), Next(-200, 450), Next(-350, 350));
                mm.SetInstanceTransform(i++, new Transform3D(Basis.FromScale(new Vector3(s, s, s)), centre + offset));
            }
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}

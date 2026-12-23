using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// The pieces on the table, as the art direction has them (docs/art/direction-artistique.md):
/// painted miniatures on round bases, with a thin ink line. A figure's parts carry
/// materials named for what they are — Skin, Coat, Metal… — and are painted here by
/// that name, so a model never brings its own look into the game.
/// </summary>
public static class Miniature
{
    /// <summary>
    /// One paint per part: its colour, how much it shines like metal, how much it burns.
    /// What glows has no ink line; <c>Clear</c> is glass, seen through.
    /// </summary>
    public readonly record struct Paint(Color Colour, float Shine = 0f, float Glow = 0f, bool Clear = false, float Wash = 0.8f);

    /// <summary>Least thickness of the ink line, in metres; from afar the shader holds it
    /// to a width in pixels instead.</summary>
    public const float InkThickness = 0.009f;

    public const float ExplorerBase = 0.27f;

    public const float GuardianBase = 0.4f;

    /// <summary>How high a figure stands on its base (tools/blender/props.py, <c>base</c>).</summary>
    private const float BaseHeight = 0.075f;

    private static Paint Of(string hex, float shine = 0f, float glow = 0f, bool clear = false, float wash = 0.8f) => new(new Color(hex), shine, glow, clear, wash);

    public static readonly IReadOnlyDictionary<string, Paint> Paints = new Dictionary<string, Paint>
    {
        // People.
        ["Skin"] = Of("e8ab84"), ["SkinTan"] = Of("c47f52"), ["SkinDark"] = Of("8a5236"), ["Lips"] = Of("c4605a", wash: 0.15f),
        ["Eye"] = Of("fffaf0", wash: 0.1f), ["Pupil"] = Of("22161a", wash: 0f),
        ["Hair"] = Of("6b4127"), ["HairBlack"] = Of("33283a"), ["HairRed"] = Of("b8502a"), ["HairBlond"] = Of("d9a24a"), ["HairGrey"] = Of("b9b3ad"),
        // What they wear. The coat is the seat's own colour; everything else stays off it.
        ["Coat"] = Of("b89a68"), ["Cloth"] = Of("4a5273"), ["Khaki"] = Of("8c7a55"), ["Linen"] = Of("e6d8b8"), ["Canvas"] = Of("a89468"),
        ["Olive"] = Of("69703f"), ["Wine"] = Of("7d2438"), ["Accent"] = Of("bf3a2b"), ["Felt"] = Of("5a3d33"), ["Fur"] = Of("d8c7a8"),
        ["Leather"] = Of("8e5330"), ["LeatherDark"] = Of("543527"), ["Boot"] = Of("6b4029"), ["Sole"] = Of("2e2222"),
        // What they carry.
        ["Steel"] = Of("a9b2bd", 0.9f), ["Iron"] = Of("5b5a63", 0.6f), ["Brass"] = Of("b9803a", 0.8f), ["Gold"] = Of("e0a02e", 1f), ["Metal"] = Of("a9b2bd", 0.9f),
        ["Wood"] = Of("8a5a34"), ["Rope"] = Of("c2a068"), ["Paper"] = Of("ecdcb4"), ["Leaf"] = Of("6d9440"), ["Stone"] = Of("a0938c"),
        ["Glass"] = Of("bfe6e4", 1f, 0f, clear: true), ["Potion"] = Of("58e08a", 0f, 1.6f),
        // The temple's own.
        ["Obsidian"] = Of("4a4058", 0.35f), ["Armor"] = Of("6f6276", 0.1f), ["Ash"] = Of("3a3240"), ["Bone"] = Of("ead9b0"),
        ["Flame"] = Of("ffb13d", 0f, 3.2f), ["Ember"] = Of("ff5a1c", 0f, 3f), ["Glyph"] = Of("ff7a28", 0f, 1.8f), ["Rune"] = Of("a45cff", 0f, 1.7f), ["GoldGlow"] = Of("ffc24a", 0f, 1.7f),
        // The pieces' bases: Seat takes the player's colour.
        ["BaseRim"] = Of("2b222a"), ["Seat"] = Of("8d7f86"),
    };

    private const string Base = "res://resources/models/props/base.glb";

    public const string Key = "res://resources/models/props/key.glb";

    public const string Artefact = "res://resources/models/props/artefact.glb";

    public const string ConsolidationMarker = "res://resources/models/props/marker_consolidation.glb";

    public const string DemolitionMarker = "res://resources/models/props/marker_demolition.glb";

    public const string ShieldMarker = "res://resources/models/props/marker_shield.glb";

    private static readonly Dictionary<string, PackedScene> Figures = [];

    /// <summary>A piece that stands on no base — the Key, the Artefact — painted like the rest.</summary>
    public static Node3D Piece(string path, Color? livery = null)
    {
        if (!Figures.TryGetValue(path, out var scene))
        {
            Figures[path] = scene = GD.Load<PackedScene>(path);
        }

        var piece = scene.Instantiate<Node3D>();
        Dress(piece, livery);
        return piece;
    }

    private static readonly Dictionary<(string Part, Color? Livery), Material> Painted = [];

    /// <summary>
    /// A figure standing on its base, painted. <paramref name="livery"/> repaints the
    /// coat in a seat's colour; <paramref name="ring"/> paints the top of the base, as
    /// board games colour their pawns' bases — seen from above, a figure is a few
    /// pixels tall and the base is what says whose it is.
    /// </summary>
    public static Node3D Stand(string figure, float baseRadius, Color? livery = null, Color? ring = null)
    {
        var stand = new Node3D();

        var plinth = Piece(Base, ring);
        plinth.Name = "Base";
        plinth.Scale = new Vector3(baseRadius, 1f, baseRadius);
        stand.AddChild(plinth);

        if (ring is { } seat)
        {
            // Around the base, on the floor: the one mark the figure cannot stand over.
            stand.AddChild(new MeshInstance3D
            {
                Name = "Ring",
                Mesh = Halo,
                MaterialOverride = GlowFor(seat),
                Scale = Vector3.One * (baseRadius * 2f + 0.34f),
                Position = new Vector3(0f, 0.022f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        if (!Figures.TryGetValue(figure, out var scene))
        {
            Figures[figure] = scene = GD.Load<PackedScene>(figure);
        }

        var model = scene.Instantiate<Node3D>();
        model.Name = "Figure";
        model.Position = new Vector3(0f, BaseHeight, 0f);
        stand.AddChild(model);
        Dress(model, livery);

        return stand;
    }

    /// <summary>The light a figure is shown in on its own, on a card: a warm lamp in front,
    /// a cold one behind, nothing around.</summary>
    public static void Studio(Node view)
    {
        view.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-42f, 38f, 0f),
            LightColor = new Color(1f, 0.88f, 0.74f),
            LightEnergy = 1.7f,
            ShadowEnabled = true,
        });
        view.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-25f, 205f, 0f),
            LightColor = new Color(0.5f, 0.6f, 1f),
            LightEnergy = 0.9f,
        });
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.62f, 0.55f, 0.75f),
                AmbientLightEnergy = 0.7f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
                TonemapExposure = 1.25f,
                AdjustmentEnabled = true,
                AdjustmentSaturation = 1.25f,
            },
        });
    }

    /// <summary>Paints every part of a figure by the name of its material.</summary>
    public static void Dress(Node node, Color? livery = null)
    {
        if (node is MeshInstance3D mesh && mesh.Mesh is { } shape)
        {
            for (var surface = 0; surface < shape.GetSurfaceCount(); surface++)
            {
                var part = shape.SurfaceGetMaterial(surface)?.ResourceName ?? "";

                if (Paints.ContainsKey(part))
                {
                    mesh.SetSurfaceOverrideMaterial(surface, PaintFor(part, part is "Coat" or "Seat" ? livery : null));
                }
                else
                {
                    GD.PushWarning($"Pas de peinture pour « {part} » ({mesh.Name}).");
                }
            }
        }

        foreach (var child in node.GetChildren())
        {
            Dress(child, livery);
        }
    }

    /// <summary>The chosen look for one part: painted, inked unless it glows.</summary>
    public static Material PaintFor(string part, Color? livery = null)
    {
        if (Painted.TryGetValue((part, livery), out var cached))
        {
            return cached;
        }

        var paint = Paints[part];

        if (paint.Clear)
        {
            return Painted[(part, livery)] = new StandardMaterial3D
            {
                AlbedoColor = paint.Colour with { A = 0.34f },
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.08f,
                RimEnabled = true,
                Rim = 0.9f,
            };
        }

        // The seat's colour as cloth: a little deeper than on paper, so its folds can be lit.
        var colour = livery is { } seat ? seat.Lerp(paint.Colour, 0.12f).Darkened(0.06f) : paint.Colour;

        var material = new ShaderMaterial { Shader = PaintedMini };
        material.SetShaderParameter("albedo", colour);
        material.SetShaderParameter("shine", paint.Shine);
        material.SetShaderParameter("wash", paint.Wash);
        material.SetShaderParameter("emission", colour * paint.Glow);

        if (paint.Glow == 0f)
        {
            material.NextPass = Ink;
        }

        return Painted[(part, livery)] = material;
    }

    private static readonly Dictionary<Color, Material> Glows = [];

    private static readonly QuadMesh Halo = new() { Size = Vector2.One, Orientation = PlaneMesh.OrientationEnum.Y };

    /// <summary>The ring on the floor round a base: bright enough to find from above.</summary>
    private static Material GlowFor(Color colour)
    {
        if (Glows.TryGetValue(colour, out var glow))
        {
            return glow;
        }

        var ring = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/seat_ring.gdshader") };
        ring.SetShaderParameter("tint", colour);
        return Glows[colour] = ring;
    }

    private static Shader PaintedMini => GD.Load<Shader>("res://resources/shaders/styles/painted_mini.gdshader");

    private static readonly ShaderMaterial Ink = MakeInk();

    private static ShaderMaterial MakeInk()
    {
        var ink = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/styles/ink_outline.gdshader") };
        ink.SetShaderParameter("thickness", InkThickness);
        return ink;
    }
}

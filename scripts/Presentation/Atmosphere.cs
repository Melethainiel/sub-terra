using Godot;
using SubTerra.App;

namespace SubTerra.Presentation;

/// <summary>
/// The air the temple is seen through, and the pen it is drawn with: bounced light,
/// mist, glow, and the ink laid over the whole picture. One place for every screen that
/// shows the 3D world — the table, the accueil, the dev benches — so they are the same
/// world, and so the quality chosen in Réglages reaches all of them.
/// </summary>
public partial class Atmosphere : Node3D
{
    private WorldEnvironment _world = null!;

    private MeshInstance3D _ink = null!;

    /// <summary>Inside a gallery the mist is thick and the light bounces close; from above
    /// it would only veil the board.</summary>
    private bool _inside;

    public static Atmosphere In(Node parent)
    {
        var made = new Atmosphere { Name = "Atmosphere" };
        parent.AddChild(made);
        return made;
    }

    public override void _Ready()
    {
        _world = new WorldEnvironment { Environment = new Godot.Environment() };
        AddChild(_world);

        _ink = new MeshInstance3D
        {
            Name = "Ink",
            Mesh = new QuadMesh { Size = new Vector2(2f, 2f) },
            MaterialOverride = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://resources/shaders/ink_screen.gdshader"),
                // Over the solid world, under whatever is see-through: flames, mist, hints.
                RenderPriority = -100,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The shader pins it to the screen; the box only keeps it from being culled.
            CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f),
        };
        AddChild(_ink);

        Settings.QualityChanged += Dress;
        Dress();
    }

    public override void _ExitTree() => Settings.QualityChanged -= Dress;

    /// <summary>Steps inside the temple, or back up above it.</summary>
    public void Enter(bool inside)
    {
        if (_inside != inside)
        {
            _inside = inside;
            Dress();
        }
    }

    private void Dress()
    {
        var quality = Settings.Quality;
        var air = _world.Environment;

        air.BackgroundMode = Godot.Environment.BGMode.Color;
        air.BackgroundColor = new Color(0.045f, 0.022f, 0.032f);

        // Cold violet in the shadows, against fire everywhere else: that pull is what
        // keeps the rock from going to one flat brown.
        air.AmbientLightSource = Godot.Environment.AmbientSource.Color;
        air.AmbientLightColor = new Color(0.5f, 0.42f, 0.72f);
        air.AmbientLightEnergy = _inside ? 0.45f : 0.6f;

        air.TonemapMode = Godot.Environment.ToneMapper.Agx;
        air.TonemapExposure = _inside ? 1.1f : 1.2f;
        air.AdjustmentEnabled = true;
        air.AdjustmentContrast = 1.08f;
        air.AdjustmentSaturation = 1.22f;

        air.GlowEnabled = true;
        air.GlowIntensity = 0.55f;
        air.GlowBloom = 0.04f;
        air.GlowHdrThreshold = 1.1f;
        air.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen;

        air.SsaoEnabled = quality >= Settings.QualityLevel.Medium;
        air.SsaoRadius = 0.7f;
        air.SsaoIntensity = 2.2f;
        air.SsaoLightAffect = 0.2f;

        air.SsilEnabled = quality == Settings.QualityLevel.High;
        air.SsilRadius = 3f;
        air.SsilIntensity = 1.1f;

        // Light traced through a distance field of the scene: lava and torches truly light
        // the rock around them, round corners included.
        air.SdfgiEnabled = quality == Settings.QualityLevel.High;
        air.SdfgiCascades = 4;
        air.SdfgiMinCellSize = 0.12f;
        air.SdfgiEnergy = _inside ? 0.4f : 0.9f;
        air.SdfgiBounceFeedback = 0.25f;
        air.SdfgiReadSkyLight = false;
        air.SdfgiUseOcclusion = true;

        air.SsrEnabled = quality == Settings.QualityLevel.High;
        air.SsrMaxSteps = 48;

        air.FogEnabled = true;
        air.FogLightColor = new Color(0.36f, 0.13f, 0.1f);
        air.FogLightEnergy = _inside ? 0.5f : 0.35f;
        air.FogDensity = _inside ? 0.03f : 0.004f;
        air.FogSkyAffect = 0f;

        air.VolumetricFogEnabled = _inside && quality >= Settings.QualityLevel.Medium;
        air.VolumetricFogDensity = 0.03f;
        air.VolumetricFogAlbedo = new Color(0.85f, 0.72f, 0.7f);
        air.VolumetricFogLength = 24f;
        air.VolumetricFogAmbientInject = 0.2f;
        air.VolumetricFogGIInject = 0.6f;
    }
}

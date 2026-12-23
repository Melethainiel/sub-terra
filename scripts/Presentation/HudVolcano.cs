using Godot;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// The Volcano's track on the expedition's sheet: how far the eruption marker has come, what
/// state the mountain is in, and whether the curse is on the party.
/// </summary>
public partial class Hud
{
    private ShaderMaterial _lava = null!;
    private Label _volcanoState = null!;
    private Control _curse = null!;

    /// <summary>Where the marker started this game — the fullest the gauge ever gets.</summary>
    private int _eruptionStart;

    private Control BuildVolcano()
    {
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 3);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(Paper.Icon("volcano", 40f));
        column.AddChild(row);

        var beside = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        beside.AddThemeConstantOverride("separation", 2);
        row.AddChild(beside);

        _volcanoState = Paper.Title("", 17);
        _volcanoState.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        beside.AddChild(_volcanoState);

        _lava = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/lava_gauge.gdshader") };
        var gauge = new Control { CustomMinimumSize = new Vector2(0f, 17f), MouseFilter = Control.MouseFilterEnum.Ignore };
        var track = new ColorRect { Material = _lava, MouseFilter = Control.MouseFilterEnum.Ignore };
        track.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 1);
        gauge.AddChild(track);
        var rim = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        rim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        rim.AddThemeStyleboxOverride("panel", new InkedBox { Fill = Colors.Transparent, Line = Paper.BorderLine, Width = 3f, Radius = 3f });
        gauge.AddChild(rim);
        beside.AddChild(gauge);

        var curse = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        curse.AddThemeConstantOverride("separation", 6);
        curse.AddChild(Paper.Icon("guardian", 26f));
        var words = Paper.Text("Maudits : deux dés de Péril par tour, l'Éruption avance double.", 14, Paper.Sienna, wrap: true);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        curse.AddChild(words);
        column.AddChild(curse);
        _curse = curse;

        return column;
    }

    private void ShowVolcano(GameState game)
    {
        _eruptionStart = Math.Max(_eruptionStart, game.EruptionCountdown);
        var burnt = _eruptionStart == 0 ? 1f : 1f - (float)game.EruptionCountdown / _eruptionStart;
        _lava.SetShaderParameter("progress", game.HasErupted ? 1f : burnt);

        _volcanoState.Text = game switch
        {
            { HasErupted: true } => "En éruption : la lave gagne le Temple !",
            { IsVolcanoReady: true } => "Prêt à exploser à la prochaine Lave",
            _ => $"Éruption dans {game.EruptionCountdown} cases",
        };

        _curse.Visible = game.IsCursed;
    }
}

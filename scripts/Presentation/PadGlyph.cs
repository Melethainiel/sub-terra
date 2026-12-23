using Godot;

namespace SubTerra.Presentation;

/// <summary>What a pad has to press or push, by where it is rather than by what is
/// printed on it.</summary>
public enum PadButton
{
    A,
    B,
    X,
    Y,
    LeftShoulder,
    RightShoulder,
    LeftTrigger,
    RightTrigger,
    Cross,
    RightStick,
    Start,
    Select,
}

/// <summary>Whose pad it is: they do not print the same signs.</summary>
public enum PadMake
{
    Xbox,
    Deck,
    PlayStation,
}

/// <summary>What some buttons do, in a word or two.</summary>
public sealed record PadHint(string Words, params PadButton[] Buttons);

/// <summary>
/// A pad's button, drawn as it looks on the pad in hand and inked like everything else.
/// Drawn rather than written: the typefaces have none of these signs.
/// </summary>
public partial class PadGlyph : Control
{
    /// <summary>What the whole game can be done with, for the help and the Réglages.</summary>
    public static readonly IReadOnlyList<PadHint> Commands =
    [
        new("Passer d'une carte à l'autre (ou à la croix)", PadButton.LeftShoulder, PadButton.RightShoulder),
        new("Prendre la carte, puis viser à la croix ou au stick gauche", PadButton.A, PadButton.Cross),
        new("Jouer sur la case visée, ou répondre", PadButton.A),
        new("Reposer la carte / revenir à la vue du dessus", PadButton.B),
        new("Maintenu : finir le tour. Pendant Courir : partir tout de suite", PadButton.Y),
        new("Changer de vue", PadButton.X),
        new("Regarder autour, ou déplacer la vue zoomée", PadButton.RightStick),
        new("Zoomer la vue du dessus", PadButton.LeftTrigger, PadButton.RightTrigger),
        new("Aide", PadButton.Select),
        new("Menu de partie", PadButton.Start),
    ];

    private readonly PadButton _button;

    private readonly float _size;

    private PadGlyph(PadButton button, float size)
    {
        _button = button;
        _size = size;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(IsWide ? size * 1.45f : size, size);
    }

    /// <summary>For Godot, which rebuilds the scripts it reloads with nothing in hand.</summary>
    private PadGlyph()
        : this(PadButton.A, 20f)
    {
    }

    public static PadGlyph Make(PadButton button, float size = 22f) => new(button, size);

    /// <summary>Buttons and what they do, in a line.</summary>
    public static Control Legend(IEnumerable<PadHint> hints, int size = 16)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 20);

        foreach (var hint in hints)
        {
            var piece = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            piece.AddThemeConstantOverride("separation", 6);

            foreach (var button in hint.Buttons)
            {
                piece.AddChild(Make(button, size * 1.4f));
            }

            piece.AddChild(Paper.Text(hint.Words, size));
            row.AddChild(piece);
        }

        return row;
    }

    private bool IsWide => _button is PadButton.LeftShoulder or PadButton.RightShoulder or PadButton.LeftTrigger or PadButton.RightTrigger;

    public override void _Draw()
    {
        var middle = Size / 2f;
        var radius = _size / 2f - 1f;
        var line = Mathf.Max(_size / 11f, 1.5f);

        switch (_button)
        {
            case PadButton.A or PadButton.B or PadButton.X or PadButton.Y:
                DrawCircle(middle, radius, Paper.Ink, antialiased: true);

                if (Pad.Make == PadMake.PlayStation)
                {
                    DrawShape(middle, radius * 0.5f, line);
                }
                else
                {
                    Write(_button.ToString(), 0.78f, Paper.CardSpine);
                }

                break;

            case PadButton.LeftShoulder or PadButton.RightShoulder or PadButton.LeftTrigger or PadButton.RightTrigger:
                var cap = Paper.CardStyle(bg: Paper.Ink, borderWidth: 0f, radius: _size * 0.3f);
                DrawStyleBox(cap, new Rect2(Vector2.Zero, Size));
                Write(Mark(), 0.62f, Paper.CardSpine);
                break;

            case PadButton.Cross:
                var arm = _size * 0.3f;
                DrawRect(new Rect2(middle.X - arm / 2f, middle.Y - radius, arm, radius * 2f), Paper.Ink);
                DrawRect(new Rect2(middle.X - radius, middle.Y - arm / 2f, radius * 2f, arm), Paper.Ink);
                break;

            case PadButton.RightStick:
                DrawArc(middle, radius - line / 2f, 0f, Mathf.Tau, 32, Paper.Ink, line, antialiased: true);
                DrawCircle(middle, radius * 0.66f, Paper.Ink, antialiased: true);
                Write("R", 0.55f, Paper.CardSpine);
                break;

            case PadButton.Start:
                DrawCircle(middle, radius, Paper.Ink, antialiased: true);

                foreach (var row in new[] { -1f, 0f, 1f })
                {
                    var at = middle + new Vector2(0f, row * radius * 0.42f);
                    DrawLine(at - new Vector2(radius * 0.5f, 0f), at + new Vector2(radius * 0.5f, 0f), Paper.CardSpine, line);
                }

                break;

            case PadButton.Select:
                DrawCircle(middle, radius, Paper.Ink, antialiased: true);
                var pane = Vector2.One * radius * 0.72f;
                DrawRect(new Rect2(middle - pane * 0.8f, pane), Paper.CardSpine, filled: false, width: line * 0.8f);
                DrawRect(new Rect2(middle - pane * 0.2f, pane), Paper.CardSpine);
                break;
        }
    }

    private string Mark() => (_button, Pad.Make) switch
    {
        (PadButton.LeftShoulder, PadMake.Xbox) => "LB",
        (PadButton.RightShoulder, PadMake.Xbox) => "RB",
        (PadButton.LeftTrigger, PadMake.Xbox) => "LT",
        (PadButton.RightTrigger, PadMake.Xbox) => "RT",
        (PadButton.LeftShoulder, _) => "L1",
        (PadButton.RightShoulder, _) => "R1",
        (PadButton.LeftTrigger, _) => "L2",
        _ => "R2",
    };

    /// <summary>A letter in the middle, as tall as a part of the whole.</summary>
    private void Write(string mark, float part, Color colour)
    {
        var size = Mathf.RoundToInt(_size * part);
        var wide = Paper.Bold.GetStringSize(mark, fontSize: size).X;
        var tall = Paper.Bold.GetAscent(size) - Paper.Bold.GetDescent(size);
        DrawString(Paper.Bold, new Vector2((Size.X - wide) / 2f, (Size.Y + tall) / 2f), mark, fontSize: size, modulate: colour);
    }

    /// <summary>The four signs of a PlayStation pad, where the four letters are elsewhere.</summary>
    private void DrawShape(Vector2 at, float reach, float line)
    {
        switch (_button)
        {
            case PadButton.A:
                DrawLine(at + new Vector2(-reach, -reach), at + new Vector2(reach, reach), Paper.CardSpine, line, antialiased: true);
                DrawLine(at + new Vector2(reach, -reach), at + new Vector2(-reach, reach), Paper.CardSpine, line, antialiased: true);
                break;

            case PadButton.B:
                DrawArc(at, reach, 0f, Mathf.Tau, 24, Paper.CardSpine, line, antialiased: true);
                break;

            case PadButton.X:
                DrawRect(new Rect2(at - Vector2.One * reach * 0.9f, Vector2.One * reach * 1.8f), Paper.CardSpine, filled: false, width: line);
                break;

            default:
                Vector2[] corners = [new(0f, -reach * 1.1f), new(reach, reach * 0.7f), new(-reach, reach * 0.7f), new(0f, -reach * 1.1f)];
                DrawPolyline([.. corners.Select(corner => at + corner)], Paper.CardSpine, line, antialiased: true);
                break;
        }
    }
}

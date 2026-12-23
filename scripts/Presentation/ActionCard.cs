using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// One action in the hand along the bottom of the screen: its picture, its name, what it
/// costs in the corner and the key that also plays it. It lifts under the pointer, or when
/// the pad has come to it, and stands clear of the row while it waits for a cell to be
/// pointed at.
/// </summary>
public partial class ActionCard : Button
{
    public const float CardWidth = 82f;

    public const float CardHeight = 116f;

    private const float HoverLift = 7f;

    private const float ArmedLift = 16f;

    private PanelContainer _face = null!;

    private Color _accent;

    private Tween? _moving;

    private bool _armed;

    private bool _chosen;

    private Control _key = null!;

    /// <summary>Whether the card is out of the hand, waiting on a target.</summary>
    public bool Armed
    {
        get => _armed;
        set
        {
            _armed = value;
            Settle();
        }
    }

    /// <summary>Whether it is the one the pad has come to: what A would play.</summary>
    public bool Chosen
    {
        get => _chosen;
        set
        {
            _chosen = value;
            Settle();
        }
    }

    /// <summary>Whether the key that plays it is printed on it.</summary>
    public bool ShowsKey
    {
        set => _key.Visible = value;
    }

    /// <summary>Whether it can be played right now.</summary>
    public bool Playable
    {
        get => !Disabled;
        set
        {
            Disabled = !value;
            Settle();
        }
    }

    public static ActionCard Make(string name, string icon, string cost, string key, Color accent)
    {
        var card = new ActionCard
        {
            _accent = accent,
            CustomMinimumSize = new Vector2(CardWidth, CardHeight),
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };

        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
        {
            card.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        }

        card._face = new PanelContainer { Material = Paper.Grain, Size = card.CustomMinimumSize, MouseFilter = MouseFilterEnum.Ignore };
        card.AddChild(card._face);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        card._face.AddChild(column);

        // A band of the action's own colour behind its picture.
        var band = new PanelContainer { CustomMinimumSize = new Vector2(0f, 54f), MouseFilter = MouseFilterEnum.Ignore };
        band.AddThemeStyleboxOverride("panel", new InkedBox { Fill = accent.Lerp(Paper.Card, 0.45f), Width = 0f, Radius = 7f, Edge = false });
        band.AddChild(Paper.Icon(icon, 42f));
        column.AddChild(band);

        // Broken between words only, and a size smaller when one word is wider than the card.
        var longest = name.Split(' ').Max(word => word.Length);
        var label = Paper.Title(name, longest > 10 ? 12 : longest > 8 ? 14 : 16);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.Word;
        label.SizeFlagsVertical = SizeFlags.ExpandFill;
        label.AddThemeConstantOverride("line_spacing", -3);
        column.AddChild(label);

        var foot = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        foot.AddThemeConstantOverride("separation", 5);
        foot.AddChild(Cost(cost));
        card._key = Paper.KeyCap(key, 12);
        foot.AddChild(card._key);
        column.AddChild(foot);

        card.MouseEntered += card.Settle;
        card.MouseExited += card.Settle;
        card.Settle();
        return card;
    }

    /// <summary>What it costs, in pictures: so many action points, so many hearts.</summary>
    private static Control Cost(string cost)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 0);

        // "2 PA", "1 ♥", "1 PA ×3" — anything else is printed as it stands.
        var parts = cost.Split(' ', 2);

        if (parts.Length == 2 && int.TryParse(parts[0], out var count) && (parts[1].StartsWith("PA") || parts[1].StartsWith('♥')))
        {
            for (var i = 0; i < count; i++)
            {
                row.AddChild(Paper.Icon(parts[1].StartsWith("PA") ? "action" : "heart", 15f));
            }

            var rest = parts[1].TrimStart('P', 'A', '♥').Trim();

            if (rest.Length > 0)
            {
                row.AddChild(Paper.Title(rest, 13));
            }
        }
        else if (cost != "—")
        {
            row.AddChild(Paper.Text(cost, 12, Paper.Ink with { A = 0.75f }));
        }

        return row;
    }

    private void Settle()
    {
        // The pad stops on a card that cannot be played too, to read what it is.
        var hovered = _chosen || (!Disabled && IsHovered());
        var line = _armed || _chosen ? Palette.Choice : hovered ? Paper.Sienna : Paper.BorderLine;
        var fill = _armed ? _accent.Lerp(Paper.CardSpine, 0.55f) : hovered ? Paper.CardSpine : Paper.Card;
        _face.AddThemeStyleboxOverride("panel", Paper.WithMargins(Paper.CardStyle(fill, line, borderWidth: _chosen ? 4.5f : 2.5f, radius: 9f, lift: _armed ? 8f : hovered ? 6f : 3f), 6f, 6f));

        // Out of reach, it goes back into the shade rather than turning see-through.
        _face.Modulate = Disabled ? new Color(0.6f, 0.54f, 0.57f) : Colors.White;

        var to = new Vector2(0f, _armed ? -ArmedLift : hovered ? -HoverLift : 0f);

        if (!IsInsideTree())
        {
            _face.Position = to;
            return;
        }

        _moving?.Kill();
        _moving = _face.CreateTween();
        _moving.TweenProperty(_face, "position", to, 0.12f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }
}

using Godot;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// What the table shows for a pad: the card it has come to put forward, what an ability
/// does written out — there is no pointer to bring its note up — and the strip under the
/// hand naming buttons instead of keys.
/// </summary>
public partial class Hud
{
    private const float NoteWidth = 560f;

    private PanelContainer _note = null!;

    private Label _noteText = null!;

    /// <summary>The strip's other half: shown for the pad where <see cref="_hintBar"/> is
    /// for the mouse and keyboard.</summary>
    private Container _padHints = null!;

    private Card? _chosen;

    private Control _strip = null!;

    /// <summary>What is laid over the table names its own buttons, in the same place.</summary>
    public override void _Process(double delta) =>
        _strip.Modulate = Pad.InUse && Pad.IsBusy ? Colors.Transparent : Colors.White;

    /// <summary>Puts forward the card A would play, if any.</summary>
    public void Choose(Card? chosen)
    {
        _chosen = chosen;

        foreach (var (card, dealt) in _actionCards.Concat(_abilityCards))
        {
            dealt.Chosen = card == chosen;
            dealt.ShowsKey = !Pad.InUse;
        }

        var ability = (chosen, _shown?.CurrentExplorer.Sheet) switch
        {
            (Card.FirstAbility, { } sheet) => sheet.First,
            (Card.SecondAbility, { } sheet) => sheet.Second,
            _ => null,
        };

        _note.Visible = ability is not null;
        _noteText.Text = ability?.Text ?? string.Empty;
    }

    /// <summary>The end of the turn is being asked for: its card rises while the button is
    /// held.</summary>
    public void ShowEndingTurn(bool asked) => _actionCards[Card.EndTurn].Armed = asked;

    private Control BuildNote()
    {
        _note = Paper.Sheet(18f, 7f, bg: Paper.CardSpine, radius: 9f, lift: 3f);
        _note.MouseFilter = Control.MouseFilterEnum.Ignore;
        _note.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _note.Visible = false;
        _noteText = Paper.Text("", 17, wrap: true);
        _noteText.CustomMinimumSize = new Vector2(NoteWidth, 0f);
        _noteText.HorizontalAlignment = HorizontalAlignment.Center;
        _note.AddChild(_noteText);
        return _note;
    }

    /// <summary>Which half of the strip is out, and what the pad's says.</summary>
    private void ShowPadHints(GameState game, bool mine, Hand hand)
    {
        _hintBar.Visible = !Pad.InUse;
        _padHints.Visible = Pad.InUse;

        foreach (var child in _padHints.GetChildren())
        {
            child.QueueFree();
        }

        if (Pad.InUse)
        {
            _padHints.AddChild(PadGlyph.Legend(PadHints(game, mine, hand), 15));
        }
    }

    private IEnumerable<PadHint> PadHints(GameState game, bool mine, Hand hand)
    {
        var menu = new PadHint("Menu", PadButton.Start);
        var view = new PadHint(_aiming ? "Vue du dessus" : "Vue FPS", PadButton.X);

        if (game.IsOver || !mine)
        {
            return [view, menu];
        }

        if (game.Pending is { } decision)
        {
            var turn = decision.Kind switch
            {
                DecisionKind.TileOrientation => "Tourner la tuile",
                DecisionKind.GuardianAwakening => "Changer de case",
                _ => "Changer de réponse",
            };

            return [new(turn, PadButton.Cross), new(decision.Kind == DecisionKind.TileOrientation ? "La poser" : "Trancher", PadButton.A), view];
        }

        if (hand.Armed is { } armed)
        {
            var ability = hand.AbilityIn(armed)?.Id;
            var act = armed switch
            {
                Card.Run => "Un pas de plus (3 au plus)",
                Card.Heal => "Soigner",
                Card.Dig => "Creuser",
                _ when ability == AbilityIds.Ordonner => "Désigner, puis où l'envoyer",
                _ => "Jouer ici",
            };

            var hints = new List<PadHint> { new("Viser", PadButton.Cross), new(act, PadButton.A) };

            if (hand.HasRoute)
            {
                hints.Add(new("Partir", PadButton.Y));
            }

            hints.Add(new("Reposer", PadButton.B));
            hints.Add(view);
            return GrantedLine(game) is { Length: > 0 } granted ? hints.Prepend(new(granted.TrimEnd(' ', '·'))) : hints;
        }

        return
        [
            new("Cartes", PadButton.LeftShoulder, PadButton.RightShoulder),
            new("Prendre", PadButton.A),
            new("Finir le tour (maintenir)", PadButton.Y),
            view,
            _aiming ? new("Regarder", PadButton.RightStick) : new("Zoom", PadButton.LeftTrigger, PadButton.RightTrigger),
            new("Aide", PadButton.Select),
            menu,
        ];
    }
}

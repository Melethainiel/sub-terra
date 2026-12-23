using Godot;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// The moments the HUD stops to show rather than lists: a die landing on the table,
/// and the end of the expedition. Both are cued by the <see cref="Choreographer"/>
/// at the point of the playback where they happen.
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void EndChosenEventHandler(bool again);

    private const float DieShown = 1.6f;

    /// <summary>
    /// Whether this table can start another expedition by itself. A networked one
    /// cannot — everyone would have to agree on a new temple — so its ending only
    /// offers the way home.
    /// </summary>
    public bool CanReplay { get; set; } = true;

    /// <summary>The game as last shown, for an ending to say who made it out.</summary>
    private GameState? _shown;

    private PanelContainer? _die;
    private Tween? _dieTween;
    private Control? _ending;

    /// <summary>A moment reached in the playback of a command.</summary>
    public void Cue(GameEvent @event)
    {
        switch (@event)
        {
            case PerilRolled peril:
                ShowDie(Drawn(peril.Face), peril.Face.Name(), [.. Enum.GetValues<PerilFace>().Select(Drawn)], Palette.Combat);
                break;

            case DieRolled die:
                ShowDie($"die_{die.Face}", $"Le dé : {die.Face}", [.. Enumerable.Range(1, 6).Select(face => $"die_{face}")], Palette.Meta);
                break;

            case GameEnded ended:
                ShowEnding(ended.Outcome);
                break;
        }
    }

    /// <summary>The drawing of a Peril face — the sign carved on the die itself.</summary>
    private static string Drawn(PerilFace face) => face switch
    {
        PerilFace.Stumble => "peril_stumble",
        PerilFace.Lava => "peril_lava",
        PerilFace.Collapse => "peril_collapse",
        PerilFace.Trap => "peril_trap",
        PerilFace.WakeGuardian => "peril_wake",
        PerilFace.ActivateGuardians => "peril_activate",
        _ => "help",
    };

    /// <summary>
    /// A die card drops in under the party bar, tumbles through a few faces, settles
    /// on the one rolled with its name underneath, and goes once it has been read.
    /// </summary>
    private void ShowDie(string face, string name, string[] tumble, Color accent)
    {
        // The last card may have gone on its own already: only a live one is taken off
        // — freeing it twice threw, and the new card never showed.
        _dieTween?.Kill();

        if (IsInstanceValid(_die))
        {
            _die!.QueueFree();
        }

        _die = Paper.Sheet(24f, 12f, border: accent.Darkened(0.1f), lift: 8f);
        _die.MouseFilter = Control.MouseFilterEnum.Ignore;

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 14);
        var picture = Paper.Icon(tumble[0], 74f);
        var caption = Paper.Title(" ", 30);
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(picture);
        row.AddChild(caption);
        _die.AddChild(row);

        // Centred under the party bar: anchored on the middle of the top edge, with
        // offsets rather than a position, which Godot would read from the corner.
        var holder = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = -260f,
            OffsetRight = 260f,
            OffsetTop = 206f,
            OffsetBottom = 326f,
        };
        holder.AddChild(_die);
        AddChild(holder);
        _die.TreeExiting += holder.QueueFree;

        _die.Modulate = Colors.Transparent;
        _dieTween = _die.CreateTween();
        _dieTween.TweenProperty(_die, "modulate", Colors.White, 0.12f);

        // A few faces flicker past before it settles — a roll, not an announcement.
        for (var i = 1; i <= 5; i++)
        {
            var shown = tumble[(i * 7 + tumble.Length) % tumble.Length];
            _dieTween.TweenCallback(Callable.From(() => picture.Texture = Paper.Drawing(shown)));
            _dieTween.TweenInterval(0.06f);
        }

        _dieTween.TweenCallback(Callable.From(() =>
        {
            picture.Texture = Paper.Drawing(face);
            caption.Text = name;
        }));
        _dieTween.TweenInterval(DieShown);
        _dieTween.TweenProperty(_die, "modulate:a", 0f, 0.35f);
        var card = _die;
        _dieTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(card))
            {
                card.QueueFree();
            }
        }));
    }

    /// <summary>How the rulebook ranks an ending, and what it means at the table.</summary>
    private static (string Title, string Line, bool Won) Verdict(Outcome outcome) => outcome switch
    {
        Outcome.Legendary => ("Victoire légendaire", "L'Artefact est sorti, et tout le monde avec lui.", true),
        Outcome.Gold => ("Victoire d'or", "L'Artefact est sorti ; un Explorateur est resté dans la montagne.", true),
        Outcome.Silver => ("Victoire d'argent", "L'Artefact est sorti ; deux Explorateurs sont restés dans la montagne.", true),
        Outcome.Bronze => ("Victoire de bronze", "L'Artefact est sorti ; trois Explorateurs sont restés dans la montagne.", true),
        _ => ("Oublié à jamais", "L'Artefact n'a jamais quitté la montagne.", false),
    };

    /// <summary>The expedition is over: the verdict on a card over a dimmed table, and
    /// the two ways on from here.</summary>
    private void ShowEnding(Outcome outcome)
    {
        _ending?.QueueFree();

        var (title, line, won) = Verdict(outcome);

        var veil = new ColorRect { Color = new Color(0f, 0f, 0f, 0f), MouseFilter = Control.MouseFilterEnum.Stop };
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var centre = new CenterContainer();
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        veil.AddChild(centre);

        var card = Paper.Sheet(48f, 30f, border: won ? Palette.Key.Darkened(0.25f) : Palette.Combat, lift: 10f);
        centre.AddChild(card);

        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 14);
        card.AddChild(column);

        column.AddChild(Paper.Icon(won ? "artefact" : "volcano", 96f));

        var heading = Paper.Title(title, 52, won ? Paper.Sienna : Ink);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(heading);

        var sub = Paper.Text(line, 20);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(sub);

        if (_shown is { } game)
        {
            var fates = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            fates.AddThemeConstantOverride("separation", 16);

            foreach (var explorer in game.Explorers)
            {
                var one = new VBoxContainer { CustomMinimumSize = new Vector2(132f, 0f) };
                var face = Paper.Portrait(explorer.Sheet?.Id, Palette.For(explorer.Id), new Vector2(96f, 96f));
                face.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
                face.Modulate = explorer.HasEscaped ? Colors.White : new Color(0.5f, 0.45f, 0.5f);
                one.AddChild(face);

                foreach (var (words, size, colour) in new[] { (explorer.Name, 17, Ink), (Fate(explorer), 14, Ink with { A = 0.75f }) })
                {
                    var said = size > 15 ? Paper.Title(words, size, colour) : Paper.Text(words, size, colour);
                    said.HorizontalAlignment = HorizontalAlignment.Center;
                    said.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    one.AddChild(said);
                }

                fates.AddChild(one);
            }

            column.AddChild(fates);

            var span = Paper.Text($"Fin à la manche {game.Round + 1}, avec {game.Board.Tiles.Count} tuiles au Temple.", 15, Ink with { A = 0.7f });
            span.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(span);
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 16);

        if (CanReplay)
        {
            buttons.AddChild(Paper.Button("Nouvelle expédition", () => EmitSignal(SignalName.EndChosen, true), 24, Palette.Step.Lerp(Paper.Card, 0.3f)));
        }

        buttons.AddChild(Paper.Button("Accueil", () => EmitSignal(SignalName.EndChosen, false), 24));
        column.AddChild(buttons);

        AddChild(veil);
        _ending = veil;
        Pad.Offer(veil);

        card.Modulate = Colors.Transparent;
        var tween = veil.CreateTween().SetParallel();
        tween.TweenProperty(veil, "color:a", 0.6f, 0.6f);
        tween.TweenProperty(card, "modulate", Colors.White, 0.6f).SetDelay(0.2f);
    }

    private static string Fate(Explorer explorer) => explorer switch
    {
        { IsDead: true } => "englouti par la lave",
        { HasEscaped: true, Carried: ItemKind.Artefact } => "sorti avec l'Artefact",
        { HasEscaped: true } => "sorti du Temple",
        { IsDown: true } => "resté à terre dans la montagne",
        _ => "resté dans la montagne",
    };
}

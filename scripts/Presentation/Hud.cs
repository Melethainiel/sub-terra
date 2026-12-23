using Godot;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// The whole screen the player reads by, built entirely from printed-card objects the way
/// the physical game's own table would be: the expedition's sheet and the last events up in
/// the corner, the party as portrait cards along the top, the actions as a hand of cards
/// along the bottom with a strip under them saying what a click would do. Every word sits on
/// some piece of paper. The HUD asks for commands and never carries them out itself.
/// </summary>
public partial class Hud : CanvasLayer
{
    /// <summary>A card was pressed. The name is the one the keyboard uses too.</summary>
    [Signal]
    public delegate void ActionRequestedEventHandler(string action);

    /// <summary>An arbitration was settled: which option was taken.</summary>
    [Signal]
    public delegate void OptionChosenEventHandler(int option);

    /// <summary>An option is being weighed up: the board shows what it would look like.</summary>
    [Signal]
    public delegate void OptionPreviewedEventHandler(int option);

    /// <summary>
    /// Every action, in the order they are held. <c>Targeted</c> ones point somewhere on the
    /// board: pressing the card only arms it — <see cref="SubTerra.App.AppRoot"/> then waits
    /// for a cell to be clicked. The rest need no target beyond the explorer's own tile. The
    /// data lives in <see cref="ActionCards"/>, shared with the Réglages screen.
    /// </summary>
    private static readonly IReadOnlyList<ActionCardInfo> Cards = ActionCards.All;

    /// <summary>Narrow enough that a full six-strong party stays between the expedition's
    /// sheet and the Menu button.</summary>
    private const float PartyCardWidth = 122f;

    private const float PortraitHeight = 88f;

    /// <summary>How far a card that isn't due to play rests above the one that is — pushed
    /// down into view, the way a hand of cards puts one forward.</summary>
    private const float PartyDrop = 14f;

    private const float StatusWidth = 300f;

    private static readonly Color Ink = Paper.Ink;

    private const string MouseLegend =
        "Choisis une carte, puis clique la case visée   ·   Molette : zoom   ·   V : vue FPS   ·   F1 : aide   ·   Échap : menu";

    private const string FpsLegend =
        "Souris : regarder   ·   Choisis une carte, puis clique ce qui est devant vous   ·   Échap : vue du dessus";

    /// <summary>Any targeted card once it is armed and waiting on a cell.</summary>
    private const string TargetLegend =
        "Clique la case visée   ·   Échap ou clic droit : annuler";

    /// <summary>Ordonner points twice: at who moves, then at where.</summary>
    private const string OrderLegend =
        "Clique l'Explorateur à qui donner l'ordre, puis la case où l'envoyer   ·   Échap ou clic droit : annuler";

    /// <summary>The ability behind an armed ability column, for whoever's turn it is.</summary>
    private static string? ArmedAbility(GameState game, string armed) => (armed, game.CurrentExplorer.Sheet) switch
    {
        ("ability1", { } sheet) => sheet.First.Id,
        ("ability2", { } sheet) => sheet.Second.Id,
        _ => null,
    };

    /// <summary>A heal, plain or at a distance, points at the one it mends.</summary>
    private const string AllyLegend =
        "Clique la case de l'Explorateur à soigner   ·   Échap ou clic droit : annuler";

    /// <summary>Creuser alone can target the explorer's own tile, not just a neighbour.</summary>
    private const string DigLegend =
        "Clique sa propre case ou une case voisine connectée pour la creuser   ·   Échap ou clic droit : annuler";

    /// <summary>Courir builds its route one click at a time instead of firing at once.</summary>
    private const string RunLegend =
        "Clique jusqu'à 3 cases pour construire l'itinéraire · reclique Courir pour valider plus tôt   ·   Échap ou clic droit : annuler";

    /// <summary>What to do with a tile that is out of the bag but not yet laid.</summary>
    private const string TurningLegend =
        "Molette ou R : tourner la tuile   ·   Clic sur la case : la poser   ·   V : vue FPS ↔ vue du dessus";

    /// <summary>What to do with a Guardian that is stirring but not yet awake.</summary>
    private const string StirringLegend =
        "Molette ou R : changer de case Gardien   ·   Clic sur la case : l'y réveiller";

    private VBoxContainer _col = null!;
    private Control _noticeRibbon = null!;
    private Label _noticeLabel = null!;
    private Label _roundValue = null!;
    private Label _leaderValue = null!;
    private Label _bagValue = null!;
    private readonly List<TextureRect> _keyPips = [];
    private Label _logLabel = null!;
    private Label _hintBar = null!;
    private HBoxContainer _party = null!;
    private PanelContainer _actions = null!;
    private PanelContainer _decision = null!;
    private Label _prompt = null!;
    private VBoxContainer _options = null!;
    private Control _crosshair = null!;

    /// <summary>Every action's card, by its name, so <see cref="Show"/> can redraw its state
    /// without dealing the hand again.</summary>
    private readonly Dictionary<string, ActionCard> _actionCards = [];

    /// <summary>The two ability cards at the end of the hand, keyed <c>ability1</c> and
    /// <c>ability2</c>; they belong to whoever's turn it is.</summary>
    private readonly Dictionary<string, ActionCard> _abilityCards = [];

    private HBoxContainer _abilityRow = null!;

    /// <summary>Whose abilities the hand currently shows, and how many uses they had left —
    /// the cards are dealt again when either changes.</summary>
    private string? _abilitiesShown;

    /// <summary>Whether this machine is currently looking through an Explorer's
    /// eyes — changes which legend the hint line shows.</summary>
    private bool _aiming;

    public override void _Ready()
    {
        _col = GetNode<VBoxContainer>("%Col");
        _party = GetNode<HBoxContainer>("%Party");
        _actions = GetNode<PanelContainer>("%Actions");
        _decision = GetNode<PanelContainer>("%Decision");
        _prompt = GetNode<Label>("%Prompt");
        _options = GetNode<VBoxContainer>("%Options");
        _crosshair = GetNode<Control>("%Crosshair");

        _decision.Material = Paper.Grain;
        _decision.AddThemeStyleboxOverride("panel", Paper.WithMargins(Paper.CardStyle(border: Paper.Sienna, borderWidth: 3.5f, lift: 6f), 24f, 18f));
        _prompt.AddThemeFontOverride("font", Paper.Display);
        _prompt.AddThemeFontSizeOverride("font_size", 22);
        _prompt.AddThemeColorOverride("font_color", Ink);

        foreach (var part in GetChildren().OfType<Control>())
        {
            part.Theme = Paper.Tips;
        }

        BuildStatusColumn();
        BuildHand();
        BuildMenuButton();
    }

    // ── The expedition ──────────────────────────────────────────────────────

    /// <summary>Top left: an alert (only when there is one), the expedition's sheet, and the
    /// last events as a note left to one side.</summary>
    private void BuildStatusColumn()
    {
        _col.AddThemeConstantOverride("separation", 10);
        _col.AddChild(BuildNoticeRibbon());
        _col.AddChild(BuildSheet());
        _col.AddChild(BuildLogScrap());
    }

    private Control BuildNoticeRibbon()
    {
        var ribbon = Paper.Sheet(12f, 7f, bg: Palette.Choice.Lerp(Paper.Card, 0.55f), radius: 9f, lift: 3f);
        ribbon.MouseFilter = Control.MouseFilterEnum.Ignore;
        ribbon.CustomMinimumSize = new Vector2(StatusWidth, 0f);
        ribbon.Visible = false;

        _noticeLabel = Paper.Title("", 18);
        _noticeLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ribbon.AddChild(_noticeLabel);
        return _noticeRibbon = ribbon;
    }

    /// <summary>The expedition's own sheet: the round, who leads it, what is left in the bag,
    /// the Keys laid down, and under them the Volcano's track.</summary>
    private Control BuildSheet()
    {
        var sheet = Paper.Sheet(14f, 10f);
        sheet.MouseFilter = Control.MouseFilterEnum.Ignore;
        sheet.CustomMinimumSize = new Vector2(StatusWidth, 0f);

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 7);
        sheet.AddChild(column);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 14);
        row.AddChild(Stat("round", "Manche", out _roundValue));
        row.AddChild(Stat("bag", "Tuiles dans le sac", out _bagValue));

        var keys = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = "Clés déposées au Sanctuaire", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.End };
        keys.AddThemeConstantOverride("separation", -3);

        for (var i = 0; i < GameState.KeysToUnlock; i++)
        {
            var pip = Paper.Icon("key_empty", 32f);
            keys.AddChild(pip);
            _keyPips.Add(pip);
        }

        row.AddChild(keys);
        column.AddChild(row);
        column.AddChild(Paper.Divider(vertical: false));
        column.AddChild(BuildVolcano());
        column.AddChild(Paper.Divider(vertical: false));

        var lead = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        lead.AddThemeConstantOverride("separation", 6);
        lead.AddChild(Paper.Icon("leader", 22f));
        _leaderValue = Paper.Text("", 16);
        lead.AddChild(_leaderValue);
        column.AddChild(lead);

        return sheet;
    }

    private static Control Stat(string icon, string tip, out Label value)
    {
        var stat = new HBoxContainer { TooltipText = tip, MouseFilter = Control.MouseFilterEnum.Stop };
        stat.AddThemeConstantOverride("separation", 5);
        stat.AddChild(Paper.Icon(icon, 30f));
        value = Paper.Title("", 28);
        stat.AddChild(value);
        return stat;
    }

    /// <summary>The last events, left as a small note — tilted a touch and inset, the way a
    /// scrap dropped on a table wouldn't square up with everything else.</summary>
    private Control BuildLogScrap()
    {
        var scrap = Paper.Sheet(14f, 8f, bg: Paper.CardShade, radius: 4f, lift: 3f);
        scrap.CustomMinimumSize = new Vector2(StatusWidth - 24f, 0f);
        scrap.RotationDegrees = -1f;
        scrap.MouseFilter = Control.MouseFilterEnum.Ignore;

        _logLabel = Paper.Text("", 15, wrap: true);
        _logLabel.Name = "Log";
        _logLabel.AddThemeConstantOverride("line_spacing", -1);
        scrap.AddChild(_logLabel);

        var offset = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        offset.AddThemeConstantOverride("margin_left", 12);
        offset.AddChild(scrap);
        return offset;
    }

    // ── The hand ────────────────────────────────────────────────────────────

    /// <summary>The actions along the bottom of the screen, and under them the strip that
    /// says what a click would now do.</summary>
    private void BuildHand()
    {
        _actions.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stack.AddThemeConstantOverride("separation", 9);
        _actions.AddChild(stack);

        var hand = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        hand.AddThemeConstantOverride("separation", 5);
        stack.AddChild(hand);

        foreach (var entry in Cards)
        {
            var id = entry.Action;
            var card = ActionCard.Make(entry.Name, entry.Icon, entry.Cost, entry.Key, entry.Accent);
            card.Pressed += () => EmitSignal(SignalName.ActionRequested, id);
            hand.AddChild(card);
            _actionCards[id] = card;
        }

        _abilityRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _abilityRow.AddThemeConstantOverride("separation", 5);
        hand.AddChild(_abilityRow);

        var strip = Paper.Sheet(18f, 3f, bg: Paper.CardShade, radius: 8f, lift: 2f);
        strip.MouseFilter = Control.MouseFilterEnum.Ignore;
        strip.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _hintBar = Paper.Text("", 15);
        _hintBar.HorizontalAlignment = HorizontalAlignment.Center;
        strip.AddChild(_hintBar);
        stack.AddChild(strip);
    }

    /// <param name="mine">
    /// Whether the seat that is due to act belongs to this machine. On a networked
    /// table the others' turns are watched, not played.
    /// </param>
    /// <param name="armed">
    /// The targeted card currently waiting on a cell, or <c>null</c> when none is —
    /// stays pressed down on the table and swaps the hint line to say what a click
    /// on the board would now do.
    /// </param>
    /// <param name="canArm">
    /// Whether a targeted card has anything to point at right now. Purely for
    /// comfort — greying out "Creuser" with no Éboulis in reach — the engine is the
    /// one that actually decides what a command does once it is sent.
    /// </param>
    public void Show(GameState game, bool mine, string notice, string? armed, Func<string, bool> canArm)
    {
        _noticeLabel.Text = notice;
        _noticeRibbon.Visible = notice.Length > 0;

        _roundValue.Text = (game.Round + 1).ToString();
        _leaderValue.Text = $"{game.Leader.Name} mène l'expédition";
        _bagValue.Text = game.Bag.Count.ToString();

        for (var i = 0; i < _keyPips.Count; i++)
        {
            _keyPips[i].Texture = Paper.Drawing(i < game.KeysDeposited ? "key" : "key_empty");
        }

        ShowVolcano(game);
        _shown = game;

        ShowParty(game);
        ShowDecision(game, mine);

        // Nothing may be done while the game is waiting on an answer, once it is over,
        // or while it is somebody else's turn.
        var frozen = game.IsOver || game.Pending is not null || !mine;

        foreach (var entry in Cards)
        {
            var card = _actionCards[entry.Action];
            card.Playable = !frozen && (!entry.Targeted || canArm(entry.Action));
            card.Armed = entry.Targeted && entry.Action == armed;
        }

        var shown = $"{game.CurrentExplorer.Id}:{UsesLeft(game, 0)}:{UsesLeft(game, 1)}";

        if (_abilitiesShown != shown)
        {
            _abilitiesShown = shown;
            DealAbilities(game);
        }

        foreach (var (action, card) in _abilityCards)
        {
            card.Playable = !frozen && canArm(action);
            card.Armed = action == armed;
        }

        _hintBar.Text = (game.IsOver, game.Pending, mine, armed) switch
        {
            (true, _, _, _) => "La partie est terminée.   ·   V : vue FPS ↔ vue du dessus",
            (_, { Kind: DecisionKind.TileOrientation }, true, _) => TurningLegend,
            (_, { Kind: DecisionKind.GuardianAwakening }, true, _) => StirringLegend,
            (_, null, true, "dig") => DigLegend,
            (_, null, true, "run") => RunLegend,
            (_, null, true, "ability1" or "ability2") when ArmedAbility(game, armed!) == AbilityIds.Ordonner => OrderLegend,
            (_, null, true, "heal") => AllyLegend,
            (_, null, true, "ability1" or "ability2") when ArmedAbility(game, armed!) == AbilityIds.Guerir => AllyLegend,
            (_, null, true, not null) => TargetLegend,
            _ => _aiming ? FpsLegend : MouseLegend,
        };

        if (mine && game.Pending is null)
        {
            _hintBar.Text = GrantedLine(game) + _hintBar.Text;
        }
    }

    /// <summary>
    /// The current explorer's two abilities, as the last cards of the hand, keyed <c>1</c>
    /// and <c>2</c> and tinted with their domain. A passive one is dealt too — it is worth
    /// knowing it is there — but never lights up.
    /// </summary>
    private void DealAbilities(GameState game)
    {
        foreach (var child in _abilityRow.GetChildren())
        {
            child.QueueFree();
        }

        _abilityCards.Clear();

        if (game.CurrentExplorer.Sheet is not { } sheet)
        {
            return;
        }

        foreach (var (index, ability) in new[] { sheet.First, sheet.Second }.Select((ability, index) => (index, ability)))
        {
            var action = $"ability{index + 1}";
            var card = ActionCard.Make(
                ability.Name,
                ability.IsPassive ? "passive" : "ability",
                UsesLeft(game, index) is { } left
                    ? $"{ability.Cost.Split(',')[0]} ×{left}"
                    : ability.Cost,
                (index + 1).ToString(),
                Palette.For(sheet.Domain));
            card.TooltipText = ability.Text;
            card.Pressed += () => EmitSignal(SignalName.ActionRequested, action);
            _abilityRow.AddChild(card);
            _abilityCards[action] = card;
        }
    }

    /// <summary>How many uses the current explorer's first or second ability has left,
    /// for those the rules count.</summary>
    private static int? UsesLeft(GameState game, int index) => game.CurrentExplorer.Sheet is { } sheet
        ? game.UsesLeft(game.CurrentExplorer.Id, index == 0 ? sheet.First.Id : sheet.Second.Id)
        : null;

    /// <summary>What Illuminer, Sprinter or Excaver left to take, as the hint bar says it.</summary>
    private static string GrantedLine(GameState game) => game.Granted switch
    {
        { Action: GrantedAction.Reveal, Remaining: var left } => $"Offert : {left} × Révéler   ·   ",
        { Action: GrantedAction.Move, Remaining: var left } => $"Offert : {left} × Se déplacer   ·   ",
        { Action: GrantedAction.Dig, Remaining: var left } => $"Offert : {left} × Creuser   ·   ",
        _ => string.Empty,
    };

    /// <summary>The last thing that happened, or the reason nothing did.</summary>
    public void Say(string message) => _logLabel.Text = message;

    /// <summary>Shows or hides the centre crosshair a click acts on in the FPS view,
    /// and swaps the hint line to match.</summary>
    public void SetAiming(bool aiming)
    {
        _aiming = aiming;
        _crosshair.Visible = aiming;
    }

    // ── The party ───────────────────────────────────────────────────────────

    private void ShowParty(GameState game)
    {
        foreach (var child in _party.GetChildren())
        {
            child.QueueFree();
        }

        foreach (var explorer in game.Explorers)
        {
            _party.AddChild(BuildPartyCard(game, explorer));
        }
    }

    /// <summary>
    /// One Explorer's card: their portrait, their name, their hearts, and whatever applies —
    /// the leader's crown, what they carry, why they can no longer act. The one due to play
    /// is put forward and framed in their own colour.
    /// </summary>
    private static Control BuildPartyCard(GameState game, Explorer explorer)
    {
        var current = explorer.Id == game.CurrentExplorer.Id && !game.IsOver;
        var accent = Palette.For(explorer.Id);
        var resting = explorer.IsDown || explorer.IsDead || explorer.HasEscaped;

        var place = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        place.AddThemeConstantOverride("margin_top", current ? (int)PartyDrop : 0);

        var card = Paper.Sheet(7f, 7f, bg: current ? Paper.CardSpine : Paper.Card, border: current ? accent.Darkened(0.12f) : null, radius: 12f, lift: current ? 7f : 3f);
        card.MouseFilter = Control.MouseFilterEnum.Ignore;
        card.CustomMinimumSize = new Vector2(PartyCardWidth, 0f);
        card.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        card.Modulate = resting ? new Color(0.6f, 0.54f, 0.58f) : Colors.White;
        place.AddChild(card);

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        card.AddChild(column);

        var portrait = Paper.Portrait(explorer.Sheet?.Id, accent, new Vector2(0f, PortraitHeight));
        column.AddChild(portrait);

        if (explorer.Id == game.Leader.Id)
        {
            Pin(portrait, "leader", 30f, Control.LayoutPreset.TopLeft);
        }

        if (explorer.Carried is { } item)
        {
            Pin(portrait, item == ItemKind.Key ? "key" : "artefact", 36f, Control.LayoutPreset.BottomRight);
        }

        var name = Paper.Title(explorer.Name, explorer.Name.Length > 14 ? 14 : 17, wrap: explorer.Name.Length > 16);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.CustomMinimumSize = new Vector2(PartyCardWidth - 14f, 0f);
        column.AddChild(name);
        column.AddChild(Paper.Hearts(explorer.Health, explorer.MaxHealth, 15f));

        if (current && !resting)
        {
            var points = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            points.AddThemeConstantOverride("separation", 1);

            for (var i = 0; i < game.ActionPoints; i++)
            {
                points.AddChild(Paper.Icon("action", 22f));
            }

            if (game.ActionPoints == 0)
            {
                points.AddChild(Paper.Text("plus d'action", 14, Ink with { A = 0.7f }));
            }

            column.AddChild(points);
        }
        else if (Standing(explorer) is { Length: > 0 } standing)
        {
            var label = Paper.Title(standing, 16, Paper.Sienna);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(label);
        }

        return place;
    }

    /// <summary>Pins a drawing over a corner of a portrait, half off its edge.</summary>
    private static void Pin(Control portrait, string icon, float size, Control.LayoutPreset corner)
    {
        var pin = Paper.Icon(icon, size);
        pin.SetAnchorsAndOffsetsPreset(corner, Control.LayoutPresetMode.KeepSize, -9);
        portrait.AddChild(pin);
    }

    // ── A question ──────────────────────────────────────────────────────────

    private void ShowDecision(GameState game, bool mine)
    {
        foreach (var child in _options.GetChildren())
        {
            child.QueueFree();
        }

        if (game.Pending is not { } decision)
        {
            _decision.Visible = false;
            return;
        }

        _decision.Visible = true;

        // What the board can show is weighed up by looking at the temple, not at a
        // list: say so, or the buttons read as several names for the same thing.
        var aside = decision.Kind switch
        {
            DecisionKind.TileOrientation =>
                "\nElle est posée à l'essai sur le plateau : molette ou R pour la tourner.",
            DecisionKind.GuardianAwakening =>
                "\nIl se dresse à l'essai sur le plateau : molette ou R pour changer de case.",
            DecisionKind.Reroll =>
                "\nAventurière : autant de relances qu'elle veut, 1 ♥ chacune.",
            _ => string.Empty,
        };

        _prompt.Text = $"{game.Chooser(decision).Name} tranche\n{decision.Prompt}{aside}";

        foreach (var (option, index) in decision.Options.Select((option, index) => (option, index)))
        {
            var taken = index;
            var button = Paper.Button(option.Label, () => EmitSignal(SignalName.OptionChosen, taken), 18);
            button.Disabled = !mine;
            button.Icon = Paper.Drawing("arrow");
            button.ExpandIcon = false;
            button.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
            button.AddThemeConstantOverride("icon_max_width", 16);
            button.AddThemeConstantOverride("h_separation", 10);

            // Pointing at an option lays it out on the board; it stays laid out when
            // the pointer leaves, so the answer can be given on the temple itself.
            button.MouseEntered += () => EmitSignal(SignalName.OptionPreviewed, taken);
            _options.AddChild(button);
        }

        Highlight(-1);
    }

    /// <summary>
    /// Marks the answer currently laid out on the board, so the list and the temple
    /// never disagree about which one a click would take.
    /// </summary>
    public void Highlight(int option)
    {
        foreach (var (button, index) in _options.GetChildren().OfType<Button>().Where(b => !b.IsQueuedForDeletion()).Select((b, i) => (b, i)))
        {
            // The arrow keeps its room when it is not shown, so the words never shift.
            foreach (var state in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_disabled_color" })
            {
                button.AddThemeColorOverride(state, index == option ? Colors.White : Colors.Transparent);
            }
        }
    }

    /// <summary>Why an Explorer can no longer act, if they can't.</summary>
    private static string Standing(Explorer explorer) => explorer switch
    {
        { HasEscaped: true } => "sorti",
        { IsDead: true } => "englouti",
        { IsDown: true } => "à terre",
        _ => string.Empty,
    };
}

using SubTerra.Core.Board;
using SubTerra.Core.Explorers;

namespace SubTerra.Core.Game;

/// <summary>
/// The card in hand: which one it is, whether it can be played, where it can point
/// and what a click makes of it. It never changes the game — it answers with the
/// command to submit, and whoever holds the table submits it.
/// </summary>
/// <remarks>
/// Whose seat it is, and the arbitrations the game raises, are the caller's business.
/// While one is pending, or once the game is over, nothing is lit and nothing is armed.
/// </remarks>
public sealed class Hand(GameState game)
{
    /// <summary>Courir covers three tiles at most.</summary>
    private const int LongestRoute = 3;

    /// <summary>Courir's route, as clicked so far.</summary>
    private readonly List<Direction> _route = [];

    /// <summary>Ordonner in hand: who has been picked to move, before where to.</summary>
    private ExplorerId? _orderee;

    /// <summary>The last grant <see cref="CatchUp"/> saw, so it arms the granted card
    /// once per change rather than on every call.</summary>
    private GrantedActions? _lastGranted;

    /// <summary>The targeted card waiting on a cell, if any.</summary>
    public Card? Armed { get; private set; }

    /// <summary>Whether Courir has a route that could be sent as it stands: pressing the
    /// card again does.</summary>
    public bool HasRoute => _route.Count > 0;

    /// <summary>Where the steps clicked so far lead.</summary>
    private Cell RouteEnd => _route.Aggregate(game.CurrentExplorer.Cell, (cell, step) => cell.Neighbour(step));

    private bool IsFrozen => game.IsOver || game.Pending is not null;

    /// <summary>The ability behind an ability card, for whoever's turn it is.</summary>
    public Ability? AbilityIn(Card card) => (card, game.CurrentExplorer.Sheet) switch
    {
        (Card.FirstAbility, { } sheet) => sheet.First,
        (Card.SecondAbility, { } sheet) => sheet.Second,
        _ => null,
    };

    /// <summary>
    /// Whether the card is worth pressing. A card that points somewhere needs somewhere
    /// to point; one that does not stays playable, so that the engine's refusal can
    /// say what is wrong.
    /// </summary>
    public bool IsPlayable(Card card) => !IsFrozen && card switch
    {
        Card.Move => game.MoveTargets().Any(),
        Card.Explore => game.ExploreTargets().Any(),
        Card.Reveal => game.RevealTargets().Any(),
        Card.Dig => game.RubbleTargets().Any(),
        Card.Run => game.RunTargets().Any(),
        Card.Heal => game.HealTargets().Any(),
        Card.FirstAbility or Card.SecondAbility => AbilityIn(card) is { } ability && ability.Id switch
        {
            AbilityIds.Ordonner => game.OrderTargets().Any(),
            _ when GameState.AimsAtACell(ability.Id) => game.AbilityCells(ability.Id).Any(),
            _ when Heals(ability.Id) => game.HealTargets(ability.Id).Any(),
            _ => game.AbilityUnavailable(ability.Id) is null,
        },
        _ => true,
    };

    /// <summary>
    /// A card from a key or a button: played on the spot if it points nowhere, put in
    /// hand otherwise. Pressing the card already in hand puts it back down — or, midway
    /// through Courir's route, sends what has been clicked so far.
    /// </summary>
    public HandResult Press(Card card)
    {
        // Mending oneself is the usual case and has nowhere else to point: no need to
        // arm the card and click one's own tile for it.
        if (card == Card.Heal && game.HealTargets().ToList() is [var only] && only == game.CurrentExplorer.Id)
        {
            return HandResult.Play(new Heal(only));
        }

        // An ability that aims at nobody is played on the spot; whatever it buys then
        // comes into hand on its own (see CatchUp).
        if (AbilityIn(card) is { } ability && !Heals(ability.Id)
            && ability.Id != AbilityIds.Ordonner && !GameState.AimsAtACell(ability.Id))
        {
            return HandResult.Play(new UseAbility(ability.Id));
        }

        return card switch
        {
            Card.EndTurn => HandResult.Play(new EndTurn()),
            Card.Attack => HandResult.Play(new Attack()),
            Card.Overexert => HandResult.Play(new Overexert()),
            Card.Drop => HandResult.Play(new DropItem()),
            Card.PickUp => game.ItemsOn(game.CurrentExplorer.Cell) is [var item, ..]
                ? HandResult.Play(new PickUpItem(item))
                : HandResult.Say("Rien à faire ici."),
            _ => Arm(card),
        };
    }

    /// <summary>
    /// A click on the board with the card in hand. A card is spent the moment it is
    /// clicked, valid target or not — same as pointing at the wrong square on the table
    /// and being told so. Only Courir's route and Ordonner's first pick keep it up.
    /// </summary>
    /// <remarks>
    /// The card is put down before the command is handed back: what it plays may put a
    /// card straight back in hand (an ability's second free action), and that one stays.
    /// </remarks>
    public HandResult Click(Cell cell)
    {
        if (game.Pending is not null)
        {
            return HandResult.None;
        }

        if (Armed is not { } card)
        {
            return HandResult.Say("Choisis d'abord une action.");
        }

        if (game.IsOver)
        {
            PutDown();
            return HandResult.None;
        }

        var ability = AbilityIn(card);

        if (card == Card.Run)
        {
            return ContinueRun(cell);
        }

        if (ability?.Id == AbilityIds.Ordonner)
        {
            return Order(cell);
        }

        var from = game.CurrentExplorer.Cell;
        PutDown();

        return card switch
        {
            Card.Move => Towards(from, cell, direction => new Move(direction)),
            Card.Explore => Towards(from, cell, direction => new Explore(direction)),
            Card.Reveal => Towards(from, cell, direction => new Reveal(direction)),
            // Unlike the others, a dig target may be the explorer's own tile —
            // no neighbour to check.
            Card.Dig => HandResult.Play(new Dig(cell)),
            _ when ability is not null && GameState.AimsAtACell(ability.Id) =>
                game.AbilityAt(ability.Id, cell) is { } command
                    ? HandResult.Play(command)
                    : HandResult.Say($"{ability.Name} ne vise pas {cell}."),
            _ => HealOn(ability, cell),
        };
    }

    /// <summary>Puts whatever card is in hand back down, unplayed.</summary>
    public void PutDown()
    {
        Armed = null;
        _orderee = null;
        _route.Clear();
    }

    /// <summary>Takes in that the game has moved on.</summary>
    /// <param name="mine">Whether whoever holds this hand is the one due to act.</param>
    public void CatchUp(bool mine)
    {
        // Illuminer, Sprinter and Excaver buy a common action to take there and then:
        // its card is put straight in hand, and again after each one taken while any
        // are left. Only when what was granted changes, so it can still be put down —
        // and not while a question stands, or the tile being turned would swallow the
        // change and the card would never come back.
        if (game.Granted != _lastGranted && game.Pending is null)
        {
            _lastGranted = game.Granted;

            if (game.Granted is { } granted && mine)
            {
                Armed = CardFor(granted.Action);
                _route.Clear();
            }
        }

        // Checked after the grant: a free action with nowhere left to go is put down
        // like any other card. Whatever was armed answers a state of the game that has
        // just moved on — a question came up, the turn changed hands, the last action
        // point went — so a card left in hand from before is not trusted.
        if (Armed is { } card && (!mine || !IsPlayable(card)))
        {
            PutDown();
        }
    }

    /// <summary>
    /// What the card in hand would do, cell by cell — nothing at all while no card is
    /// armed, so a lit-up temple never promises more than one click will spend.
    /// </summary>
    public IReadOnlyDictionary<Cell, Aim> Targets
    {
        get
        {
            var targets = new Dictionary<Cell, Aim>();

            if (IsFrozen || Armed is not { } card)
            {
                return targets;
            }

            void Light(IEnumerable<Cell> cells, Aim aim)
            {
                foreach (var cell in cells)
                {
                    targets[cell] = aim;
                }
            }

            IEnumerable<Cell> Where(IEnumerable<ExplorerId> explorers) =>
                explorers.Select(id => game.Explorers[id.Value].Cell);

            var ability = AbilityIn(card);

            switch (card)
            {
                case Card.Move:
                    Light(game.MoveTargets(), Aim.Step);
                    break;

                case Card.Explore:
                    Light(game.ExploreTargets(), Aim.Unknown);
                    break;

                case Card.Reveal:
                    Light(game.RevealTargets(), Aim.Unknown);
                    break;

                case Card.Dig:
                    Light(game.RubbleTargets(), Aim.Rubble);
                    break;

                // Each step from where the ones before it lead; the engine checks the
                // whole route again once it is sent.
                case Card.Run:
                    Light(_route.Count == 0 ? game.RunTargets() : game.RunOnTargets(RouteEnd), Aim.Step);
                    break;

                case Card.Heal:
                    Light(Where(game.HealTargets()), Aim.Ally);
                    break;

                case Card.FirstAbility or Card.SecondAbility when ability is not null:
                    if (ability.Id == AbilityIds.Ordonner)
                    {
                        if (_orderee is { } orderee)
                        {
                            var at = game.Explorers[orderee.Value].Cell;
                            Light(game.StepsOf(orderee).Select(at.Neighbour), Aim.Step);
                        }
                        else
                        {
                            Light(Where(game.OrderTargets()), Aim.Ally);
                        }
                    }
                    else if (GameState.AimsAtACell(ability.Id))
                    {
                        Light(game.AbilityCells(ability.Id), ability.Id switch
                        {
                            AbilityIds.Lunette or AbilityIds.Rechercher => Aim.Unknown,
                            AbilityIds.Demolir => Aim.Rubble,
                            _ => Aim.Enemy,
                        });
                    }
                    else if (Heals(ability.Id))
                    {
                        Light(Where(game.HealTargets(ability.Id)), Aim.Ally);
                    }

                    break;
            }

            return targets;
        }
    }

    /// <summary>The abilities the engine plays that mend another Explorer.</summary>
    private static bool Heals(string ability) => ability is AbilityIds.Guerir or AbilityIds.Ranimer;

    private static Card CardFor(GrantedAction action) => action switch
    {
        GrantedAction.Move => Card.Move,
        GrantedAction.Reveal => Card.Reveal,
        _ => Card.Dig,
    };

    private HandResult Arm(Card card)
    {
        if (IsFrozen)
        {
            return HandResult.None;
        }

        if (Armed == card)
        {
            if (card == Card.Run && _route.Count > 0)
            {
                return SubmitRun();
            }

            PutDown();
            return HandResult.None;
        }

        if (!IsPlayable(card))
        {
            return HandResult.Say("Rien à faire avec cette action pour l'instant.");
        }

        Armed = card;
        _route.Clear();
        return HandResult.None;
    }

    private static HandResult Towards(Cell from, Cell cell, Func<Direction, GameCommand> command) =>
        from.DirectionTo(cell) is { } direction
            ? HandResult.Play(command(direction))
            : HandResult.Say($"{cell} n'est pas voisine de {from}.");

    /// <summary>
    /// One more step of Courir's route. Where the route stands after the steps already
    /// clicked is geometry alone — the engine checks each step is open once the whole
    /// route is sent.
    /// </summary>
    private HandResult ContinueRun(Cell cell)
    {
        var projected = RouteEnd;

        if (projected.DirectionTo(cell) is not { } direction)
        {
            PutDown();
            return HandResult.Say($"{cell} n'est pas voisine de {projected}.");
        }

        _route.Add(direction);

        return _route.Count >= LongestRoute ? SubmitRun() : HandResult.None;
    }

    private HandResult SubmitRun()
    {
        var run = new Run([.. _route]);
        PutDown();
        return HandResult.Play(run);
    }

    /// <summary>
    /// Ordonner takes two clicks: first the Explorer who is told to move, then the
    /// tile they are sent to.
    /// </summary>
    private HandResult Order(Cell cell)
    {
        if (_orderee is not { } orderee)
        {
            var targets = game.OrderTargets().ToHashSet();

            if (game.Explorers.FirstOrDefault(e => e.Cell == cell && targets.Contains(e.Id)) is not { } picked)
            {
                return HandResult.Say("Personne ici à qui donner un ordre.");
            }

            _orderee = picked.Id;
            return HandResult.Say($"Où envoyer {picked.Name} ?");
        }

        var from = game.Explorers[orderee.Value].Cell;
        PutDown();

        return from.DirectionTo(cell) is { } direction && game.StepsOf(orderee).Contains(direction)
            ? HandResult.Play(new UseAbility(AbilityIds.Ordonner, orderee, direction))
            : HandResult.Say($"{cell} n'est pas un pas possible depuis {from}.");
    }

    /// <summary>
    /// Plays the armed heal — plain Soigner, or the healing ability — on whoever stands
    /// on <paramref name="cell"/> and can be reached: the most hurt of them if the tile
    /// is crowded, since that is who a player pointing at it almost always means.
    /// </summary>
    private HandResult HealOn(Ability? ability, Cell cell)
    {
        // An ability card can stay in hand across a turn, and turn into one that mends
        // nobody.
        var reachable = ability is null ? game.HealTargets()
            : Heals(ability.Id) ? game.HealTargets(ability.Id)
            : [];
        var ids = reachable.ToHashSet();
        var patient = game.Explorers
            .Where(explorer => explorer.Cell == cell && ids.Contains(explorer.Id))
            .OrderBy(explorer => explorer.Health)
            .FirstOrDefault();

        if (patient is null)
        {
            return HandResult.Say("Personne à soigner sur cette case.");
        }

        return HandResult.Play(ability is null
            ? new Heal(patient.Id)
            : new UseAbility(ability.Id, patient.Id));
    }
}

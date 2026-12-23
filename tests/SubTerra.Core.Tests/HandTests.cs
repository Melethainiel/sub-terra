using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Randomness;
using SubTerra.Core.Setup;
using SubTerra.Core.Tiles;

namespace SubTerra.Core.Tests;

/// <summary>The card in hand: whether it plays, where it points, what a click makes of it.</summary>
public class HandTests
{
    private static readonly Cell Start = TempleSetup.EntranceCrossing;

    /// <summary>A crossroads laid just south of the Entrance: from it, three ways lie open.</summary>
    private static readonly Cell Hub = Start.Neighbour(Direction.South);

    private static readonly Cell East = Hub.Neighbour(Direction.East);

    private static readonly Cell West = Hub.Neighbour(Direction.West);

    private static TileDefinition Tile(TileKind kind) => new($"{kind}-test", kind, TileShape.Crossroads);

    private static Explorer Dealt(int seat, string sheetId, Cell at)
    {
        var sheet = ExplorerRoster.Find(sheetId)!;
        return new Explorer(new ExplorerId(seat), sheet.Name, sheet.MaxHealth, at, sheet);
    }

    /// <summary>A temple with the hub, the tiles asked for, and two bags' worth of plain ones.</summary>
    private static GameState Game(Explorer[] party, params (Cell Cell, TileKind Kind)[] tiles)
    {
        var board = TempleSetup.CreateBoard();
        board.PlaceFixed(Hub, new PlacedTile(Tile(TileKind.Normal)));

        foreach (var (cell, kind) in tiles)
        {
            board.PlaceFixed(cell, new PlacedTile(Tile(kind)));
        }

        return new GameState(party, board, new TileBag([Tile(TileKind.Normal), Tile(TileKind.Normal), Tile(TileKind.Normal)]), new Rng(1));
    }

    private static GameState Game(string sheetId, params (Cell Cell, TileKind Kind)[] tiles) =>
        Game([Dealt(0, sheetId, Hub)], tiles);

    /// <summary>Submits what the hand handed back, the way the table would.</summary>
    private static void Submit(GameState game, Hand hand, HandResult result)
    {
        var played = game.Play(result.Command!);
        Assert.True(played.Accepted, played.Rejection);
        hand.CatchUp(mine: true);
    }

    [Fact]
    public void ATargetedCardIsArmedAndLightsItsCells()
    {
        var game = Game("sapeur");
        var hand = new Hand(game);

        Assert.Equal(HandResult.None, hand.Press(Card.Move));

        Assert.Equal(Card.Move, hand.Armed);
        Assert.Equal(new Dictionary<Cell, Aim> { [Start] = Aim.Step }, hand.Targets);
    }

    [Fact]
    public void PressingTheArmedCardPutsItDown()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Reveal);
        Assert.All(hand.Targets.Values, aim => Assert.Equal(Aim.Unknown, aim));

        hand.Press(Card.Reveal);

        Assert.Null(hand.Armed);
        Assert.Empty(hand.Targets);
    }

    [Fact]
    public void AClickPlaysTheArmedCardAndPutsItDown()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Explore);

        var result = hand.Click(East);

        Assert.Equal(new Explore(Direction.East), result.Command);
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void AWrongClickSpendsTheCard()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Move);
        var far = East.Neighbour(Direction.East);

        Assert.Equal(HandResult.Say($"{far} n'est pas voisine de {Hub}."), hand.Click(far));
        Assert.Null(hand.Armed);
        Assert.Equal(HandResult.Say("Choisis d'abord une action."), hand.Click(Start));
    }

    [Fact]
    public void ACardWithNowhereToPointSaysSo()
    {
        var hand = new Hand(Game("sapeur"));

        Assert.False(hand.IsPlayable(Card.Dig));
        Assert.Equal(HandResult.Say("Rien à faire avec cette action pour l'instant."), hand.Press(Card.Dig));
        Assert.Null(hand.Armed);
    }

    [Theory]
    [InlineData(Card.Attack)]
    [InlineData(Card.Drop)]
    [InlineData(Card.Overexert)]
    [InlineData(Card.EndTurn)]
    public void ACardThatPointsNowhereIsPlayedAtOnceAndLeavesTheHandAlone(Card card)
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Move);

        Assert.True(hand.IsPlayable(card));
        Assert.NotNull(hand.Press(card).Command);
        Assert.Equal(Card.Move, hand.Armed);
    }

    [Fact]
    public void PickingUpNothingSaysThereIsNothingToDo()
    {
        var hand = new Hand(Game("sapeur"));

        Assert.True(hand.IsPlayable(Card.PickUp));
        Assert.Equal(HandResult.Say("Rien à faire ici."), hand.Press(Card.PickUp));
    }

    [Fact]
    public void MendingOnlyOneselfPlaysAtOnce()
    {
        var game = Game("sapeur");
        game.Play(new Overexert());
        var hand = new Hand(game);

        Assert.Equal(new Heal(new ExplorerId(0)), hand.Press(Card.Heal).Command);
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void MendingAmongSeveralTakesTheMostHurtOnTheCell()
    {
        var game = Game([Dealt(0, "sapeur", Hub), Dealt(1, "guide", Hub)]);
        game.Play(new Overexert());
        game.Play(new EndTurn());
        game.Play(new Overexert());
        game.Play(new Overexert());
        var hurt = game.Explorers.OrderBy(e => e.Health).First().Id;
        var hand = new Hand(game);

        Assert.Equal(HandResult.None, hand.Press(Card.Heal));
        Assert.Equal(Aim.Ally, hand.Targets[Hub]);
        Assert.Equal(new Heal(hurt), hand.Click(Hub).Command);
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void AHealOnAnEmptyCellSaysSo()
    {
        var game = Game([Dealt(0, "guerisseuse", Hub), Dealt(1, "guide", Start)]);
        game.Play(new EndTurn());
        game.Play(new Overexert());
        game.Play(new EndTurn());
        var hand = new Hand(game);

        hand.Press(Card.FirstAbility);

        Assert.Equal(new Dictionary<Cell, Aim> { [Start] = Aim.Ally }, hand.Targets);
        Assert.Equal(HandResult.Say("Personne à soigner sur cette case."), hand.Click(East));
        Assert.Null(hand.Armed);

        hand.Press(Card.FirstAbility);
        Assert.Equal(new UseAbility(AbilityIds.Guerir, new ExplorerId(1)), hand.Click(Start).Command);
    }

    [Fact]
    public void OrdonnerTakesTwoClicks()
    {
        var game = Game([Dealt(0, "aristocrate", Hub), Dealt(1, "guide", Start)]);
        var hand = new Hand(game);
        hand.Press(Card.FirstAbility);
        Assert.Equal(new Dictionary<Cell, Aim> { [Start] = Aim.Ally }, hand.Targets);

        Assert.Equal(HandResult.Say("Personne ici à qui donner un ordre."), hand.Click(East));
        Assert.Equal(Card.FirstAbility, hand.Armed);

        Assert.Equal(HandResult.Say("Où envoyer Le Guide ?"), hand.Click(Start));
        Assert.Equal(Aim.Step, hand.Targets[Hub]);

        var result = hand.Click(Hub);

        Assert.Equal(new UseAbility(AbilityIds.Ordonner, new ExplorerId(1), Direction.South), result.Command);
        Assert.Null(hand.Armed);
        Submit(game, hand, result);
    }

    [Fact]
    public void AnOrderToNowhereSpendsTheCard()
    {
        var game = Game([Dealt(0, "aristocrate", Hub), Dealt(1, "guide", Start)]);
        var hand = new Hand(game);
        hand.Press(Card.FirstAbility);
        hand.Click(Start);

        Assert.Equal(HandResult.Say($"{East} n'est pas un pas possible depuis {Start}."), hand.Click(East));
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void CourirSendsItsRouteAtTheThirdStep()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Run);

        Assert.False(hand.HasRoute);
        Assert.Equal(HandResult.None, hand.Click(Start));
        Assert.True(hand.HasRoute);
        // The way on from there, not from where the runner still stands.
        Assert.Contains(Hub, hand.Targets.Keys);
        Assert.All(hand.Targets.Keys, cell => Assert.NotNull(Start.DirectionTo(cell)));
        Assert.Equal(HandResult.None, hand.Click(Hub));
        var run = Assert.IsType<Run>(hand.Click(Start).Command);

        Assert.Equal([Direction.North, Direction.South, Direction.North], run.Steps);
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void PressingCourirAgainSendsTheRouteEarly()
    {
        var game = Game("sapeur");
        var hand = new Hand(game);
        hand.Press(Card.Run);
        hand.Click(Start);

        var result = hand.Press(Card.Run);

        Assert.Equal([Direction.North], Assert.IsType<Run>(result.Command).Steps);
        Assert.Null(hand.Armed);
        Submit(game, hand, result);
    }

    [Fact]
    public void ACourirStepThatIsNotNextDoorDropsTheRoute()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Run);
        hand.Click(Start);

        Assert.Equal(HandResult.Say($"{East} n'est pas voisine de {Start}."), hand.Click(East));
        Assert.Null(hand.Armed);
    }

    [Fact]
    public void ACellAimedAbilityPlaysWhereItAimsAndSaysWhereItDoesNot()
    {
        var hand = new Hand(Game("pretre"));
        Assert.False(hand.IsPlayable(Card.SecondAbility));

        // A dead end to the east, turned away: a wall to knock down.
        var board = TempleSetup.CreateBoard();
        board.PlaceFixed(Hub, new PlacedTile(Tile(TileKind.Normal)));
        board.PlaceFixed(East, new PlacedTile(new TileDefinition("dead-end", TileKind.Normal, TileShape.DeadEnd)));
        var sapper = new Hand(new GameState([Dealt(0, "sapeur", Hub)], board, new TileBag([]), new Rng(1)));
        sapper.Press(Card.SecondAbility);
        var (wall, aim) = sapper.Targets.First();
        Assert.Equal(Aim.Rubble, aim);
        Assert.IsType<UseAbility>(sapper.Click(wall).Command);

        sapper.Press(Card.SecondAbility);
        Assert.Equal(HandResult.Say($"Démolir ne vise pas {Hub}."), sapper.Click(Hub));
        Assert.Null(sapper.Armed);
    }

    [Fact]
    public void AGrantPutsItsCardInHandOncePerChange()
    {
        var game = Game("guide");
        var hand = new Hand(game);
        Submit(game, hand, hand.Press(Card.SecondAbility));
        Assert.Equal(Card.Reveal, hand.Armed);

        hand.PutDown();
        hand.CatchUp(mine: true);
        Assert.Null(hand.Armed);

        hand.Press(Card.Reveal);
        Submit(game, hand, hand.Click(East));

        // One of the two was taken: the card comes back for the other.
        Assert.Equal(Card.Reveal, hand.Armed);
    }

    [Fact]
    public void AGrantWaitsForThePendingQuestion()
    {
        var game = Game([Dealt(0, "guide", Hub)]);
        var hand = new Hand(game);
        Submit(game, hand, hand.Press(Card.SecondAbility));

        // A tile that can be turned more than one way raises a question.
        var board = TempleSetup.CreateBoard();
        board.PlaceFixed(Hub, new PlacedTile(Tile(TileKind.Normal)));
        var asking = new GameState(
            [Dealt(0, "guide", Hub)],
            board,
            new TileBag([new("t", TileKind.Normal, TileShape.Junction), new("u", TileKind.Normal, TileShape.Junction)]),
            new Rng(1));
        var other = new Hand(asking);
        asking.Execute(new UseAbility(AbilityIds.Illuminer));
        other.CatchUp(mine: true);
        asking.Execute(new Reveal(Direction.East));
        Assert.NotNull(asking.Pending);
        other.CatchUp(mine: true);

        Assert.Null(other.Armed);
        Assert.False(other.IsPlayable(Card.EndTurn));
        Assert.Equal(HandResult.None, other.Press(Card.Reveal));
        Assert.Equal(HandResult.None, other.Click(West));
        Assert.Empty(other.Targets);

        asking.Execute(new Decide(0));
        other.CatchUp(mine: true);

        Assert.Equal(Card.Reveal, other.Armed);
    }

    [Fact]
    public void ACardIsPutDownWhenItIsNoLongerMine()
    {
        var hand = new Hand(Game("sapeur"));
        hand.Press(Card.Move);

        hand.CatchUp(mine: false);

        Assert.Null(hand.Armed);
    }

    [Fact]
    public void ACardIsPutDownWhenItCanNoLongerBeUsed()
    {
        var game = Game("sapeur");
        var hand = new Hand(game);
        hand.Press(Card.Reveal);

        game.Play(new Move(Direction.North));
        game.Play(new Move(Direction.South));
        hand.CatchUp(mine: true);

        Assert.Null(hand.Armed);
        Assert.False(hand.IsPlayable(Card.Reveal));
        Assert.False(hand.IsPlayable(Card.Explore));
    }

    [Fact]
    public void ExploringNeverComesOutOfAGrant()
    {
        var game = Game("guide");
        Assert.True(game.Play(new Reveal(Direction.East)).Accepted);
        Assert.True(game.Play(new UseAbility(AbilityIds.Illuminer)).Accepted);
        var hand = new Hand(game);

        // No point left: the grant still reveals, but Explorer would let it go.
        Assert.Equal(0, game.ActionPoints);
        Assert.True(hand.IsPlayable(Card.Reveal));
        Assert.False(hand.IsPlayable(Card.Explore));
    }

    [Fact]
    public void ADownedExplorerOnlyCrawls()
    {
        var board = TempleSetup.CreateBoard();
        board.PlaceFixed(Hub, new PlacedTile(Tile(TileKind.Normal)));
        var game = new GameState(
            [Dealt(0, "guide", Hub), Dealt(1, "sapeur", Hub)],
            board,
            new TileBag([Tile(TileKind.Ruins), Tile(TileKind.Ruins)]),
            new Rng(1));

        // Ruins next door, so that there would be something to dig.
        Assert.True(game.Play(new Reveal(Direction.East)).Accepted);

        // Three hearts, one a turn, and the Guide is on the floor.
        while (!game.Explorers[0].IsDown)
        {
            game.Play(game.CurrentExplorer.Id.Value == 0 ? new Overexert() : new EndTurn());

            if (game.CurrentExplorer.Id.Value == 0 && game.HasOverexerted)
            {
                game.Play(new EndTurn());
            }
        }

        while (game.CurrentExplorer.Id.Value != 0)
        {
            game.Play(new EndTurn());
        }

        Assert.True(game.CurrentExplorer.IsDown);
        Assert.NotEmpty(game.DigTargets());
        var hand = new Hand(game);

        Assert.True(hand.IsPlayable(Card.Move));

        foreach (var card in new[] { Card.Explore, Card.Reveal, Card.Dig, Card.Run, Card.Heal })
        {
            Assert.False(hand.IsPlayable(card), card.ToString());
        }
    }

    // ---- Over many games ------------------------------------------------------

    private const int Games = 100;

    private const int Sampling = 10;

    private static readonly Card[] Targeted =
        [Card.Move, Card.Explore, Card.Reveal, Card.Dig, Card.Run, Card.Heal, Card.FirstAbility, Card.SecondAbility];

    [Fact]
    public void WhatTheHandOffersTheEngineAcceptsAndTheDownedAreOfferedOnlyLegs()
    {
        var offered = new HashSet<string>();
        var downedSeen = 0;

        for (var seed = 1; seed <= Games; seed++)
        {
            var random = new Random(seed);

            // Three of the ten, walking round the roster so that every sheet is dealt.
            var party = Enumerable.Range(0, 3)
                .Select(seat => ExplorerRoster.All[(seed + seat * 3) % ExplorerRoster.All.Count].Id)
                .ToArray();
            var game = GameState.NewGame(party.Select(id => ExplorerRoster.Find(id)!), (ulong)seed);
            var record = GameRecord.Start((ulong)seed, game.Difficulty, party);
            var hand = new Hand(game);

            bool Execute(GameCommand command)
            {
                if (!game.Execute(command).Accepted)
                {
                    return false;
                }

                record = record.With(command);
                hand.CatchUp(mine: true);
                return true;
            }

            for (var turn = 0; turn < 250 && !game.IsOver; turn++)
            {
                if (game.Pending is { } decision)
                {
                    Assert.Empty(hand.Targets);
                    Assert.Null(hand.Armed);
                    Execute(new Decide(random.Next(decision.Options.Count)));
                    continue;
                }

                if (game.CurrentExplorer.IsDown)
                {
                    downedSeen++;
                    AssertOnlyLegs(game, hand);
                }

                foreach (var card in Targeted.Where(card => new Hand(game).IsPlayable(card)))
                {
                    // Trying every cell replays the whole game each time: done the
                    // first time a card comes up, then only now and again.
                    var first = offered.Add($"{card}:{(card >= Card.FirstAbility ? hand.AbilityIn(card)!.Id : "")}");

                    if (first || turn % Sampling == Sampling - 1)
                    {
                        AssertEveryOfferIsAccepted(record, card);
                    }
                }

                Wander(game, hand, random, Execute);
            }
        }

        var expected = Targeted.Where(card => card < Card.FirstAbility).Select(card => $"{card}:")
            .Concat(ExplorerRoster.All.SelectMany(sheet => new[] { (Card.FirstAbility, sheet.First), (Card.SecondAbility, sheet.Second) })
                .Where(pair => !pair.Item2.IsPassive)
                .Select(pair => $"{pair.Item1}:{pair.Item2.Id}"));

        // Otherwise the property holds only for what happened to come up.
        Assert.Empty(expected.Except(offered));
        Assert.True(downedSeen > 0);
    }

    private static void AssertOnlyLegs(GameState game, Hand hand)
    {
        foreach (var card in new[] { Card.Explore, Card.Reveal, Card.Dig, Card.Run, Card.Heal })
        {
            Assert.False(hand.IsPlayable(card), $"{card} offered to {game.CurrentExplorer}");
            Assert.False(hand.Armed == card && hand.Targets.Count > 0, $"{card} lit for {game.CurrentExplorer}");
        }
    }

    /// <summary>
    /// Presses a playable card on a copy of the game and tries everything it lights,
    /// each on a fresh copy so that one click does not spoil the next.
    /// </summary>
    private static void AssertEveryOfferIsAccepted(GameRecord record, Card card)
    {
        (GameState Game, Hand Hand, HandResult Pressed) PressOnACopy()
        {
            var copy = record.Replay()!;
            var hand = new Hand(copy);
            return (copy, hand, hand.Press(card));
        }

        void Accepts(GameState copy, HandResult result)
        {
            Assert.True(result.Command is not null, $"{card}: {result.Line}");
            var played = copy.Execute(result.Command!);
            Assert.True(played.Accepted, $"{card} {result.Command}: {played.Rejection}");
        }

        var first = PressOnACopy();

        if (first.Pressed.Command is not null)
        {
            Accepts(first.Game, first.Pressed);
            return;
        }

        Assert.Equal(card, first.Hand.Armed);
        Assert.NotEmpty(first.Hand.Targets);

        foreach (var cell in first.Hand.Targets.Keys)
        {
            var (copy, hand, _) = PressOnACopy();
            var clicked = hand.Click(cell);

            if (card == Card.Run)
            {
                Assert.Equal(HandResult.None, clicked);

                // Any way on that is lit makes a route the engine takes.
                foreach (var further in hand.Targets.Keys)
                {
                    var (longer, running, _) = PressOnACopy();
                    running.Click(cell);
                    running.Click(further);
                    Accepts(longer, running.Press(card));
                }

                Accepts(copy, hand.Press(card));
            }
            else if (hand.Armed == card)
            {
                // Ordonner: the one picked, then each place to send them.
                Assert.NotEmpty(hand.Targets);

                foreach (var destination in hand.Targets.Keys)
                {
                    var (again, ordering, _) = PressOnACopy();
                    ordering.Click(cell);
                    Accepts(again, ordering.Click(destination));
                }
            }
            else
            {
                Accepts(copy, clicked);
            }
        }
    }

    /// <summary>Plays something through the hand, at random: a card, and a cell if it asks for one.</summary>
    private static void Wander(GameState game, Hand hand, Random random, Func<GameCommand, bool> execute)
    {
        var roll = random.Next(20);

        if (roll < 3)
        {
            if (execute(new Overexert()))
            {
                return;
            }
        }
        else if (roll < 6)
        {
            var cards = new[] { Card.PickUp, Card.Drop, Card.Attack };

            if (hand.Press(cards[random.Next(cards.Length)]).Command is { } command && execute(command))
            {
                return;
            }
        }

        var playable = Targeted.Where(hand.IsPlayable).ToList();

        if (playable.Count > 0 && roll != 19)
        {
            var card = playable[random.Next(playable.Count)];

            if (hand.Armed == card)
            {
                hand.PutDown();
            }

            var result = hand.Press(card);

            while (result.Command is null && hand.Targets.Count > 0)
            {
                var cells = hand.Targets.Keys.ToList();
                result = hand.Click(cells[random.Next(cells.Count)]);
            }

            if (card == Card.Run && result.Command is null)
            {
                result = hand.Press(card);
            }

            Assert.NotNull(result.Command);
            Assert.True(execute(result.Command!), $"{card}: {result.Command}");
            return;
        }

        execute(new EndTurn());
    }
}

using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Randomness;
using SubTerra.Core.Setup;
using SubTerra.Core.Tiles;

namespace SubTerra.Core.Tests;

/// <summary>Courir is one Se déplacer after another: each is settled before the next is taken.</summary>
public class RunTests
{
    private static readonly Cell Start = TempleSetup.EntranceCrossing;

    /// <summary>The Archéologue and a companion, with two spike traps in a row south of them.</summary>
    private static GameState OverTheSpikes(ulong seed)
    {
        var board = TempleSetup.CreateBoard();

        for (var row = 1; row <= 2; row++)
        {
            board.PlaceFixed(new Cell(Start.Column, row), new PlacedTile(
                new TileDefinition($"Spikes-{row}", TileKind.SpikeTrap, TileShape.Crossroads)));
        }

        var sheet = ExplorerRoster.Find("archeologue")!;

        return new GameState(
            [new Explorer(new ExplorerId(0), sheet.Name, sheet.MaxHealth, Start, sheet),
             new Explorer(new ExplorerId(1), "Prêtre", 5, Start)],
            board,
            new TileBag([]),
            new Rng(seed));
    }

    /// <summary>A seed whose first die springs the spikes.</summary>
    private static ulong Unlucky() =>
        Enumerable.Range(1, 100).Select(seed => (ulong)seed)
            .First(seed => new Rng(seed).RollDie() < GameState.SpikeTrapSafeRoll);

    /// <summary>Events as text: a question and its answer compare by what they say.</summary>
    private static IEnumerable<string> Told(IEnumerable<GameEvent> events) =>
        events.Select(e => e switch
        {
            DecisionRequired required => required.Decision.Prompt,
            DecisionMade made => made.Chosen.Label,
            _ => e.ToString()!,
        });

    [Fact]
    public void TheRerollIsOfferedBeforeTheSpikesDrawBlood()
    {
        var game = OverTheSpikes(Unlucky());

        var result = game.Execute(new Run([Direction.South]));

        Assert.Equal(DecisionKind.Reroll, game.Pending?.Kind);
        Assert.DoesNotContain(result.Events, e => e is HealthLost);
        Assert.Equal(5, game.Explorers[0].Health);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AnsweringMidRunDoesWhatItDoesMidMove(int answer)
    {
        var running = OverTheSpikes(Unlucky());
        var walking = OverTheSpikes(Unlucky());

        List<string> Take(GameState game, GameCommand command)
        {
            var events = Told(game.Execute(command).Events).ToList();
            events.AddRange(Told(game.Execute(new Decide(answer)).Events));

            while (game.Pending is not null)
            {
                events.AddRange(Told(game.Execute(new Decide(0)).Events));
            }

            return events;
        }

        Assert.Equal(Take(walking, new Move(Direction.South)), Take(running, new Run([Direction.South])));
        Assert.Equal(walking.Explorers[0].Health, running.Explorers[0].Health);
        Assert.Equal(walking.Rng.State, running.Rng.State);
    }

    [Fact]
    public void TwoSpikeTrapsInOneRunAskTwice()
    {
        var game = OverTheSpikes(Unlucky());

        var events = game.Play(new Run([Direction.South, Direction.South])).Events;

        Assert.Equal(2, events.Count(e => e is DecisionRequired { Decision.Kind: DecisionKind.Reroll }));
        Assert.Equal(2, events.Count(e => e is ExplorerMoved));
    }

    [Fact]
    public void ARunStopsAtTheWayOut()
    {
        var game = new GameState(
            [new Explorer(new ExplorerId(0), "Guide", 3, Start),
             new Explorer(new ExplorerId(1), "Prêtre", 5, Start)],
            TempleSetup.CreateBoard(),
            new TileBag([]),
            new Rng(1));

        var result = game.Play(new Run([Direction.North, Direction.South]));

        Assert.True(result.Accepted);
        Assert.True(game.Explorers[0].HasEscaped);
        Assert.Equal(TempleSetup.EntranceExit, game.Explorers[0].Cell);
        Assert.Single(result.Events.OfType<ExplorerMoved>());
        Assert.False(game.IsOver);
    }
}

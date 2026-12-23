using SubTerra.Core.Board;
using SubTerra.Core.Game;
using SubTerra.Core.Randomness;
using SubTerra.Core.Setup;
using SubTerra.Core.Tiles;

namespace SubTerra.Core.Tests;

public class EruptionTests
{
    private static GameState Game(Difficulty difficulty, int explorers, ulong seed = 1) =>
        new(
            Enumerable.Range(0, explorers).Select(index =>
                new Explorer(new ExplorerId(index), $"E{index}", 400, TempleSetup.EntranceCrossing)),
            TempleSetup.CreateBoard(),
            new TileBag([new TileDefinition("Normal", TileKind.Normal, TileShape.Crossroads)]),
            new Rng(seed),
            difficulty);

    [Theory]
    [InlineData(Difficulty.Beginner, 3, 27)]
    [InlineData(Difficulty.Beginner, 6, 20)]
    [InlineData(Difficulty.Normal, 4, 21)]
    [InlineData(Difficulty.Advanced, 5, 16)]
    [InlineData(Difficulty.Expert, 6, 12)]
    public void TheMarkerStartsWhereTheRulebookSaysItDoes(Difficulty difficulty, int party, int expected)
    {
        Assert.Equal(expected, EruptionTrack.StartingCount(difficulty, party));
    }

    [Fact]
    public void ASmallPartyIsReadOffTheThreeExplorerColumn()
    {
        // The rules never let you control fewer than three, so nothing below it exists.
        Assert.Equal(
            EruptionTrack.StartingCount(Difficulty.Normal, 3),
            EruptionTrack.StartingCount(Difficulty.Normal, 1));
    }

    [Fact]
    public void TheMarkerMovesOneStepPerRound()
    {
        var game = Game(Difficulty.Expert, explorers: 1);
        var start = game.EruptionCountdown;

        var result = game.Play(new EndTurn());

        Assert.Equal(start - 1, game.EruptionCountdown);
        Assert.Contains(new EruptionAdvanced(start - 1), result.Events);
    }

    [Fact]
    public void TheMarkerStandsStillMidRound()
    {
        var game = Game(Difficulty.Expert, explorers: 2);
        var start = game.EruptionCountdown;

        game.Play(new EndTurn());

        Assert.Equal(start, game.EruptionCountdown);
    }

    [Fact]
    public void ReachingZeroPutsTheMountainOnTheBrink()
    {
        var game = Game(Difficulty.Expert, explorers: 1);
        GameEvent? announcement = null;

        while (!game.IsVolcanoReady && !game.IsOver)
        {
            announcement = game.Play(new EndTurn()).Events.LastOrDefault(e => e is VolcanoReady)
                ?? announcement;
        }

        Assert.True(game.IsVolcanoReady);
        Assert.Equal(0, game.EruptionCountdown);
        Assert.IsType<VolcanoReady>(announcement);
        Assert.False(game.HasErupted);
    }

    [Fact]
    public void TheFlameAfterTheCountdownEndsTheExpeditionIfTheArtefactIsStillInside()
    {
        var game = Game(Difficulty.Expert, explorers: 1);

        while (!game.IsVolcanoReady && !game.IsOver)
        {
            game.Play(new EndTurn());
        }

        // Keep taking turns until the Peril die shows a flame.
        for (var turn = 0; turn < 400 && !game.IsOver; turn++)
        {
            game.Play(new EndTurn());
        }

        Assert.True(game.HasErupted);
        Assert.Equal(Outcome.ForgottenForever, game.Outcome);
        Assert.True(game.IsOver);
    }

    [Fact]
    public void ALostEruptionIsTheLastThingThatHappens()
    {
        // Two explorers share a guardian's tile, and the mountain opens on the second
        // one's turn: the round would end there, with the guardian asking whom to strike.
        for (ulong seed = 1; seed < 2_000; seed++)
        {
            var game = new GameState(
                Enumerable.Range(0, 2).Select(index =>
                    new Explorer(new ExplorerId(index), $"E{index}", 400, TempleSetup.EntranceCrossing)),
                TempleSetup.CreateBoard(),
                new TileBag([new TileDefinition("Guardian", TileKind.Guardian, TileShape.Crossroads)]),
                new Rng(seed),
                Difficulty.Expert);
            game.Play(new Reveal(Direction.South));

            while (!game.IsOver)
            {
                var tie = game.CurrentExplorer.Id == new ExplorerId(1)
                    && game.Guardians.Any(cell => game.ExplorersOn(cell).Count() == 2);
                var result = game.Execute(new EndTurn());

                while (!game.IsOver && game.Pending is not null)
                {
                    result = game.Execute(new Decide(0));
                }

                if (tie && result.Events.Any(e => e is VolcanoErupted))
                {
                    Assert.Equal(new GameEnded(Outcome.ForgottenForever), result.Events[^1]);
                    Assert.Null(game.Pending);
                    return;
                }
            }
        }

        Assert.Fail("Aucune graine ne convient.");
    }
}

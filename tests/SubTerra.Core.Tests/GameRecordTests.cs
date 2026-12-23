using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Setup;
using SubTerra.Core.Tiles;

namespace SubTerra.Core.Tests;

/// <summary>A game is its record: saved, sent to a latecomer, replayed — always the same game.</summary>
public class GameRecordTests
{
    private static readonly string[] Party = ["guide", "pretre", "combattante"];

    /// <summary>A few turns of a real game, recorded as they are played.</summary>
    private static (GameState Game, GameRecord Record) Played(ulong seed = 7)
    {
        var game = GameState.NewGame(Party.Select(id => ExplorerRoster.Find(id)!), seed);
        var record = GameRecord.Start(seed, Difficulty.Normal, Party);

        void Play(GameCommand command)
        {
            if (game.Execute(command).Accepted)
            {
                record = record.With(command);
            }

            // Whatever the table is asked along the way is answered, and recorded too.
            while (game.Pending is not null)
            {
                game.Execute(new Decide(0));
                record = record.With(new Decide(0));
            }
        }

        Play(new Reveal(Direction.South));
        Play(new Move(Direction.South));
        Play(new EndTurn());
        Play(new Overexert());
        Play(new EndTurn());
        Play(new EndTurn());
        Play(new Move(Direction.North));
        Play(new EndTurn());

        return (game, record);
    }

    [Fact]
    public void ReplayingARecordRebuildsTheSameGame()
    {
        var (game, record) = Played();

        var replayed = record.Replay();

        Assert.NotNull(replayed);
        Assert.Equal(game.Fingerprint, replayed.Fingerprint);
    }

    [Fact]
    public void ARecordSurvivesBeingWrittenAndReadBack()
    {
        var (game, record) = Played();

        var back = GameRecord.Decode(record.Encode());

        Assert.NotNull(back);
        Assert.Equal(record.Commands, back.Commands);
        Assert.Equal(game.Fingerprint, back.Replay()!.Fingerprint);
    }

    [Fact]
    public void ANewRecordReplaysIntoAFreshGame()
    {
        var record = GameRecord.Start(3, Difficulty.Expert, Party);
        var fresh = GameState.NewGame(Party.Select(id => ExplorerRoster.Find(id)!), 3, Difficulty.Expert);

        Assert.Equal(fresh.Fingerprint, record.Replay()!.Fingerprint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("subterra-record 999\nseed 1\ndifficulty Normal\nparty guide,pretre,combattante\n")]
    [InlineData("subterra-record 2\nseed -1\ndifficulty Normal\nparty guide,pretre,combattante\n")]
    [InlineData("subterra-record 2\nseed 1\ndifficulty Impossible\nparty guide,pretre,combattante\n")]
    [InlineData("subterra-record 2\nseed 1\ndifficulty Normal\nparty guide,pretre,combattante\nfly:North\n")]
    public void WhatIsNotARecordIsRefused(string text) => Assert.Null(GameRecord.Decode(text));

    [Fact]
    public void ARecordThatNoLongerPlaysDoesNotReplay()
    {
        // Reads fine, but nothing has been laid south of the Entrance to walk onto.
        var record = GameRecord.Start(1, Difficulty.Normal, Party).With(new Move(Direction.South));

        Assert.Null(record.Replay());
    }

    [Fact]
    public void AnUnknownExplorerDoesNotReplay()
    {
        Assert.Null(GameRecord.Start(1, Difficulty.Normal, ["guide", "pretre", "fantome"]).Replay());
    }

    [Fact]
    public void ARunAndItsArbitrationReplayIntoTheSameGame()
    {
        string[] party = ["archeologue", "guide", "pretre"];

        // A seed whose first reveal can put spikes south of the Entrance.
        for (ulong seed = 1; seed < 500; seed++)
        {
            var game = GameState.NewGame(party.Select(id => ExplorerRoster.Find(id)!), seed);
            var record = GameRecord.Start(seed, Difficulty.Normal, party);

            void Play(GameCommand command)
            {
                Assert.True(game.Execute(command).Accepted);
                record = record.With(command);
            }

            Play(new Reveal(Direction.South));

            while (game.Pending is { } asked)
            {
                var spikes = asked.Options.ToList().FindIndex(option => option.Tile?.Kind == TileKind.SpikeTrap);
                Play(new Decide(asked.Kind == DecisionKind.TileChoice && spikes >= 0 ? spikes : 0));
            }

            if (game.Board.TileAt(TempleSetup.EntranceCrossing.Neighbour(Direction.South))?.Kind != TileKind.SpikeTrap)
            {
                continue;
            }

            Play(new Overexert());
            Play(new Run([Direction.South]));
            Assert.Equal(DecisionKind.Reroll, game.Pending?.Kind);
            Play(new Decide(1));

            while (game.Pending is not null)
            {
                Play(new Decide(0));
            }

            Assert.Equal(game.Fingerprint, GameRecord.Decode(record.Encode())!.Replay()!.Fingerprint);
            return;
        }

        Assert.Fail("Aucune graine ne convient.");
    }

    private const string FirstVersion =
        "subterra-record 1\nseed 7\ndifficulty Normal\nparty guide,pretre,combattante\n";

    [Fact]
    public void AFirstVersionRecordWithoutARunIsStillRead()
    {
        var record = GameRecord.Decode(FirstVersion + "reveal:South\n");

        Assert.NotNull(record);
        Assert.StartsWith("subterra-record 2\n", record.Encode());
    }

    [Fact]
    public void AFirstVersionRecordWithARunIsRefused() =>
        Assert.Null(GameRecord.Decode(FirstVersion + "reveal:South\nrun:East\n"));
}

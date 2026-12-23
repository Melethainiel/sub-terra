using SubTerra.Core.Board;
using SubTerra.Core.Game;
using SubTerra.Core.Randomness;
using SubTerra.Core.Seating;
using SubTerra.Core.Setup;
using SubTerra.Core.Tiles;

namespace SubTerra.Core.Tests;

/// <summary>Who may play, who is told, and what a table does when machines disagree.</summary>
public class SharedTableTests
{
    private const long Ana = 2;

    private const long Ben = 3;

    /// <summary>The first Explorer is Ana's, the second Ben's, the third the host's.</summary>
    private static readonly IReadOnlyList<Seat> Party =
        [new("guide", Ana), new("pretre", Ben), new("combattante", Seat.HostPeer)];

    private static readonly GameCommand Reveal = new Reveal(Direction.South);

    /// <summary>A host and its clients, all with the same fresh game, not yet seated.</summary>
    private static (TableWire Wire, TableWire.Machine Host, TableWire.Machine[] Clients) Lobby(
        IReadOnlyList<Seat> party, params long[] peers)
    {
        var wire = new TableWire();
        var machines = new[] { Seat.HostPeer }.Concat(peers).Select(peer =>
        {
            var machine = wire.Connect(peer);
            machine.Sit(SharedTable.Start(11, Difficulty.Normal, party, machine, peer));
            return machine;
        }).ToList();

        return (wire, machines[0], [.. machines.Skip(1)]);
    }

    /// <summary>The same, everyone seated and play open.</summary>
    private static (TableWire Wire, TableWire.Machine Host, TableWire.Machine[] Clients) Seated(
        IReadOnlyList<Seat> party, params long[] peers)
    {
        var table = Lobby(party, peers);
        table.Host.Table.Open();

        foreach (var client in table.Clients)
        {
            client.Table.Open();
            client.Table.Knock();
        }

        table.Wire.Deliver();
        return table;
    }

    private static void Submit(TableWire wire, TableWire.Machine machine, GameCommand command)
    {
        machine.Table.Submit(command);
        wire.Deliver();
    }

    private static void AssertSameGame(params TableWire.Machine[] machines)
    {
        foreach (var machine in machines)
        {
            Assert.Equal(machines[0].Table.Game.Fingerprint, machine.Table.Game.Fingerprint);
            Assert.Equal(machines[0].Table.Record!.Commands, machine.Table.Record!.Commands);
        }
    }

    [Fact]
    public void ASoloPlayerPlaysEverySeatAtOnce()
    {
        var table = SharedTable.Start(11, Difficulty.Normal, Party);
        var settled = new List<GameCommand>();
        table.Settled += (_, command, _) => settled.Add(command);
        table.Open();

        table.Submit(Reveal);
        table.Submit(new EndTurn());
        table.Submit(new EndTurn());

        Assert.True(table.Begun);
        Assert.True(table.KeepsTheGame);
        Assert.Equal(3, settled.Count);
        Assert.Equal(["reveal:South", "endturn", "endturn"], table.Record!.Commands);
        Assert.Equal(table.Game.Fingerprint, table.Record.Replay()!.Fingerprint);
    }

    [Fact]
    public void AClientsMoveReachesEveryone()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);

        Submit(wire, clients[0], Reveal);
        Submit(wire, clients[0], new EndTurn());
        Submit(wire, clients[1], new EndTurn());

        Assert.Equal(3, host.Table.Record!.Commands.Count);
        AssertSameGame(host, clients[0], clients[1]);
        Assert.True(host.Table.KeepsTheGame);
        Assert.False(clients[0].Table.KeepsTheGame);
    }

    [Fact]
    public void PlayingOutOfTurnIsRefused()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);

        Submit(wire, clients[1], Reveal);

        Assert.Equal("C'est à Le Guide de jouer.", clients[1].Said.Last());
        Assert.DoesNotContain(wire.Delivered, message => message.Kind == "Request");

        // A client that asks anyway is turned down by the host, privately.
        clients[1].Request("reveal:South");
        wire.Deliver();

        Assert.Equal("Ce n'est pas à vous de jouer.", clients[1].Said.Last());
        Assert.DoesNotContain("Ce n'est pas à vous de jouer.", clients[0].Said);
        Assert.Empty(host.Table.Record!.Commands);
    }

    [Fact]
    public void AnIllegalMoveIsRefusedAndAnUnreadableOneDropped()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);

        Submit(wire, clients[0], new Decide(0));

        Assert.Equal("Aucun arbitrage en attente.", clients[0].Said.Last());

        var said = clients[0].Said.Count;
        clients[0].Request("teleport:South");
        wire.Deliver();

        Assert.Equal(said, clients[0].Said.Count);
        Assert.Single(host.Logged);
        Assert.Empty(host.Table.Record!.Commands);
        Assert.DoesNotContain(wire.Delivered, message => message.Kind == "Play");
    }

    /// <summary>Seat 1 empties the bag on their turn, and the leader, seat 0, must say
    /// where the Sanctuary opens.</summary>
    private static GameState AboutToFindTheSanctuary()
    {
        var start = TempleSetup.EntranceCrossing;
        var game = new GameState(
            [new Explorer(new ExplorerId(0), "Guide", 20, start),
             new Explorer(new ExplorerId(1), "Prêtre", 20, start)],
            TempleSetup.CreateBoard(),
            new TileBag([new TileDefinition("Normal-test", TileKind.Normal, TileShape.Corner)]),
            new Rng(1));
        game.Execute(new EndTurn());
        game.Execute(new Reveal(Direction.South));
        game.Execute(new Decide(0)); // Which way the tile lies: seat 1's own call.
        return game;
    }

    [Fact]
    public void ADecisionIsAnsweredOnlyByItsChooser()
    {
        IReadOnlyList<Seat> party = [new("guide", Ana), new("pretre", Ben)];
        var wire = new TableWire();
        var host = wire.Connect(Seat.HostPeer);
        var ana = wire.Connect(Ana);
        var ben = wire.Connect(Ben);

        foreach (var (machine, peer) in new[] { (host, Seat.HostPeer), (ana, Ana), (ben, Ben) })
        {
            machine.Sit(new SharedTable(AboutToFindTheSanctuary(), null, party, machine, peer));
        }

        host.Table.Open();
        ana.Table.Knock();
        ben.Table.Knock();
        wire.Deliver();

        Assert.Equal(new ExplorerId(1), host.Table.Game.CurrentExplorer.Id);
        Assert.Equal(new ExplorerId(0), host.Table.Due);
        Assert.Equal(DecisionKind.SanctuarySite, host.Table.Game.Pending!.Kind);

        ben.Request("decide:1");
        wire.Deliver();

        Assert.NotNull(host.Table.Game.Pending);
        Assert.Equal("Ce n'est pas à vous de jouer.", ben.Said.Last());

        Submit(wire, ana, new Decide(1));

        Assert.Null(host.Table.Game.Pending);
        Assert.Equal(host.Table.Game.Fingerprint, ana.Table.Game.Fingerprint);
        Assert.Equal(host.Table.Game.Fingerprint, ben.Table.Game.Fingerprint);
    }

    [Fact]
    public void PlayWaitsForEverybody()
    {
        var (wire, host, clients) = Lobby(Party, Ana, Ben);
        host.Table.Open();
        clients[0].Table.Knock();
        wire.Deliver();

        Assert.False(host.Table.Begun);
        Assert.False(clients[0].Table.Begun);

        // Neither the host's own player nor a request jumps the gun.
        host.Table.Submit(Reveal);
        clients[0].Request("reveal:South");
        wire.Deliver();

        Assert.Empty(host.Table.Record!.Commands);
        Assert.Equal("En attente des autres joueurs…", clients[0].Said.Last());

        clients[1].Table.Knock();
        wire.Deliver();

        Assert.All([host, clients[0], clients[1]], machine => Assert.True(machine.Table.Begun));
        Assert.Equal("Tout le monde est là. L'expédition commence.", clients[1].Said.Last());
    }

    [Fact]
    public void PlayOpensWhenTheLastOneAwaitedLeaves()
    {
        var (wire, host, clients) = Lobby(Party, Ana, Ben);
        host.Table.Open();
        clients[0].Table.Knock();
        wire.Deliver();
        Assert.False(host.Table.Begun);

        wire.Disconnect(Ben);
        host.Table.PeerLeft(Ben);
        wire.Deliver();

        Assert.True(host.Table.Begun);
        Assert.True(clients[0].Table.Begun);
    }

    [Fact]
    public void AHostLeftAloneBeforePlayOpensPlaysOn()
    {
        IReadOnlyList<Seat> party = [new("guide", Ana), new("pretre", Seat.HostPeer), new("combattante", Seat.HostPeer)];
        var (wire, host, _) = Lobby(party, Ana);
        host.Table.Open();

        wire.Disconnect(Ana);
        host.Table.PeerLeft(Ana);

        Assert.True(host.Table.Begun);
        Assert.All(host.Table.Party, seat => Assert.Equal(Seat.HostPeer, seat.Peer));
    }

    [Fact]
    public void SomeoneSeatedWhoLeavesDoesNotCountForSomeoneStillLoading()
    {
        const long Cleo = 40;
        var (wire, host, clients) = Lobby(Party, Ana, Ben, Cleo);
        host.Table.Open();
        clients[0].Table.Knock();
        wire.Deliver();

        wire.Disconnect(Ana);
        host.Table.PeerLeft(Ana);
        clients[1].Table.Knock();
        wire.Deliver();
        Assert.False(host.Table.Begun);

        clients[2].Table.Knock();
        wire.Deliver();
        Assert.True(host.Table.Begun);
    }

    [Fact]
    public void AKnockThatCrossedBeginIsAnsweredAlone()
    {
        var (wire, host, clients) = Lobby(Party, Ana, Ben);
        host.Table.Open();
        clients[0].Table.Knock();
        clients[0].Table.Knock();
        clients[1].Table.Knock();
        wire.Deliver();

        var before = wire.Delivered.Count;
        clients[1].Knock(0);
        wire.Deliver();

        var answer = Assert.Single(wire.Delivered.Skip(before), message => message.Kind == "Begin");
        Assert.Equal(Ben, answer.To);
    }

    [Fact]
    public void AKnockFromBehindGetsTheGameHandedOver()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);
        wire.Drop = message => message.Kind == "Play" && message.To == Ben;
        Submit(wire, clients[0], Reveal);
        wire.Drop = _ => false;
        var behind = clients[1].Table;

        clients[1].Knock(behind.Record!.Commands.Count);
        wire.Deliver();

        Assert.NotSame(behind, clients[1].Table);
        AssertSameGame(host, clients[1]);
    }

    [Fact]
    public void ALateArrivalReplaysTheGameAndTakesTheSeatsLeftBehind()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);
        Submit(wire, clients[0], Reveal);

        wire.Disconnect(Ana);
        host.Table.PeerLeft(Ana);
        wire.Deliver();

        Assert.True(host.Table.Owns(new ExplorerId(0)));
        Assert.Equal(Seat.HostPeer, clients[1].Table.Party[0].Peer);
        Submit(wire, host, new EndTurn());

        const long back = 9;
        var late = wire.Connect(back);
        host.Table.PeerArrived(back);
        wire.Deliver();
        late.Table.Knock();
        wire.Deliver();

        Assert.True(late.Table.Begun);
        Assert.True(late.Table.Owns(new ExplorerId(0)));
        Assert.False(host.Table.Owns(new ExplorerId(0)));
        Assert.Equal(back, clients[1].Table.Party[0].Peer);
        AssertSameGame(host, late, clients[1]);
    }

    [Fact]
    public void ADroppedPlayLeadsToAResync()
    {
        var (wire, host, clients) = Seated(Party, Ana, Ben);
        var drifted = clients[1].Table;
        wire.Drop = message => message.Kind == "Play" && message.To == Ben;
        Submit(wire, clients[0], Reveal);
        wire.Drop = _ => false;

        Submit(wire, clients[0], new EndTurn());

        Assert.Contains("Désynchronisation avec l'hôte : la partie est rechargée depuis la sienne.", clients[1].Said);
        Assert.NotSame(drifted, clients[1].Table);
        AssertSameGame(host, clients[0], clients[1]);
    }

    [Fact]
    public void APlayThatIsRefusedIsNotRecorded()
    {
        var (wire, _, clients) = Seated(Party, Ana, Ben);
        var client = clients[0];
        var fingerprint = client.Table.Game.Fingerprint;
        var settled = 0;
        client.Table.Settled += (_, _, _) => settled++;
        wire.Hold = message => message.Kind == "Resync";

        client.Table.OnPlay("decide:0", fingerprint);
        wire.Deliver();

        Assert.Empty(client.Table.Record!.Commands);
        Assert.Equal(0, settled);
        Assert.Equal("Désynchronisation avec l'hôte : la partie est rechargée depuis la sienne.", client.Said.Last());

        wire.Release();

        Assert.Contains(wire.Delivered, message => message.Kind == "Resync");
    }

    [Fact]
    public void TheHostLeavingClosesPlay()
    {
        var (_, _, clients) = Seated(Party, Ana, Ben);

        clients[0].Table.HostGone();

        Assert.False(clients[0].Table.Begun);
        Assert.Equal("L'hôte a quitté la partie.", clients[0].Said.Last());
    }

    [Fact]
    public void ThePartyGoesOverTheWireAndBack()
    {
        Assert.Equal("guide:2;pretre:3;combattante:1", Seat.Encode(Party));
        Assert.Equal(Party, Seat.Decode(Seat.Encode(Party)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(";;;")]
    [InlineData("guide")]
    [InlineData("guide:moi")]
    [InlineData("guide:1:2")]
    [InlineData("intrus:1")]
    public void JunkIsNobodyAtTheTable(string? text) => Assert.Empty(Seat.Decode(text));

    [Fact]
    public void AJunkSeatDoesNotTakeTheOthersWithIt() =>
        Assert.Equal([new Seat("guide", 1)], Seat.Decode("intrus:1;guide:1;pretre:x"));
}

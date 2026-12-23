using SubTerra.Core.Explorers;
using SubTerra.Core.Game;

namespace SubTerra.Core.Seating;

/// <summary>
/// One machine's end of a table: its game, who sits where, and the protocol that
/// keeps every machine on the same game. The host alone decides; a client asks, then
/// replays what the host says happened. A solo game is the same table with no link.
/// </summary>
public sealed class SharedTable
{
    private const string Waiting = "En attente des autres joueurs…";

    private readonly ITableLink? _link;

    private readonly long _localPeer;

    /// <summary>Host only: the peers that have the temple on screen.</summary>
    private readonly HashSet<long> _seated = [];

    /// <summary>Seats the host only minds for a player who dropped out.</summary>
    private readonly HashSet<int> _orphans = [];

    /// <param name="record">The game so far, or <c>null</c> for a throwaway game that
    /// nobody will save or be handed.</param>
    /// <param name="link">The way to the other machines, or <c>null</c> for a solo game.</param>
    public SharedTable(
        GameState game,
        GameRecord? record,
        IReadOnlyList<Seat> party,
        ITableLink? link = null,
        long localPeer = Seat.HostPeer)
    {
        Game = game;
        Record = record;
        Party = party;
        _link = link;
        _localPeer = localPeer;
        Begun = link is null;
    }

    /// <summary>A fresh game for the party the lobby agreed on.</summary>
    public static SharedTable Start(
        ulong seed,
        Difficulty difficulty,
        IReadOnlyList<Seat> party,
        ITableLink? link = null,
        long localPeer = Seat.HostPeer)
    {
        var record = GameRecord.Start(seed, difficulty, party.Select(seat => seat.SheetId));
        var sheets = party.Select(seat => ExplorerRoster.Find(seat.SheetId)).OfType<ExplorerSheet>().ToList();

        return new SharedTable(GameState.NewGame(sheets, seed, difficulty), record, party, link, localPeer);
    }

    /// <summary>
    /// A game picked up — a save, or the game a latecomer is handed — or <c>null</c>
    /// if its record does not replay.
    /// </summary>
    public static SharedTable? Replay(
        GameRecord record,
        IReadOnlyList<Seat> party,
        ITableLink? link = null,
        long localPeer = Seat.HostPeer) =>
        record.Replay() is { } game ? new SharedTable(game, record, party, link, localPeer) : null;

    /// <summary>A command was played on this machine's game: who acted, what, and what came of it.</summary>
    public event Action<ExplorerId, GameCommand, IReadOnlyList<GameEvent>>? Settled;

    /// <summary>A line for the players to read.</summary>
    public event Action<string>? Said;

    /// <summary>A line for the developer's log: something went wrong on the wire.</summary>
    public event Action<string>? Logged;

    /// <summary>Seats or the state of play changed: redraw. A settled command only
    /// raises <see cref="Settled"/>.</summary>
    public event Action? Changed;

    public GameState Game { get; }

    /// <summary>The game so far: what is saved, and what a latecomer is handed.</summary>
    public GameRecord? Record { get; private set; }

    public IReadOnlyList<Seat> Party { get; private set; }

    /// <summary>
    /// Whoever is due to act: the chooser while an arbitration stands, the explorer
    /// whose turn it is otherwise.
    /// </summary>
    public ExplorerId Due => Game.Pending is { } decision ? decision.Chooser : Game.CurrentExplorer.Id;

    /// <summary>Whether play is open: at once when solo, once everyone is seated online.</summary>
    public bool Begun { get; private set; }

    public bool IsOnline => _link is not null;

    public bool IsHost => !IsOnline || _localPeer == Seat.HostPeer;

    /// <summary>Whether this machine keeps the game: alone, or hosting — a client's
    /// game is the host's to save. A finished game is not worth keeping: see
    /// <see cref="GameState.IsOver"/>.</summary>
    public bool KeepsTheGame => IsHost && Record is not null;

    /// <summary>Whether this machine is the one that plays that Explorer.</summary>
    public bool Owns(ExplorerId explorer) => !IsOnline || PeerOf(explorer) == _localPeer;

    /// <summary>The line that turns this machine's player away, or <c>null</c> when it
    /// is theirs to act.</summary>
    public string? NotYourTurn => Owns(Due) ? null : $"C'est à {Game.Explorers[Due.Value].Name} de jouer.";

    // ------------------------------------------------------- this machine's player

    /// <summary>Plays a command for this machine's player, or asks the host to.</summary>
    public void Submit(GameCommand? command)
    {
        if (command is null)
        {
            Say("Rien à faire ici.");
            return;
        }

        if (!Begun)
        {
            Say(Waiting);
            return;
        }

        if (NotYourTurn is { } refusal)
        {
            Say(refusal);
            return;
        }

        if (!IsHost)
        {
            _link!.Request(CommandCodec.Encode(command));
            return;
        }

        var result = Settle(command);

        if (!result.Accepted)
        {
            Say(result.Rejection ?? "Impossible.");
        }
    }

    /// <summary>
    /// Sits down, once the screen is listening. Nobody plays until everyone has the
    /// temple on screen: a command sent to a peer still loading would be lost, and a
    /// lost command is a divergence.
    /// </summary>
    public void Open()
    {
        if (!IsOnline)
        {
            return;
        }

        if (IsHost)
        {
            SitDown(_localPeer);
            return;
        }

        Changed?.Invoke();
    }

    /// <summary>A client says it is here, to be repeated until <see cref="Begun"/>: the
    /// host may still be leaving the lobby.</summary>
    public void Knock()
    {
        if (!IsHost && !Begun)
        {
            _link!.Knock(Record?.Commands.Count ?? 0);
        }
    }

    // --------------------------------------------------------------- the messages

    /// <summary>A client asking the host for something. Anything here is suspect.</summary>
    public void OnRequest(long sender, string line)
    {
        if (!IsOnline || !IsHost)
        {
            return;
        }

        if (CommandCodec.Decode(line) is not { } command)
        {
            Logged?.Invoke($"Commande illisible de {sender} : {line}");
            return;
        }

        if (!Begun)
        {
            _link!.Refuse(sender, Waiting);
            return;
        }

        if (PeerOf(Due) != sender)
        {
            _link!.Refuse(sender, "Ce n'est pas à vous de jouer.");
            return;
        }

        var result = Settle(command);

        if (!result.Accepted)
        {
            _link!.Refuse(sender, result.Rejection ?? "Impossible.");
        }
    }

    public void OnRefused(string reason) => Say(reason);

    /// <summary>
    /// The host says this happened. Every peer replays it on its own game — same seed,
    /// same commands, same temple — and checks it landed on the same state.
    /// </summary>
    public void OnPlay(string line, long fingerprint)
    {
        if (CommandCodec.Decode(line) is not { } command)
        {
            return;
        }

        // Rather than play on a game that is no longer the host's, take the host's.
        if (!Settle(command).Accepted || Game.Fingerprint != fingerprint)
        {
            Logged?.Invoke($"Désynchronisation après « {line} » : resynchronisation.");
            Say("Désynchronisation avec l'hôte : la partie est rechargée depuis la sienne.");
            _link?.AskForResync();
        }
    }

    /// <summary>
    /// A peer is at the table, having played <paramref name="commands"/> commands. One
    /// that fell behind — the game moved on while it was still loading, and the
    /// commands sent meanwhile found no table — is handed the game again rather than
    /// let in to drift.
    /// </summary>
    public void OnKnock(long sender, int commands)
    {
        if (!IsOnline || !IsHost)
        {
            return;
        }

        if (Record is { } record && commands != record.Commands.Count)
        {
            HandGame(sender);
            return;
        }

        SitDown(sender);
    }

    public void OnBegin()
    {
        Begun = true;
        Changed?.Invoke();
        Say("Tout le monde est là. L'expédition commence.");
    }

    public void OnSeats(string party)
    {
        Party = Seat.Decode(party);
        Changed?.Invoke();
    }

    public void OnResync(long sender)
    {
        if (IsOnline && IsHost)
        {
            HandGame(sender);
        }
    }

    // ------------------------------------------------------------ coming and going

    /// <summary>
    /// Someone connects while this host's game is under way: they take over the seats
    /// of whoever dropped out, if anyone did — the same player back, most likely, under
    /// a new peer id — and are handed the whole game to replay.
    /// </summary>
    public void PeerArrived(long peer)
    {
        if (!IsOnline || !IsHost)
        {
            return;
        }

        if (_orphans.Count > 0)
        {
            Party = [.. Party.Select((seat, index) => _orphans.Contains(index) ? seat with { Peer = peer } : seat)];
            _orphans.Clear();
            _link!.Seats(Seat.Encode(Party));
            Changed?.Invoke();
            Say("Un joueur revient et reprend ses Explorateurs.");
        }

        HandGame(peer);
    }

    /// <summary>
    /// A player who drops out would otherwise take their Explorers' turns with them.
    /// The host picks up their seats so the expedition can go on.
    /// </summary>
    public void PeerLeft(long peer)
    {
        if (!IsOnline || !IsHost)
        {
            return;
        }

        for (var index = 0; index < Party.Count; index++)
        {
            if (Party[index].Peer == peer)
            {
                _orphans.Add(index);
            }
        }

        Party = [.. Party.Select(seat => seat.Peer == peer ? seat with { Peer = Seat.HostPeer } : seat)];
        _link!.Seats(Seat.Encode(Party));
        Changed?.Invoke();
        Say($"Le joueur {peer} a quitté la table ; l'hôte reprend ses Explorateurs.");

        // They may have been the last one everybody was waiting for.
        _seated.Remove(peer);

        if (!Begun)
        {
            BeginIfAllSeated();
        }
    }

    /// <summary>The host left: there is no table any more to play at.</summary>
    public void HostGone()
    {
        Say("L'hôte a quitté la partie.");
        Begun = false;
        Changed?.Invoke();
    }

    // -------------------------------------------------------------------- within

    private long? PeerOf(ExplorerId explorer) =>
        explorer.Value >= 0 && explorer.Value < Party.Count ? Party[explorer.Value].Peer : null;

    private void Say(string line) => Said?.Invoke(line);

    /// <summary>
    /// The one place a command is played: execute, remember, tell the screen and, on a
    /// host, tell everyone else. A refused command leaves no trace.
    /// </summary>
    private CommandResult Settle(GameCommand command)
    {
        var actor = Due;
        var result = Game.Execute(command);

        if (!result.Accepted)
        {
            return result;
        }

        Record = Record?.With(command);
        Settled?.Invoke(actor, command, result.Events);

        if (IsOnline && IsHost)
        {
            _link!.Play(CommandCodec.Encode(command), Game.Fingerprint);
        }

        return result;
    }

    private void HandGame(long peer)
    {
        if (Record is { } record)
        {
            _link!.HandGame(peer, record.Encode(), Seat.Encode(Party));
        }
    }

    private void SitDown(long peer)
    {
        _seated.Add(peer);

        // A knock that crossed the answer: say it again to that peer alone.
        if (Begun)
        {
            if (peer != _localPeer)
            {
                _link!.Begin(peer);
            }

            return;
        }

        BeginIfAllSeated();
    }

    private void BeginIfAllSeated()
    {
        if (_seated.Count <= _link!.PeerCount)
        {
            Changed?.Invoke();
            return;
        }

        _link.Begin(null);
        OnBegin();
    }
}

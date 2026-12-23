using SubTerra.Core.Game;
using SubTerra.Core.Seating;

namespace SubTerra.Core.Tests;

/// <summary>
/// The network in memory: one host and any number of clients. Messages wait in a
/// queue until <see cref="Deliver"/> hands them over in the order sent; a test may
/// drop some, or hold them back and release them later.
/// </summary>
internal sealed class TableWire
{
    private readonly Queue<Message> _queue = new();

    private readonly List<Message> _held = [];

    private readonly Dictionary<long, Machine> _machines = [];

    /// <summary>A message on its way, by the name of the <see cref="ITableLink"/> method.</summary>
    public sealed record Message(string Kind, long From, long To, Action<SharedTable> Receive);

    /// <summary>One connected machine: its table, once it has one, and what it was told.</summary>
    public sealed class Machine(TableWire wire, long peer) : ITableLink
    {
        public SharedTable Table { get; private set; } = null!;

        public List<string> Said { get; } = [];

        public List<string> Logged { get; } = [];

        public int PeerCount => wire._machines.Count - 1;

        public SharedTable Sit(SharedTable table)
        {
            Table = table;
            table.Said += Said.Add;
            table.Logged += Logged.Add;
            return table;
        }

        public void Request(string line) => Send("Request", Seat.HostPeer, table => table.OnRequest(peer, line));

        public void Refuse(long to, string reason) => Send("Refuse", to, table => table.OnRefused(reason));

        public void Play(string line, long fingerprint) => ToAll("Play", table => table.OnPlay(line, fingerprint));

        public void Knock(int commands) => Send("Knock", Seat.HostPeer, table => table.OnKnock(peer, commands));

        public void Begin(long? to)
        {
            if (to is { } one)
            {
                Send("Begin", one, table => table.OnBegin());
            }
            else
            {
                ToAll("Begin", table => table.OnBegin());
            }
        }

        public void Seats(string party) => ToAll("Seats", table => table.OnSeats(party));

        // The real game changes scene here and builds a new table from what it was sent.
        public void HandGame(long to, string record, string party) => Send("HandGame", to, _ =>
        {
            var machine = wire._machines[to];
            var table = SharedTable.Replay(GameRecord.Decode(record)!, Seat.Decode(party), machine, to)!;
            machine.Sit(table).Open();
        });

        public void AskForResync() => Send("Resync", Seat.HostPeer, table => table.OnResync(peer));

        private void Send(string kind, long to, Action<SharedTable> receive) =>
            wire._queue.Enqueue(new Message(kind, peer, to, receive));

        private void ToAll(string kind, Action<SharedTable> receive)
        {
            foreach (var other in wire._machines.Keys.Where(other => other != peer))
            {
                Send(kind, other, receive);
            }
        }
    }

    /// <summary>Which messages never arrive.</summary>
    public Func<Message, bool> Drop { get; set; } = _ => false;

    /// <summary>Which messages wait for <see cref="Release"/>.</summary>
    public Func<Message, bool> Hold { get; set; } = _ => false;

    /// <summary>Every message handed over so far.</summary>
    public List<Message> Delivered { get; } = [];

    public Machine Connect(long peer) => _machines[peer] = new Machine(this, peer);

    public void Disconnect(long peer) => _machines.Remove(peer);

    public void Deliver()
    {
        while (_queue.TryDequeue(out var message))
        {
            if (Drop(message) || !_machines.TryGetValue(message.To, out var to))
            {
                continue;
            }

            if (Hold(message))
            {
                _held.Add(message);
                continue;
            }

            Delivered.Add(message);

            // A machine still in the lobby has no table: only the game handed to it finds it.
            if (to.Table is not null || message.Kind == "HandGame")
            {
                message.Receive(to.Table!);
            }
        }
    }

    public void Release()
    {
        Hold = _ => false;
        _held.ForEach(_queue.Enqueue);
        _held.Clear();
        Deliver();
    }
}

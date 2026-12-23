using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Seating;

namespace SubTerra.App;

/// <summary>
/// What the lobby agreed on, handed over to the table. A scene change is all that
/// separates the two, and there is exactly one game per process — so this is static
/// rather than an autoload with a node behind it.
/// </summary>
public static class Session
{
    /// <summary>The port a host listens on unless told otherwise.</summary>
    public const int DefaultPort = 27015;

    /// <summary>The port this machine hosts on, or joins a host on.</summary>
    public static int Port { get; set; } = DefaultPort;

    /// <summary>
    /// A game to pick up rather than begin: a save being resumed, or the game already
    /// under way that a player joining late is handed. <c>null</c> for a fresh game.
    /// </summary>
    public static GameRecord? Resume { get; private set; }

    /// <summary>Which door of the lobby the accueil was opened by — Solo hides the
    /// host/join row entirely and seats the one machine at its own table; Coop shows
    /// it, since a shared table needs one before anyone can be seated at all.</summary>
    public enum LobbyMode
    {
        Solo,
        Coop,
    }

    /// <summary>Set by the accueil right before it opens the lobby.</summary>
    public static LobbyMode RequestedMode { get; set; } = LobbyMode.Solo;

    /// <summary>Who sat where when the table opened. From then on the table knows better.</summary>
    public static IReadOnlyList<Seat> Party { get; private set; } = [];

    public static ulong Seed { get; private set; } = 42;

    public static Difficulty Difficulty { get; private set; } = Difficulty.Normal;

    /// <summary>Whether there is a network at all. A solo game has none.</summary>
    public static bool IsOnline { get; private set; }

    /// <summary>This machine's peer id, or <see cref="Seat.HostPeer"/> when playing alone.</summary>
    public static long LocalPeer { get; private set; } = Seat.HostPeer;

    public static IEnumerable<ExplorerSheet> Sheets =>
        Party.Select(seat => ExplorerRoster.Find(seat.SheetId)).OfType<ExplorerSheet>();

    /// <summary>A fresh game on this machine alone, which holds every seat.</summary>
    public static void Solo(IEnumerable<string> sheets, ulong seed, Difficulty difficulty = Difficulty.Normal)
    {
        Resume = null;
        Party = [.. sheets.Select(sheet => new Seat(sheet, Seat.HostPeer))];
        Seed = seed;
        Difficulty = difficulty;
        IsOnline = false;
        LocalPeer = Seat.HostPeer;
    }

    /// <summary>A fresh game over the network, as its host or as one of the others.</summary>
    public static void Online(IReadOnlyList<Seat> party, ulong seed, Difficulty difficulty, long localPeer)
    {
        Resume = null;
        Party = party;
        Seed = seed;
        Difficulty = difficulty;
        IsOnline = true;
        LocalPeer = localPeer;
    }

    /// <summary>A save picked up, alone.</summary>
    public static void PickUp(GameRecord record)
    {
        Solo(record.Party, record.Seed, record.Difficulty);
        Resume = record;
    }

    /// <summary>The host's game under way, handed to this machine.</summary>
    public static void Join(GameRecord record, IReadOnlyList<Seat> party, long localPeer)
    {
        Online(party, record.Seed, record.Difficulty, localPeer);
        Resume = record;
    }

    /// <summary>The same party, another temple.</summary>
    public static void Redeal(ulong seed) => Seed = seed;

    /// <summary>The record to sit down with, once: the next table starts afresh.</summary>
    public static GameRecord? TakeResume()
    {
        var record = Resume;
        Resume = null;
        return record;
    }
}

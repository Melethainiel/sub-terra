using SubTerra.Core.Explorers;

namespace SubTerra.Core.Seating;

/// <summary>A chosen Explorer and the player who runs them.</summary>
public sealed record Seat(string SheetId, long Peer)
{
    /// <summary>Godot's id for the host. Everyone else gets a random one.</summary>
    public const long HostPeer = 1;

    /// <summary>The party on the wire: "guide:1;pretre:34;combattante:1".</summary>
    public static string Encode(IEnumerable<Seat> party) =>
        string.Join(';', party.Select(seat => $"{seat.SheetId}:{seat.Peer}"));

    public static IReadOnlyList<Seat> Decode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var party = new List<Seat>();

        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            // A seat naming an Explorer that is not in the box is dropped rather than
            // trusted: this arrives over the network.
            if (entry.Split(':') is [var sheet, var peer]
                && ExplorerRoster.Find(sheet) is not null
                && long.TryParse(peer, out var owner))
            {
                party.Add(new Seat(sheet, owner));
            }
        }

        return party;
    }
}

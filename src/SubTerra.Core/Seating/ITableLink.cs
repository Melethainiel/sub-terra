namespace SubTerra.Core.Seating;

/// <summary>
/// What one machine sends to the others, one method per message. They must arrive
/// reliably and in order. Each is received by the matching method of the
/// <see cref="SharedTable"/> at the other end.
/// </summary>
public interface ITableLink
{
    /// <summary>How many other machines are connected right now.</summary>
    int PeerCount { get; }

    /// <summary>A client asks the host to play a command.</summary>
    void Request(string line);

    /// <summary>The host turns one peer down, privately.</summary>
    void Refuse(long peer, string reason);

    /// <summary>The host says this happened, and where it landed.</summary>
    void Play(string line, long fingerprint);

    /// <summary>A client is at the table, having played that many commands.</summary>
    void Knock(int commands);

    /// <summary>The host opens play, to one peer or, when <c>null</c>, to all.</summary>
    void Begin(long? peer);

    /// <summary>The host says who sits where now.</summary>
    void Seats(string party);

    /// <summary>The host hands a peer the whole game, to replay and sit down at.</summary>
    void HandGame(long peer, string record, string party);

    /// <summary>A client whose game drifted from the host's asks for the host's again.</summary>
    void AskForResync();
}

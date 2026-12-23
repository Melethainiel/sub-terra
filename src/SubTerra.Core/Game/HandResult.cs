namespace SubTerra.Core.Game;

/// <summary>
/// What a press or a click amounts to: a command to submit, a line to say, or
/// neither when only the hand itself changed, or nothing did.
/// </summary>
public readonly record struct HandResult(GameCommand? Command, string? Line)
{
    public static HandResult None => default;

    public static HandResult Play(GameCommand command) => new(command, null);

    public static HandResult Say(string line) => new(null, line);
}

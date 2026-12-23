namespace SubTerra.Core.Game;

/// <summary>What a lit cell stands for: what clicking it would be about.</summary>
public enum Aim
{
    /// <summary>Walk onto a tile that is already there.</summary>
    Step,

    /// <summary>Lay a tile where there is nothing yet.</summary>
    Unknown,

    /// <summary>Dig the rock out, or knock a wall down.</summary>
    Rubble,

    /// <summary>An Explorer to mend or to order about.</summary>
    Ally,

    /// <summary>A Guardian.</summary>
    Enemy,
}

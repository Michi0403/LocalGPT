namespace LocalGPT.BusinessObjects.GameEngine;

/// <summary>Portable cosmetic data. This never grants a model binding, action or tool permission.</summary>
public sealed record CouncilCreature(string Role, string Name, string Color, string Crest, string Icon, string Prop)
{
    /// <summary>A display label for a saved lineup in the local browser.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{Name} · {Role} · {Prop}";

    /// <summary>Rejects malformed data from browser storage before projecting it into other engines.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Role is "install" or "check" or "application" or "summary"
        && Safe(Name, 32) && Safe(Crest, 8) && Safe(Icon, 8) && Safe(Prop, 64)
        && Color is { Length: 7 } && Color[0] == '#' && Color.Skip(1).All(Uri.IsHexDigit);

    private bool Safe(string? value, int limit) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= limit && !value.Any(c => char.IsControl(c) || c is '<' or '>' or '|'
            or '\u061c' or '\u200e' or '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069');
}

/// <summary>Presentation only. Attacks and turn outcomes still come from the selected game rules.</summary>
public enum CreaturePose
{
    /// <summary>Idle breathing.</summary>
    Idle,
    /// <summary>Team formation.</summary>
    Evolve,
    /// <summary>Move forward.</summary>
    Attack,
    /// <summary>Shield up.</summary>
    Guard,
    /// <summary>Heal animation.</summary>
    Recover,
    /// <summary>Rest.</summary>
    Wait,
    /// <summary>Celebrate.</summary>
    Victory
}

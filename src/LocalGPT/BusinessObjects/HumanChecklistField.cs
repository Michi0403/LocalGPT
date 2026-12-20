using System.Globalization;

namespace LocalGPT.BusinessObjects;

/// <summary>Versioned answer format in the existing question label. Approval fields never use this format.</summary>
public sealed record HumanChecklistField(string Kind, string Caption)
{
    internal const string Prefix = "[checklist/1/";
    internal bool IsSupported => Kind is "text" or "memo" or "number" or "date" or "yesno" or "choice";

    public string? Error(string? input, IReadOnlyList<string> choices)
    {
        if (string.IsNullOrWhiteSpace(input)) return "Enter an answer before sending.";
        var value = input.Trim();
        return Kind switch
        {
            "date" when !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) => "Choose a valid date.",
            "number" when !decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out _) => "Enter a valid decimal number.",
            "yesno" when value is not ("Yes" or "No") => "Choose Yes or No.",
            "choice" when !choices.Contains(value, StringComparer.Ordinal) => "Choose one of the listed options.",
            "text" when value.Length > 500 || value.Any(char.IsControl) => "Enter a single line of up to 500 characters.",
            "memo" when value.Length > 4000 => "Use up to 4,000 characters.",
            _ => null
        };
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>Puts the names of variables into sentences.</summary>
internal static class GraphText
{
    /// <summary>
    /// The name inside a sentence: "Prior grade" becomes "prior grade". A name whose second letter is also large, such as "IQ",
    /// and one of a single letter stay as they are.
    /// </summary>
    public static string InSentence(string name) =>
        name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1]) && !char.IsDigit(name[1]) && name[1] != ' '
            ? char.ToLowerInvariant(name[0]) + name[1..]
            : name;

    /// <summary>An effect in standard deviations, with two decimals.</summary>
    public static string Effect(double value) =>
        (double.Round(value, 2, MidpointRounding.AwayFromZero) + 0.0).ToString("N2", StudyText.Culture);

    /// <summary>"a", "a and b" or "a, b and c".</summary>
    public static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        2 => $"{items[0]} and {items[1]}",
        _ => string.Join(", ", items.SkipLast(1)) + " and " + items[^1],
    };
}


// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Benchmarking;

/// <summary>What a command runs. When the arguments name no part, or no model or case, it is all of them.</summary>
internal sealed record Selection(string[] Parts, string[] Names, Dictionary<string, string> Options)
{
    /// <summary>Reads parts, names, options with a value and flags in any order. Returns null for anything else.</summary>
    internal static Selection? Parse(string[] arguments, string[] parts, string[] names, string[] options, string[] flags)
    {
        var words = new HashSet<string>();
        var values = new Dictionary<string, string>();
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = arguments[i];
            if (flags.Contains(argument))
            {
                values[argument] = "";
            }
            else if (options.Contains(argument) && i + 1 < arguments.Length)
            {
                values[argument] = arguments[++i];
            }
            else if (parts.Contains(argument) || names.Contains(argument))
            {
                words.Add(argument);
            }
            else
            {
                return null;
            }
        }

        string[] chosenParts = [.. parts.Intersect(words)];
        string[] chosenNames = [.. names.Intersect(words)];
        return new(chosenParts is [] ? parts : chosenParts, chosenNames is [] ? names : chosenNames, values);
    }

    internal bool Has(string flag) => Options.ContainsKey(flag);

    /// <summary>The text after an option, or null without the option.</summary>
    internal string? Text(string option) => Options.GetValueOrDefault(option);

    /// <summary>The whole number after an option, or null when the text is not one.</summary>
    internal int? Count(string option, int absent) =>
        !Options.TryGetValue(option, out var text) ? absent
        : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number
        : null;

    /// <summary>The finite number after an option, or null when the text is not one.</summary>
    internal double? Ratio(string option, double absent) =>
        !Options.TryGetValue(option, out var text) ? absent
        : double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) ? number
        : null;
}

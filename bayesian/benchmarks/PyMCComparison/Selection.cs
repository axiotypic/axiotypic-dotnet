
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>What a command runs. When the arguments name no part or no model, it is all of them.</summary>
internal sealed record Selection(string[] Parts, string[] ModelNames, Dictionary<string, string> Options)
{
    /// <summary>Reads parts, models, options with a value and flags in any order. Returns null for anything else.</summary>
    internal static Selection? Parse(string[] arguments, string[] parts, string[] models, string[] options, string[] flags)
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
            else if (parts.Contains(argument) || models.Contains(argument))
            {
                words.Add(argument);
            }
            else
            {
                return null;
            }
        }

        string[] chosenParts = [.. parts.Intersect(words)];
        string[] chosenModels = [.. models.Intersect(words)];
        return new(chosenParts is [] ? parts : chosenParts, chosenModels is [] ? models : chosenModels, values);
    }

    internal bool Has(string flag) => Options.ContainsKey(flag);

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

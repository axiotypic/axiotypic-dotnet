// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Reads and writes names such as <c>[schema].[object]</c> as a model and a refactor log give them. Brackets are
/// optional for each part, and <c>]]</c> inside them is a literal <c>]</c>.
/// </summary>
internal static class SqlModelName
{
    public static IReadOnlyList<string> SplitParts(string name) => SplitParts(name, out _, out _);

    public static string[] SplitStrictParts(string name, string description)
    {
        var parts = SplitParts(name, out var unterminatedQuote, out var misplacedBracket);
        if (unterminatedQuote)
        {
            throw new FormatException($"{description} '{name}', which has an unterminated [ identifier quote.");
        }

        if (misplacedBracket)
        {
            throw new FormatException($"{description} '{name}', where brackets do not enclose a whole name part.");
        }

        return parts.Any(part => part.Length is 0)
            ? throw new FormatException($"{description} '{name}', which has an empty name part.")
            : [.. parts];
    }

    public static string Format(IEnumerable<string> parts) =>
        string.Join('.', parts.Select(Bracket));

    public static string Bracket(string identifier) => $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";

    private static List<string> SplitParts(string name, out bool unterminatedQuote, out bool misplacedBracket)
    {
        misplacedBracket = false;
        var parts = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (quoted)
            {
                if (character == ']')
                {
                    if (index + 1 < name.Length && name[index + 1] == ']')
                    {
                        _ = current.Append(']');
                        index++;
                        continue;
                    }

                    misplacedBracket |= index + 1 < name.Length && name[index + 1] != '.';
                    quoted = false;
                }
                else
                {
                    _ = current.Append(character);
                }
            }
            else if (character == '[')
            {
                misplacedBracket |= current.Length > 0;
                quoted = true;
            }
            else if (character == '.')
            {
                parts.Add(current.ToString());
                _ = current.Clear();
            }
            else
            {
                misplacedBracket |= character == ']';
                _ = current.Append(character);
            }
        }

        unterminatedQuote = quoted;
        parts.Add(current.ToString());
        return parts;
    }
}

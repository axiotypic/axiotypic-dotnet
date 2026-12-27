// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>Recognizes simple IS NOT NULL tests that every row must pass.</summary>
internal static partial class NotNullChecks
{
    public static IReadOnlyList<string> Columns(string expression)
    {
        var columns = new List<string>();
        var position = 0;
        _ = ReadGroup(expression, ref position, columns, 0);
        return columns;
    }

    // Each AND starts a new term. An OR can let NULL through, so it cancels all the tests in this group.
    // The AND in BETWEEN also splits a term, leaving two fragments that are not IS NOT NULL tests.
    // Return an identifier only if it is the entire group, as in ([column]) IS NOT NULL.
    private static ReadOnlySpan<char> ReadGroup(string expression, scoped ref int position, List<string> columns, int depth)
    {
        if (depth > 128)
        {
            throw new InvalidDataException("A check constraint has more than 128 nested groups.");
        }

        var groupStart = columns.Count;
        var termStart = groupStart;
        var hasOr = false;
        var singleTerm = true;
        var cases = 0;
        var term = Term.Empty;
        ReadOnlySpan<char> column = default;
        while (true)
        {
            var token = NextToken(expression, ref position);
            if (token is "(")
            {
                var nested = ReadGroup(expression, ref position, columns, depth + 1);
                if (term == Term.Empty && !nested.IsEmpty)
                {
                    column = nested;
                    term = Term.Column;
                }
                else
                {
                    term = term == Term.Empty ? Term.Group : Term.Other;
                }
            }
            else if (Is(token, "case"))
            {
                // A different branch may allow NULL. Still check the nesting of each branch.
                cases++;
                term = Term.Other;
            }
            else if (cases > 0)
            {
                if (token.IsEmpty || token is ")")
                {
                    throw new InvalidDataException("A check constraint has an unterminated CASE.");
                }

                if (Is(token, "end"))
                {
                    cases--;
                }
            }
            else if (token.IsEmpty || token is ")" || Is(token, "and") || Is(token, "or"))
            {
                if (term == Term.Test)
                {
                    columns.Add(Unquote(column.ToString()));
                }
                else if (term != Term.Group)
                {
                    // A group inside NOT or another expression need not hold on its own.
                    columns.RemoveRange(termStart, columns.Count - termStart);
                }

                if (token.IsEmpty || token is ")")
                {
                    if (token.IsEmpty != (depth == 0))
                    {
                        throw new InvalidDataException("A check constraint has unmatched parentheses.");
                    }

                    if (hasOr)
                    {
                        columns.RemoveRange(groupStart, columns.Count - groupStart);
                    }

                    return singleTerm && term == Term.Column ? column : default;
                }

                hasOr |= Is(token, "or");
                singleTerm = false;
                term = Term.Empty;
                termStart = columns.Count;
            }
            else if (term == Term.Empty && IsColumn(token))
            {
                column = token;
                term = Term.Column;
            }
            else
            {
                term = term switch
                {
                    Term.Column when Is(token, "is") => Term.Is,
                    Term.Is when Is(token, "not") => Term.IsNot,
                    Term.IsNot when Is(token, "null") => Term.Test,
                    _ => Term.Other,
                };
            }
        }
    }

    private static bool Is(ReadOnlySpan<char> token, string keyword) => token.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    private static bool IsColumn(ReadOnlySpan<char> token) =>
        token[0] is '[' or '"' or '_' or '#' || (char.IsLetter(token[0]) && !Is(token, "null"));

    private static string Unquote(string name) => name[0] switch
    {
        '[' => name[1..^1].Replace("]]", "]", StringComparison.Ordinal),
        '"' => name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal),
        _ => name,
    };

    private static ReadOnlySpan<char> NextToken(string expression, scoped ref int position)
    {
        while (position < expression.Length)
        {
            var tokens = Token().EnumerateMatches(expression.AsSpan(position));
            if (!tokens.MoveNext())
            {
                break;
            }

            var match = tokens.Current;
            var text = expression.AsSpan(position + match.Index, match.Length);
            position += match.Index + match.Length;
            if (text is "/*")
            {
                // SQL Server permits nested comments. Quotes and line comments have no meaning inside them.
                var depth = 1;
                while (depth > 0)
                {
                    if (position + 1 >= expression.Length)
                    {
                        throw new InvalidDataException("A check constraint has an unterminated comment.");
                    }

                    var pair = expression.AsSpan(position, 2);
                    depth += pair switch { "/*" => 1, "*/" => -1, _ => 0 };
                    position += pair is "/*" or "*/" ? 2 : 1;
                }
            }
            else if (!text.StartsWith("--", StringComparison.Ordinal))
            {
                if (text is "'" or "[" or "\"")
                {
                    throw new InvalidDataException("A check constraint has an unterminated quote.");
                }

                return text;
            }
        }

        return default;
    }

    // Consume quoted names and strings whole so their contents cannot be mistaken for operators or comments.
    [GeneratedRegex(@"--[^\r\n]*|/\*|'(?:[^']|'')*'|\[(?:[^\]]|\]\])*\]|""(?:[^""]|"""")*""|[\p{L}_@#$][\p{L}\p{N}_@#$]*|\S", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    private enum Term
    {
        Empty,
        Column,
        Is,
        IsNot,
        Test,
        Group,
        Other,
    }
}

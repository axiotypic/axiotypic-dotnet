// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Whether the next line of a T-SQL / SQLCMD script starts inside a quoted literal or identifier
/// (<c>'</c>, <c>"</c> or <c>[</c>) or inside nested <c>/* ... */</c> block comments.
/// </summary>
internal readonly record struct SqlCmdLineState(char Quote, int CommentDepth)
{
    public bool InCode => Quote is '\0' && CommentDepth is 0;

    public SqlCmdLineState After(ReadOnlySpan<char> line)
    {
        var (quote, commentDepth) = this;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            var next = index + 1 < line.Length ? line[index + 1] : '\0';
            if (commentDepth > 0)
            {
                if (character is '/' && next is '*')
                {
                    index++;
                    commentDepth++;
                }
                else if (character is '*' && next is '/')
                {
                    index++;
                    commentDepth--;
                }
            }
            else if (quote is not '\0')
            {
                var closing = quote is '[' ? ']' : quote;
                if (character == closing)
                {
                    // A doubled closing character is an escaped one inside the literal or identifier.
                    if (next == closing)
                    {
                        index++;
                    }
                    else
                    {
                        quote = '\0';
                    }
                }
            }
            else if (character is '\'' or '"' or '[')
            {
                quote = character;
            }
            else if (character is '-' && next is '-')
            {
                // The rest of the line is a comment.
                break;
            }
            else if (character is '/' && next is '*')
            {
                index++;
                commentDepth = 1;
            }
        }

        return new SqlCmdLineState(quote, commentDepth);
    }
}

/// <summary>
/// A SQLCMD script, such as a publish script or a DACPAC's deployment script, parsed as the batches that sqlcmd
/// would send, with quoted identifiers on.
/// </summary>
internal static partial class SqlCmdScript
{
    /// <summary>Each batch, parsed, with the script line it starts on.</summary>
    /// <exception cref="SqlDeploymentException">A batch does not parse, so nothing can vouch for what it does.</exception>
    public static IEnumerable<(int StartLine, TSqlFragment Fragment)> Parse(string text, string description)
    {
        var parser = new TSql170Parser(initialQuotedIdentifiers: true);
        foreach (var (startLine, batch, _) in Split(text, description, sqlCmd: true))
        {
            var fragment = parser.Parse(new StringReader(batch), out var errors);
            if (errors.Count > 0)
            {
                throw new SqlDeploymentException($"Line {startLine + errors[0].Line - 1} of {description} does not parse ({errors[0].Message}).");
            }

            yield return (startLine, fragment);
        }
    }

    /// <summary>
    /// Splits a plain T-SQL script (such as a once-only step's <c>.seed.sql</c> or <c>.assert.sql</c>
    /// fixture) on <c>GO [count]</c> batch separators outside string literals, bracketed/quoted
    /// identifiers and nested <c>/* ... */</c> comments, yielding repeated batches <c>count</c> times.
    /// </summary>
    public static IEnumerable<string> Batches(string text, string description)
    {
        foreach (var (_, batch, count) in Split(text, description, sqlCmd: false))
        {
            for (var run = 0; run < count; run++)
            {
                yield return batch;
            }
        }
    }

    /// <summary>
    /// Recognizes a <c>GO [count]</c> batch-separator line (including trailing <c>--</c> or
    /// <c>/* ... */</c> comments) on a line that starts in code, carrying any block-comment depth
    /// opened on the <c>GO</c> line into <paramref name="afterLine"/>.
    /// </summary>
    private static bool TryMatchGo(ReadOnlySpan<char> line, string where, out int count, out SqlCmdLineState afterLine)
    {
        count = 1;
        afterLine = default;
        var trimmed = line.TrimStart();
        if (trimmed.Length < 2 ||
            !trimmed[..2].Equals("go", StringComparison.OrdinalIgnoreCase) ||
            (trimmed.Length > 2 &&
             !char.IsWhiteSpace(trimmed[2]) &&
             !trimmed[2..].StartsWith("--", StringComparison.Ordinal) &&
             !trimmed[2..].StartsWith("/*", StringComparison.Ordinal)))
        {
            return false;
        }

        var rest = trimmed[2..].TrimStart();
        if (rest.Length > 0 && !rest.StartsWith("--", StringComparison.Ordinal) && !rest.StartsWith("/*", StringComparison.Ordinal))
        {
            var tokenEnd = 0;
            while (tokenEnd < rest.Length &&
                   !char.IsWhiteSpace(rest[tokenEnd]) &&
                   !rest[tokenEnd..].StartsWith("--", StringComparison.Ordinal) &&
                   !rest[tokenEnd..].StartsWith("/*", StringComparison.Ordinal))
            {
                tokenEnd++;
            }

            var token = rest[..tokenEnd];
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1)
            {
                throw new SqlDeploymentException($"{where}: 'GO {token}' is not a positive batch repeat count.");
            }

            rest = rest[tokenEnd..];
        }

        var commentDepth = 0;
        for (var index = 0; index < rest.Length; index++)
        {
            var character = rest[index];
            var next = index + 1 < rest.Length ? rest[index + 1] : '\0';
            if (commentDepth > 0)
            {
                if (character is '/' && next is '*')
                {
                    index++;
                    commentDepth++;
                }
                else if (character is '*' && next is '/')
                {
                    index++;
                    commentDepth--;
                }
            }
            else if (char.IsWhiteSpace(character))
            {
                continue;
            }
            else if (character is '-' && next is '-')
            {
                break;
            }
            else if (character is '/' && next is '*')
            {
                index++;
                commentDepth = 1;
            }
            else
            {
                throw new SqlDeploymentException($"{where}: unexpected '{rest[index..].Trim()}' on GO line.");
            }
        }

        afterLine = new SqlCmdLineState('\0', commentDepth);
        return true;
    }

    public static string OpenComments(int depth) => string.Concat(Enumerable.Repeat("/*", depth));

    /// <summary>
    /// Replaces <c>--</c> line comments, nested <c>/* ... */</c> block comments and <c>'...'</c> /
    /// <c>N'...'</c> string literals with spaces while keeping code and quoted identifiers intact.
    /// </summary>
    public static string StripCommentsAndStrings(string text)
    {
        var result = new StringBuilder(text.Length);
        var quote = '\0';
        var commentDepth = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            var next = index + 1 < text.Length ? text[index + 1] : '\0';
            if (commentDepth > 0)
            {
                if (character is '/' && next is '*')
                {
                    index++;
                    commentDepth++;
                }
                else if (character is '*' && next is '/')
                {
                    index++;
                    commentDepth--;
                    if (commentDepth is 0)
                    {
                        _ = result.Append(' ');
                    }
                }
            }
            else if (quote is '\'')
            {
                if (character is '\'')
                {
                    if (next is '\'')
                    {
                        index++;
                    }
                    else
                    {
                        quote = '\0';
                        _ = result.Append(' ');
                    }
                }
            }
            else if (quote is '"' or '[')
            {
                _ = result.Append(character);
                var closing = quote is '[' ? ']' : '"';
                if (character == closing)
                {
                    if (next == closing)
                    {
                        _ = result.Append(next);
                        index++;
                    }
                    else
                    {
                        quote = '\0';
                    }
                }
            }
            else if (character is 'N' or 'n' && next is '\'')
            {
                quote = '\'';
                index++;
            }
            else if (character is '\'')
            {
                quote = '\'';
            }
            else if (character is '"' or '[')
            {
                quote = character;
                _ = result.Append(character);
            }
            else if (character is '-' && next is '-')
            {
                while (index + 1 < text.Length && text[index + 1] is not ('\r' or '\n'))
                {
                    index++;
                }

                _ = result.Append(' ');
            }
            else if (character is '/' && next is '*')
            {
                index++;
                commentDepth = 1;
            }
            else
            {
                _ = result.Append(character);
            }
        }

        return result.ToString();
    }

    // Only CR and LF end a SQL line comment. Keep the offsets so fixtures retain line endings inside values.
    internal static ReadOnlySpan<char> ReadLine(ReadOnlySpan<char> text, scoped ref int position)
    {
        var rest = text[position..];
        var length = rest.IndexOfAny('\r', '\n');
        if (length < 0)
        {
            position = text.Length;
            return rest;
        }

        position += length + (rest[length..] is ['\r', '\n', ..] ? 2 : 1);
        return rest[..length];
    }

    // Both readers split on GO only outside comments, literals and identifiers. Fixtures run as plain T-SQL.
    // For static analysis, keep line numbers by blanking SQLCMD commands and give variables parseable names.
    private static IEnumerable<(int StartLine, string Text, int Count)> Split(string text, string description, bool sqlCmd)
    {
        text = text.TrimStart('\ufeff');
        var batch = new StringBuilder();
        var startLine = 1;
        var number = 0;
        var state = default(SqlCmdLineState);
        var position = 0;
        while (position < text.Length)
        {
            var start = position;
            var line = ReadLine(text, ref position);
            number++;
            if (state.InCode && TryMatchGo(line, $"Line {number} of {description}", out var count, out var afterGo))
            {
                var built = batch.ToString();
                if (!string.IsNullOrWhiteSpace(built))
                {
                    yield return (startLine, built, count);
                }

                _ = batch.Clear();
                state = afterGo;
                if (state.CommentDepth > 0)
                {
                    startLine = number;
                    _ = batch.Append(OpenComments(state.CommentDepth)).Append('\n');
                }
                else
                {
                    startLine = number + 1;
                }

                continue;
            }

            if (sqlCmd && state.InCode && line.TrimStart() is [':', ..])
            {
                _ = batch.Append('\n');
                continue;
            }

            state = state.After(line);
            if (!sqlCmd)
            {
                _ = batch.Append(text, start, position - start);
            }
            else if (line.Contains("$(", StringComparison.Ordinal))
            {
                _ = batch.Append(Variable().Replace(line.ToString(), "sqlcmd_$1")).Append('\n');
            }
            else
            {
                _ = batch.Append(line).Append('\n');
            }
        }

        var last = batch.ToString();
        if (!string.IsNullOrWhiteSpace(last))
        {
            yield return (startLine, last, 1);
        }
    }

    [GeneratedRegex(@"\$\((\w+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Variable();
}

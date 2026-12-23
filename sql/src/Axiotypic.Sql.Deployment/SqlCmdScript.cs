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

    public SqlCmdLineState After(string line)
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
        foreach (var (startLine, batch) in Split(text, description))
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
        var lines = text.TrimStart('\ufeff').Split('\n');
        var batch = new StringBuilder();
        var state = default(SqlCmdLineState);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (state.InCode && TryMatchGo(line, $"{description} line {index + 1}", out var count, out var afterGo))
            {
                var built = batch.ToString();
                if (built.Trim().Length > 0)
                {
                    for (var run = 0; run < count; run++)
                    {
                        yield return built;
                    }
                }

                _ = batch.Clear();
                state = afterGo;
                if (state.CommentDepth > 0)
                {
                    _ = batch.Append(OpenComments(state.CommentDepth)).Append('\n');
                }

                continue;
            }

            state = state.After(line);
            _ = batch.Append(line).Append('\n');
        }

        if (batch.ToString().Trim().Length > 0)
        {
            yield return batch.ToString();
        }
    }

    /// <summary>
    /// Recognizes a <c>GO [count]</c> batch-separator line (including trailing <c>--</c> or
    /// <c>/* ... */</c> comments) on a line that starts in code, carrying any block-comment depth
    /// opened on the <c>GO</c> line into <paramref name="afterLine"/>.
    /// </summary>
    public static bool TryMatchGo(string line, string where, out int count, out SqlCmdLineState afterLine)
    {
        count = 1;
        afterLine = default;
        var trimmed = line.AsSpan().TrimStart();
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
                while (index + 1 < text.Length && text[index + 1] is not '\n')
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

    // A GO line ends a batch, in either case. A line starting ':' is a SQLCMD command and is blanked
    // rather than removed, so line numbers still name the script's own lines. Both count only on a
    // line that starts outside a string literal and a /* */ comment, as sqlcmd and sqlpackage read
    // them: statements commented out in one block keep their GO lines, and the block is still one comment. $(Name) variables become identifiers: they stand inside brackets
    // and string literals, where any identifier parses.
    private static IEnumerable<(int StartLine, string Text)> Split(string text, string description)
    {
        var lines = text.TrimStart('\ufeff').Split('\n');
        var batch = new StringBuilder();
        var startLine = 1;
        var state = default(SqlCmdLineState);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            var inCode = state.InCode;
            if (inCode && TryMatchGo(line, $"Line {index + 1} of {description}", out _, out var afterGo))
            {
                if (batch.ToString().Trim().Length > 0)
                {
                    yield return (startLine, batch.ToString());
                }

                _ = batch.Clear();
                state = afterGo;
                if (state.CommentDepth > 0)
                {
                    startLine = index + 1;
                    _ = batch.Append(OpenComments(state.CommentDepth)).Append('\n');
                }
                else
                {
                    startLine = index + 2;
                }

                continue;
            }

            if (inCode && line.TrimStart() is [':', ..])
            {
                _ = batch.Append('\n');
                continue;
            }

            state = state.After(line);
            _ = batch.Append(Variable().Replace(line, "sqlcmd_$1")).Append('\n');
        }

        if (batch.ToString().Trim().Length > 0)
        {
            yield return (startLine, batch.ToString());
        }
    }

    [GeneratedRegex(@"\$\((\w+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Variable();
}

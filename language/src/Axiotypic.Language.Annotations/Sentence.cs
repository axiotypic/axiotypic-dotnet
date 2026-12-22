// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Globalization;
using Axiotypic.Values.Primitives.Hashing;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A linguistically-annotated sentence, composed of one or more <see cref="Token"/>s.
/// </summary>
public record Sentence : ISpanFormattable, IRepeatableHash64
{
    private ReadOnlyValueCollection<Word>? _words;

    /// <summary>
    /// The 1-based index of the sentence within its document.
    /// </summary>
    [JsonPropertyName("index")]
    public int Index { get; init; } = 1;

    /// <summary>
    /// The optional identifier of the sentence. CoNLL-U requires one, so the writer uses <see cref="Index"/>
    /// when there is none.
    /// </summary>
    [JsonPropertyName("sent_id")]
    public string? Id { get; init; }

    /// <summary>
    /// The optional identifier of the containing document.
    /// </summary>
    [JsonPropertyName("doc_id")]
    public string? DocumentId { get; init; }

    /// <summary>
    /// The optional language of the sentence.
    /// </summary>
    [JsonPropertyName("language")]
    public LanguageTag? Language { get; init; }

    /// <summary>
    /// The text of the sentence.
    /// </summary>
    [JsonPropertyName("text")]
    public required string Text { get; init => field = value ?? ""; } = "";

    /// <summary>
    /// The tokens that make up the sentence.
    /// </summary>
    [JsonPropertyName("tokens")]
    public required ReadOnlyValueCollection<Token> Tokens
    {
        get;
        init
        {
            field = value ?? [];
            // A record copy can inherit a populated cache from its source.
            _words = null;
        }
    } = [];

    /// <summary>
    /// The flattened sequence of <see cref="Word"/>s drawn from <see cref="Tokens"/>.
    /// </summary>
    [JsonIgnore]
    public ReadOnlyValueCollection<Word> Words
    {
        get
        {
            var words = Volatile.Read(ref _words);
            if (words is not null)
            {
                return words;
            }

            words = [.. Tokens.SelectMany(t => t.Words)];
            return Interlocked.CompareExchange(ref _words, words, null) ?? words;
        }
    }

    /// <summary>
    /// The other CoNLL-U comment lines of the sentence, each with its <c>#</c>.
    /// </summary>
    /// <remarks>
    /// The <c>sent_id</c>, <c>lang</c> and <c>text</c> comments come from <see cref="Id"/>, <see cref="Language"/>
    /// and <see cref="Text"/>. The writer skips a comment here that would repeat one of them.
    /// </remarks>
    [JsonPropertyName("comments")]
    public required ReadOnlyValueCollection<string> Comments { get; init => field = value ?? []; } = [];

    /// <inheritdoc/>
    public virtual bool Equals(Sentence? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || EqualityContract != other.EqualityContract)
        {
            return false;
        }

        return Index == other.Index
            && string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(DocumentId, other.DocumentId, StringComparison.Ordinal)
            && Nullable.Equals(Language, other.Language)
            && string.Equals(Text, other.Text, StringComparison.Ordinal)
            && EqualityComparer<ReadOnlyValueCollection<Token>>.Default.Equals(Tokens, other.Tokens)
            && EqualityComparer<ReadOnlyValueCollection<string>>.Default.Equals(Comments, other.Comments);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EqualityContract);
        hash.Add(Index);
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(DocumentId, StringComparer.Ordinal);
        hash.Add(Language);
        hash.Add(Text, StringComparer.Ordinal);
        hash.Add(Tokens);
        hash.Add(Comments);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(default, default);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        var buffer = ArrayPool<char>.Shared.Rent(GetCharCount());

        try
        {
            if (TryFormat(buffer, out var charsWritten, default, default))
            {
                return new(buffer, 0, charsWritten);
            }
            else
            {
                ThrowHelper.ThrowFormatException("Failed to format sentence.");
                return string.Empty;
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    internal int GetCharCount()
    {
        var count = SentIdPrefix.Length
            + (Id?.Length ?? ConlluText.GetCharCount(Index))
            + 1
            + TextPrefix.Length
            + Text.Length
            + 1
            + 1;

        if (Language is not null)
        {
            count += LangPrefix.Length
                + Language.Value.Length
                + 1;
        }

        count += OtherComments.Sum(c => c.Length + 1);

        foreach (var token in Tokens)
        {
            count += token.GetCharCount() + 1;
        }

        return count;
    }

    private IEnumerable<string> OtherComments => Comments.Where(c =>
        !TryReadComment(c, "sent_id", out _)
        && !TryReadComment(c, "text", out _)
        && (Language is null || !TryReadComment(c, "lang", out _)));

    // CoNLL-U writes "# key = value", but tools vary the case and the spacing.
    private static bool TryReadComment(ReadOnlySpan<char> comment, string key, out ReadOnlySpan<char> value)
    {
        var separator = comment.IndexOf('=');

        if (separator > 0
            && comment[0] == '#'
            && comment[1..separator].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
        {
            value = comment[(separator + 1)..].Trim();
            return true;
        }

        value = default;
        return false;
    }

    private const string SentIdPrefix = "# sent_id = ";
    private const string LangPrefix = "# lang = ";
    private const string TextPrefix = "# text = ";
    private const char NewLine = '\n';

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        charsWritten = 0;
        var written = 0;

        if (Id.AsSpan().ContainsAny('\t', '\r', '\n'))
        {
            throw new FormatException("A sentence ID cannot contain a tab or a line break.");
        }

        if (OtherComments.Any(c => !c.StartsWith('#', StringComparison.Ordinal) || c.AsSpan().ContainsAny('\r', '\n')))
        {
            throw new FormatException("A comment must start with '#' and cannot contain a line break.");
        }

        // The text comment has one line, so a line break in the text becomes a space.
        var text = Text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');

        if (SentIdPrefix.TryCopyTo(destination))
        {
            written += SentIdPrefix.Length;
        }
        else
        {
            return false;
        }

        if (Id is not null)
        {
            if (Id.TryCopyTo(destination[written..]))
            {
                written += Id.Length;
            }
            else
            {
                return false;
            }
        }
        else
        {
            if (Index.TryFormat(destination[written..], out var idChars, default, CultureInfo.InvariantCulture))
            {
                written += idChars;
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = NewLine;
        }
        else
        {
            return false;
        }

        if (Language is not null)
        {
            if (LangPrefix.TryCopyTo(destination[written..]))
            {
                written += LangPrefix.Length;
            }
            else
            {
                return false;
            }

            if (Language.Value.TryFormat(destination[written..], out var langChars, default, CultureInfo.InvariantCulture))
            {
                written += langChars;
            }
            else
            {
                return false;
            }

            if (destination.Length > written)
            {
                destination[written++] = NewLine;
            }
            else
            {
                return false;
            }
        }

        if (TextPrefix.TryCopyTo(destination[written..]))
        {
            written += TextPrefix.Length;
        }
        else
        {
            return false;
        }

        if (text.TryCopyTo(destination[written..]))
        {
            written += text.Length;
        }
        else
        {
            return false;
        }

        if (destination.Length > written)
        {
            destination[written++] = NewLine;
        }
        else
        {
            return false;
        }

        foreach (var comment in OtherComments)
        {
            if (comment.TryCopyTo(destination[written..]))
            {
                written += comment.Length;
            }
            else
            {
                return false;
            }

            if (destination.Length > written)
            {
                destination[written++] = NewLine;
            }
            else
            {
                return false;
            }
        }

        foreach (var t in Tokens)
        {
            if (t.TryFormat(destination[written..], out var tChars, default, CultureInfo.InvariantCulture))
            {
                written += tChars;
            }
            else
            {
                return false;
            }

            if (destination.Length > written)
            {
                destination[written++] = NewLine;
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = NewLine;
        }
        else
        {
            return false;
        }

        charsWritten = written;
        return true;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = RepeatableHash64Provider.Default.CombineHashCodes(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Index),
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Id.AsSpan()),
            RepeatableHash64Provider.Default.GetRepeatableHashCode(DocumentId.AsSpan()),
            Language?.GetRepeatableHashCode() ?? 0u,
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Text.AsSpan())
            );

        foreach (var t in Tokens)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, t.GetRepeatableHashCode());
        }

        // ignore comments

        return hash;
    }

    /// <summary>
    /// Parses a <see cref="Sentence"/> from a CoNLL-U formatted string.
    /// </summary>
    [Obsolete("Use FromConllu instead.")]
    public static Sentence ReadConllu(string conlluDefinition)
    {
        return FromConllu(conlluDefinition);
    }

    /// <summary>
    /// Parses one <see cref="Sentence"/> from a CoNLL-U formatted string.
    /// </summary>
    /// <exception cref="FormatException">A row is not valid, the words are not numbered in order from 1, or
    /// there is more than one sentence. The message gives the line and, for a field, its name and value.</exception>
    public static Sentence FromConllu(string conlluDefinition)
    {
        ArgumentNullException.ThrowIfNull(conlluDefinition);

        string? id = null;
        LanguageTag? language = null;
        string? text = null;
        var comments = new List<string>();
        var rows = new List<string>();
        var rowLines = new List<int>();
        var lineNumber = 0;
        var hasRows = false;
        var hasEnded = false;
        var remaining = conlluDefinition.AsSpan().TrimStart('\uFEFF'); // byte order mark

        while (ConlluText.TryReadLine(ref remaining, out var line))
        {
            lineNumber++;

            // Trailing spaces belong to the final MISC value.
            line = line.TrimStart();

            if (line.IsEmpty)
            {
                hasEnded = hasRows;
            }
            else if (hasEnded)
            {
                throw CreateLineException(lineNumber, "A blank line ends a sentence. Parse one sentence at a time.");
            }
            else if (line[0] != '#')
            {
                hasRows = true;

                if (!IsEmptyNode(line))
                {
                    rows.Add(line.ToString());
                    rowLines.Add(lineNumber);
                }
            }
            else if (TryReadComment(line, "sent_id", out var value))
            {
                id ??= value.ToString();
            }
            else if (TryReadComment(line, "text", out value))
            {
                text ??= value.ToString();
            }
            else if (language is null
                && TryReadComment(line, "lang", out value)
                && LanguageTag.TryParse(value, CultureInfo.InvariantCulture, out var tag))
            {
                language = tag;
            }
            else
            {
                comments.Add(line.ToString());
            }
        }

        var tokens = ParseTokens([.. rows], rowLines).ToArray();

        return new Sentence
        {
            Id = id,
            Language = language,
            Text = text ?? JoinTokens(tokens),
            Tokens = [.. tokens],
            Comments = [.. comments]
        };
    }

    private static bool IsEmptyNode(ReadOnlySpan<char> row)
    {
        return row.Count('\t') == 9
            && TokenIndex.TryParse(row[..row.IndexOf('\t')], CultureInfo.InvariantCulture, out var index)
            && index.IsEmptyNode;
    }

    private static string JoinTokens(Token[] tokens)
    {
        var text = new StringBuilder();
        var separator = "";

        foreach (var token in tokens)
        {
            text.Append(separator).Append(token.Text.Value.Span);
            separator = token.Attributes.TryGetValue("SpaceAfter", out var spaceAfter) && spaceAfter.Value.Span is "No"
                ? ""
                : " ";
        }

        return text.ToString();
    }

    private static FormatException CreateLineException(int lineNumber, string message)
    {
        return new(string.Create(CultureInfo.InvariantCulture, $"Line {lineNumber}: {message}"));
    }

    private static IEnumerable<Token> ParseTokens(string[] lines, List<int> lineNumbers)
    {
        var nextIndex = 1;

        for (var i = 0; i < lines.Length; i++)
        {
            var firstRow = i;
            var line = lines[i];
            var tabIndex = line.IndexOf('\t', StringComparison.Ordinal);
            if (tabIndex > 0
                && TokenIndex.TryParse(line.AsSpan(0, tabIndex), CultureInfo.InvariantCulture, out var tokenIndex)
                && tokenIndex.IsMultiwordIndex)
            {
                // If too few rows are left, the token parser reports the word that is missing.
                var wordCount = (int)Math.Min((long)tokenIndex.End - tokenIndex.Start + 1, lines.Length - 1 - i);
                line = string.Join('\n', lines.AsSpan(i, wordCount + 1));
                i += wordCount;
            }

            if (!Token.TryParse(line, CultureInfo.InvariantCulture, out var token, out var error))
            {
                throw CreateLineException(lineNumbers[firstRow + error.Line], error.Describe(line));
            }

            if (token.Words[0].Index != nextIndex)
            {
                error = new(ConlluFieldIndex.Id, ExpectedWord: nextIndex);
                throw CreateLineException(lineNumbers[firstRow], error.Describe(line));
            }

            nextIndex += token.Words.Count;
            yield return token;
        }
    }
}

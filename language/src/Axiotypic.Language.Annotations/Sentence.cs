// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Collections.Generic;
using Axiotypic.Globalization;
using Axiotypic.Hashing;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// An annotated sentence and its tokens.
/// </summary>
/// <remarks>
/// <see cref="Id"/>, <see cref="DocumentId"/>, <see cref="Text"/> and <see cref="Comments"/> refuse half of a surrogate
/// pair with an <see cref="ArgumentException"/>.
/// </remarks>
public record Sentence : ISpanFormattable, IRepeatableHash64, IJsonOnSerializing
{
    private ReadOnlyValueCollection<Word>? _words;

    /// <summary>
    /// The 1-based index of the sentence within its document. CoNLL-U does not hold it, so the reader leaves it at 1.
    /// </summary>
    [JsonPropertyName("index")]
    public int Index { get; init; } = 1;

    /// <summary>
    /// The optional identifier of the sentence. CoNLL-U requires one, so the writer uses <see cref="Index"/>
    /// when there is none.
    /// </summary>
    [JsonPropertyName("sent_id")]
    public string? Id { get; init => field = SurrogatePairs.ThrowIfIncomplete(value); }

    /// <summary>
    /// The optional identifier of the containing document. The CoNLL-U reader and writer ignore it.
    /// </summary>
    [JsonPropertyName("doc_id")]
    public string? DocumentId { get; init => field = SurrogatePairs.ThrowIfIncomplete(value); }

    /// <summary>
    /// The language of the sentence, or <see langword="null"/> if unknown. The CoNLL-U writer throws
    /// <see cref="FormatException"/> for <c>default(LanguageTag)</c>, which has no text.
    /// </summary>
    [JsonPropertyName("language")]
    public LanguageTag? Language { get; init; }

    /// <summary>
    /// The text of the sentence.
    /// </summary>
    [JsonPropertyName("text")]
    public required string Text { get; init => field = SurrogatePairs.ThrowIfIncomplete(value) ?? ""; } = "";

    /// <summary>
    /// A snapshot of the tokens in sentence order. The collection refuses edits. To change the tokens, copy the sentence
    /// with <c>sentence with { Tokens = [...] }</c>.
    /// </summary>
    [JsonPropertyName("tokens")]
    public required ReadOnlyValueCollection<Token> Tokens
    {
        get;
        init
        {
            // An edit would leave Words out of date.
            field = FixedValueCollection<Token>.From(NonNullItems.OrEmpty(value));
            // A record copy can inherit a populated cache from its source.
            _words = null;
        }
    } = [];

    /// <summary>
    /// The words of all tokens in order, including each word of a multiword token.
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

            words = new FixedValueCollection<Word>([.. Tokens.SelectMany(t => t.Words)]);
            return Interlocked.CompareExchange(ref _words, words, null) ?? words;
        }
    }

    /// <summary>
    /// The other CoNLL-U comment lines of the sentence, each with its <c>#</c>.
    /// </summary>
    /// <remarks>
    /// The <c>sent_id</c>, <c>lang</c> and <c>text</c> comments come from <see cref="Id"/>, <see cref="Language"/>
    /// and <see cref="Text"/>. The writer skips comments that repeat these properties and keeps unrecognized
    /// language tags. The sentence keeps the supplied collection. JSON and CoNLL-U writers reject null comments
    /// and incomplete surrogate pairs in a derived collection with a <see cref="FormatException"/>.
    /// </remarks>
    [JsonPropertyName("comments")]
    public required ReadOnlyValueCollection<string> Comments
    {
        get;
        init
        {
            field = NonNullItems.OrEmpty(value);

            foreach (var comment in field)
            {
                _ = SurrogatePairs.ThrowIfIncomplete(comment, nameof(value));
            }
        }
    } = [];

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
        const int estimatedRowCharCount = 80;
        const int maxInitialCharCount = 32 * 1024;

        // A large comment can be a duplicate that the writer will omit. Let the buffer grow for comments it keeps.
        var estimate = Text.Length + ((long)Tokens.Count * estimatedRowCharCount);
        return ConlluText.Format(this, charCount: (int)Math.Min(estimate, maxInitialCharCount));
    }

    private bool IsOtherComment(string comment)
    {
        return !TryReadComment(comment, "sent_id", out _)
            && !TryReadComment(comment, "text", out _)
            && (Language is null || !TryReadLanguage(comment, out _));
    }

    private static bool TryReadLanguage(ReadOnlySpan<char> comment, out LanguageTag language)
    {
        language = default;
        return TryReadComment(comment, "lang", out var value)
            && LanguageTag.TryParse(value, CultureInfo.InvariantCulture, out language);
    }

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

#pragma warning disable CA1033 // Only the serializer calls this, so a derived type does not need it.
    void IJsonOnSerializing.OnSerializing()
    {
        CheckComments(forConllu: false);
    }
#pragma warning restore CA1033

    // A derived collection can reflect changes to its backing list after initialization.
    private void CheckComments(bool forConllu)
    {
        foreach (var comment in Comments)
        {
            if (comment is null)
            {
                throw new FormatException("A sentence cannot contain a null comment.");
            }

            if (!Utf16.IsValid(comment))
            {
                throw new FormatException(SurrogatePairs.ErrorMessage);
            }

            if (forConllu && IsOtherComment(comment)
                && (!comment.StartsWith('#', StringComparison.Ordinal) || comment.AsSpan().ContainsAny('\r', '\n')))
            {
                throw new FormatException("A comment must start with '#' and cannot contain a line break.");
            }
        }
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

        if (Id.AsSpan().ContainsAny('\r', '\n'))
        {
            throw new FormatException("A sentence ID cannot contain a line break.");
        }

        if (Language is { Length: 0 })
        {
            throw new FormatException("A language tag cannot be empty. Use null for an unknown language.");
        }

        CheckComments(forConllu: true);
        ThrowIfNotNumberedFromOne();

        var writer = new ConlluWriter(destination);

        if (!(writer.TryWrite(SentIdPrefix)
            && (Id is null ? writer.TryWrite(Index) : writer.TryWrite(Id))
            && writer.TryWrite(NewLine)))
        {
            return false;
        }

        if (Language is { } language
            && !(writer.TryWrite(LangPrefix) && writer.TryWrite(language) && writer.TryWrite(NewLine)))
        {
            return false;
        }

        if (!(writer.TryWrite(TextPrefix) && writer.TryWriteSingleLine(Text) && writer.TryWrite(NewLine)))
        {
            return false;
        }

        foreach (var comment in Comments)
        {
            if (IsOtherComment(comment) && !(writer.TryWrite(comment) && writer.TryWrite(NewLine)))
            {
                return false;
            }
        }

        foreach (var token in Tokens)
        {
            if (!(writer.TryWrite(token) && writer.TryWrite(NewLine)))
            {
                return false;
            }
        }

        if (!writer.TryWrite(NewLine))
        {
            return false;
        }

        charsWritten = writer.Length;
        return true;
    }

    private void ThrowIfNotNumberedFromOne()
    {
        var nextIndex = 1;

        // The token checks that its own words are consecutive.
        foreach (var token in Tokens)
        {
            if (token.Words.Count > 0 && token.Words[0].Index != nextIndex)
            {
                throw new FormatException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The words of a sentence must be numbered in order from 1. Expected word {nextIndex}, but found {token.Words[0].Index}."));
            }

            nextIndex += token.Words.Count;
        }
    }

    /// <summary>
    /// Returns a repeatable hash of the sentence and its tokens. Comments do not contribute to this hash.
    /// </summary>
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
    /// there is more than one sentence. For a field error the message gives the line and column name. It includes
    /// short field values unless they contain control or format characters, line or paragraph separators,
    /// or invalid UTF-16.</exception>
    public static Sentence FromConllu(string conlluDefinition)
    {
        ArgumentNullException.ThrowIfNull(conlluDefinition);

        string? id = null;
        LanguageTag? language = null;
        string? text = null;
        var comments = new List<string>();
        var tokens = new List<Token>();
        var tokenBuilder = new ConlluTokenBuilder();
        var tokenRow = ReadOnlySpan<char>.Empty; // the first row of the token
        var tokenLineNumber = 0;
        var nextIndex = 1;
        var lineNumber = 0;
        var hasRows = false;
        var hasEnded = false;
        var remaining = conlluDefinition.AsSpan().TrimStart('\uFEFF'); // byte order mark

        while (ConlluText.TryReadLine(ref remaining, out var line))
        {
            lineNumber++;

            line = TrimIndent(line);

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

                if (!tokenBuilder.IsIncomplete)
                {
                    if (ConlluText.IsEmptyNode(line))
                    {
                        continue;
                    }

                    tokenRow = line;
                    tokenLineNumber = lineNumber;
                }

                if (!tokenBuilder.TryAdd(line, out var token, out var error))
                {
                    throw CreateLineException(lineNumber, error.Describe(line));
                }

                if (token is null)
                {
                    continue;
                }

                if (token.Words[0].Index != nextIndex)
                {
                    error = new(ConlluError.IdField, ExpectedWord: nextIndex);
                    throw CreateLineException(tokenLineNumber, error.Describe(tokenRow));
                }

                tokens.Add(token);
                nextIndex += token.Words.Count;
            }
            else if (!Utf16.IsValid(line))
            {
                throw CreateLineException(lineNumber, SurrogatePairs.ErrorMessage);
            }
            else if (TryReadComment(line, "sent_id", out var value))
            {
                id ??= value.ToString();
            }
            else if (TryReadComment(line, "text", out value))
            {
                text ??= value.ToString();
            }
            else if (TryReadLanguage(line, out var tag))
            {
                language ??= tag;
            }
            else
            {
                comments.Add(line.ToString());
            }
        }

        if (tokenBuilder.IsIncomplete)
        {
            throw CreateLineException(tokenLineNumber, tokenBuilder.MissingWordError.Describe(tokenRow));
        }

        return new Sentence
        {
            Id = id,
            Language = language,
            Text = text ?? JoinTokens(tokens),
            Tokens = new FixedValueCollection<Token>(tokens),
            Comments = comments.Count == 0 ? [] : ReadOnlyValueCollection.CreateUnsafe(comments)
        };
    }

    private static ReadOnlySpan<char> TrimIndent(ReadOnlySpan<char> line)
    {
        // Trailing spaces belong to MISC. A leading tab in a ten-column row means the ID is missing,
        // even if the form starts with '#' or the other fields are empty.
        var trimmed = line.TrimStart();
        if (trimmed.Length == line.Length || !line[..(line.Length - trimmed.Length)].Contains('\t'))
        {
            return trimmed;
        }

        if (ConlluText.HasTenFields(line))
        {
            return line;
        }

        // Keep the original column count in errors for malformed rows.
        return trimmed.IsEmpty || trimmed[0] == '#' || ConlluText.HasTenFields(trimmed) ? trimmed : line;
    }

    private static string JoinTokens(List<Token> tokens)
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
}

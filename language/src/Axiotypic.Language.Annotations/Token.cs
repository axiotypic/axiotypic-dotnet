// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Hashing;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Carries data about a token in a sentence. Can be serialized to and from JSON
/// and CoNLL-U Format (<see href="https://universaldependencies.org/format.html"/>).
/// </summary>
/// <remarks>
/// The token/word model is based on the CoNLL-U format and Stanza NLP
/// data objects (<see href="https://stanfordnlp.github.io/stanza/data_objects.html#token"/>).
/// </remarks>
public record Token
    : ISpanFormattable,
      ISpanParsable<Token>,
      IRepeatableHash64
{
    private static readonly TokenIndex s_one = new(1);
    private const string EmptyFields = "\t_\t_\t_\t_\t_\t_\t_\t";

    /// <summary>
    /// The index of the token in the sentence.
    /// </summary>
    /// <remarks>
    /// The index of its word, or the range from its first word to its last. A token without words has the index 1.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The last word has a lower index than the first.</exception>
    [JsonPropertyName("id")]
    public TokenIndex Index
    {
        get
        {
            if (Words.Count == 0)
            {
                return s_one;
            }

            if (Words.Count == 1)
            {
                return new(Words[0].Index);
            }

            return new(Words[0].Index, Words[^1].Index);
        }
    }

    /// <summary>
    /// The text of the token as it appears in the sentence.
    /// </summary>
    [JsonPropertyName("text")]
    public required TokenText Text { get; init; }

    /// <summary>
    /// Miscellaneous annotations on the token. A single-word token shares the parsed MISC
    /// field with its word. When formatting that row, token values take precedence over
    /// word values with the same name. Other word attributes follow the token attributes.
    /// </summary>
    [JsonPropertyName("misc")]
    public ReadOnlyAttributeValueCollection Attributes { get; init => field = value ?? []; } = [];

    /// <summary>
    /// <see langword="true"/> if the token is a multiword token (its <see cref="Index"/> is a range).
    /// </summary>
    [JsonIgnore]
    public bool IsMultiwordToken => Index.IsMultiwordIndex;

    /// <summary>
    /// Always <see langword="false"/>. An empty node is not a token, and the reader skips it.
    /// </summary>
    [JsonIgnore]
    public bool IsEmptyNode => Index.IsEmptyNode;

    /// <summary>
    /// The syntactic words that comprise this token. The collection refuses edits. To change the words, copy the token
    /// with <c>token with { Words = [...] }</c>.
    /// </summary>
    [JsonPropertyName("words")]
    public ReadOnlyValueCollection<Word> Words
    {
        get;
        // An edit would leave Sentence.Words out of date.
        init => field = FixedValueCollection<Word>.From(NonNullItems.OrEmpty(value));
    } = [];

    /// <summary>
    /// Parses a <see cref="Token"/> from the specified character span.
    /// </summary>
    public static Token Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, default);
    }

    /// <summary>
    /// Parses a <see cref="Token"/> from the specified character span using the invariant culture.
    /// </summary>
    public static Token ParseInvariant(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static Token Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, out var token, out var error))
        {
            return token;
        }

        return ThrowHelper.ThrowFormatException<Token>(string.Create(
            CultureInfo.InvariantCulture, $"Cannot parse {nameof(Token)}. Line {error.Line + 1}: {error.Describe(s)}"));
    }

    /// <summary>
    /// Parses a <see cref="Token"/> from the specified string.
    /// </summary>
    public static Token Parse(string s)
    {
        return Parse(s, default);
    }

    /// <summary>
    /// Parses a <see cref="Token"/> from the specified string using the invariant culture.
    /// </summary>
    public static Token ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static Token Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Token result)
    {
        return TryParse(s, out result, out _);
    }

    private static bool TryParse(ReadOnlySpan<char> s, [MaybeNullWhen(false)] out Token result, out ConlluError error)
    {
        var builder = new ConlluTokenBuilder();
        result = null;

        for (var line = 0; ConlluText.TryReadLine(ref s, out var row); line++)
        {
            if (result is not null)
            {
                // The rows before this one are a whole token.
                error = new(ConlluError.IdField, line);
                result = null;
                return false;
            }

            if (!builder.TryAdd(row, out result, out error))
            {
                error = error with { Line = line };
                return false;
            }
        }

        error = builder.MissingWordError;
        return result is not null;
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Token result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(default, default);
    }

    /// <summary>
    /// Returns a string representation of this <see cref="Token"/> using the invariant culture.
    /// </summary>
    public string ToStringInvariant()
    {
        return ToString(default, CultureInfo.InvariantCulture);
    }

    private Word GetSingleWordRow()
    {
        var word = Words[0];
        if (Attributes.Count == 0 || Attributes.Equals(word.Attributes))
        {
            return word;
        }

        if (word.Attributes.Count == 0)
        {
            return word with { Attributes = Attributes };
        }

        return word with
        {
            Attributes = [.. Attributes, .. word.Attributes.Where(a => !Attributes.ContainsKey(a.Name))]
        };
    }

    private void ThrowIfNotRepresentable()
    {
        if (Words.Count == 0)
        {
            throw new FormatException("CoNLL-U cannot represent a token without words.");
        }

        if (Words.Count == 1 && Text != Words[0].Form)
        {
            throw new FormatException("CoNLL-U cannot represent a token of one word whose text differs from the form of the word.");
        }

        for (var i = 1; i < Words.Count; i++)
        {
            if (Words[i].Index != (long)Words[0].Index + i)
            {
                throw new FormatException("The words of a multiword token must have consecutive indexes.");
            }
        }
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return ConlluText.Format(this);
    }

    /// <summary>
    /// Tries to format this <see cref="Token"/> into the provided destination buffer.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, default);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        charsWritten = 0;
        ThrowIfNotRepresentable();

        if (Words.Count == 1)
        {
            return GetSingleWordRow().TryFormat(destination, out charsWritten, format, provider);
        }

        // A multiword token has a row of its own before the rows of its words. Only the ID, FORM and MISC fields of
        // that row have a value.
        var writer = new ConlluWriter(destination);

        if (!(writer.TryWrite(Index)
            && writer.TryWrite('\t')
            && writer.TryWrite(Text)
            && writer.TryWrite(EmptyFields)
            && writer.TryWriteField(Attributes)))
        {
            return false;
        }

        ConlluText.ThrowIfNotOneRow(writer.Written);

        foreach (var word in Words)
        {
            if (!(writer.TryWrite('\n') && writer.TryWrite(word)))
            {
                return false;
            }
        }

        charsWritten = writer.Length;
        return true;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var h0 = Text.GetRepeatableHashCode();
        var h1 = Index.GetRepeatableHashCode();

        var hash = RepeatableHash64Provider.Default.CombineHashCodes(h0, h1);

        foreach (var word in Words)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, word.GetRepeatableHashCode());
        }

        // A single CoNLL-U row contributes its shared MISC field once, through the word.
        if (Words.Count == 1 && Attributes.Equals(Words[0].Attributes))
        {
            return hash;
        }

        foreach (var attribute in Attributes)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, attribute.GetRepeatableHashCode());
        }

        return hash;
    }
}

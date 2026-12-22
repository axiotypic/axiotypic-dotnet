// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Values;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Primitives.Runtime.Helpers;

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
    /// Index of the token in the sentence.
    /// </summary>
    /// <remarks>The index of its word, or the range of its words for a multiword token.</remarks>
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
    /// The syntactic words that comprise this token.
    /// </summary>
    [JsonPropertyName("words")]
    public ReadOnlyValueCollection<Word> Words { get; init => field = value ?? []; } = [];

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
        if (TryParse(s, provider, out var token, out var error))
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
        return TryParse(s, provider, out result, out _);
    }

    internal static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Token result,
        out ConlluError error)
    {
        var words = new List<Word>(2);
        var multiword = false;
        var lineIndex = 0;
        error = new(ConlluFieldIndex.Id);

        (TokenIndex Index, TokenText Text, ReadOnlyAttributeValueCollection Attributes) tokenData = default;

        while (ConlluText.TryReadLine(ref s, out var line))
        {
            var ci = 0;
            var token = false;

            if (lineIndex == 0)
            {
                while (ci < line.Length)
                {
                    if (char.IsAsciiDigit(line[ci]))
                    {
                        ci++;
                        continue;
                    }

                    if (line[ci] == '-')
                    {
                        if (token)
                        {
                            // >1 "-" in line
                            result = default;
                            return false;
                        }

                        token = true;
                        ci++;
                        continue;
                    }

                    if (line[ci] == '\t')
                    {
                        if (token)
                        {
                            multiword = true;
                        }

                        break;
                    }

                    // invalid character
                    result = default;
                    return false;
                }
            }

            if (multiword && lineIndex == 0)
            {
#pragma warning disable CA2014 // Do not use stackalloc in loops [only used once]
                Span<Range> fields = stackalloc Range[11];
#pragma warning restore CA2014 // Do not use stackalloc in loops

                var count = line.Split(fields, '\t');

                if (count != 10)
                {
                    error = new(-1);
                    result = default;
                    return false;
                }

                if (TokenIndex.TryParse(line[fields[ConlluFieldIndex.Id]], provider, out var id)
                    && id.IsMultiwordIndex)
                {
                    tokenData.Index = id;
                }
                else
                {
                    result = default;
                    return false;
                }

                if (TokenText.TryParse(line[fields[ConlluFieldIndex.Form]], provider, out var word))
                {
                    tokenData.Text = word;
                }
                else
                {
                    error = new(ConlluFieldIndex.Form);
                    result = default;
                    return false;
                }

                var miscSpan = line[fields[ConlluFieldIndex.Misc]];

                if (miscSpan.Length == 1 && miscSpan[0] == '_')
                {
                    tokenData.Attributes = [];
                }
                else
                {
                    if (ReadOnlyAttributeValueCollection.TryParse(miscSpan, provider, out var miscValue))
                    {
                        tokenData.Attributes = miscValue;
                    }
                    else
                    {
                        error = new(ConlluFieldIndex.Misc);
                        result = default;
                        return false;
                    }
                }
            }
            else
            {
                if (!Word.TryParse(line, provider, out var word, out var field))
                {
                    error = new(field, lineIndex);
                    result = default;
                    return false;
                }

                if (multiword ? word.Index != (long)tokenData.Index.Start + words.Count : words.Count != 0)
                {
                    error = new(ConlluFieldIndex.Id, lineIndex, multiword ? tokenData.Index.Start + words.Count : 0);
                    result = default;
                    return false;
                }

                words.Add(word);
            }

            lineIndex++;
        }

        var wordCount = multiword ? tokenData.Index.End - tokenData.Index.Start + 1 : 1;

        if (words.Count != wordCount)
        {
            error = new(ConlluFieldIndex.Id, 0, words.Count < wordCount ? tokenData.Index.Start + words.Count : 0);
            result = default;
            return false;
        }

        result = new()
        {
            Text = multiword ? tokenData.Text : words[0].Form,
            Words = [.. words],
            Attributes = multiword ? tokenData.Attributes! : words[0].Attributes
        };
        return true;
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

    private void ThrowIfNotConsecutiveWords()
    {
        if (Words.Count == 0)
        {
            throw new FormatException("CoNLL-U cannot represent a token without words.");
        }

        for (var i = 1; i < Words.Count; i++)
        {
            if (Words[i].Index != (long)Words[0].Index + i)
            {
                throw new FormatException("The words of a multiword token must have consecutive indexes.");
            }
        }
    }

    internal int GetCharCount()
    {
        ThrowIfNotConsecutiveWords();

        if (Words.Count == 1)
        {
            return GetSingleWordRow().GetCharCount();
        }

        return Index.GetCharCount()
            + 1                         // tab after ID
            + Text.Length
            + EmptyFields.Length
            + Word.GetFieldCharCount(Attributes)
            + 1                         // newline after multiword row
            + Words.Sum(w => w.GetCharCount())
            + Math.Max(0, Words.Count - 1);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        var charCount = GetCharCount();

        char[]? rented = null;

        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(charCount)
            ? stackalloc char[charCount]
            : (rented = ArrayPool<char>.Shared.Rent(charCount));

        try
        {
            if (TryFormat(buffer, out var charsWritten, format, formatProvider))
            {
                return buffer[..charsWritten].ToString();
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        ThrowHelper.ThrowFormatException($"Failed to format {nameof(Token)} to string.");
        return null; // unreachable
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
        ThrowIfNotConsecutiveWords();

        if (Words.Count == 1)
        {
            return GetSingleWordRow().TryFormat(destination, out charsWritten, format, provider);
        }

        // Multiword tokens are indexed with integer ranges like 1-2 or 3-5. Lines representing such
        // tokens are inserted before the first word in the range. These ranges must be nonempty and
        // must not overlap. They have a FORM value – the string that occurs in the sentence – but have
        // an underscore in all the remaining fields except MISC (because the token represents multiple
        // words, each with its own lemma, part-of-speech tag, syntactic head, and so on).

        if (!Index.TryFormat(destination, out var indexChars, default, default))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = indexChars;

        if (destination.Length <= charsWritten)
        {
            charsWritten = 0;
            return false;
        }

        destination[charsWritten++] = '\t';

        if (!Text.TryFormat(destination[charsWritten..], out var textChars, format, provider))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten += textChars;

        if (!EmptyFields.TryCopyTo(destination[charsWritten..]))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten += EmptyFields.Length;

        if (Attributes.Count > 0)
        {
            if (!Attributes.TryFormat(destination[charsWritten..], out var attributeChars, format, provider))
            {
                charsWritten = 0;
                return false;
            }

            charsWritten += attributeChars;
        }
        else
        {
            if (destination.Length <= charsWritten)
            {
                charsWritten = 0;
                return false;
            }

            destination[charsWritten++] = '_';
        }

        if (destination.Length <= charsWritten)
        {
            charsWritten = 0;
            return false;
        }

        ConlluText.ThrowIfNotOneRow(destination[..charsWritten]);
        destination[charsWritten++] = '\n';

        for (var i = 0; i < Words.Count; i++)
        {
            var word = Words[i];

            if (!word.TryFormat(destination[charsWritten..], out var wordChars2, format, provider))
            {
                charsWritten = 0;
                return false;
            }

            charsWritten += wordChars2;

            if (i < Words.Count - 1)
            {
                if (destination.Length <= charsWritten)
                {
                    charsWritten = 0;
                    return false;
                }

                destination[charsWritten++] = '\n';
            }
        }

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

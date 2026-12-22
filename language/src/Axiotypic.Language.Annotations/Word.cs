// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Primitives.Runtime.Helpers;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// An annotation of a syntactic word.
/// </summary>
/// <remarks>
/// The token/word model is based on the CoNLL-U format and Stanza NLP
/// data objects (<see href="https://stanfordnlp.github.io/stanza/data_objects.html#token"/>).
/// </remarks>
public record Word : ISpanFormattable, ISpanParsable<Word>, IRepeatableHash64
{
    /// <summary>
    /// Index of the token in the sentence.
    /// </summary>
    /// <remarks>Word index, integer starting at 1 for each new sentence.</remarks>
    [JsonPropertyName("id")]
    public required int Index
    {
        get;
        init
        {
            Guard.IsGreaterThan(value, 0);
            field = value;
        }
    }

    /// <summary>
    /// The word form or punctuation symbol as it appears in the sentence.
    /// </summary>
    [JsonPropertyName("form")]
    public required TokenText Form { get; init; }

    /// <summary>
    /// The canonical or base form of the word, which is the form typically found in dictionaries.
    /// </summary>
    [JsonPropertyName("lemma")]
    public TokenText? Lemma { get; init; }

    /// <summary>
    /// The universal POS tag (<see href="https://universaldependencies.org/u/pos/index.html"/>).
    /// </summary>
    [JsonPropertyName("upos")]
    public required UniversalPosTag Pos { get; init; }

    /// <summary>
    /// An optional additional POS tag. May be a <see cref="TreebankPosTag"/>
    /// (<see href="https://www.ling.upenn.edu/courses/Fall_2003/ling001/penn_treebank_pos.html"/>)
    /// </summary>
    [JsonPropertyName("xpos")]
    public PosTag? AltPos { get; init; }

    /// <summary>
    /// List of morphological features from the universal feature inventory or from a defined
    /// language-specific extension.
    /// </summary>
    [JsonPropertyName("feats")]
    public ReadOnlyWordFeatureValueCollection Features { get; init => field = value ?? []; } = [];

    /// <summary>
    /// Head of the current word, which is either a value of <see cref="Index"/> or zero (0).
    /// </summary>
    [JsonPropertyName("head")]
    public int? HeadIndex { get; init; }

    /// <summary>
    /// Universal dependency relation to the HEAD (root if HEAD = 0) or a defined language-specific
    /// subtype of one.
    /// </summary>
    [JsonPropertyName("deprel")]
    public UniversalRelationTag? Relation { get; init; }

    // DEPS, the enhanced dependencies, is not kept. The reader ignores the field and the writer leaves it empty.

    /// <summary>
    /// Gets or sets misc annotations/attributes associated with the token.
    /// </summary>
    [JsonPropertyName("misc")]
    public ReadOnlyAttributeValueCollection Attributes { get; init => field = value ?? []; } = [];

    internal int GetCharCount()
    {
        var count = 9 // tabs
            + ConlluText.GetCharCount(Index)
            + Form.Length
            + (Lemma?.Length ?? 1)
            + Pos.Length
            + (AltPos?.Length ?? 1)
            + GetFieldCharCount(Features)
            + (HeadIndex is null ? 1 : ConlluText.GetCharCount(HeadIndex.Value))
            + (Relation?.Length ?? 1)
            + 1 // DEPS
            + GetFieldCharCount(Attributes);

        return count;
    }

    private static int GetFieldCharCount(ReadOnlyWordFeatureValueCollection values)
    {
        return values.Count == 0
            ? 1
            : values.Sum(v => v.GetCharCount()) + values.Count - 1;
    }

    internal static int GetFieldCharCount(ReadOnlyAttributeValueCollection values)
    {
        return values.Count == 0
            ? 1
            : values.Sum(v => v.GetCharCount()) + values.Count - 1;
    }

    /// <summary>
    /// Parses a <see cref="Word"/> from the specified character span.
    /// </summary>
    public static Word Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, default);
    }

    /// <inheritdoc/>
    public static Word Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var token, out var field))
        {
            return token;
        }

        return ThrowHelper.ThrowFormatException<Word>(
            $"Cannot parse {nameof(Word)}. {new ConlluError(field).Describe(s)}");
    }

    /// <summary>
    /// Parses a <see cref="Word"/> from the specified string.
    /// </summary>
    public static Word Parse(string s)
    {
        return Parse(s, default);
    }

    /// <inheritdoc/>
    public static Word Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Word result)
    {
        return TryParse(s, provider, out result, out _);
    }

    /// <summary>
    /// Parses a row. <paramref name="field"/> is the last field that was read, for <see cref="ConlluError"/>.
    /// </summary>
    internal static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Word result,
        out int field)
    {
        field = -1;

        if (s.Length < 19)
        {
            return Fail(out result);
        }

        Span<Range> fields = stackalloc Range[11];

        var count = s.Split(fields, '\t');

        if (count != 10)
        {
            return Fail(out result);
        }

        field = ConlluFieldIndex.Id;

        if (!TokenIndex.TryParseNumber(s[fields[field]], out var index) || index == 0)
        {
            return Fail(out result);
        }

        field = ConlluFieldIndex.Form;

        if (!TokenText.TryParse(s[fields[field]], provider, out var word))
        {
            return Fail(out result);
        }

        field = ConlluFieldIndex.Lemma;
        TokenText? lemma;
        var lemmaSpan = s[fields[field]];

        if (lemmaSpan.Length == 1 && lemmaSpan[0] == '_')
        {
            lemma = null;
        }
        else
        {
            if (TokenText.TryParse(lemmaSpan, provider, out var lemmaValue))
            {
                lemma = lemmaValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        field = ConlluFieldIndex.Pos;
        UniversalPosTag? pos;
        var posSpan = s[fields[field]];

        if (UniversalPosTag.TryParse(posSpan, provider, out var posValue))
        {
            pos = posValue;
        }
        else
        {
            return Fail(out result);
        }

        field = ConlluFieldIndex.AltPos;
        PosTag? xpos;
        var xposSpan = s[fields[field]];

        if (xposSpan.Length == 1 && xposSpan[0] == '_')
        {
            xpos = null;
        }
        else
        {
            if (PosTag.TryParse(xposSpan, provider, out var xposValue))
            {
                xpos = xposValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        field = ConlluFieldIndex.Features;
        var featuresSpan = s[fields[field]];
        ReadOnlyWordFeatureValueCollection features;

        if (featuresSpan.Length == 1 && featuresSpan[0] == '_')
        {
            features = [];
        }
        else
        {
            if (ReadOnlyWordFeatureValueCollection.TryParse(featuresSpan, provider, out var featuresValue))
            {
                features = featuresValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        field = ConlluFieldIndex.Head;
        int? head;
        var headSpan = s[fields[field]];

        if (headSpan.Length == 1 && headSpan[0] == '_')
        {
            head = null;
        }
        else
        {
            if (TokenIndex.TryParseNumber(headSpan, out var headValue))
            {
                head = headValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        field = ConlluFieldIndex.Relation;
        UniversalRelationTag? relation;
        var relationSpan = s[fields[field]];
        if (relationSpan.Length == 1 && relationSpan[0] == '_')
        {
            relation = null;
        }
        else if (relationSpan.Equals("ROOT", StringComparison.OrdinalIgnoreCase))
        {
            relation = UniversalRelationTag.Root;
        }
        else
        {
            if (UniversalRelationTag.TryParse(relationSpan, provider, out var relationValue))
            {
                relation = relationValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        field = ConlluFieldIndex.Misc;
        var miscSpan = s[fields[field]];
        ReadOnlyAttributeValueCollection misc;

        if (miscSpan.Length == 1 && miscSpan[0] == '_')
        {
            misc = [];
        }
        else
        {
            if (ReadOnlyAttributeValueCollection.TryParse(miscSpan, provider, out var miscValue))
            {
                misc = miscValue;
            }
            else
            {
                return Fail(out result);
            }
        }

        result = new()
        {
            Index = index,
            Form = word,
            Lemma = lemma,
            Pos = (UniversalPosTag)pos,
            AltPos = xpos,
            HeadIndex = head,
            Features = features,
            Relation = relation,
            Attributes = misc,
        };

        return true;

        static bool Fail(out Word? result)
        {
            result = default;
            return false;
        }
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out Word result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(default, default);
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

        ThrowHelper.ThrowFormatException($"Failed to format {nameof(Word)} to string.");
        return null; // unreachable
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        charsWritten = 0;

        if (HeadIndex < 0)
        {
            throw new FormatException("CoNLL-U cannot represent a negative head.");
        }

        // CoNLL-U has one form in every culture.
        format = default;
        provider = CultureInfo.InvariantCulture;

        // ID

        if (!Index.TryFormat(destination, out var written, format, provider))
        {
            return false;
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // FORM

        if (!Form.TryFormat(destination[written..], out var cwForm, format, provider))
        {
            return false;
        }

        written += cwForm;

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // LEMMA

        if (Lemma is not null)
        {
            if (!Lemma.Value.TryFormat(destination[written..], out var cwLemma, format, provider))
            {
                return false;
            }

            written += cwLemma;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // UPOS

        if (!Pos.Value.TryFormat(destination[written..], out var cwUpos, format, provider))
        {
            return false;
        }

        written += cwUpos;

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // XPOS

        if (AltPos is not null)
        {
            if (!AltPos.Value.TryFormat(destination[written..], out var cwAltPos, format, provider))
            {
                return false;
            }

            written += cwAltPos;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // FEATS

        if (Features.Count > 0)
        {
            if (!Features.TryFormat(destination[written..], out var cwFeats, format, provider))
            {
                return false;
            }

            written += cwFeats;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // HEAD

        if (HeadIndex is not null)
        {
            if (!HeadIndex.Value.TryFormat(destination[written..], out var cwHead, format, provider))
            {
                return false;
            }

            written += cwHead;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // DEPREL

        if (Relation is not null)
        {
            if (!Relation.Value.TryFormat(destination[written..], out var cwRelation, format, provider))
            {
                return false;
            }

            written += cwRelation;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // DEPS

        if (destination.Length > written)
        {
            destination[written++] = '_';
        }
        else
        {
            return false;
        }

        if (destination.Length > written)
        {
            destination[written++] = '\t';
        }
        else
        {
            return false;
        }

        // MISC

        if (Attributes.Count > 0)
        {
            if (!Attributes.TryFormat(destination[written..], out var cwAnnotations, format, provider))
            {
                return false;
            }

            written += cwAnnotations;
        }
        else
        {
            if (destination.Length > written)
            {
                destination[written++] = '_';
            }
            else
            {
                return false;
            }
        }

        ConlluText.ThrowIfNotOneRow(destination[..written]);
        charsWritten = written;
        return true;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = RepeatableHash64Provider.Default.CombineHashCodes(
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Index),
            RepeatableHash64Provider.Default.GetRepeatableHashCode(Form),
            Lemma?.GetRepeatableHashCode() ?? 0u,
            Pos.GetRepeatableHashCode(),
            AltPos?.GetRepeatableHashCode() ?? 0u,
            HeadIndex is int head ? RepeatableHash64Provider.Default.GetRepeatableHashCode(head) : 0u,
            Relation?.GetRepeatableHashCode() ?? 0u);

        foreach (var feature in Features)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, feature.GetRepeatableHashCode());
        }

        foreach (var attribute in Attributes)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, attribute.GetRepeatableHashCode());
        }

        return hash;
    }
}

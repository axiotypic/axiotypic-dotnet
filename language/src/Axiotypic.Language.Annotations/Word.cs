// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;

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
        string reason;

        if (s.ContainsAny('\r', '\n'))
        {
            reason = "A word has one row, without a line break.";
        }
        else if (TryParse(s, out var word, out var field))
        {
            return word;
        }
        else
        {
            reason = new ConlluError(field).Describe(s);
        }

        return ThrowHelper.ThrowFormatException<Word>($"Cannot parse {nameof(Word)}. {reason}");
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
        if (s.ContainsAny('\r', '\n'))
        {
            result = default;
            return false;
        }

        return TryParse(s, out result, out _);
    }

    /// <summary>
    /// Parses a row. The caller checks that <paramref name="row"/> has no line break.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="result">The word, if the row is valid.</param>
    /// <param name="field">If the row is not valid, the field to give to <see cref="ConlluError"/>.</param>
    internal static bool TryParse(ReadOnlySpan<char> row, [MaybeNullWhen(false)] out Word result, out int field)
    {
        var reader = new ConlluRowReader(row);

        if (ConlluText.HasTenFields(row)
            && reader.TryReadOptionalNumber(out var index)
            && index > 0
            && reader.TryRead<TokenText>(out var form)
            && reader.TryReadOptional<TokenText>(out var lemma)
            && reader.TryRead<UniversalPosTag>(out var pos)
            && reader.TryReadOptional<PosTag>(out var altPos)
            && reader.TryReadItems<ReadOnlyWordFeatureValueCollection>(out var features)
            && reader.TryReadOptionalNumber(out var head)
            && TryReadRelation(ref reader, out var relation)
            && reader.Skip(1) // DEPS
            && reader.TryReadItems<ReadOnlyAttributeValueCollection>(out var attributes))
        {
            result = new()
            {
                Index = index.Value,
                Form = form,
                Lemma = lemma,
                Pos = pos,
                AltPos = altPos,
                Features = features,
                HeadIndex = head,
                Relation = relation,
                Attributes = attributes,
            };

            field = reader.Field;
            return true;
        }

        result = null;
        field = reader.Field;
        return false;
    }

    private static bool TryReadRelation(ref ConlluRowReader reader, out UniversalRelationTag? relation)
    {
        // Some tools write ROOT.
        if (reader.Next.Equals("root", StringComparison.OrdinalIgnoreCase))
        {
            relation = UniversalRelationTag.Root;
            return reader.Skip(1);
        }

        return reader.TryReadOptional(out relation);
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
        return ConlluText.Format(this);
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

        var writer = new ConlluWriter(destination);

        if (!(writer.TryWrite(Index)
            && writer.TryWrite('\t')
            && writer.TryWrite(Form)
            && writer.TryWrite('\t')
            && writer.TryWriteField(Lemma)
            && writer.TryWrite('\t')
            && writer.TryWrite(Pos)
            && writer.TryWrite('\t')
            && writer.TryWriteField(AltPos)
            && writer.TryWrite('\t')
            && writer.TryWriteField(Features)
            && writer.TryWrite('\t')
            && writer.TryWriteField(HeadIndex)
            && writer.TryWrite('\t')
            && writer.TryWriteField(Relation)
            && writer.TryWrite("\t_\t") // DEPS
            && writer.TryWriteField(Attributes)))
        {
            return false;
        }

        ConlluText.ThrowIfNotOneRow(writer.Written);
        charsWritten = writer.Length;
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

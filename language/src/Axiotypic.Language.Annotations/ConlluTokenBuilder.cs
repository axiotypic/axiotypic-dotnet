// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Builds tokens from CoNLL-U rows. A multiword token has a row for its range, such as <c>1-2</c>, and then a row for
/// each of its words. Any other token has one row.
/// </summary>
internal sealed class ConlluTokenBuilder
{
    // Retain the range row until all of its words have arrived.
    private TokenIndex _range;
    private TokenText _text;
    private ReadOnlyAttributeValueCollection? _attributes;
    private List<Word>? _words;

    /// <summary>
    /// <see langword="true"/> if the last token needs more rows.
    /// </summary>
    [MemberNotNullWhen(true, nameof(_words), nameof(_attributes))]
    public bool IsIncomplete => _words is not null;

    /// <summary>
    /// Identifies the next expected word when a range ends early or a row is out of order.
    /// </summary>
    public ConlluError MissingWordError => new(ConlluError.IdField, ExpectedWord: NextIndex);

    // A range starts at 1 or more, so this is 0 only if there is no range.
    private int NextIndex => _range.Start + (_words?.Count ?? 0);

    /// <summary>
    /// Adds a row.
    /// </summary>
    /// <param name="row">The row, without a line break.</param>
    /// <param name="token">The token that the row completes, or <see langword="null"/> if it needs more rows.</param>
    /// <param name="error">The error, for a description of <paramref name="row"/>.</param>
    /// <returns><see langword="false"/> if the row is not valid.</returns>
    public bool TryAdd(ReadOnlySpan<char> row, out Token? token, out ConlluError error)
    {
        token = null;

        if (!IsIncomplete && new ConlluRowReader(row).Next.Contains('-'))
        {
            return TryAddRange(row, out error);
        }

        // An empty node can occur between two words of the same token. It does not fill a position in the range.
        if (_words is { Count: > 0 } && ConlluText.IsEmptyNode(row, afterWord: _words[^1].Index))
        {
            error = default;
            return true;
        }

        if (!Word.TryParse(row, out var word, out var field))
        {
            error = new(field);
            return false;
        }

        error = default;

        if (!IsIncomplete)
        {
            token = new() { Text = word.Form, Words = new FixedValueCollection<Word>([word]), Attributes = word.Attributes };
            return true;
        }

        if (word.Index != NextIndex)
        {
            error = MissingWordError;
            return false;
        }

        _words.Add(word);

        if (word.Index == _range.End)
        {
            token = new() { Text = _text, Words = new FixedValueCollection<Word>(_words), Attributes = _attributes };
            _range = default;
            _words = null;
        }

        return true;
    }

    private bool TryAddRange(ReadOnlySpan<char> row, out ConlluError error)
    {
        var reader = new ConlluRowReader(row);

        if (ConlluText.HasTenFields(row)
            && reader.TryRead<TokenIndex>(out var range)
            && range.IsMultiwordIndex
            && reader.TryRead<TokenText>(out var text)
            && reader.Skip(7) // LEMMA to DEPS
            && reader.TryReadItems(ReadOnlyAttributeValueCollection.Empty, out var attributes))
        {
            _range = range;
            _text = text;
            _attributes = attributes;
            _words = [];
            error = default;
            return true;
        }

        error = new(reader.Field);
        return false;
    }
}

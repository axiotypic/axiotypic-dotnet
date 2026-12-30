// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Serializes and deserializes sequences of <see cref="WordFeature"/> to and
/// from pipe-delimited (<c>|</c>) strings, as used by the CoNLL-U
/// <c>FEATS</c> field.
/// </summary>
public static class WordFeatureSerializer
{
    internal static int GetCharCount(IEnumerable<WordFeature> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var count = 0;
        foreach (var feature in value)
        {
            var separator = count == 0 ? 0 : 1;
            count = checked(count + separator + feature.GetCharCount());
        }

        return count;
    }

    /// <summary>
    /// Writes <paramref name="features"/> to <paramref name="destination"/>
    /// as a pipe-delimited sequence.
    /// </summary>
    /// <returns><see langword="false"/> with zero characters reported if the buffer is too small.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>.</exception>
    public static bool TrySerialize(
        Span<char> destination,
        IEnumerable<WordFeature> features,
        out int charsWritten)
    {
        ArgumentNullException.ThrowIfNull(features);

        var writer = new ConlluWriter(destination);
        var isWritten = writer.TryWriteItems(features, '|');
        charsWritten = isWritten ? writer.Length : 0;
        return isWritten;
    }

    /// <inheritdoc cref="TrySerialize(Span{char}, IEnumerable{WordFeature}, out int)"/>
    public static bool TrySerialize(
        Span<char> destination,
        IReadOnlyList<WordFeature> features,
        out int charsWritten)
    {
        return TrySerialize(destination, (IEnumerable<WordFeature>)features, out charsWritten);
    }

    /// <summary>
    /// Serializes <paramref name="features"/> to a pipe-delimited string.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>.</exception>
    public static string SerializeToString(IEnumerable<WordFeature> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ConlluText.JoinItems(features);
    }

    /// <summary>
    /// Parses a collection of <see cref="WordFeature"/>s from a pipe-delimited sequence of characters.
    /// </summary>
    /// <param name="values">The characters to parse.</param>
    /// <param name="features">When the method returns <see langword="true"/>,
    /// the parsed values. An empty sequence when <paramref name="values"/>
    /// is empty.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise
    /// <see langword="false"/>.</returns>
    public static bool TryDeserialize(ReadOnlySpan<char> values, out IEnumerable<WordFeature> features)
    {
        return ConlluText.TryReadItems(values, trimEnd: true, out features);
    }

    /// <summary>
    /// Parses a collection of <see cref="WordFeature"/>s from a pipe-delimited
    /// string. A <see langword="null"/> value is treated as an empty sequence.
    /// </summary>
    public static bool TryDeserialize(string? values, out IEnumerable<WordFeature> features)
    {
        return TryDeserialize(values.AsSpan(), out features);
    }
}

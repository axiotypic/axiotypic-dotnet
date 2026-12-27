// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Serializes and deserializes sequences of <see cref="AttributeValue"/> to
/// and from pipe-delimited (<c>|</c>) strings, as used by the CoNLL-U
/// <c>MISC</c> field.
/// </summary>
public static class AttributeValueSerializer
{
    /// <summary>
    /// Writes <paramref name="features"/> to <paramref name="destination"/>
    /// as a pipe-delimited sequence.
    /// </summary>
    /// <returns><see langword="false"/> with zero characters reported if the buffer is too small.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>.</exception>
    public static bool TrySerialize(
        Span<char> destination,
        IEnumerable<AttributeValue> features,
        out int charsWritten)
    {
        ArgumentNullException.ThrowIfNull(features);

        var writer = new ConlluWriter(destination);
        var isWritten = writer.TryWriteItems(features, '|');
        charsWritten = isWritten ? writer.Length : 0;
        return isWritten;
    }

    /// <inheritdoc cref="TrySerialize(Span{char}, IEnumerable{AttributeValue}, out int)"/>
    public static bool TrySerialize(
        Span<char> destination,
        IReadOnlyList<AttributeValue> features,
        out int charsWritten)
    {
        return TrySerialize(destination, (IEnumerable<AttributeValue>)features, out charsWritten);
    }

    /// <summary>
    /// Serializes <paramref name="features"/> to a pipe-delimited string.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>.</exception>
    public static string SerializeToString(IEnumerable<AttributeValue> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ConlluText.JoinItems(features);
    }

    /// <summary>
    /// Parses a collection of <see cref="AttributeValue"/>s from a pipe-delimited sequence of characters.
    /// </summary>
    /// <param name="values">The characters to parse.</param>
    /// <param name="features">When the method returns <see langword="true"/>,
    /// the parsed values. An empty sequence when <paramref name="values"/>
    /// is empty.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise
    /// <see langword="false"/>.</returns>
    public static bool TryDeserialize(ReadOnlySpan<char> values, out IEnumerable<AttributeValue> features)
    {
        return ConlluText.TryReadItems(values, trimEnd: false, out features);
    }

    /// <summary>
    /// Parses a collection of <see cref="AttributeValue"/>s from a pipe-delimited
    /// string. A <see langword="null"/> value is treated as an empty sequence.
    /// </summary>
    public static bool TryDeserialize(string? values, out IEnumerable<AttributeValue> features)
    {
        return TryDeserialize(values.AsSpan(), out features);
    }
}

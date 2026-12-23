// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Writes text to a buffer one part after another. Each method returns <see langword="false"/> if the part does not fit.
/// </summary>
internal ref struct ConlluWriter(Span<char> destination)
{
    private readonly Span<char> _destination = destination;

    public int Length { get; private set; }

    public readonly ReadOnlySpan<char> Written => _destination[..Length];

    public bool TryWrite(char value)
    {
        if (Length >= _destination.Length)
        {
            return false;
        }

        _destination[Length++] = value;
        return true;
    }

    public bool TryWrite(string value)
    {
        if (!value.TryCopyTo(_destination[Length..]))
        {
            return false;
        }

        Length += value.Length;
        return true;
    }

    // CoNLL-U has one form in every culture.
    public bool TryWrite<T>(T value)
        where T : ISpanFormattable
    {
        if (!value.TryFormat(_destination[Length..], out var charsWritten, default, CultureInfo.InvariantCulture))
        {
            return false;
        }

        Length += charsWritten;
        return true;
    }

    /// <summary>
    /// Writes a value, or <c>_</c> if there is none.
    /// </summary>
    public bool TryWriteField<T>(T? value)
        where T : struct, ISpanFormattable
    {
        return value is { } present ? TryWrite(present) : TryWrite('_');
    }

    /// <inheritdoc cref="TryWriteField{T}(T?)"/>
    public bool TryWriteField(ReadOnlyWordFeatureValueCollection features)
    {
        return features.Count > 0 ? TryWrite(features) : TryWrite('_');
    }

    /// <inheritdoc cref="TryWriteField{T}(T?)"/>
    public bool TryWriteField(ReadOnlyAttributeValueCollection attributes)
    {
        return attributes.Count > 0 ? TryWrite(attributes) : TryWrite('_');
    }
}

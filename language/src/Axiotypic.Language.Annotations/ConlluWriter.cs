// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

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

    public bool TryWrite(ReadOnlySpan<char> value)
    {
        if (!value.TryCopyTo(_destination[Length..]))
        {
            return false;
        }

        Length += value.Length;
        return true;
    }

    // A text comment has one line. Replace each CR, LF or CRLF with one space as we write.
    public bool TryWriteSingleLine(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            var length = text.Length;
            _ = ConlluText.TryReadLine(ref text, out var line);
            if (!TryWrite(line) || (line.Length < length && !TryWrite(' ')))
            {
                return false;
            }
        }

        return true;
    }

    // CoNLL-U has one form in every culture.
    public bool TryWrite<T>(T value, ReadOnlySpan<char> format = default)
        where T : ISpanFormattable
    {
        if (!value.TryFormat(_destination[Length..], out var charsWritten, format, CultureInfo.InvariantCulture))
        {
            return false;
        }

        Length += charsWritten;
        return true;
    }

    /// <summary>
    /// Writes the items with <paramref name="separator"/> between them.
    /// </summary>
    public bool TryWriteItems<T>(IReadOnlyList<T> items, char separator, ReadOnlySpan<char> format = default)
        where T : struct, ISpanFormattable
    {
        for (var i = 0; i < items.Count; i++)
        {
            if ((i > 0 && !TryWrite(separator)) || !TryWrite(items[i], format))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc cref="TryWriteItems{T}(IReadOnlyList{T}, char, ReadOnlySpan{char})"/>
    public bool TryWriteItems<T>(
        IEnumerable<T> items,
        char separator,
        ReadOnlySpan<char> format = default,
        [CallerArgumentExpression(nameof(items))] string? paramName = null)
        where T : ISpanFormattable
    {
        var isFirst = true;

        foreach (var item in items)
        {
            NonNullItems.ThrowIfNull(item, paramName);

            if ((!isFirst && !TryWrite(separator)) || !TryWrite(item, format))
            {
                return false;
            }

            isFirst = false;
        }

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

    /// <summary>
    /// Writes the items with <c>|</c> between them, or <c>_</c> if there are none.
    /// </summary>
    public bool TryWriteField<T>(IReadOnlyCollection<T> items)
        where T : ISpanFormattable
    {
        return items.Count > 0 ? TryWriteItems(items, '|') : TryWrite('_');
    }

    // A token and its only word share one MISC field. Token attributes take precedence.
    public bool TryWriteAttributes(ReadOnlyAttributeValueCollection word, ReadOnlyAttributeValueCollection? token)
    {
        if (token is null || token.Count == 0 || ReferenceEquals(token, word))
        {
            return TryWriteField(word);
        }

        if (!TryWriteField(token))
        {
            return false;
        }

        foreach (var attribute in word)
        {
            if (!token.ContainsKey(attribute.Name) && !(TryWrite('|') && TryWrite(attribute)))
            {
                return false;
            }
        }

        return true;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Reads the fields of a row one after another. Each method returns <see langword="false"/> if the field is not valid.
/// </summary>
internal ref struct ConlluRowReader(ReadOnlySpan<char> row)
{
    private ReadOnlySpan<char> _remaining = row;

    /// <summary>
    /// The position of the last field that was read, starting at 0, or -1 before the first.
    /// </summary>
    public int Field { get; private set; } = -1;

    /// <summary>
    /// The text of the next field.
    /// </summary>
    public readonly ReadOnlySpan<char> Next
    {
        get
        {
            var end = _remaining.IndexOf('\t');
            return end < 0 ? _remaining : _remaining[..end];
        }
    }

    /// <summary>
    /// Skips fields. Always returns <see langword="true"/>, so that a condition can include it.
    /// </summary>
    public bool Skip(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _ = Read();
        }

        return true;
    }

    // CoNLL-U has one form in every culture.
    public bool TryRead<T>([MaybeNullWhen(false)] out T value)
        where T : ISpanParsable<T>
    {
        return T.TryParse(Read(), CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Reads a value, or <see langword="null"/> for <c>_</c>.
    /// </summary>
    public bool TryReadOptional<T>(out T? value)
        where T : struct, ISpanParsable<T>
    {
        value = null;
        var text = Read();

        if (text is "_")
        {
            return true;
        }

        if (!T.TryParse(text, CultureInfo.InvariantCulture, out var present))
        {
            return false;
        }

        value = present;
        return true;
    }

    /// <summary>
    /// Uses the shared empty collection for a missing field.
    /// </summary>
    public bool TryReadItems<T>(T empty, [MaybeNullWhen(false)] out T items)
        where T : class, ISpanParsable<T>
    {
        var text = Read();

        if (text is "" or "_")
        {
            items = empty;
            return true;
        }

        return T.TryParse(text, CultureInfo.InvariantCulture, out items);
    }

    /// <summary>
    /// Reads a word index or a head, or <see langword="null"/> for <c>_</c>.
    /// </summary>
    public bool TryReadOptionalNumber(out int? value)
    {
        value = null;
        var text = Read();

        if (text is "_")
        {
            return true;
        }

        if (!TokenIndex.TryParseNumber(text, out var number))
        {
            return false;
        }

        value = number;
        return true;
    }

    private ReadOnlySpan<char> Read()
    {
        var text = Next;
        _remaining = _remaining[Math.Min(text.Length + 1, _remaining.Length)..];
        Field++;
        return text;
    }
}

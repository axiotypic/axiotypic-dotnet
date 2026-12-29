// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

internal abstract class ColumnBuffer(ColumnRef field, int? ordinal)
{
    internal ColumnRef Field { get; } = field;

    internal int? Ordinal { get; } = ordinal;

    internal abstract void Reserve(int count);

    internal abstract void Append(int index, int maxRows);

    internal abstract ReadOnlySeries Freeze(int count);
}

internal sealed class ColumnBuffer<T>(FieldRules<T> rules, int? ordinal, int maxFieldLength)
    : ColumnBuffer(rules.Column, ordinal) where T : IEquatable<T>
{
    private T[] _values = [];
    private int _initialCapacity = 4;
    private T _pending = default!;

    internal bool TooLong<TValue>(TValue value) =>
        (value is string text && text.Length > maxFieldLength)
        || (value is NaValue<string> { HasValue: true } optional && optional.Value.Length > maxFieldLength);

    internal FrameImportReason? Missing() => rules.AllowsNull ? Stage(rules.Missing) : FrameImportReason.Missing;

    internal FrameImportReason? Stage(T value)
    {
        if (value is null)
        {
            return Missing();
        }

        if (TooLong(value))
        {
            return FrameImportReason.FieldTooLong;
        }

        if (rules.Categories is { } levels && !CategorySet.IsMissing(value) && !levels.Contains(value))
        {
            return FrameImportReason.UnknownCategory;
        }

        _pending = value;
        return null;
    }

    internal override void Reserve(int count) => _values = new T[count];

    internal override void Append(int index, int maxRows)
    {
        if (index == _values.Length)
        {
            int capacity = checked((int)Math.Min(maxRows, index == 0 ? _initialCapacity : 2L * index));
            Array.Resize(ref _values, capacity);
        }

        _values[index] = _pending;
    }

    internal override ReadOnlySeries Freeze(int count)
    {
        // Transfer the array. Allocate the next one only if another row arrives.
        var values = _values;
        _values = [];
        _pending = default!;
        _initialCapacity = Math.Max(1, count);
        Array.Resize(ref values, count);
        // Stage checked every accepted value against our private snapshot.
        return new ReadOnlySeries<T>(values, Field.Name, rules.Categories, null, skipCategoryValidation: true);
    }
}

internal sealed class FieldInput<TSource, T>(ColumnBuffer<T> buffer, Func<TSource, T> convert) where T : IEquatable<T>
{
    internal ColumnBuffer<T> Buffer { get; } = buffer;

    internal FrameImportReason? Stage(TSource? value, CancellationToken cancellationToken = default)
    {
        // A selector or provider can return a value even after the caller cancels.
        cancellationToken.ThrowIfCancellationRequested();
        if (value is null or DBNull)
        {
            return Buffer.Missing();
        }

        if (Buffer.TooLong(value))
        {
            return FrameImportReason.FieldTooLong;
        }

        // Keep selector, provider, and category comparer exceptions outside this catch.
        T converted;
        try
        {
            converted = convert(value);
        }
        catch (FormatException)
        {
            return FrameImportReason.InvalidFormat;
        }
        catch (OverflowException)
        {
            return FrameImportReason.OutOfRange;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Buffer.Stage(converted);
    }
}

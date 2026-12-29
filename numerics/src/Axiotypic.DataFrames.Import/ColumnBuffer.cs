// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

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
    // For text, 16,384 references occupy 128 KiB on a 64-bit runtime.
    private const int BlockSize = 16_384;
    private List<T[]>? _blocks;
    private int _blockStart;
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

    // For shared text, copying all earlier references on each resize makes the collector
    // revisit them. Keep full blocks in place until we know the final column length.
    internal void GrowInBlocks() => _blocks = [];

    internal override void Append(int index, int maxRows)
    {
        if (index - _blockStart == _values.Length)
        {
            if (_blocks is not null && _values.Length >= BlockSize)
            {
                _blocks.Add(_values);
                _blockStart = index;
                _values = new T[Math.Min(BlockSize, maxRows - index)];
            }
            else
            {
                int capacity = checked((int)Math.Min(maxRows, index == 0 ? _initialCapacity : 2L * index));
                Array.Resize(ref _values, capacity);
            }
        }

        _values[index - _blockStart] = _pending;
    }

    internal override ReadOnlySeries Freeze(int count)
    {
        var values = TakeValues(count);
        _values = [];
        _pending = default!;
        _initialCapacity = Math.Max(1, count);
        // Stage checked every accepted value against our private snapshot.
        return new ReadOnlySeries<T>(values, Field.Name, rules.Categories, null, skipCategoryValidation: true);
    }

    private T[] TakeValues(int count)
    {
        if (_blocks is not { Count: > 0 })
        {
            // Transfer an exact-sized array, as in successive batches of the same size.
            Array.Resize(ref _values, count);
            return _values;
        }

        var values = new T[count];
        int offset = 0;
        foreach (var block in _blocks)
        {
            block.CopyTo(values, offset);
            offset += block.Length;
        }

        _values.AsSpan(0, count - offset).CopyTo(values.AsSpan(offset));
        _blocks.Clear();
        _blockStart = 0;
        return values;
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
        catch (ArgumentOutOfRangeException) when (typeof(T).IsGenericType
            && typeof(T).GetGenericTypeDefinition() == typeof(NaInt<>))
        {
            // The implicit conversion to NaInt<T> throws this for the integer it reserves for missing values.
            return FrameImportReason.OutOfRange;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Buffer.Stage(converted);
    }
}

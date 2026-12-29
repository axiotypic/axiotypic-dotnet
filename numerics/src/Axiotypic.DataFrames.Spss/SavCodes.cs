// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// The codes of one column: those with a label, and those that the file declares as missing.
internal abstract class SavCodes
{
    internal abstract IReadOnlyList<SpssCode> All { get; }

    internal abstract bool HasDuplicateLabels { get; }

    internal abstract bool HasMissing { get; }

    internal virtual SpssMissingRange? Range => null;
}

// Dates and times are numbers here too, because a code such as 99 need not be a date.
internal sealed class SavNumberCodes(SavKind kind, SavLabels<double>? labels, double[] missing, SpssMissingRange? range) : SavCodes
{
    // Many cells can have the same code, and the file chooses the codes.
    private readonly Dictionary<double, string> _reasons = new(SeededEqualityComparer<double>.Instance);

    internal override IReadOnlyList<SpssCode> All { get; } =
        new SavCodeList<double>(labels, missing, value => IsIn(value, missing, range), value => SavTime.ToValue(kind, value));

    internal override bool HasDuplicateLabels => labels is { HasDuplicates: true };

    internal override bool HasMissing => missing.Length > 0 || range is not null;

    internal override SpssMissingRange? Range => range;

    internal bool IsMissing(double value) => IsIn(value, missing, range);

    // The label, or the code if it has none.
    internal string Reason(double value)
    {
        if (!_reasons.TryGetValue(value, out string? reason))
        {
            reason = labels?.Find(value) ?? SavTime.Describe(kind, value);
            _reasons.Add(value, reason);
        }

        return reason;
    }

    internal ReadOnlyValueLabelCollection<T>? OnFrame<T>(Func<double, T> convert) where T : IEquatable<T> => labels?.OnFrame(convert);

    private static bool IsIn(double value, double[] missing, SpssMissingRange? range) =>
        missing.AsSpan().Contains(value) || (range is { } declared && value >= declared.Low && value <= declared.High);
}

// The bytes of a missing code come without the padding at their end.
internal sealed class SavTextCodes(SavLabels<string>? labels, (byte[] Bytes, string Text)[] missing) : SavCodes
{
    internal override IReadOnlyList<SpssCode> All { get; } = new SavCodeList<string>(labels, [.. missing.Select(code => code.Text)],
        value => Array.Exists(missing, code => code.Text == value), SeriesValue.FromString);

    internal override bool HasDuplicateLabels => labels is { HasDuplicates: true };

    internal override bool HasMissing => missing.Length > 0;

    // The label, or the code if it has none. Null if this is an answer.
    internal string? Reason(ReadOnlySpan<byte> trimmed)
    {
        foreach (var (bytes, text) in missing)
        {
            if (trimmed.SequenceEqual(bytes))
            {
                return labels?.Find(text) ?? text;
            }
        }

        return null;
    }

    internal ReadOnlyValueLabelCollection<T>? OnFrame<T>(Func<string, T> convert) where T : IEquatable<T> => labels?.OnFrame(convert);
}

// First the codes with a label, and then the missing ones without. The columns that share a set of labels share its memory, so
// this makes each code when the caller asks for it.
internal sealed class SavCodeList<T> : IReadOnlyList<SpssCode> where T : IEquatable<T>
{
    private readonly SavLabels<T>? _labels;
    private readonly T[] _others;
    private readonly Func<T, bool> _isMissing;
    private readonly Func<T, SeriesValue> _toValue;

    internal SavCodeList(SavLabels<T>? labels, T[] missing, Func<T, bool> isMissing, Func<T, SeriesValue> toValue)
    {
        _labels = labels;
        _others = [.. missing.Distinct().Where(value => labels?.Find(value) is null)];
        _isMissing = isMissing;
        _toValue = toValue;
    }

    public int Count => Labeled + _others.Length;

    public SpssCode this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            if (index >= Labeled)
            {
                return new(_toValue(_others[index - Labeled]), null, isMissing: true);
            }

            var (value, label) = _labels![index];
            return new(_toValue(value), label, _isMissing(value));
        }
    }

    private int Labeled => _labels?.Count ?? 0;

    public IEnumerator<SpssCode> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

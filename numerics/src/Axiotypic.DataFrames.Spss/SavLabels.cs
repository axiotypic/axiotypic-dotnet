// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// A set of value labels as the file holds it. Many variables can name the same set, so a hostile file could ask for far more
// labels than it has bytes. The set is therefore decoded at most once for numbers and once for texts, and the columns share the
// result.
internal sealed class SavLabelSet(List<(ReadOnlyMemory<byte> Value, ReadOnlyMemory<byte> Label)> labels)
{
    private SavLabels<double>? _numbers;
    private SavLabels<string>? _texts;

    internal SavLabels<double> Numbers(SavText text, Func<ReadOnlySpan<byte>, double> toNumber, string where) =>
        _numbers ??= Decode(text, value => toNumber(value.Span), where);

    // The file pads each value with spaces. A value that is longer than its variable cannot occur in the column, so it does no
    // harm. The PSPP manual says that ReadStat writes such values.
    internal SavLabels<string> Texts(SavText text, string where) =>
        _texts ??= Decode(text, value => text.DecodeField(value.Span, where), where);

    private SavLabels<T> Decode<T>(SavText text, Func<ReadOnlyMemory<byte>, T> toValue, string where) where T : IEquatable<T>
    {
        var result = new SavLabels<T>();
        foreach (var (value, label) in labels)
        {
            // Older versions of SPSS allow 60 bytes in a label, and later ones 120. The format has room for 255.
            string decoded = text.DecodeField(label.Span, where, mayBeCut: label.Length is 60 or 120 or >= 255);
            if (decoded.Length > 0)
            {
                result.Add(toValue(value), decoded);
            }
        }

        return result;
    }
}

// Labels by value. If a file labels one value twice, the first label counts.
internal sealed class SavLabels<TValue> where TValue : IEquatable<TValue>
{
    private readonly List<ValueLabel<TValue>> _all = [];
    private readonly Dictionary<TValue, string> _byValue = new(SeededEqualityComparer<TValue>.Instance);
    private readonly HashSet<string> _labels = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, ReadOnlyValueLabelCollection> _onFrame = [];

    internal int Count => _all.Count;

    internal ValueLabel<TValue> this[int index] => _all[index];

    internal bool HasDuplicates => _labels.Count < _all.Count;

    internal void Add(TValue value, string label)
    {
        if (_byValue.TryAdd(value, label))
        {
            _all.Add(new(value, label));
            _ = _labels.Add(label);
        }
    }

    internal string? Find(TValue value) => _byValue.GetValueOrDefault(value);

    // The labels for a column of the frame, which cannot hold two values with one label. The conversion gives a missing value
    // for one that does not fit the type of the column, such as 99 in a column of dates, and that value gets no label. Two
    // values can also give the same time, because .NET counts in steps of 100 ns.
    internal ReadOnlyValueLabelCollection<T>? OnFrame<T>(Func<TValue, T> convert) where T : IEquatable<T>
    {
        if (HasDuplicates || Count == 0)
        {
            return null;
        }

        if (!_onFrame.TryGetValue(typeof(T), out var labels))
        {
            labels = new ReadOnlyValueLabelCollection<T>(_all
                .Select(label => new ValueLabel<T>(convert(label.Value), label.Label))
                .Where(label => !MissingValue<T>.Is(label.Value))
                .DistinctBy(label => label.Value, SeededEqualityComparer<T>.Instance));
            _onFrame.Add(typeof(T), labels);
        }

        return (ReadOnlyValueLabelCollection<T>)labels;
    }
}

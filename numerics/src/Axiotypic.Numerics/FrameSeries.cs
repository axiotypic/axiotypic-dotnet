// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

// Dispatch once per column. The inner loops always read and write the concrete element type.
internal abstract class FrameSeries
{
    internal abstract ColumnRef Reference(string name);

    internal abstract bool Accepts(IReadOnlySeries source);

    internal abstract ReadOnlySeries View(IReadOnlySeries source, string? name, int start, int length);

    internal abstract ReadOnlySeries Copy(IReadOnlySeries source, ReadOnlySpan<int> positions, bool snapshot);
}

internal sealed class FrameSeries<T> : FrameSeries where T : IEquatable<T>
{
    internal override ColumnRef Reference(string name) => new ColumnRef<T>(name);

    internal override bool Accepts(IReadOnlySeries source) => source is IReadOnlySeries<T>;

    internal static ReadOnlySpan<T> Values(IReadOnlySeries<T> series)
    {
        var values = series.AsReadOnlySpan();
        if (values.Length != series.Length)
        {
            throw new ArgumentException($"Column '{series.Name}' reports {series.Length} rows but supplies {values.Length}.", nameof(series));
        }

        return values;
    }

    internal override ReadOnlySeries View(IReadOnlySeries source, string? name, int start, int length)
    {
        var whole = start == 0 && length == source.Length;
        ReadOnlySeries<T> view;
        if (source is ReadOnlySeries<T> readOnly)
        {
            view = whole ? readOnly : readOnly.Slice(start, length);
        }
        else if (source is Series<T> mutable)
        {
            view = (whole ? mutable : mutable.Slice(start, length)).AsReadOnly();
        }
        else
        {
            // A third-party series exposes a span, which a ReadOnlySeries cannot retain.
            var typed = (IReadOnlySeries<T>)source;
            return WithCopiedMetadata(typed, Values(typed).Slice(start, length).ToArray(), name);
        }

        return view.Name == name ? view : view.WithName(name);
    }

    internal override ReadOnlySeries Copy(IReadOnlySeries source, ReadOnlySpan<int> positions, bool snapshot)
    {
        var typed = (IReadOnlySeries<T>)source;
        var values = Values(typed);
        var result = snapshot ? values.ToArray() : RowSelection.Gather(values, positions);
        return source is ReadOnlySeries<T> readOnly
            ? readOnly.WithCopiedMetadata(result)
            : WithCopiedMetadata(typed, result, source.Name);
    }

    private static ReadOnlySeries<T> WithCopiedMetadata(IReadOnlySeries<T> source, T[] values, string? name)
    {
        IReadOnlyCategorySet<T>? categories = source switch
        {
            Series<T> mutable => mutable.CategoriesToCarry,
            _ => source.Categories switch
            {
                IReadOnlyCategorySet<T> typed => typed,
                { IsEmpty: true, IsOrdered: false } => null,
                _ => throw new ArgumentException($"Column '{name}' has incompatible categories.", nameof(source)),
            },
        };
        ReadOnlyCategorySet<T>? copy = categories is null ? null :
            new((IReadOnlySet<T>)CategorySet.CopyStorage(categories), CategorySet.GetComparers(categories).ForCopy());
        ReadOnlyValueLabelCollection<T>? labels = source.HasValueLabels ? new(source.ValueLabels) : null;
        return new ReadOnlySeries<T>(values, name, copy, labels, skipCategoryValidation: !source.IsCategorical);
    }
}

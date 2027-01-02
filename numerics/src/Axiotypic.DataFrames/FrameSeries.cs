// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Dispatch once per column. The inner loops always read and write the concrete element type.
internal abstract class FrameSeries
{
    internal abstract ColumnRef Reference(string name);

    internal abstract bool Accepts(IReadOnlySeries source);

    /// <summary>Checks that a series supplies as many values as it reports.</summary>
    /// <exception cref="ArgumentException">It does not.</exception>
    internal abstract void CheckLength(IReadOnlySeries source, string parameterName);

    internal abstract ColumnProfile Profile(IReadOnlySeries source, int index);

    internal abstract int[] Ranks(IReadOnlySeries source, int[]? buffer);

    internal abstract (int[] Codes, int Count) GroupCodes(IReadOnlySeries source, int[]? buffer);

    internal abstract void ExcludeMissing(IReadOnlySeries source, bool[] keep);

    internal abstract ReadOnlySeries View(IReadOnlySeries source, string? name, int start, int length, string parameterName = "frame");

    internal abstract ReadOnlySeries Copy(IReadOnlySeries source, ReadOnlySpan<int> positions, bool snapshot, string parameterName = "frame");

    internal abstract void CheckAppend(IReadOnlySeries first, IReadOnlySeries second);

    internal abstract ReadOnlySeries Append(IReadOnlySeries first, IReadOnlySeries second);

    internal abstract JoinKey BindJoinKey(IReadOnlySeries left, IReadOnlySeries right, int pair);

    internal abstract bool CanStoreMissing { get; }

    internal abstract void RequireMissing(string name, string parameterName);

    internal abstract ReadOnlySeries CopyWithGaps(IReadOnlySeries source, ReadOnlySpan<int> positions, string parameterName);
}

internal sealed partial class FrameSeries<T>(T missing) : FrameSeries where T : IEquatable<T>
{
    internal override ColumnRef Reference(string name) => new ColumnRef<T>(name);

    internal override bool Accepts(IReadOnlySeries source) => source is IReadOnlySeries<T>;

    internal override void CheckLength(IReadOnlySeries source, string parameterName) => _ = Values((IReadOnlySeries<T>)source, parameterName);

    internal override ColumnProfile Profile(IReadOnlySeries source, int index) =>
        FrameKeys.Profile((IReadOnlySeries<T>)source, index);

    internal override int[] Ranks(IReadOnlySeries source, int[]? buffer) =>
        FrameKeys.Ranks((IReadOnlySeries<T>)source, buffer);

    internal override (int[] Codes, int Count) GroupCodes(IReadOnlySeries source, int[]? buffer)
    {
        var (codes, count, _) = FrameKeys.GroupCodes((IReadOnlySeries<T>)source, buffer);
        return (codes, count);
    }

    internal override void ExcludeMissing(IReadOnlySeries source, bool[] keep)
    {
        var values = Values((IReadOnlySeries<T>)source, "frame");
        for (int i = 0; i < values.Length; i++)
        {
            if (CategorySet.IsMissing(values[i]))
            {
                keep[i] = false;
            }
        }
    }

    internal static ReadOnlySpan<T> Values(IReadOnlySeries<T> series, string parameterName)
    {
        var values = series.AsReadOnlySpan();
        if (values.Length != series.Length)
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(series.Name ?? "")}' reports {series.Length} rows but supplies {values.Length}.",
                parameterName);
        }

        return values;
    }

    internal override ReadOnlySeries View(IReadOnlySeries source, string? name, int start, int length, string parameterName = "frame")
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
            var values = Values(typed, parameterName).Slice(start, length).ToArray();
            return WithCopiedMetadata(typed, values, name, parameterName);
        }

        return view.Name == name ? view : view.WithName(name);
    }

    internal override ReadOnlySeries Copy(IReadOnlySeries source, ReadOnlySpan<int> positions, bool snapshot, string parameterName = "frame")
    {
        var typed = (IReadOnlySeries<T>)source;
        var values = Values(typed, parameterName);
        var result = snapshot ? values.ToArray() : RowSelection.Gather(values, positions);
        return source is ReadOnlySeries<T> readOnly
            ? readOnly.WithCopiedMetadata(result)
            : WithCopiedMetadata(typed, result, source.Name, parameterName);
    }

    internal static IReadOnlyCategorySet<T>? Categories(IReadOnlySeries<T> source, string parameterName)
    {
        var categories = source switch
        {
            Series<T> mutable => mutable.CategoriesToCarry,
            _ => source.Categories switch
            {
                IReadOnlyCategorySet<T> typed => typed,
                { IsEmpty: true, IsOrdered: false } => null,
                _ => throw new ArgumentException(
                    $"Column '{MessageText.Describe(source.Name ?? "")}' has incompatible categories.", parameterName),
            },
        };

        if (source.IsCategorical != (categories is { IsEmpty: false }))
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(source.Name ?? "")}' has inconsistent category metadata.",
                parameterName);
        }

        return categories;
    }

    internal static ReadOnlySeries<T> WithCopiedMetadata(
        IReadOnlySeries<T> source, T[] values, string? name, string parameterName)
    {
        var categories = Categories(source, parameterName);
        ReadOnlyCategorySet<T>? copy = categories is null ? null :
            new((IReadOnlySet<T>)CategorySet.CopyStorage(categories), CategorySet.GetComparers(categories).ForCopy());
        // A custom series can disagree with its own category set. Never skip validation for a nonempty copy.
        var categorical = copy is { IsEmpty: false };
        if (categorical != source.IsCategorical)
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(name ?? "")}' must report IsCategorical as {categorical} for its category set.",
                parameterName);
        }

        ReadOnlyValueLabelCollection<T>? labels = source.HasValueLabels ? new(source.ValueLabels) : null;
        return new ReadOnlySeries<T>(values, name, copy, labels, skipCategoryValidation: !categorical);
    }
}

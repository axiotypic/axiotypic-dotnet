// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>Builds typed cleaning operations for <see cref="DataFrameExtensions.WithColumn(IReadOnlyDataFrame, ColumnExpression)"/>.</summary>
public static partial class FrameColumnExtensions
{
    /// <summary>Trims whitespace from present strings, category keys and label keys. Null stays null.</summary>
    public static ColumnExpression Trim(this ColumnRef<string> column) =>
        Translate(column, static _ => static value => value.Trim(), column);

    /// <summary>Trims present text, category keys and label keys. NA stays missing.</summary>
    public static ColumnExpression Trim(this ColumnRef<NaValue<string>> column) =>
        Translate(column, static _ => static value => value.Value.Trim());

    /// <summary>Replaces missing entries with one present value, preserving categories and labels.</summary>
    /// <remarks>A categorical column requires a declared category, even when the column is empty.</remarks>
    public static ColumnExpression FillMissing<T>(this ColumnRef<T> column, T replacement) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (CategorySet.IsMissing(replacement))
        {
            throw new ArgumentException("The replacement must be present.", nameof(replacement));
        }

        return new(column.Name, index =>
        {
            var source = index.Typed(column);
            var categories = FrameSeries<T>.Categories(source, "frame");
            if (categories is { IsEmpty: false } && !categories.Contains(replacement))
            {
                throw new ArgumentException(
                    $"The replacement for '{MessageText.Describe(column.Name)}' must be a declared category.",
                    nameof(replacement));
            }

            var values = FrameSeries<T>.Values(source, "frame").ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                if (CategorySet.IsMissing(values[i]))
                {
                    values[i] = replacement;
                }
            }

            return FrameSeries<T>.WithCopiedMetadata(source, values, column.Name, "frame");
        });
    }

    /// <summary>Replaces matching present values once, using the column's category equality. Other values stay unchanged.</summary>
    /// <remarks>Copies the mapping. Translates unused categories and labels too. Merged levels keep the first position.
    /// Conflicting labels or duplicate source keys under the column's equality cause an exception.</remarks>
    public static ColumnExpression Recode<T>(this ColumnRef<T> column, IReadOnlyDictionary<T, T> replacements) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(replacements);
        var pairs = replacements.ToArray();
        foreach (var (from, to) in pairs)
        {
            if (CategorySet.IsMissing(from) || CategorySet.IsMissing(to))
            {
                throw new ArgumentException("Recode requires present keys and replacements.", nameof(replacements));
            }
        }

        return Translate(column, rules =>
        {
            var map = FrameKeys.Positions(rules);
            for (int i = 0; i < pairs.Length; i++)
            {
                if (!map.TryAdd(pairs[i].Key, i))
                {
                    throw new ArgumentException(
                        $"Two replacements match the same key in '{MessageText.Describe(column.Name)}'.",
                        nameof(replacements));
                }
            }

            return value => map.TryGetValue(value, out int i) ? pairs[i].Value : value;
        });
    }

    /// <summary>Converts numbers to the destination column's type with checked numeric conversion.</summary>
    /// <remarks>Missing inputs require a destination that represents missing values. Numeric conversion can round
    /// or truncate. The new column has no categories or labels.</remarks>
    /// <exception cref="ArgumentException">Either column is not numeric.</exception>
    public static ColumnExpression ConvertChecked<T, TResult>(this ColumnRef<T> column, ColumnRef<TResult> destination)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        RequireNumeric(column, nameof(column));
        RequireNumeric(destination, nameof(destination));
        return column.Map(destination.Name, static value => ConvertNumber<T, TResult>(value));
    }

    /// <summary>Converts present numbers to decimals with overflow checking and preserves missing values as NA.</summary>
    /// <exception cref="ArgumentException">The source column is not numeric.</exception>
    public static ColumnExpression ConvertChecked<T>(this ColumnRef<T> column, ColumnRef<NaValue<decimal>> destination)
        where T : struct, INumberBase<T>
    {
        RequireNumeric(column, nameof(column));
        ArgumentNullException.ThrowIfNull(destination);
        return column.Map<NaValue<decimal>>(destination.Name, static value =>
            CategorySet.IsMissing(value) ? NaValue<decimal>.Na : ConvertNumber<T, decimal>(value));
    }

    /// <summary>Converts present decimals and preserves NA if the numeric destination supports it.</summary>
    /// <exception cref="ArgumentException">The destination column is not numeric.</exception>
    public static ColumnExpression ConvertChecked<TResult>(this ColumnRef<NaValue<decimal>> column, ColumnRef<TResult> destination)
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        RequireNumeric(destination, nameof(destination));
        return column.Map(destination.Name, static value => value.HasValue
            ? ConvertNumber<decimal, TResult>(value.Value)
            : NumericsNumberHelper.GetMissing<TResult>("The input"));
    }

    internal static void RequireNumeric(ColumnRef column, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(column, parameterName);
        // Char implements INumberBase<char>, but a character series holds text.
        if (!Series.IsNumericType(column.ItemType))
        {
            throw new ArgumentException(
                $"Column '{MessageText.Describe(column.Name)}' must have a numeric element type.", parameterName);
        }
    }

    private static TResult ConvertNumber<T, TResult>(T value)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        var result = NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
        if (T.IsFinite(value) && !TResult.IsFinite(result))
        {
            throw new OverflowException($"A finite input is outside the range of {typeof(TResult)}.");
        }

        return result;
    }

    private static ColumnExpression Translate<T>(ColumnRef<T> column, Func<CategoryComparers<T>, Func<T, T>> bind,
        ColumnRef<string>? trimmedText = null)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column.Name, index =>
        {
            var source = index.Typed(column);
            var categories = FrameSeries<T>.Categories(source, "frame");
            var rules = FrameKeys.Rules(categories, "frame");
            var transform = bind(rules);
            T TranslateKey(T key) => CategorySet.IsMissing(key) ? key : transform(key);

            return TranslateValues(source, categories, rules, TranslateKey, merge: true);
        })
        { TrimmedText = trimmedText };
    }

    private static ReadOnlySeries<TResult> TranslateValues<T, TResult>(IReadOnlySeries<T> source,
        IReadOnlyCategorySet<T>? categories, CategoryComparers<TResult> rules, Func<T, TResult> convert, bool merge)
        where T : IEquatable<T>
        where TResult : IEquatable<TResult>
    {
        var input = FrameSeries<T>.Values(source, "frame");
        var values = new TResult[input.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = convert(input[i]);
        }

        ReadOnlyCategorySet<TResult>? levels = null;
        if (categories is not null && (!categories.IsEmpty || categories.IsOrdered || rules.PreserveWhenEmpty))
        {
            ISet<TResult> storage = categories.IsOrdered
                ? new OrderedCategories<TResult>(categories.Count, rules.Equality)
                : rules.Sort is not null ? new SortedSet<TResult>(rules.Sort) : new HashSet<TResult>(rules.Equality);
            foreach (var category in categories)
            {
                if (!storage.Add(convert(category)) && !merge)
                {
                    throw new InvalidOperationException(
                        $"The conversion of '{MessageText.Describe(source.Name)}' would merge categories.");
                }
            }

            levels = new((IReadOnlySet<TResult>)storage, rules);
        }

        ReadOnlyValueLabelCollection<TResult>? labels = null;
        if (source.HasValueLabels)
        {
            var mapped = new List<ValueLabel<TResult>>();
            var seen = merge ? FrameKeys.Positions(rules) : null;
            foreach (var pair in source.ValueLabels)
            {
                var key = convert(pair.Value);
                // A missing value keeps its own label even if the category comparer equates it with zero.
                if (seen is not null && !CategorySet.IsMissing(key) && !seen.TryAdd(key, mapped.Count))
                {
                    throw new InvalidOperationException(
                        $"The transformation of '{MessageText.Describe(source.Name)}' would merge labeled values.");
                }

                mapped.Add(new(key, pair.Label));
            }

            labels = new(mapped);
        }

        return new ReadOnlySeries<TResult>(values, source.Name, levels, labels, skipCategoryValidation: levels is null or { IsEmpty: true });
    }
}

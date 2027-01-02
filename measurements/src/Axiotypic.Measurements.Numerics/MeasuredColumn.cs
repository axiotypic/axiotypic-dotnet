// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Validates and snapshots stored values before exposing them to Numerics.</summary>
/// <remarks>Exceptions from a custom domain or indexed source propagate to the caller.</remarks>
public static class MeasuredColumn
{
    /// <summary>Binds a complete array without sharing its storage.</summary>
    /// <exception cref="ArgumentNullException">The definition, array or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    /// <exception cref="ProjectionException">A value is outside the domain or is NaN.</exception>
    /// <exception cref="NotSupportedException">Numerics has no series of this type, the type can hold NA, or a category
    /// code is NaN.</exception>
    public static MeasuredColumn<T> Bind<T>(VariableDefinition<T> definition, T[] values, string name)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return Bind(definition, values.AsSpan(), name);
    }

    /// <summary>Copies a complete span and keeps the declared categories, including unused levels.</summary>
    /// <exception cref="ArgumentNullException">The definition or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    /// <exception cref="ProjectionException">A value is outside the domain or is NaN.</exception>
    /// <exception cref="NotSupportedException">Numerics has no series of this type, the type can hold NA, or a category
    /// code is NaN.</exception>
    public static MeasuredColumn<T> Bind<T>(VariableDefinition<T> definition, ReadOnlySpan<T> values, string name)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(definition);
        CheckColumn<T>(name);
        var snapshot = values.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            Validate(definition, snapshot[i], i, nameof(values));
        }

        return new MeasuredColumn<T>(definition, SeriesFor(definition, snapshot, name));
    }

    /// <summary>Projects aligned buffers. Values at false positions are never read.</summary>
    /// <exception cref="ArgumentNullException">The definition, either array or the name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or the arrays differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    /// <exception cref="ProjectionException">A selected value is outside the domain or is NaN, or the policy cannot accept
    /// a missing row.</exception>
    /// <exception cref="NotSupportedException">Numerics has no series of this type, the type can hold NA, or a category
    /// code is NaN.</exception>
    public static ColumnProjection<T> Project<T>(VariableDefinition<T> definition, T[] values, bool[] present,
        string name, MissingRowHandling policy) where T : notnull, IEquatable<T> =>
        Project(FromArrays(definition, values, present), name, policy);

    /// <summary>Projects an indexed source such as an observation batch, retaining original row indices.</summary>
    /// <remarks>
    /// Only selected rows are read. With <see cref="MissingRowHandling.Omit"/>, the same selection can give different
    /// output rows in different columns. Use <see cref="MeasuredFrame.CreateCompleteCases"/> to keep rows paired.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The source or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, the source has no definition, its count is outside the
    /// array length range, or the selection length differs from the source count.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    /// <exception cref="ProjectionException">A selected value is outside the domain or is NaN, or the policy cannot accept
    /// a missing row.</exception>
    /// <exception cref="NotSupportedException">Numerics has no series of this type, the type can hold NA, or a category
    /// code is NaN.</exception>
#pragma warning disable RS0027 // The longer overload requires five arguments, and this one takes at most four.
    public static ColumnProjection<T> Project<T>(IMeasuredValues<T> source, string name, MissingRowHandling policy,
        bool[]? selection = null) where T : notnull, IEquatable<T>
#pragma warning restore RS0027
    {
        var definition = CheckSource(source, name);
        var (values, rows) = Read(source, definition, policy, selection, static value => value);
        return new ColumnProjection<T>(definition, SeriesFor(definition, values, name), rows, ProjectionPrecision.Exact);
    }

    /// <summary>Explicitly converts a numeric decimal column to approximate double values after validation.</summary>
    /// <exception cref="ArgumentNullException">The definition, either array or the name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or the arrays differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    /// <exception cref="ProjectionException">A selected value is outside the domain or the policy cannot accept
    /// a missing row.</exception>
    /// <exception cref="NotSupportedException">The domain is not numeric.</exception>
    public static ColumnProjection<double> ProjectDouble(VariableDefinition<decimal> definition, decimal[] values,
        bool[] present, string name, MissingRowHandling policy) =>
        ProjectDouble(FromArrays(definition, values, present), name, policy);

    /// <summary>Converts selected decimal measurements to double. Retain the source for exact calculations.</summary>
    /// <remarks>The storage unit is unchanged. Rounding can collapse distinct decimals, so category codes are excluded.</remarks>
    /// <exception cref="ArgumentNullException">The source or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, the source has no definition, its count is outside the
    /// array length range, or the selection length differs from the source count.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    /// <exception cref="ProjectionException">A selected value is outside the domain or the policy cannot accept
    /// a missing row.</exception>
    /// <exception cref="NotSupportedException">The domain is not numeric.</exception>
#pragma warning disable RS0027 // The longer overload requires five arguments, and this one takes at most four.
    public static ColumnProjection<double> ProjectDouble(IMeasuredValues<decimal> source, string name,
        MissingRowHandling policy, bool[]? selection = null)
#pragma warning restore RS0027
    {
        var definition = CheckSource(source, name);
        if (definition.DomainKind != DomainKind.Numeric)
        {
            throw new NotSupportedException("Only numeric decimal domains support approximate projection.");
        }

        var (values, rows) = Read(source, definition, policy, selection, static amount => (double)amount);
        var series = new ReadOnlySeries<double>(values, name);
        return new ColumnProjection<double>(definition, series, rows, ProjectionPrecision.Approximate);
    }

    private static ArraySource<T> FromArrays<T>(VariableDefinition<T> definition, T[] values, bool[] present)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(present);
        if (values.Length != present.Length)
        {
            throw new ArgumentException("Provide one validity bit per source row.", nameof(present));
        }

        return new ArraySource<T>(definition, values, present);
    }

    private sealed class ArraySource<T>(VariableDefinition<T> definition, T[] values, bool[] present)
        : IMeasuredValues<T> where T : notnull
    {
        public VariableDefinition<T> Definition => definition;
        public int Count => values.Length;

        public bool TryGetValue(int index, [MaybeNullWhen(false)] out T value)
        {
            if (present[index])
            {
                value = values[index];
                return true;
            }

            value = default;
            return false;
        }
    }

    private static (ReadOnlyMemory<TResult> Values, ProjectionRows Rows) Read<T, TResult>(
        IMeasuredValues<T> source, VariableDefinition<T> definition, MissingRowHandling policy, bool[]? selection,
        Func<T, TResult> convert) where T : notnull
    {
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        int count = source.Count;
        if (count < 0 || count > Array.MaxLength)
        {
            throw new ArgumentException("The source count must be a valid array length.", nameof(source));
        }

        if (selection is not null && selection.Length != count)
        {
            throw new ArgumentException("Provide one selection bit per source row.", nameof(selection));
        }

        var values = new TResult[count];
        var excluded = new List<ProjectionExclusion>();
        bool[]? present = policy == MissingRowHandling.Preserve ? new bool[count] : null;
        // The array overloads supply values and presence separately. Report the caller's parameter.
        bool fromArrays = source is ArraySource<T>;
        string valueParameter = fromArrays ? "values" : nameof(source);
        string missingParameter = fromArrays ? "present" : nameof(source);
        int missing = 0;
        int retained = 0;
        for (int index = 0; index < count; index++)
        {
            if (selection is not null && !selection[index])
            {
                excluded.Add(new(index, ExclusionReason.NotSelected));
                continue;
            }

            if (source.TryGetValue(index, out var value))
            {
                Validate(definition, value, index, valueParameter);
                values[retained] = convert(value);
                if (present is not null) present[retained] = true;
            }
            else
            {
                missing++;
                if (policy == MissingRowHandling.Reject)
                {
                    throw new ProjectionException(index, "A stored value is required.", missingParameter);
                }

                if (policy == MissingRowHandling.Omit)
                {
                    excluded.Add(new(index, ExclusionReason.Missing));
                    continue;
                }

                // A false bit carries no observation. The buffer still has to satisfy the series codebook.
                if (missing == 1 && !definition.TryValidate(default!, out _))
                {
                    throw new ProjectionException(index, "The default placeholder is outside the domain. Cannot preserve missing rows.",
                        missingParameter);
                }
            }

            retained++;
        }

        // A slice avoids a second full-size copy for a handful of omissions. Compact sparse
        // selections so the result does not retain a large, mostly unused backing array.
        if (retained <= count / 2)
        {
            Array.Resize(ref values, retained);
        }

        if (present is not null) Array.Resize(ref present, retained);
        var rows = new ProjectionRows(count, excluded, present, policy, missing);
        return (values.AsMemory(0, retained), rows);
    }

    private static VariableDefinition<T> CheckSource<T>(IMeasuredValues<T> source, string name)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(source);
        var definition = source.Definition ?? throw new ArgumentException("The source has no definition.", nameof(source));
        CheckColumn<T>(name);
        return definition;
    }

    private static void CheckColumn<T>(string name) where T : notnull, IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Series<T>.IsSupported || typeof(INaValue).IsAssignableFrom(typeof(T)))
        {
            throw new NotSupportedException("A supported, non-NA series element type is required.");
        }
    }

    private static void Validate<T>(VariableDefinition<T> definition, T value, int index, string parameter) where T : notnull
    {
        if (!definition.TryValidate(value, out var issue))
        {
            throw new ProjectionException(index, issue.Message, parameter);
        }

        if (CategorySet.IsMissing(value))
        {
            throw new ProjectionException(index, "Numerics would treat the stored value as missing.", parameter);
        }
    }

    private static ReadOnlySeries<T> SeriesFor<T>(VariableDefinition<T> definition, ReadOnlyMemory<T> values, string name)
        where T : notnull, IEquatable<T>
    {
        if (definition.Domain is not CategoryDomain<T> domain)
        {
            return new ReadOnlySeries<T>(values, name);
        }

        // The codes may come from a file, so Numerics hashes those of a large codebook with random keys.
        int count = domain.Categories.Count;
        var equality = new CategoryComparers<T>(SeededEqualityComparer<T>.Instance).GetTableEquality(count);
        ISet<T> codes = domain.IsOrdered ? new OrderedCategories<T>(count, equality) : new HashSet<T>(count, equality);
        var valueLabels = new ValueLabel<T>[count];
        var distinctLabels = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            var category = domain.Categories[i];
            if (CategorySet.IsMissing(category.Code))
            {
                throw new NotSupportedException("NaN cannot represent a category in a measured series.");
            }

            codes.Add(category.Code);
            valueLabels[i] = new ValueLabel<T>(category.Code, category.Label);
            distinctLabels.Add(category.Label);
        }

        // The Numerics lookup must be reversible. Never drop levels or invent unique display text.
        var lookup = distinctLabels.Count == count ? ReadOnlyValueLabelCollection.Create<T>(valueLabels.AsSpan()) : null;
        return new ReadOnlySeries<T>(values, name, new CategorySet<T>(codes).AsReadOnly(), lookup);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>How many times each row was observed, how precise each row is, or both.</summary>
/// <remarks>
/// <para>
/// The two kinds of weight answer different questions, so they have separate names. A frequency of three says that three
/// observations had the same values as this row. A fit then counts three observations, as if the row appeared three times.
/// A precision of three says that this one observation has a third of the variance that a row of precision one has, for
/// example because it is the mean of three measurements. A fit then still counts one observation.
/// </para>
/// <para>
/// Neither kind is a number of trials. Give the trials of grouped binomial data to
/// <see cref="Response.Binomial(ReadOnlySpan{int},ReadOnlySpan{int})"/>. Neither kind is an exposure. Give an exposure to
/// <see cref="Offset.LogExposure(ReadOnlySpan{double})"/>. These are also not sampling weights from a survey, which need
/// another variance.
/// </para>
/// <para>The weights are copies in row order. A missing value stays missing, and a fit reports it.</para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
///
/// var copies = ObservationWeights.Frequency([3, 1, 2]);
/// var precise = ObservationWeights.Precision([1d, 4, 0.25]);
/// var both = ObservationWeights.Combine(copies, precise);
/// int first = both.Frequencies[0];       // 3 observations have the values of row 0
/// double second = both.Precisions[1];    // row 1 has a quarter of the variance of row 0
/// </code>
/// </example>
public sealed class ObservationWeights
{
    private readonly int[] _frequencies;
    private readonly double[] _precisions;

    private ObservationWeights(int count, int[] frequencies, double[] precisions, ImmutableArray<MissingObservation> missing)
    {
        Count = count;
        _frequencies = frequencies;
        _precisions = precisions;
        Missing = missing;
    }

    /// <summary>Gets the number of rows.</summary>
    public int Count { get; }

    /// <summary>Gets the supplied frequencies, or an empty span if only precisions were supplied.</summary>
    /// <remarks>A missing frequency has a zero entry and appears in <see cref="Missing"/>.</remarks>
    public ReadOnlySpan<int> Frequencies => _frequencies;

    /// <summary>Gets the supplied precisions, or an empty span if only frequencies were supplied.</summary>
    /// <remarks>A missing precision has a NaN entry and appears in <see cref="Missing"/>.</remarks>
    public ReadOnlySpan<double> Precisions => _precisions;

    /// <summary>Gets the missing weights, frequencies before precisions, each in row order.</summary>
    public IReadOnlyList<MissingObservation> Missing { get; }

    /// <summary>Copies how many observations have the values of each row.</summary>
    /// <param name="counts">Nonnegative whole numbers. Zero leaves a row out. If no count is missing, at least one
    /// must be positive.</param>
    /// <exception cref="ArgumentException">A count is negative, has a fraction or exceeds an Int32, or all are zero.</exception>
    public static ObservationWeights Frequency(ReadOnlySpan<int> counts) => Frequency<int>(counts);

    /// <inheritdoc cref="Frequency(ReadOnlySpan{int})"/>
    public static ObservationWeights Frequency<T>(ReadOnlySpan<T> counts) where T : struct, INumberBase<T> =>
        FromCounts(Counts.Read("frequency", counts), nameof(counts));

    /// <summary>Copies a named series of how many observations have the values of each row.</summary>
    /// <inheritdoc cref="Frequency(ReadOnlySpan{int})"/>
    public static ObservationWeights Frequency<T>(IReadOnlySeries<T> counts) where T : struct, INumberBase<T> =>
        FromCounts(Counts.Read("frequency", counts), nameof(counts));

    /// <summary>Copies the precision of each row, which is the inverse of its variance on any common scale.</summary>
    /// <param name="precisions">Positive finite numbers. To leave a row out, use <see cref="RegressionSpec.SelectRows"/>
    /// or a frequency of zero.</param>
    /// <exception cref="ArgumentException">A precision is zero, negative or infinite.</exception>
    public static ObservationWeights Precision(ReadOnlySpan<double> precisions) => Precision<double>(precisions);

    /// <inheritdoc cref="Precision(ReadOnlySpan{double})"/>
    public static ObservationWeights Precision<T>(ReadOnlySpan<T> precisions) where T : struct, INumberBase<T> =>
        FromPrecisions("precision", NumericInput.Copy("precision", precisions), nameof(precisions));

    /// <summary>Copies a named series of the precision of each row.</summary>
    /// <inheritdoc cref="Precision(ReadOnlySpan{double})"/>
    public static ObservationWeights Precision<T>(IReadOnlySeries<T> precisions) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(precisions);
        var name = precisions.Name ?? "precision";
        return FromPrecisions(name, NumericInput.Copy(name, precisions), nameof(precisions));
    }

    /// <summary>Joins the frequencies of one set of weights and the precisions of another.</summary>
    /// <remarks>Each of the observations that a row stands for then has the precision of that row.</remarks>
    /// <param name="frequency">Weights from <see cref="Frequency(ReadOnlySpan{int})"/>.</param>
    /// <param name="precision">Weights from <see cref="Precision(ReadOnlySpan{double})"/>.</param>
    /// <exception cref="ArgumentException">An argument has the other kind of weight, or the numbers of rows differ.</exception>
    public static ObservationWeights Combine(ObservationWeights frequency, ObservationWeights precision)
    {
        ArgumentNullException.ThrowIfNull(frequency);
        ArgumentNullException.ThrowIfNull(precision);
        if (frequency.Precisions.Length != 0)
        {
            throw new ArgumentException("Supply weights that have only frequencies.", nameof(frequency));
        }

        if (precision.Frequencies.Length != 0)
        {
            throw new ArgumentException("Supply weights that have only precisions.", nameof(precision));
        }

        if (precision.Count != frequency.Count)
        {
            throw new ArgumentException("Supply one precision per frequency.", nameof(precision));
        }

        return new ObservationWeights(frequency.Count, frequency._frequencies, precision._precisions,
            [.. frequency.Missing, .. precision.Missing]);
    }

    private static ObservationWeights FromCounts(Counts counts, string parameter)
    {
        var missing = FindMissing(counts.Name, counts.Missing);
        if (missing.IsEmpty && !counts.Values.AsSpan().ContainsAnyExcept(0))
        {
            throw new ArgumentException($"Every '{MessageText.Describe(counts.Name)}' is zero.", parameter);
        }

        return new ObservationWeights(counts.Values.Length, counts.Values, [], missing);
    }

    private static ObservationWeights FromPrecisions(string name, double[] values, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        for (var i = 0; i < values.Length; i++)
        {
            // The copy has already refused infinite values. NaN is a missing value.
            if (values[i] <= 0)
            {
                throw new ArgumentException(
                    $"Expected a positive finite precision for '{MessageText.Describe(name)}' at row {i}.", parameter);
            }
        }

        return new ObservationWeights(values.Length, [], values, FindMissing(name, Array.ConvertAll(values, double.IsNaN)));
    }

    private static ImmutableArray<MissingObservation> FindMissing(string name, bool[] missing) =>
        [.. Enumerable.Range(0, missing.Length).Where(i => missing[i]).Select(i => new MissingObservation(name, i))];
}

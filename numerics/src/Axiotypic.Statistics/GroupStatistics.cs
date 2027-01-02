// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

/// <summary>Builds numeric summaries for <see cref="FrameGroups.Summarize"/>.</summary>
/// <remarks>Each result is a <see cref="double"/>. Missing values propagate unless omitted.
/// An all-missing group gives NaN. Categorical columns are rejected, even when their codes are numbers.</remarks>
public static class GroupStatistics
{
    // NaValue<decimal> does not implement INumberBase, so no column can match both overloads of a statistic.
#pragma warning disable RS0026
    /// <summary>Computes sample variance with divisor <c>n - 1</c>. Fewer than two values give NaN.</summary>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary Variance<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, INumberBase<T> =>
        FrameColumnExtensions.NumericSummary(column, "_variance", missing, SampleVarianceOf<T>);

    /// <summary>Computes the sample variance of decimals. Fewer than two values give NaN.</summary>
    public static GroupSummary Variance(this ColumnRef<NaValue<decimal>> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        FrameColumnExtensions.NumericSummary(column, "_variance", missing, SampleVarianceOf<decimal>);

    /// <summary>Computes sample standard deviation. Fewer than two values give NaN.</summary>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary StandardDeviation<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, INumberBase<T> =>
        FrameColumnExtensions.NumericSummary(column, "_standard_deviation", missing, SampleDeviationOf<T>);

    /// <summary>Computes the sample standard deviation of decimals. Fewer than two values give NaN.</summary>
    public static GroupSummary StandardDeviation(this ColumnRef<NaValue<decimal>> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        FrameColumnExtensions.NumericSummary(column, "_standard_deviation", missing, SampleDeviationOf<decimal>);

    /// <summary>Returns the middle value, or the mean of the two middle values for an even group size.</summary>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary Median<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, INumber<T> =>
        FrameColumnExtensions.NumericSummary(column, "_median", missing, static values => Stats.Median<T, double>(values));

    /// <summary>Returns the middle decimal or the mean of the two middle decimals as a double.</summary>
    public static GroupSummary Median(this ColumnRef<NaValue<decimal>> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        FrameColumnExtensions.NumericSummary(column, "_median", missing, static values => Stats.Median<decimal, double>(values));

    /// <summary>Computes a quantile at a probability from zero to one. The default interpolates linearly.</summary>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside the interval,
    /// or the method or missing value rule is unknown.</exception>
    public static GroupSummary Quantile<T>(this ColumnRef<T> column, double probability,
        QuantileMethod method = QuantileMethod.Linear, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, INumberBase<T> =>
        FrameColumnExtensions.NumericSummary(column, "_quantile", missing, QuantileOf<T>(probability, method));

    /// <summary>Computes a quantile of decimals at a probability from zero to one, with linear interpolation by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside the interval,
    /// or the method or missing value rule is unknown.</exception>
    public static GroupSummary Quantile(this ColumnRef<NaValue<decimal>> column, double probability,
        QuantileMethod method = QuantileMethod.Linear, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        FrameColumnExtensions.NumericSummary(column, "_quantile", missing, QuantileOf<decimal>(probability, method));
#pragma warning restore RS0026

    private static double SampleVarianceOf<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        values.Length < 2 ? double.NaN : Stats.Variance<T, double>(values);

    private static double SampleDeviationOf<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        values.Length < 2 ? double.NaN : Stats.StandardDeviation<T, double>(values);

    private static Func<ReadOnlySpan<T>, double> QuantileOf<T>(double probability, QuantileMethod method)
        where T : struct, INumberBase<T>
    {
        // Validate even when there are no groups or every result is missing.
        Stats.ValidateProbability(probability, nameof(probability));
        Stats.ValidateQuantileMethod(method);
        return values => Stats.Quantile<T, double>(values, probability, method);
    }
}

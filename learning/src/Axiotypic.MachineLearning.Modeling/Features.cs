// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Builds a plan for turning named data frame columns into a numeric design matrix.</summary>
/// <example>
/// Learn the fill value and site names from three visits. On the new visit the missing duration becomes
/// the training mean, which centers to zero. Site C gets the indicator reserved for unseen sites.
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.MachineLearning.Modeling;
/// using Axiotypic.Statistics;
///
/// ReadOnlyDataFrame train =
/// [
///     ReadOnlySeries.Create([0d, 2, double.NaN], "hours"),
///     ReadOnlySeries.Create(["A", " B ", "A"], "site")
/// ];
/// var plan = Features.Combine(
///     Col.Named&lt;double&gt;("hours").ImputeMean().Standardize(),
///     Col.Named&lt;string&gt;("site").Trim().Treatment(reference: "A", unknownLevel: "Other"));
///
/// ReadOnlyDataFrame visit =
/// [
///     ReadOnlySeries.Create(["C"], "site"),
///     ReadOnlySeries.Create([double.NaN], "hours")
/// ];
/// var matrix = plan.Fit(train).Transform(visit);
/// // The row is [0, 0, 1] in the order hours, site[B], site[Other].
/// </code>
/// </example>
public static class Features
{
    /// <summary>Replaces each missing value (NaN) with the mean of the observed training values.</summary>
    /// <param name="column">A named double predictor containing measurements.</param>
    /// <returns>A branch that produces one numeric column. Call one of the scaling methods, such as
    /// <see cref="NumericFeature.Standardize"/>, to center and scale it after filling.</returns>
    /// <remarks>
    /// This rule is called mean imputation. At fit time, sum the recorded values and divide by
    /// their count, leaving out NaN. At least one value must be present. New rows reuse this mean
    /// even if every new value is missing. Both steps reject infinities and categorical codes.
    /// Filling a gap this way makes it indistinguishable from a recorded value equal to the mean.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
    public static NumericFeature ImputeMean(this ColumnRef<double> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column, fillsWithMedian: false);
    }

    /// <summary>Replaces each missing value (NaN) with the median of the observed training values.</summary>
    /// <param name="column">A named double predictor containing measurements.</param>
    /// <returns>A branch that produces one numeric column. Call one of the scaling methods, such as
    /// <see cref="NumericFeature.ScaleByInterquartileRange"/>, to center and scale it after filling.</returns>
    /// <remarks>
    /// The median is the middle recorded value in sorted order, or the mean of the middle two when their count is
    /// even. Fitting leaves out NaN. For 1, 3, 5, 7 and 9 it is 5. Replacing 9 with 900 leaves the median at 5 but raises
    /// the mean from 5 to 183.2.
    /// <para>
    /// The median suits a column where a few values are far larger than the rest and the missing values are
    /// probably ordinary ones. If each value is equally likely to be missing, the mean can predict
    /// better, because some of the gaps then stand for the large values.
    /// </para>
    /// <para>
    /// The same checks apply as for <see cref="ImputeMean"/>. At least one training value must be present, new rows reuse
    /// the fitted median, and both steps reject infinities and categorical codes.
    /// </para>
    /// </remarks>
    /// <example>
    /// One visit lasted 90 hours. The median and quartiles describe the other visits, and the new
    /// 90-hour visit keeps its distance from them.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame train = [ReadOnlySeries.Create([1d, 3, 5, 7, 90], "hours")];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMedian().ScaleByInterquartileRange());
    /// var encoder = plan.Fit(train); // The median is 5 and the quartiles are 3 and 7.
    ///
    /// ReadOnlyDataFrame visits = [ReadOnlySeries.Create([double.NaN, 9d, 90], "hours")];
    /// var matrix = encoder.Transform(visits);
    /// // The column is 0, 1 and 21.25.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
    public static NumericFeature ImputeMedian(this ColumnRef<double> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column, fillsWithMedian: true);
    }

    /// <summary>Encodes trimmed text with one indicator for each level except the reference.</summary>
    /// <param name="column">A string column after trimming, for example <c>Col.Named&lt;string&gt;("site").Trim()</c>.</param>
    /// <param name="reference">The known level whose rows have zero in every indicator.</param>
    /// <param name="levels">Optional keys in the desired order, including the reference. They must match
    /// any declared categories and preserve their order for an ordered category.</param>
    /// <param name="unknownLevel">A distinct key to reserve a final indicator for unseen text in new rows,
    /// or null to reject unseen text.</param>
    /// <returns>A branch with one column per level in order, skipping the reference. Each entry is one
    /// if the row belongs to that level and zero otherwise.</returns>
    /// <remarks>
    /// Each distinct category is a level. For levels A, B and C with reference B, the columns
    /// indicate A and C. Rows for A, B and C become <c>[1, 0]</c>, <c>[0, 0]</c> and <c>[0, 1]</c>.
    /// With an intercept, this lets each slope describe a difference from B.
    /// <para>
    /// The branch copies the supplied levels and trims spaces and other surrounding whitespace
    /// from keys and data. Without explicit levels, fitting uses declared categories, including unused
    /// ones, or the order of first appearance in plain text. Supply levels to fix the column layout
    /// across training sets. Keys must be distinct after trimming under the column's comparison rules.
    /// </para>
    /// <para>
    /// The reference and every training value must belong to the known levels. The reserved
    /// key must be new. It counts toward the minimum of two levels and lets new rows contain
    /// unseen text. A null string still fails. Fitting checks these rules against the training column.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="reference"/> is null.</exception>
    /// <exception cref="ArgumentException">The expression is not a string trim or an entry in <paramref name="levels"/> is null.</exception>
    public static Feature Treatment(this ColumnExpression column, string reference, string[]? levels = null,
        string? unknownLevel = null)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(reference);
        var source = column.TrimmedText
            ?? throw new ArgumentException("Call Trim on a string column before Treatment.", nameof(column));
        return new TreatmentFeature(source, reference.Trim(), levels, unknownLevel?.Trim());
    }

    /// <summary>Combines predictors in the order their columns should appear in the design matrix.</summary>
    /// <param name="features">One or more branches, each for a different column name.</param>
    /// <returns>A reusable plan that copies the list of branches. Call <see cref="FeaturePlan.Fit"/> on training rows.</returns>
    /// <exception cref="ArgumentNullException">The array or a branch is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The array is empty.</exception>
    /// <exception cref="ArgumentException">A predictor name occurs more than once.</exception>
    public static FeaturePlan Combine(params Feature[] features)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentOutOfRangeException.ThrowIfZero(features.Length, nameof(features));
        foreach (var feature in features)
        {
            ArgumentNullException.ThrowIfNull(feature, nameof(features));
        }

        return new(features);
    }
}

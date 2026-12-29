// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Builds a plan for turning named data frame columns into a numeric design matrix.</summary>
/// <example>
/// Learn the fill value and site names from three visits. On the new visit the missing duration becomes
/// the training mean, which centers to zero. Site C gets the indicator reserved for unseen sites.
/// <code>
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
    /// <returns>A branch that produces one numeric column. Call <see cref="NumericFeature.Standardize"/>
    /// to center and scale it after filling.</returns>
    /// <remarks>Fitting needs at least one finite value. New rows reuse the training mean even if every
    /// new value is missing. Both steps reject infinities and categorical codes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
    public static NumericFeature ImputeMean(this ColumnRef<double> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column, standardize: false);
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
    /// The branch copies and trims the supplied keys. Without explicit levels, fitting uses declared categories
    /// or, for plain text, the order of first appearance in training. All training values and the reference
    /// must be known before adding the reserved key. The resulting set needs at least two distinct levels.
    /// Null text always fails, even with a reserved key.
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
        ArgumentOutOfRangeException.ThrowIfZero(features.Length);
        foreach (var feature in features)
        {
            ArgumentNullException.ThrowIfNull(feature, nameof(features));
        }

        return new(features);
    }
}

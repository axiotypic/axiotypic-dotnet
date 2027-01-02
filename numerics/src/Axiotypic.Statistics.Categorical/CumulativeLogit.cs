// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Models the log odds of being at or below each cut in the declared class order.</summary>
public static class CumulativeLogit
{
    /// <summary>Fits a joint ordered likelihood. Thresholds replace the design intercept.</summary>
    /// <remarks>The probability of a class at or below cut k is Logistic(threshold k - predictor), where the predictor
    /// is the sum of the slopes times the design columns. A positive slope therefore favors higher classes. Slopes are
    /// shared unless selected in <paramref name="constraints"/>. Only strictly ordered interior solutions give estimates. A maximum
    /// on a crossing boundary gives no fit.</remarks>
    /// <returns>A fit or a structured failure. An empty category gives <see cref="Separated"/>, even if the cuts
    /// around it would meet at a finite value. So does a direction that keeps the cuts in order and increases the likelihood
    /// without end. Any other maximum on a crossing boundary gives <see cref="NotConverged"/>. The search for a direction is
    /// the same as in <see cref="MultinomialLogit.Fit"/>.</returns>
    /// <exception cref="ArgumentException">The domain uses a different schema or the dense workspace exceeds 256 MiB.</exception>
    public static FitResult<CategoryFit> Fit(CategoricalResponseSpec spec, OrdinalConstraints? constraints = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        constraints ??= OrdinalConstraints.Proportional;
        if (constraints.Domain is { } domain && domain.Schema != spec.Design.Schema)
            throw new ArgumentException("Use the training schema for the prediction domain.", nameof(constraints));
        return CategorySolver.Fit(CategoryDesign.Ordered(spec, constraints), cancellationToken);
    }

    /// <summary>Fits separate binary summaries for each prefix versus the remaining classes, in class order.</summary>
    /// <remarks>These fits can cross. They have no joint likelihood or joint covariance. In each one, a positive
    /// slope raises the odds of a class at or below its cut. In <see cref="Fit"/>, a positive shared slope favors higher
    /// classes.</remarks>
    public static FitResult<BinomialFit>[] Separate(CategoricalResponseSpec spec, CancellationToken cancellationToken = default) =>
        BinaryComparison.Partitions(spec, cumulative: true, cancellationToken);
}

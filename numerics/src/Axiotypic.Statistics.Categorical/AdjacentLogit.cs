// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Compares each class with the next one in the declared order.</summary>
public static class AdjacentLogit
{
    /// <summary>Fits one intercept per adjacent pair and common slopes by joint maximum likelihood.</summary>
    /// <remarks>The design intercept, if present, is replaced by the pair intercepts.</remarks>
    /// <returns>A fit or a structured failure. The search for a separating direction is the same as in
    /// <see cref="MultinomialLogit.Fit"/>.</returns>
    /// <exception cref="ArgumentException">The dense workspace exceeds 256 MiB.</exception>
    public static FitResult<CategoryFit> Fit(CategoricalResponseSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        return CategorySolver.Fit(CategoryDesign.Ordered(spec, null), cancellationToken);
    }

    /// <summary>Estimates log(P[class] / P[class + 1]) from an existing joint fit, without refitting it.</summary>
    /// <exception cref="ArgumentException">The pair or prediction rows are invalid.</exception>
    public static TableEstimate Contrast(CategoryFit fit, DesignMatrix rows, int category)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, fit.Spec.Classes.LevelCount - 1);
        return fit.LogOdds(rows, category, category + 1);
    }
}

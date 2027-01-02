// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits one multinomial likelihood with a reference class and fixed profile totals.</summary>
public static class MultinomialLogit
{
    /// <summary>Fits log odds against a class whose coefficients are fixed at zero.</summary>
    /// <param name="spec">Counts and design in profile order. Empty rows supply no information.</param>
    /// <param name="referenceClass">Zero-based position in the class axis.</param>
    /// <param name="classColumns">Optional design column indices for each class, copied in the given order.
    /// Supply an empty array for the reference. By default each other class uses every column.</param>
    /// <param name="cancellationToken">Cancels between iterations and profiles.</param>
    /// <returns>The joint fit, or a missing data, rank, separation or convergence failure. An absent class gives
    /// <see cref="Separated"/> when its intercept can vary freely relative to all observed classes.
    /// </returns>
    /// <remarks>
    /// <para>
    /// If the steps stop without a maximum or a separating direction, an exact search looks for such a direction. It uses
    /// the design values exactly as stored. For example, 0.1 + 0.2 and 0.3 are different doubles, so they do not tie.
    /// </para>
    /// <para>
    /// The result is <see cref="NotConverged"/> if the search finds that a maximum exists, or reaches its limit on work
    /// or memory. Large problems can reach it, mainly those with many coefficients on continuous predictors.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">A class or column selection is invalid or the dense workspace exceeds 256 MiB.</exception>
    public static FitResult<CategoryFit> Fit(CategoricalResponseSpec spec, int referenceClass = 0,
        IReadOnlyList<int[]>? classColumns = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        var model = CategoryDesign.Nominal(spec, referenceClass, classColumns);
        return CategorySolver.Fit(model, cancellationToken);
    }
}

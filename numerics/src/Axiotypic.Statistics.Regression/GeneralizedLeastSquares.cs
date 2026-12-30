// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits Gaussian linear models with correlated observation errors.</summary>
/// <remarks>
/// For covariance proportional to LLᵀ, solve with the lower Cholesky factor L for both the adjusted response and
/// every design column, including the intercept. This gives ordinary least squares in the transformed coordinates.
/// See <see href="https://doi.org/10.1017/S0370164600014346">Aitken (1936)</see>.
/// </remarks>
public static class GeneralizedLeastSquares
{
    /// <summary>Fits a full-rank linear model with a supplied observation covariance.</summary>
    /// <param name="spec">A Gaussian model with fixed coefficients and an optional offset.</param>
    /// <param name="rowIds">The identifiers of the response and design rows in order. They must match the covariance.</param>
    /// <param name="covariance">The covariance of the errors, possibly up to a common scale.</param>
    /// <param name="scale">Whether to use the covariance as given or estimate its multiplier.</param>
    /// <returns>The fit, <see cref="MissingData"/> for incomplete rows, <see cref="RankDeficient"/> for dependent columns
    /// or <see cref="NotConverged"/> if the solver cannot resolve the fit.</returns>
    /// <exception cref="ArgumentException">The model is not Gaussian with fixed effects or the row identities differ.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is undefined.</exception>
    /// <exception cref="OverflowException">A transformed value or result exceeds the range of a double.</exception>
    public static FitResult<GlsFit> Fit(RegressionSpec spec, ReadOnlySpan<int> rowIds, ObservationCovariance covariance,
        CovarianceScale scale)
    {
        GeneralizedLinearModel.RequireFixedEffects(spec);
        ArgumentNullException.ThrowIfNull(covariance);
        if (!Enum.IsDefined(scale))
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (spec.Response is not GaussianResponse response)
            throw new ArgumentException("Expected a Gaussian response.", nameof(spec));

        var n = spec.Design.RowCount;
        var p = spec.Design.ColumnCount;
        covariance.CheckRows(rowIds, n);
        if (spec.Missing.Count != 0)
            return new MissingData(spec.Missing);
        if (p > n)
            return new RankDeficient();
        if (DesignRank.Find(spec.Design).AliasedColumns is [var column, ..])
            return new RankDeficient { AliasedColumn = column };

        var adjusted = new double[n];
        var remainder = new double[n];
        for (var i = 0; i < n; i++)
            (adjusted[i], remainder[i]) = GeneralizedLinearModel.SubtractOffset(response.Values[i], spec.OffsetAt(i));
        if (!TensorPrimitives.IsFiniteAll<double>(adjusted))
            throw new OverflowException("An adjusted response overflowed.");

        // A common offset can dwarf the differences between rows. Remove a multiple of the intercept
        // before whitening so that rounding in the triangular solve cannot turn it into a slope.
        var center = default(DoublePair);
        if (spec.Design.Schema.Terms[0].Kind == TermKind.Intercept)
        {
            var minimum = TensorPrimitives.Min<double>(adjusted);
            var maximum = TensorPrimitives.Max<double>(adjusted);
            center = new DoublePair(Math.Clamp(0.0, minimum, maximum));
            for (var i = 0; i < n; i++)
                (adjusted[i], remainder[i]) = new DoublePair(adjusted[i], remainder[i]) - center;
        }

        var values = new double[checked(n * p)];
        covariance.Factor.SolveLowerMany(spec.Design.AsTensorSpan(), new TensorSpan<double>(values, [n, p]));
        covariance.Factor.SolveLower(adjusted, adjusted);
        if (remainder.AsSpan().ContainsAnyExcept(0.0))
            covariance.Factor.SolveLower(remainder, remainder);
        var whitened = new DoublePair[n];
        for (var i = 0; i < n; i++)
        {
            whitened[i] = new DoublePair(adjusted[i]) + new DoublePair(remainder[i]);
            adjusted[i] = whitened[i].High;
        }

        if (!TensorPrimitives.IsFiniteAll<double>(values) || !TensorPrimitives.IsFiniteAll<double>(adjusted))
            throw new OverflowException("A transformed row overflowed.");

        // The transformed intercept is a numerical column like every other one.
        var design = new DesignMatrix(spec.Design.Schema, n, values, []);
        var transformed = new RegressionSpec(design, new GaussianResponse(response.Name, adjusted, nameof(spec)), Link.Identity);
        var units = new double[n];
        Array.Fill(units, 1);
        var weights = new RowWeights(units, [], true);
        return CountSolver.FitGaussian(transformed, whitened, weights, CountFitOptions.DefaultIterations, default)
            .Then<GlsFit>(solution => new GlsFit(spec, covariance, scale, solution, center));
    }
}

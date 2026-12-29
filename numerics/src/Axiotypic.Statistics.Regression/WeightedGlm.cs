// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The numbers of a fit with weights, on the scale of the response.</summary>
/// <param name="Coefficients">The estimates in schema order.</param>
/// <param name="Covariance">The covariance of the estimates, or an empty array without a dispersion.</param>
/// <param name="Means">The fitted mean of each design row.</param>
/// <param name="Residuals">The response minus the fitted mean of each design row.</param>
internal sealed record WeightedSolution(double[] Coefficients, double[] Covariance, double[] Means, double[] Residuals)
{
    internal required long Observations { get; init; }
    internal required int Iterations { get; init; }
    internal required double Deviance { get; init; }
    internal required double? Dispersion { get; init; }
    internal required double? LogLikelihood { get; init; }
}

/// <summary>Prepares the rows of a model with weights for <see cref="CountSolver"/>, and converts the solution back.</summary>
internal static class WeightedGlm
{
    // The rows that the solver sees. Their weights are the products of frequency and precision divided by 4^Exponent.
    // The root of that power is a power of two, so it leaves every digit of the solution as it was.
    private sealed record Active(RegressionSpec Spec, int[] Rows, double[] Weights, int Exponent, long Observations);

    // A Gaussian response in units of 2^Unit, less any offset and then less Center.
    private sealed record Standard(double[] Values, double Center, int CenterUnit, int Unit);

    internal static FitResult<WeightedSolution> Fit(GlmSpec spec, ObservationWeights weights, CountFitOptions options,
        FitCancellation cancellation)
    {
        var active = SelectActive(spec, weights);
        cancellation.Check();
        return spec.Response is GaussianResponse response
            ? FitGaussian(spec, weights, response, active, options, cancellation)
            : CountSolver.Fit(active.Spec, options.MaxIterations, options.Tolerance, new FitRecord(active.Spec, options),
                cancellation, active.Weights).Then<WeightedSolution>(solution => FromCounts(spec, weights, active, solution));
    }

    private static Active SelectActive(GlmSpec spec, ObservationWeights weights)
    {
        var frequencies = weights.Frequencies;
        var precisions = weights.Precisions;
        var rows = new List<int>(spec.Design.RowCount);
        for (var i = 0; i < weights.Count; i++)
        {
            if (frequencies.IsEmpty || frequencies[i] != 0)
            {
                rows.Add(i);
            }
        }

        // Only the ratios of the precisions matter to the coefficients. Bring the largest into [1, 4), so that the solver
        // does not depend on their unit. Frequencies stay as they are, like repeated rows.
        var exponent = 0;
        if (!precisions.IsEmpty)
        {
            var largest = 0.0;
            foreach (var i in rows)
            {
                largest = Math.Max(largest, precisions[i]);
            }

            exponent = (int)Math.Floor(Math.ILogB(largest) / 2.0);
        }

        var products = new double[rows.Count];
        var observations = 0L;
        for (var k = 0; k < products.Length; k++)
        {
            var frequency = frequencies.IsEmpty ? 1 : frequencies[rows[k]];
            observations += frequency;
            products[k] = precisions.IsEmpty ? frequency : frequency * Math.ScaleB(precisions[rows[k]], -2 * exponent);
        }

        var selected = rows.ToArray();
        var regression = selected.Length == weights.Count ? spec.Regression : spec.Regression.SelectRows(selected);
        return new Active(regression, selected, products, exponent, observations);
    }

    private static FitResult<WeightedSolution> FromCounts(GlmSpec spec, ObservationWeights weights, Active active,
        CountSolution solution)
    {
        var means = spec.Regression.PredictMean(spec.Design.Schema.BindCoefficients(solution.Coefficients));
        var residuals = new double[means.Length];
        for (var i = 0; i < means.Length; i++)
        {
            residuals[i] = spec.Response is BinomialResponse binomial
                ? (double)binomial.Successes[i] / binomial.Trials[i] - means[i]
                : ((PoissonResponse)spec.Response).Counts[i] - means[i];
        }

        return new WeightedSolution(solution.Coefficients, GetCovariance(solution, 1, -active.Exponent), means, residuals)
        {
            Observations = active.Observations,
            Iterations = solution.Iterations,
            Deviance = Math.ScaleB(solution.Deviance, 2 * active.Exponent),
            Dispersion = 1,
            LogLikelihood = weights.Precisions.IsEmpty ? solution.LogLikelihood : null,
        };
    }

    private static FitResult<WeightedSolution> FitGaussian(GlmSpec spec, ObservationWeights weights, GaussianResponse response,
        Active active, CountFitOptions options, FitCancellation cancellation)
    {
        var design = active.Spec.Design;
        if (design.ColumnCount > design.RowCount)
        {
            return new RankDeficient();
        }

        // Positive weights do not change which columns are combinations of others. So use the rule for models without weights.
        if (DesignRank.Find(design).AliasedColumns is [var column, ..])
        {
            return new RankDeficient { AliasedColumn = column };
        }

        cancellation.Check();
        var standard = Standardize(spec, response, active);
        var scaled = active.Spec.WithResponse(new GaussianResponse(response.Name, standard.Values, nameof(spec)), offset: null);
        return CountSolver.Fit(scaled, options.MaxIterations, options.Tolerance, null, cancellation, active.Weights)
            .Then<WeightedSolution>(solution => FromGaussian(spec, weights, active, standard, solution));
    }

    // The solver stops at an absolute change in the linear predictor, and rounds each residual relative to the response. So
    // bring the response close to one. If there is an intercept, first remove the mean, which can hide small differences.
    private static Standard Standardize(GlmSpec spec, GaussianResponse response, Active active)
    {
        var values = new double[active.Rows.Length];
        var removed = new double[values.Length];
        for (var k = 0; k < values.Length; k++)
        {
            var row = active.Rows[k];
            (values[k], removed[k]) =
                GeneralizedLinearModel.SubtractOffset(response.Values[row], spec.Regression.OffsetAt(row));
            if (!double.IsFinite(values[k]))
            {
                throw new OverflowException($"The adjusted response overflowed at row {row}.");
            }
        }

        var first = Normalize(values, removed);
        var center = 0.0;
        if (spec.Design.Schema.Terms[0].Kind == TermKind.Intercept)
        {
            var total = 0.0;
            for (var k = 0; k < values.Length; k++)
            {
                center += active.Weights[k] * values[k];
                total += active.Weights[k];
            }

            center /= total;
        }

        for (var k = 0; k < values.Length; k++)
        {
            var (difference, lost) = GeneralizedLinearModel.SubtractOffset(values[k], center);
            values[k] = difference + (lost + removed[k]);
        }

        return new Standard(values, center, first, first + Normalize(values, []));
    }

    // Divides by the power of two that brings the largest magnitude into [1, 2), and returns its exponent.
    private static int Normalize(double[] values, double[] removed)
    {
        var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(values));
        if (largest == 0)
        {
            return 0;
        }

        var exponent = Math.ILogB(largest);
        Scale(values, -exponent);
        Scale(removed, -exponent);
        return exponent;
    }

    private static void Scale(double[] values, int exponent)
    {
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Math.ScaleB(values[i], exponent);
        }
    }

    private static FitResult<WeightedSolution> FromGaussian(GlmSpec spec, ObservationWeights weights, Active active,
        Standard standard, CountSolution solution)
    {
        var coefficients = Array.ConvertAll(solution.Coefficients, value => Math.ScaleB(value, standard.Unit));
        if (standard.Center != 0)
        {
            coefficients[0] = Restore(solution.Coefficients[0]);
        }

        if (!TensorPrimitives.IsFiniteAll<double>(coefficients))
        {
            throw new OverflowException("A coefficient overflowed.");
        }

        // The solver knows the means of its own rows more exactly than their rounded coefficients do.
        var response = (GaussianResponse)spec.Response;
        var means = spec.Regression.PredictMean(spec.Design.Schema.BindCoefficients(coefficients));
        var residuals = new double[means.Length];
        PinnedPrimitives.Subtract(response.Values, means, residuals);
        var logPrecision = 0.0;
        for (var k = 0; k < active.Rows.Length; k++)
        {
            var row = active.Rows[k];
            means[row] = Restore(solution.Predictors[k]) + spec.Regression.OffsetAt(row);
            residuals[row] = Math.ScaleB(standard.Values[k] - solution.Predictors[k], standard.Unit);
            if (!weights.Precisions.IsEmpty)
            {
                var frequency = weights.Frequencies.IsEmpty ? 1 : weights.Frequencies[row];
                logPrecision += frequency * Math.Log(weights.Precisions[row]);
            }
        }

        // The deviance is in units of the response squared and of the weights.
        var n = active.Observations;
        var df = n - coefficients.Length;
        var exponent = 2 * (standard.Unit + active.Exponent);
        var logVariance = Math.Log(solution.Deviance / n) + exponent * Math.Log(2);
        var isEstimated = df > 0;
        return new WeightedSolution(coefficients,
            isEstimated ? GetCovariance(solution, Math.Sqrt(solution.Deviance / df), standard.Unit) : [], means, residuals)
        {
            Observations = n,
            Iterations = solution.Iterations,
            Deviance = Math.ScaleB(solution.Deviance, exponent),
            Dispersion = isEstimated ? Math.ScaleB(solution.Deviance / df, exponent) : null,
            LogLikelihood = (logPrecision - n * (Math.Log(2 * Math.PI) + 1 + logVariance)) / 2,
        };

        double Restore(double value) =>
            Math.ScaleB(standard.Center + Math.ScaleB(value, standard.Unit - standard.CenterUnit), standard.CenterUnit);
    }

    // Scales the factor rather than the covariance, whose entries can leave the range of a double before the scaling.
    private static double[] GetCovariance(CountSolution solution, double scale, int exponent)
    {
        var factor = Array.ConvertAll(solution.Factor, value => Math.ScaleB(value * scale, exponent));
        return CoefficientFactor.GetCovariance(factor, solution.Coefficients.Length);
    }
}

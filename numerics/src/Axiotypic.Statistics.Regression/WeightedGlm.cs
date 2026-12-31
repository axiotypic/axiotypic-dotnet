// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The numbers of a fit with weights, on the scale of the response.</summary>
/// <param name="Coefficients">The estimates in schema order.</param>
/// <param name="UnitFactor">A square matrix B, for which B Bᵀ is the covariance for a dispersion of one.</param>
/// <param name="Covariance">The covariance of the estimates, or an empty array without a dispersion.</param>
/// <param name="Means">The fitted mean of each design row.</param>
/// <param name="Residuals">The response minus the fitted mean of each design row.</param>
internal sealed record WeightedSolution(double[] Coefficients, double[] UnitFactor, double[] Covariance, double[] Means,
    double[] Residuals)
{
    internal required long Observations { get; init; }
    internal required int Iterations { get; init; }
    internal required double Deviance { get; init; }
    internal required double PearsonStatistic { get; init; }
    internal required double? Dispersion { get; init; }
    internal required double? LogLikelihood { get; init; }
}

/// <summary>Prepares the rows for <see cref="CountSolver"/> and converts the solution back.</summary>
/// <remarks>It fits a model with weights, or with another link or variance law than the ordinary ones.</remarks>
internal static class WeightedGlm
{
    // Leave room for the sum of the weighted responses at the top of the range and for small residuals at the bottom.
    private const int LargestExponent = 900;

    // The rows that the solver sees. Their weights are the products of frequency and precision divided by 4^Exponent.
    // The root of that power is a power of two, so it leaves every digit of the solution as it was.
    private sealed record Active(RegressionSpec Spec, int[] Rows, RowWeights Weights, int Exponent, long Observations);

    // A Gaussian response in units of 2^Unit, less any offset and then less Center.
    private sealed record Standard(DoublePair[] Values, DoublePair Center, int Unit);

    internal static FitResult<WeightedSolution> Fit(GlmSpec spec, CountFitOptions? options, FitCancellation cancellation)
    {
        var weights = spec.Weights ?? RepeatOnce(spec.Design.RowCount);
        var active = SelectActive(spec, weights);
        cancellation.Check();
        if (spec.Kind != GlmKind.Ordinary)
        {
            var rows = new GlmRows(spec, active.Spec.Response);
            return CountSolver.FitGeneral(active.Spec, rows, options ?? new() { MaxIterations = CountSolver.GeneralIterations },
                cancellation, active.Weights).Then<WeightedSolution>(solution => FromGeneral(spec, weights, active, solution));
        }

        options ??= new();
        return spec.Response is GaussianResponse response
            ? FitGaussian(spec, weights, response, active, options, cancellation)
            : CountSolver.Fit(active.Spec, options.MaxIterations, options.Tolerance, new FitRecord(active.Spec, options),
                cancellation, active.Weights).Then<WeightedSolution>(solution => FromCounts(spec, weights, active, solution));
    }

    private static ObservationWeights RepeatOnce(int count)
    {
        var frequencies = new int[count];
        Array.Fill(frequencies, 1);
        return ObservationWeights.Frequency(frequencies);
    }

    private static Active SelectActive(GlmSpec spec, ObservationWeights weights)
    {
        var frequencies = weights.Frequencies;
        var precisions = weights.Precisions;
        var rows = new List<int>(spec.Design.RowCount);
        for (var i = 0; i < weights.Count; i++)
        {
            if (!frequencies.IsEmpty && frequencies[i] == 0)
            {
                continue;
            }

            // Check this here, because the solver numbers only the rows that it sees.
            if (spec.Response is BinomialResponse binomial && binomial.Trials[i] == 0)
            {
                throw new ArgumentException($"Row {i} has no trials. Give it a frequency of zero, or leave it out.",
                    nameof(spec));
            }

            rows.Add(i);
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
        var repeats = new double[frequencies.IsEmpty ? 0 : rows.Count];
        var hasEqualPrecisions = true;
        var observations = 0L;
        for (var k = 0; k < products.Length; k++)
        {
            var frequency = frequencies.IsEmpty ? 1 : frequencies[rows[k]];
            observations += frequency;
            products[k] = precisions.IsEmpty ? frequency : frequency * Math.ScaleB(precisions[rows[k]], -2 * exponent);
            hasEqualPrecisions &= precisions.IsEmpty || precisions[rows[k]] == precisions[rows[0]];
            if (repeats.Length != 0)
            {
                repeats[k] = frequency;
            }
        }

        var selected = rows.ToArray();
        var regression = selected.Length == weights.Count ? spec.Regression : spec.Regression.SelectRows(selected);
        return new Active(regression, selected, new RowWeights(products, repeats, hasEqualPrecisions), exponent, observations);
    }

    private static FitResult<WeightedSolution> FromCounts(GlmSpec spec, ObservationWeights weights, Active active,
        CountSolution solution)
    {
        var means = PredictOmitted(spec, active, solution.Coefficients);
        for (var k = 0; k < active.Rows.Length; k++)
        {
            var row = active.Rows[k];
            means[row] = RegressionSpec.Mean(spec.Regression.Link, solution.Predictors[k] + spec.Regression.OffsetAt(row));
        }

        var residuals = new double[means.Length];
        for (var i = 0; i < means.Length; i++)
        {
            residuals[i] = spec.Response is BinomialResponse binomial
                ? (double)binomial.Successes[i] / binomial.Trials[i] - means[i]
                : ((PoissonResponse)spec.Response).Counts[i] - means[i];
        }

        var factor = Array.ConvertAll(solution.Factor, value => Math.ScaleB(value, -active.Exponent));
        return new WeightedSolution(solution.Coefficients, factor,
            CoefficientFactor.GetCovariance(factor, spec.Design.ColumnCount), means, residuals)
        {
            Observations = active.Observations,
            Iterations = solution.Iterations,
            Deviance = Math.ScaleB(solution.Deviance, 2 * active.Exponent),
            PearsonStatistic = GetPearsonStatistic(solution.Rows, active.Exponent),
            Dispersion = 1,
            LogLikelihood = weights.Precisions.IsEmpty ? solution.LogLikelihood : null,
        };
    }

    private static FitResult<WeightedSolution> FromGeneral(GlmSpec spec, ObservationWeights weights, Active active,
        CountSolution solution)
    {
        var means = PredictOmitted(spec, active, solution.Coefficients);
        for (var k = 0; k < active.Rows.Length; k++)
        {
            var row = active.Rows[k];
            means[row] = GlmRows.GetMean(spec, solution.Predictors[k] + spec.Regression.OffsetAt(row));
        }

        var residuals = GlmRows.GetValues(spec.Response);
        PinnedPrimitives.Subtract(residuals, means, residuals);
        var df = active.Observations - spec.Design.ColumnCount;
        var pearsonStatistic = GetPearsonStatistic(solution.Rows, active.Exponent);
        var estimate = df > 0 ? pearsonStatistic / df : double.NaN;
        var dispersion = spec.KnownDispersion ?? (double.IsFinite(estimate) ? estimate : null);
        var unitFactor = Array.ConvertAll(solution.Factor, value => Math.ScaleB(value, -active.Exponent));
        var factor = Array.ConvertAll(unitFactor, value => value * Math.Sqrt(dispersion ?? double.NaN));
        var deviance = Math.ScaleB(solution.Deviance, 2 * active.Exponent);
        return new WeightedSolution(solution.Coefficients, unitFactor,
            dispersion is null ? [] : CoefficientFactor.GetCovariance(factor, spec.Design.ColumnCount), means, residuals)
        {
            Observations = active.Observations,
            Iterations = solution.Iterations,
            Deviance = spec.Variance.HasUnitDeviance ? deviance : double.NaN,
            PearsonStatistic = pearsonStatistic,
            Dispersion = dispersion,
            LogLikelihood = spec.Kind switch
            {
                GlmKind.Quasi => null,
                GlmKind.Binomial => weights.Precisions.IsEmpty ? solution.LogLikelihood : null,
                _ => GammaLikelihood.Maximize(spec, weights, active.Rows, deviance),
            },
        };
    }

    private static double GetPearsonStatistic(CountRow[] rows, int exponent)
    {
        var squares = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var (score, root, _, _) in rows)
        {
            var pearson = score == 0 ? 0 : score / root;
            squares.Add(pearson * pearson);
        }

        return Math.ScaleB(squares.GetSum(), 2 * exponent);
    }

    // The mean of each row that has no observations, from the coefficients. The solver knows the means of the other rows more
    // exactly than the rounded coefficients do, so this leaves them at zero.
    private static double[] PredictOmitted(GlmSpec spec, Active active, double[] coefficients)
    {
        var means = new double[spec.Design.RowCount];
        var next = 0;
        for (var i = 0; i < means.Length; i++)
        {
            if (next < active.Rows.Length && active.Rows[next] == i)
            {
                next++;
            }
            else
            {
                means[i] = PredictOmitted(spec, i, coefficients);
            }
        }

        return means;
    }

    // The row has no part in the estimates, so a mean that is too large for a double must not stop the fit. It is infinite. The
    // mean is NaN if the link has none.
    private static double PredictOmitted(GlmSpec spec, int row, double[] coefficients)
    {
        var values = spec.Design.RowSpan(row);
        var offset = spec.Regression.OffsetAt(row);
        var predictor = NumericInput.Dot(values, coefficients) + offset;
        if (!double.IsFinite(predictor))
        {
            // Terms that overflow can cancel, so round only their sum.
            predictor = SpectralProduct.ExactDot([.. values, offset], [.. coefficients, 1]).Restore();
        }

        return spec.Kind == GlmKind.Ordinary ? RegressionSpec.Mean(spec.Regression.Link, predictor) : GlmRows.GetMean(spec, predictor);
    }

    private static FitResult<WeightedSolution> FitGaussian(GlmSpec spec, ObservationWeights weights, GaussianResponse response,
        Active active, CountFitOptions options, FitCancellation cancellation)
    {
        var design = active.Spec.Design;
        if (design.ColumnCount > design.RowCount)
        {
            return new RankDeficient();
        }

        // A precision does not change which columns are combinations of others. So use the rule for models without weights.
        var rank = DesignRank.FindWithRoots(design, DesignRank.DefaultTolerance, active.Weights.FrequencyRoots);
        if (rank.AliasedColumns is [var column, ..])
        {
            return new RankDeficient { AliasedColumn = column };
        }

        cancellation.Check();
        var hasIntercept = design.Schema.Terms[0].Kind == TermKind.Intercept;
        var standard = Standardize(spec, response, active, hasIntercept);
        var result = hasIntercept && design.ColumnCount == 1
            ? GetMeanSolution(active, standard)
            : CountSolver.FitGaussian(active.Spec, standard.Values, active.Weights, options.MaxIterations, cancellation);
        return result.Then<WeightedSolution>(solution => FromGaussian(spec, weights, active, standard, solution));
    }

    // With only an intercept, the center of the response is the solution.
    private static FitResult<LinearSolution> GetMeanSolution(Active active, Standard standard) => new LinearSolution(0)
    {
        Coefficients = new DoublePair[1],
        Predictors = new DoublePair[active.Rows.Length],
        Residuals = standard.Values,
        Factor = [1 / Math.Sqrt(GetTotal(active.Weights.Values))],
        ColumnExponents = [0],
    };

    // If there is an intercept, first remove the mean, which can hide small differences.
    private static Standard Standardize(GlmSpec spec, GaussianResponse response, Active active, bool hasIntercept)
    {
        var values = new DoublePair[active.Rows.Length];
        var largest = 0.0;
        for (var k = 0; k < values.Length; k++)
        {
            var row = active.Rows[k];
            var (difference, removed) =
                GeneralizedLinearModel.SubtractOffset(response.Values[row], spec.Regression.OffsetAt(row));
            if (!double.IsFinite(difference))
            {
                throw new OverflowException($"The adjusted response overflowed at row {row}.");
            }

            values[k] = new DoublePair(difference, removed);
            largest = Math.Max(largest, Math.Abs(difference));
        }

        // A slope can be of ordinary size even when the response and its predictor are both subnormal.
        var exponent = largest == 0 ? 0 : Math.ILogB(largest);
        var unit = exponent - Math.Clamp(exponent, -LargestExponent, LargestExponent);
        for (var k = 0; unit != 0 && k < values.Length; k++)
        {
            values[k] = values[k].Scale(-unit);
        }

        var center = hasIntercept ? GetMean(values, active.Weights.Values) : default;
        for (var k = 0; k < values.Length; k++)
        {
            values[k] -= center;
        }

        return new Standard(values, center, unit);
    }

    // The mean of large values of both signs can be smaller than their rounding. So round it once, and then add the mean of what
    // is left.
    private static DoublePair GetMean(DoublePair[] values, double[] weights)
    {
        var total = GetTotal(weights);
        var mean = default(DoublePair);
        for (var pass = 0; pass < 2; pass++)
        {
            var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            for (var k = 0; k < values.Length; k++)
            {
                var difference = values[k] - mean;
                var product = weights[k] * difference.High;
                sum.Add(product);
                sum.Add(Math.FusedMultiplyAdd(weights[k], difference.High, -product) + weights[k] * difference.Low);
            }

            mean += new DoublePair(sum.GetSum() / total);
        }

        return mean;
    }

    private static double GetTotal(double[] weights)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var weight in weights)
        {
            sum.Add(weight);
        }

        return sum.GetSum();
    }

    private static FitResult<WeightedSolution> FromGaussian(GlmSpec spec, ObservationWeights weights, Active active,
        Standard standard, LinearSolution solution)
    {
        var (_, center, unit) = standard;
        var fitted = new double[active.Rows.Length];
        for (var k = 0; k < fitted.Length; k++)
        {
            // A large offset can cancel the center or the predictor, so round only the sum.
            var row = active.Rows[k];
            var offset = spec.Regression.OffsetAt(row);
            var scaled = Math.ScaleB(offset, -unit);
            // A tiny adjusted response can result from subtracting two large, equal numbers.
            fitted[k] = double.IsFinite(scaled)
                ? Math.ScaleB((new DoublePair(scaled) + center + solution.Predictors[k]).High, unit)
                : offset + Math.ScaleB((center + solution.Predictors[k]).High, unit);
            if (!double.IsFinite(fitted[k]))
            {
                throw new OverflowException($"The fitted mean overflowed at row {row}.");
            }
        }

        var coefficients = new double[solution.Coefficients.Length];
        for (var j = 0; j < coefficients.Length; j++)
        {
            // Only an intercept has a center to add back. Its column scale is one.
            var coefficient = j == 0 ? center + solution.Coefficients[0] : solution.Coefficients[j];
            coefficients[j] = Math.ScaleB(coefficient.High, unit - solution.ColumnExponents[j]);
            if (!double.IsFinite(coefficients[j]))
            {
                throw new OverflowException("A coefficient overflowed.");
            }
        }

        var response = ((GaussianResponse)spec.Response).Values;
        var means = PredictOmitted(spec, active, coefficients);
        var residuals = new double[means.Length];
        PinnedPrimitives.Subtract(response, means, residuals);
        var logPrecision = 0.0;
        for (var k = 0; k < active.Rows.Length; k++)
        {
            var row = active.Rows[k];
            means[row] = fitted[k];
            residuals[row] = Math.ScaleB(solution.Residuals[k].High, unit);
            if (!weights.Precisions.IsEmpty)
            {
                var frequency = weights.Frequencies.IsEmpty ? 1 : weights.Frequencies[row];
                logPrecision += frequency * Math.Log(weights.Precisions[row]);
            }
        }

        // The deviance is in units of the response squared and of the weights.
        var n = active.Observations;
        var df = n - coefficients.Length;
        var squares = CountSolver.GetSumOfSquares(solution.Residuals, active.Weights.Roots);
        var exponent = squares.Exponent + 2 * (unit + active.Exponent);
        var logVariance = Math.Log(squares.Value / n) + exponent * Math.Log(2);
        var isEstimated = df > 0;
        return new WeightedSolution(coefficients, GetUnitFactor(), isEstimated ? GetCovariance() : [], means, residuals)
        {
            Observations = n,
            Iterations = solution.Iterations,
            Deviance = Math.ScaleB(squares.Value, exponent),
            PearsonStatistic = Math.ScaleB(squares.Value, exponent),
            Dispersion = isEstimated ? Math.ScaleB(squares.Value / df, exponent) : null,
            LogLikelihood = (logPrecision - n * (Math.Log(2 * Math.PI) + 1 + logVariance)) / 2,
        };

        double[] GetUnitFactor()
        {
            var p = coefficients.Length;
            return [.. solution.Factor.Select((value, k) => Math.ScaleB(value, -active.Exponent - solution.ColumnExponents[k / p]))];
        }

        // The common factor of the weights is in the deviance and in the factor, and cancels. Combine every other power of two
        // before the entries of the covariance are formed, because each part alone can leave the range of a double.
        double[] GetCovariance()
        {
            var p = coefficients.Length;
            var scale = Math.Sqrt(squares.Value / df);
            var factor = new double[solution.Factor.Length];
            for (var j = 0; j < p; j++)
            {
                for (var k = 0; k < p; k++)
                {
                    factor[j * p + k] = Math.ScaleB(solution.Factor[j * p + k] * scale,
                        squares.Exponent / 2 + unit - solution.ColumnExponents[j]);
                }
            }

            return CoefficientFactor.GetCovariance(factor, p);
        }
    }
}

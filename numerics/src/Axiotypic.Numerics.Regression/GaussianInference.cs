// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>An upper-tail F test, with the restriction and residual degrees of freedom.</summary>
public readonly record struct FTestResult(double Statistic, int NumeratorDegreesOfFreedom,
    int DenominatorDegreesOfFreedom, double PValue);

/// <summary>A fitted mean and pointwise bounds for a mean or a future observation.</summary>
public readonly record struct FittedInterval(double Mean, double Lower, double Upper);

public sealed partial class GaussianFit
{
    internal override double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor)
    {
        ApplyFactor(weights, factor);
        var estimate = State.Slopes?.Predictor is not { } model ? weights[0] * Coefficients[0]
            : model.HasIntercept ? model.Evaluate(weights[1..], weights[0]) : model.Evaluate(weights, 0);
        return double.IsFinite(estimate) ? estimate : throw new OverflowException("Contrast estimate overflowed.");
    }

    private void ApplyFactor(ReadOnlySpan<double> weights, Span<double> factor)
    {
        if (State.Slopes is { } slopes)
        {
            var model = slopes.Predictor;
            MultipleLinearRegressionResult.ApplyCovarianceFactor(weights, factor, slopes.Factor.Span, model.Origins,
                model.Exponents, Sigma, model.HasIntercept);
        }
        else
        {
            factor[0] = weights[0] * State.InterceptStandardError;
        }
    }

    private protected override void ReadScores(Span<double> rows, Span<double> scores, Span<double> sizes,
        Span<double> leverage)
    {
        if (IsExact)
        {
            throw new InvalidOperationException("Every residual is zero, so no method can estimate an error from them.");
        }

        var design = Specification.Design;
        var offset = Specification.Offset;
        var sigma = Sigma;
        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] = Standardize(Solution.Residuals[i]);
            sizes[i] = Math.Abs(scores[i]) + Math.Abs(Standardize(Solution.FittedValues[i])) +
                (offset is null ? 0 : Math.Abs(Standardize(offset.Values[i])));
            var row = rows.Slice(i * Rank, Rank);
            if (State.Slopes is { } slopes)
            {
                // With a residual standard deviation of one, the covariance factor gives the rows of Q.
                var model = slopes.Predictor;
                MultipleLinearRegressionResult.ApplyCovarianceFactor(design.RowSpan(i), row, slopes.Factor.Span,
                    model.Origins, model.Exponents, new Scaled(1, 0), model.HasIntercept);
            }
            else
            {
                row[0] = design[i, 0] / Math.Sqrt(ObservationCount);
            }

            leverage[i] = TensorPrimitives.Dot<double>(row, row);
        }

        double Standardize(double value) => new Scaled(value, 0).Ratio(sigma);
    }

    internal override void MeasureTerms(Contrast contrast, ReadOnlySpan<double> scales, Span<Scaled> sizes)
    {
        // Two restrictions need two columns, so there are slopes.
        var slopes = State.Slopes!;
        var model = slopes.Predictor;
        var p = Rank;

        // ApplyFactor moves the weights to the origins of the predictors, which makes the terms and their rounding small.
        // But the caller rounded each weight before that move, so the size of the terms before it counts too. The limit in
        // WaldStatistic allows p roundings for each contrast row. The weights need only one, so divide by p. The first half
        // of each array is for the terms after the move, and the second half is for the terms before it.
        var lengths = new Scaled[2 * p];
        for (var j = 0; j < p; j++)
        {
            var length = GetLength(slopes.Factor.Span.Slice(j * p, p), scales);
            lengths[j] = length;
            lengths[p + j] = new Scaled(length.Value / p, length.Exponent);
        }

        var weights = new Scaled[2 * p];
        for (var i = 0; i < sizes.Length; i++)
        {
            Scale(contrast.RowSpan(i), weights.AsSpan(0, p), model.HasIntercept);
            Scale(contrast.RowSpan(i), weights.AsSpan(p), false);
            sizes[i] = Scaled.SumOfMagnitudes(weights, lengths);
        }

        void Scale(ReadOnlySpan<double> row, Span<Scaled> scaled, bool move) =>
            MultipleLinearRegressionResult.ScaleWeights(row, scaled, model.Origins, model.Exponents, Sigma, move);
    }

    // The residual standard deviation, with its power of two kept apart until the predictor's scale is known.
    private Scaled Sigma =>
        new(State.ResidualNorm.Value / Math.Sqrt(DegreesOfFreedom), State.ResidualNorm.Exponent);

    // Repeats the solver's own formula for its covariance. ApplyFactor rounds each term before it adds them, so its
    // intercept can differ from the covariance when predictors nearly coincide.
    private protected override int CopyFactorRow(int index, Span<double> row)
    {
        if (State.Slopes is not { } slopes)
        {
            row[0] = State.InterceptStandardError;
            return 0;
        }

        var p = row.Length;
        var model = slopes.Predictor;
        var factor = slopes.Factor.Span;
        var (sigma, exponent) = Sigma;
        if (index > 0 || !model.HasIntercept)
        {
            TensorPrimitives.Multiply(factor.Slice(index * p, p), sigma, row);
        }
        else
        {
            var column = new double[p];
            for (var j = 0; j < p; j++)
            {
                for (var k = 0; k < p; k++)
                {
                    column[k] = factor[k * p + j];
                }

                row[j] = LeastSquares.Difference(factor[j], model.Origins, column) * sigma;
            }
        }

        return exponent - model.Exponents[index];
    }

    /// <summary>Tests one coefficient against zero in the fitted schema's column order.</summary>
    public TTestResult GetCoefficientTest(int index)
    {
        RequireInference();
        if (State.Slopes is not { } slopes)
        {
            return TTest(Contrast.ForColumn(Schema.Columns[index]).EqualTo());
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Rank, nameof(index));
        var statistic = slopes.Statistics.Span[index];
        return new TTestResult
        {
            Estimate = Coefficients[index],
            StandardError = slopes.StandardErrors.Span[index],
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            Statistic = statistic,
            PValue = StudentTInference.GetPValue(statistic, DegreesOfFreedom, AlternativeHypothesis.TwoSided),
        };
    }

    /// <summary>Tests one linear restriction against its specified value.</summary>
    public TTestResult TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1 || hypothesis.Contrast.RowSpan(0).IndexOfAnyExcept(0d) < 0)
        {
            throw new ArgumentException("Supply one nonzero contrast row.", nameof(hypothesis));
        }

        var test = Estimate(hypothesis.Contrast, nameof(hypothesis)).Test(0, hypothesis.Target[0]);
        return new TTestResult
        {
            Estimate = test.Estimate,
            StandardError = test.StandardError,
            Statistic = test.Statistic,
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            PValue = test.PValue,
        };
    }

    /// <summary>Tests independent linear restrictions jointly with the Gaussian finite-sample F distribution.</summary>
    public override WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        RequireFTest();
        var count = hypothesis.Contrast.RowCount;
        var test = FTest(WaldStatistic(hypothesis) / count, count);
        return new(test.Statistic, count, DegreesOfFreedom, test.PValue);
    }

    /// <summary>Tests the additional columns in this fit against a nested reduction with the same observations.</summary>
    /// <remarks>Pass a fit of a specification derived with Without. Rows, offsets and retained columns must match.</remarks>
    public FTestResult CompareNested(GaussianFit reduced)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        // Without the rows no comparison is possible, whatever the variance is.
        reduced.RequireTrainingData();
        RequireTrainingData();
        RequireFTest();
        reduced.RequireDigits();
        var omitted = CheckNested(reduced);

        // Orthogonal projections give RSS(reduced) - RSS(full) = ||e(reduced) - e(full)||².
        // Accumulate the norm directly to avoid subtracting nearly equal sums of squares.
        var ratio = Solution.RelativeResidualDifference(reduced.Solution);
        var scaled = ratio * Math.Sqrt((double)DegreesOfFreedom / omitted);
        return FTest(scaled * scaled, omitted);
    }

    /// <summary>Calculates pointwise t intervals for the conditional means of new rows.</summary>
    public FittedInterval[] GetConfidenceIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
        => Intervals(rows, offset, level, observation: false);

    /// <summary>Calculates pointwise t intervals for independent future observations, including residual variance.</summary>
    public FittedInterval[] GetPredictionIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
        => Intervals(rows, offset, level, observation: true);

    private FittedInterval[] Intervals(DesignMatrix rows, Offset? offset, double level, bool observation)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RequireInference();
        StudentTInference.ValidateLevel(level);

        var means = PredictMean(rows, offset);
        var critical = new StudentTDistribution(DegreesOfFreedom).UpperQuantile((1 - level) / 2);
        var result = new FittedInterval[means.Length];
        var factor = new double[Rank];
        for (var i = 0; i < means.Length; i++)
        {
            if (double.IsNaN(means[i]))
            {
                result[i] = new(double.NaN, double.NaN, double.NaN);
                continue;
            }

            ApplyFactor(rows.RowSpan(i), factor);
            var error = observation ? ResidualStandardDeviation : 0;
            foreach (var component in factor)
            {
                error = double.Hypot(error, component);
            }

            result[i] = new(means[i], Math.FusedMultiplyAdd(-critical, error, means[i]),
                Math.FusedMultiplyAdd(critical, error, means[i]));
        }

        return result;
    }

    private FTestResult FTest(double statistic, int restrictions) => new(statistic, restrictions, DegreesOfFreedom,
        new FDistribution(restrictions, DegreesOfFreedom).UpperProbability(statistic));

    private void RequireFTest()
    {
        RequireInference();
        if (IsExact)
        {
            throw new InvalidOperationException("An F test requires positive residual variance.");
        }
    }

    private protected override void RequireInference()
    {
        if (DegreesOfFreedom == 0)
        {
            throw new InvalidOperationException("Variance-based inference requires residual degrees of freedom.");
        }

        RequireDigits();
    }

    /// <summary>Refuses a fit whose tests rounding could change.</summary>
    internal void RequireDigits()
    {
        if (_losesDigits.Value)
        {
            throw new InvalidOperationException(LostDigits);
        }
    }
}

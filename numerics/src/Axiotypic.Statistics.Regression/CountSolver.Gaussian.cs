// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The solution of a linear model with weights. It keeps powers of two apart from numbers that they could overflow.</summary>
internal sealed record LinearSolution(int Iterations)
{
    internal required DoublePair[] Coefficients { get; init; }

    // The mean of each row.
    internal required DoublePair[] Predictors { get; init; }

    // The response less the mean of each row.
    internal required DoublePair[] Residuals { get; init; }

    // A matrix B by rows, for which B Bᵀ is the inverse of Xᵀ W X. Divide row j by two to the power of ColumnExponents[j].
    internal required double[] Factor { get; init; }
    internal required int[] ColumnExponents { get; init; }
}

internal sealed partial class CountSolver
{
    // The largest last step, relative to the largest weighted residual. Most fits meet it in two steps.
    private const double LargestRest = 1e-12;

    // If the steps no longer get shorter, the last one must be at most this share of the first.
    private const double LargestLastStep = 1e-9;

    /// <summary>Fits a linear model by weighted least squares.</summary>
    /// <remarks>
    /// The mean is linear in the coefficients, so one step would do without rounding. Each further step fits the residuals of
    /// the coefficients so far, in a unit of their own. So a row that is far from the others, or has a tiny weight, sets neither the
    /// unit of the small residuals nor the test for the end. See section 7 of
    /// <see href="https://doi.org/10.1007/BF02166032">Golub and Wilkinson (1966)</see>.
    /// </remarks>
    internal static FitResult<LinearSolution> FitGaussian(RegressionSpec spec, DoublePair[] response, RowWeights weights,
        int maxIterations, FitCancellation cancellation) =>
        new CountSolver(spec, cancellation, weights).RunGaussian(response, weights.Roots, maxIterations);

    private FitResult<LinearSolution> RunGaussian(DoublePair[] response, double[] roots, int maxIterations)
    {
        if (FactorDesign() is not { } design)
        {
            return new NotConverged(0);
        }

        if (design.Rank < _p)
        {
            return new RankDeficient();
        }

        Rotate(design);
        SetWeighted(roots);
        if (TryFactor(_weighted) is not { } svd || svd.Rank < _p)
        {
            return new NotConverged(1);
        }

        // Until the end, the coefficients are those of the columns divided by their scales.
        var coefficients = new DoublePair[_p];
        var predictors = new DoublePair[_n];
        var residuals = (DoublePair[])response.Clone();
        var direction = new double[_p];
        var change = new double[_p];
        var (first, secondLast, last) = (default(Scaled), default(Scaled), default(Scaled));
        var size = GetSize(residuals, roots);
        for (var iteration = 1; iteration <= maxIterations; iteration++)
        {
            _cancellation.Start(FitTrial.Count);
            var unit = size.Exponent;
            for (var i = 0; i < _n; i++)
            {
                _working[i] = Weigh(residuals[i], roots[i]).Restore(-unit);
            }

            svd.Solve(_working, direction);
            for (var j = 0; j < _p; j++)
            {
                change[j] = 0;
                for (var m = 0; m < _p; m++)
                {
                    change[j] = Math.FusedMultiplyAdd(_rotation[j * _p + m], direction[m], change[j]);
                }

                coefficients[j] += new DoublePair(change[j]).Scale(unit);
            }

            var step = default(Scaled);
            var isFinite = true;
            for (var i = 0; i < _n; i++)
            {
                _cancellation.CheckRow(i);
                var values = _spec.Design.RowSpan(i);
                var predictor = default(DoublePair);
                for (var j = 0; j < _p; j++)
                {
                    predictor += values[j] / _scale[j] * coefficients[j];
                }

                step = GetLarger(step, Weigh(predictor - predictors[i], roots[i]));
                predictors[i] = predictor;
                residuals[i] = response[i] - predictor;
                isFinite &= double.IsFinite(predictor.High);
            }

            // The caller reports the row of a mean that overflowed.
            size = isFinite ? GetSize(residuals, roots) : default;
            var isDone = step.Value == 0 || size.Value == 0;
            if (!isDone && iteration > 1)
            {
                isDone = step.Ratio(size) <= LargestRest;

                // Rounding can keep the steps from getting shorter, as in an exact fit. Compare each step with the second last one.
                // The rounding of the coefficients moves the mean of a row with a large weight and large predictors, and that can
                // be more than the rest of the step. The next step, which is about as long, moves it back.
                if (!isDone && iteration > 2 && !(step.Ratio(secondLast) <= 0.5))
                {
                    if (!(step.Ratio(first) <= LargestLastStep))
                    {
                        return new NotConverged(iteration);
                    }

                    isDone = true;
                }
            }

            if (isDone)
            {
                var exponents = Array.ConvertAll(_scale, Math.ILogB);
                return new LinearSolution(iteration)
                {
                    Coefficients = [.. coefficients.Zip(exponents, (coefficient, exponent) => coefficient.Scale(-exponent))],
                    Predictors = predictors,
                    Residuals = residuals,
                    Factor = GetFactor(svd),
                    ColumnExponents = exponents,
                };
            }

            first = iteration == 1 ? step : first;
            (secondLast, last) = (last, step);
        }

        return new NotConverged(maxIterations);
    }

    /// <summary>Gets the sum of the weights times the squares of the residuals.</summary>
    internal static Scaled GetSumOfSquares(DoublePair[] residuals, double[] roots)
    {
        var unit = GetSize(residuals, roots).Exponent;
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < residuals.Length; i++)
        {
            var value = Weigh(residuals[i], roots[i]).Restore(-unit);
            sum.Add(value * value);
        }

        return new Scaled(sum.GetSum(), 2 * unit);
    }

    // The largest magnitude of a residual times the root of its weight, with its value in [1, 2), or zero.
    private static Scaled GetSize(DoublePair[] residuals, double[] roots)
    {
        var largest = default(Scaled);
        for (var i = 0; i < residuals.Length; i++)
        {
            largest = GetLarger(largest, Weigh(residuals[i], roots[i]));
        }

        return largest;
    }

    // The larger magnitude of two normalized numbers.
    private static Scaled GetLarger(Scaled a, Scaled b)
    {
        var isLarger = a.Value == 0 || (b.Value != 0 &&
            (b.Exponent > a.Exponent || (b.Exponent == a.Exponent && Math.Abs(b.Value) > Math.Abs(a.Value))));
        var larger = isLarger ? b : a;
        return larger with { Value = Math.Abs(larger.Value) };
    }

    private static Scaled Weigh(DoublePair residual, double root)
    {
        var (value, exponent) = new Scaled(residual.High, 0).Normalize();
        return new Scaled(root * value, exponent).Normalize();
    }
}

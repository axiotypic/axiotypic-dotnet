// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>Logistic regression with known unit dispersion.</summary>
/// <remarks>
/// Each row has a known number of trials. If the success probability is p, the expected number of successes
/// in m trials is m times p and the variance is m times p times (1 − p). Fitted values are probabilities.
/// The linear predictor is the natural logarithm of the odds, p / (1 − p).
/// </remarks>
/// <example>
/// In this F# example, the fitted probability rises from 0.2 to 0.6. The odds rise from
/// 0.2 / 0.8 = 0.25 to 0.6 / 0.4 = 1.5. The slope is the log of their ratio.
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let treated = Series.Create([| 0.; 1. |], name = "treated")
/// let hits = Series.Create([| 2; 6 |], name = "hits")
/// let spec = Binomial(hits, 10).On(Intercept + Effect treated)
/// let fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow()
/// let difference = fit.FittedValues[1] - fit.FittedValues[0] // 0.4
/// let oddsRatio = exp fit.Coefficients[1]                    // 6
/// </code>
/// </example>
public sealed class BinomialFit : CountFit
{
    private readonly double[]? _predictors;
    private bool[]? _singletonRows;

    internal BinomialFit(RegressionSpec spec, CountSolution solution) : base(spec, solution) =>
        _predictors = solution.Predictors;

    internal BinomialFit(FitSummary summary, CountState state) : base(summary, state) { }

    // The solver evaluates Xβ in a rotated basis before undoing the column scaling and rounding β.
    internal ReadOnlySpan<double> Predictors => _predictors ?? throw TrainingDataRequired;

    // Deleting the sole nonzero entry of any column necessarily loses rank. Check the design
    // once, and only if a deletion or residual needs a rank check near unit leverage.
    internal bool HasSingletonColumn(int row)
    {
        var rows = Volatile.Read(ref _singletonRows) ?? LazyInitializer.EnsureInitialized(ref _singletonRows, FindSingletonRows);
        return rows[row];
    }

    private bool[] FindSingletonRows()
    {
        var design = Specification.Design;
        var singletons = new bool[design.RowCount];
        for (var j = 0; j < design.ColumnCount; j++)
        {
            var first = NextNonzero(j, 0);
            if (first < design.RowCount && NextNonzero(j, first + 1) == design.RowCount)
            {
                singletons[first] = true;
            }
        }

        return singletons;

        int NextNonzero(int column, int start)
        {
            while (start < design.RowCount && design[start, column] == 0)
            {
                start++;
            }

            return start;
        }
    }

    /// <summary>Predicts the population quantity and gives its delta-method standard error.</summary>
    /// <remarks>
    /// <para>
    /// Predict the success probability in each population cell, then combine the predictions with the
    /// population weights. A proportion uses relative weights and a total uses counts. The delta method
    /// approximates how the result changes for small changes in the coefficients. It accounts for the fact
    /// that the same fitted coefficients enter every prediction.
    /// </para>
    /// <para>Uses the full covariance of the fitted coefficients. The population counts are fixed.</para>
    /// <para>
    /// The prediction is equation 3 of <see href="https://doi.org/10.1093/ije/dyu029">Muller and MacLehose (2014)</see>. For the
    /// standard error, see equations 16 to 18 of
    /// <see href="https://doi.org/10.1111/1475-6773.12122">Dowd, Greene and Norton (2014)</see>.
    /// </para>
    /// </remarks>
    /// <param name="population">The target bound to the specification used for this fit.</param>
    /// <exception cref="ArgumentException">The population belongs to another study or specification.</exception>
    /// <exception cref="NotSupportedException">A cell needs a distribution of new group effects.</exception>
    /// <exception cref="InvalidOperationException">The fit has no training data.</exception>
    /// <exception cref="OverflowException">The standard error or the log odds of a cell are too large for a double.</exception>
    public PopulationEstimate EstimatePopulation(BoundPopulation population)
    {
        ArgumentNullException.ThrowIfNull(population);
        if (population.Specification != Specification)
        {
            throw new ArgumentException("Bind the population to the study used for this fit.", nameof(population));
        }

        var target = population.Target;
        if (target.Cells.Any(cell => cell.Group != PopulationGroup.Fitted))
        {
            throw new NotSupportedException("A fixed-effects binomial fit has no distribution of new group intercepts.");
        }

        var logOdds = Specification.LinearPredictor(population.Design, Coefficients);
        var gradient = new double[population.Design.ColumnCount];
        double[]? smallGradient = null;
        var estimate = 0.0;
        var smallEstimate = 0.0;
        for (var i = 0; i < logOdds.Length; i++)
        {
            var eta = logOdds[i];
            var (half, denominator, small) = GetTailRoot(eta);
            var sum = small ? smallGradient ??= new double[gradient.Length] : gradient;
            var root = half / denominator;
            var weight = target.Multiplier(i);
            var weightedRoot = weight * root;
            if (eta >= 0)
            {
                estimate += weight / denominator;
            }
            else if (small)
            {
                smallEstimate += weightedRoot * half;
            }
            else
            {
                estimate += weightedRoot * half;
            }

            var row = population.Design.RowSpan(i);
            for (var j = 0; j < gradient.Length; j++)
            {
                sum[j] += weightedRoot * (root * row[j]);
            }
        }

        var error = GradientError(gradient, smallGradient);
        if (!double.IsFinite(error))
        {
            // A large predictor can overflow the gradient although its coefficient has a small error.
            error = GradientError(GetExactGradient(population, logOdds));
            if (!double.IsFinite(error))
            {
                throw new OverflowException("The standard error is too large for a double.");
            }
        }

        return new PopulationEstimate(new Scaled(estimate, 0).AddSmall(smallEstimate).Restore(), error);
    }

    // The root of p(1 - p) is Half / Denominator. It is still representable when p rounds to zero or one.
    private static (double Half, double Denominator, bool Small) GetTailRoot(double eta)
    {
        var half = Math.Exp(-Math.Abs(eta) / 2);
        var denominator = 1 + half * half;
        // When the tail odds are below 2^-512, keep a separate sum scaled up by 2^512.
        // Many small cells or a large covariance factor can bring the result back into range.
        var small = half < Math.ScaleB(1, -Scaled.SplitExponent / 2);
        return (small ? Math.ScaleB(half, Scaled.SplitExponent / 2) : half, denominator, small);
    }

    private static ExactProductSum[] GetExactGradient(BoundPopulation population, ReadOnlySpan<double> logOdds)
    {
        var gradient = new ExactProductSum[population.Design.ColumnCount];
        for (var i = 0; i < logOdds.Length; i++)
        {
            var (half, denominator, small) = GetTailRoot(logOdds[i]);
            var root = half / denominator;
            var slope = new ExactProductSum();
            slope.AddProduct(root, root, small ? -Scaled.SplitExponent : 0);
            // A rounded product can differ when a cell is split, and a large predictor would magnify the difference.
            slope.Multiply(population.Target.Multiplier(i));
            var row = population.Design.RowSpan(i);
            for (var j = 0; j < gradient.Length; j++)
            {
                var term = slope;
                term.Multiply(row[j]);
                gradient[j].Add(term);
            }
        }

        return gradient;
    }
}

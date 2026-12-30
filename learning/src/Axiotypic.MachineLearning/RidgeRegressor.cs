// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>Ridge regression with an optional penalty on the intercept.</summary>
/// <remarks>
/// <para>For each row, predict the intercept plus the sum of each feature times its slope. A residual is the target
/// minus this prediction. The fit minimizes the sum of squared residuals plus <see cref="Penalty"/> times the sum of
/// squared slopes. If <see cref="PenalizeIntercept"/> is true, the penalty also applies to the squared
/// intercept.</para>
/// <para>An unpenalized intercept absorbs constant features. A penalized intercept shares their effect with their
/// slopes. Exactly proportional varying columns receive slopes in proportion to their signed scales. For
/// example, if the columns are x and 2x, the second slope is twice the first.</para>
/// <para>The solver normally fits one slope per group of proportional features. It uses column-pivoted QR, a way of
/// solving least squares by reordering columns and reducing the equations to a triangular system. It adds one row per
/// fitted penalty. If this reduced system lacks numerical rank, the fit throws
/// <see cref="InvalidOperationException"/>.</para>
/// <para>Weights multiply the squared residuals before summing. Doubling every weight has the same effect as halving
/// the penalty. If the weights should only be relative, divide them by their mean first.</para>
/// </remarks>
public sealed class RidgeRegressor : Regressor<RidgeRegressionModel>
{
    internal RidgeRegressor(double penalty, bool penalizeIntercept)
    {
        if (!double.IsFinite(penalty) || penalty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(penalty), penalty, "The penalty must be finite and positive.");
        }

        Penalty = penalty;
        PenalizeIntercept = penalizeIntercept;
    }

    /// <summary>Multiplier for the sum of squared penalized coefficients.</summary>
    public double Penalty { get; }

    /// <summary>Whether the penalty includes the squared intercept.</summary>
    public bool PenalizeIntercept { get; }

    /// <inheritdoc/>
    protected override RidgeRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => Fit(features, targets, [], options, cancellationToken);

    /// <inheritdoc/>
    public override bool AcceptsWeights => true;

    /// <inheritdoc/>
    protected override RidgeRegressionModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => Fit(features, targets, weights, options, cancellationToken);

    // Without weights the span is empty.
    private RidgeRegressionModel Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var featureCount = (int)features.Lengths[1];
        var rows = (long)targets.Length + featureCount + (PenalizeIntercept ? 1 : 0);
        if (rows * (featureCount + 1L) > Array.MaxLength)
        {
            throw new ArgumentException("The augmented design exceeds the maximum array length.", nameof(features));
        }

        var groups = new RidgeColumns(features, PenalizeIntercept, cancellationToken);
        if (groups.Count == 0 && !PenalizeIntercept)
        {
            var (mean, _) = weights.IsEmpty ? TrainingMean.Compute(targets) : WeightedMoments.Mean(targets, weights);
            return new RidgeRegressionModel(mean, Penalty, featureCount);
        }

        // Retain the rank check even for a constant optimum. In an accepted
        // fit, opposing QR coefficients can hide an exactly zero slope vector.
        var solver = groups.Count == 0 || !weights.IsEmpty
            ? null : Factor(features, targets.Length, groups, cancellationToken);
        var weighted = groups.Count == 0 || weights.IsEmpty
            ? null : FactorWeighted(features, weights, groups, cancellationToken);
        var statistics = new RidgeStatistics(features, targets, weights, Penalty, PenalizeIntercept, groups,
            options.MaxDegreeOfParallelism, cancellationToken);
        if (statistics.IsConstant)
        {
            var constant = RidgeCoefficients.FromConstant(groups, statistics.SumY, statistics.Weight);
            return new RidgeRegressionModel(constant, Penalty, PenalizeIntercept);
        }

        // Multiplying the rows by √w rounds them. A small block is cheap to solve from the exact sums, so do that sooner.
        var roundedRows = weighted is not null && groups.Count < RidgeNormalEquations.WideBlock;
        var predictor = weighted is null
            ? TryFitPredictor(solver!, solver!.FitPredictor<double>, targets, groups.InterceptShift, roundedRows)
            : TryFitPredictor(weighted.Solver, weighted.FitPredictor, targets, groups.InterceptShift, roundedRows);
        var coefficients = RidgeRefinement.Fit(features, targets, statistics, predictor, cancellationToken);
        return new RidgeRegressionModel(coefficients, Penalty, PenalizeIntercept);
    }

    private delegate MultipleLinearRegressionPredictor PredictorFit(ReadOnlySpan<double> targets);

    private static MultipleLinearRegressionPredictor? TryFitPredictor(LeastSquares solver, PredictorFit fit,
        ReadOnlySpan<double> targets, int interceptShift, bool roundedRows)
    {
        // An ill-conditioned solve can lose significant bits even in large
        // coefficients. Refine every group before using the estimates.
        if (solver.NeedsRidgeRefinement(roundedRows))
        {
            return null;
        }

        MultipleLinearRegressionPredictor predictor;
        try
        {
            predictor = fit(targets);
        }
        catch (OverflowException)
        {
            // QR roundoff or the combined effect of proportional columns
            // can overflow. Check the individual coefficients after refinement.
            return null;
        }

        // QR can round an overflowing coefficient back into range. Refine
        // estimates within a factor of two of the limit before splitting
        // proportional slopes or sharing the scaled intercept with constants.
        const double limit = double.MaxValue / 2;
        var slopes = predictor.Slopes;
        var effect = predictor.HasIntercept ? predictor.Intercept : Math.ScaleB(slopes[0], interceptShift);
        if (Math.Abs(effect) >= limit)
        {
            return null;
        }

        // The cancellation checks use slopes in the original units. A slope
        // that lost bits on conversion can still have a large effect on a row.
        for (var i = 0; i < slopes.Length; i++)
        {
            if (Math.Abs(slopes[i]) >= limit ||
                (!double.IsNormal(slopes[i]) && predictor.ExactSlope(i).MagnitudeExponent != int.MinValue))
            {
                return null;
            }
        }

        return predictor;
    }

    private LeastSquares Factor(in ReadOnlyTensorSpan<double> features, int rowCount,
        RidgeColumns groups, CancellationToken cancellationToken)
    {
        var first = PenalizeIntercept ? 1 : 0;
        var columns = groups.Count + first;
        var design = features;
        if (PenalizeIntercept || groups.Representatives is not null)
        {
            var values = new double[rowCount * columns];
            var constant = Math.ScaleB(1, groups.InterceptShift);
            for (var i = 0; i < rowCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = values.AsSpan(i * columns, columns);
                if (PenalizeIntercept)
                {
                    row[0] = constant;
                }

                RidgeColumns.CopyRow(features, i, groups.Representatives, row[first..]);
            }

            design = new ReadOnlyTensorSpan<double>(values, [rowCount, columns]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return LeastSquares.CreateRidge(design, !PenalizeIntercept, PenaltyRoots(groups).AsSpan(1 - first));
    }

    private WeightedLeastSquares FactorWeighted(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> weights,
        RidgeColumns groups, CancellationToken cancellationToken) => new(features, groups.Representatives, weights,
            PenalizeIntercept ? Math.ScaleB(1, groups.InterceptShift) : null, PenaltyRoots(groups), cancellationToken);

    // The intercept comes first. Its entry is 0 if it has no penalty.
    private double[] PenaltyRoots(RidgeColumns groups)
    {
        var root = Math.Sqrt(Penalty);
        var roots = new double[groups.Count + 1];
        roots[0] = PenalizeIntercept ? root / groups.InterceptNorm : 0;
        for (var group = 0; group < groups.Count; group++)
        {
            roots[group + 1] = root / groups.RelativeNorm(group);
        }

        return roots;
    }
}

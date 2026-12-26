// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

/// <summary>Ridge regression with an optional penalty on the intercept.</summary>
/// <remarks>
/// The loss uses the sum of squared residuals. An unpenalized intercept absorbs constant features.
/// A penalized intercept shares their effect according to the coefficient penalties.
/// Exactly proportional varying features receive slopes in proportion to their signed
/// scales. Column-pivoted QR checks the reduced design's rank and normally fits one
/// slope per group, with one extra row per fitted penalty. A numerically rank-deficient
/// reduced design raises <see cref="InvalidOperationException"/>.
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
            return new RidgeRegressionModel(TrainingMean.Compute(targets).Mean, Penalty, featureCount);
        }

        // Retain the rank check even for a constant optimum. In an accepted
        // fit, opposing QR coefficients can hide an exactly zero slope vector.
        var solver = groups.Count == 0 ? null : Factor(features, targets.Length, groups, cancellationToken);
        var statistics = new RidgeStatistics(features, targets, Penalty, PenalizeIntercept, groups,
            options.MaxDegreeOfParallelism, cancellationToken);
        if (statistics.IsConstant)
        {
            var constant = RidgeCoefficients.FromConstant(groups, statistics.SumY, statistics.Weight);
            return new RidgeRegressionModel(constant, Penalty, PenalizeIntercept);
        }

        Debug.Assert(solver is not null);
        var predictor = TryFitPredictor(solver, targets, groups.InterceptShift);
        var coefficients = RidgeRefinement.Fit(features, targets, statistics, predictor, cancellationToken);
        return new RidgeRegressionModel(coefficients, Penalty, PenalizeIntercept);
    }

    private static MultipleLinearRegressionPredictor? TryFitPredictor(LeastSquares solver,
        ReadOnlySpan<double> targets, int interceptShift)
    {
        // An ill-conditioned solve can lose significant bits even in large
        // coefficients. Refine every group before using the estimates.
        if (solver.NeedsRidgeRefinement())
        {
            return null;
        }

        MultipleLinearRegressionPredictor predictor;
        try
        {
            predictor = solver.FitPredictor(targets);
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

        var root = Math.Sqrt(Penalty);
        var penaltyRoots = new double[columns];
        if (PenalizeIntercept)
        {
            penaltyRoots[0] = root / groups.InterceptNorm;
        }

        for (var group = 0; group < groups.Count; group++)
        {
            penaltyRoots[group + first] = root / groups.RelativeNorm(group);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return LeastSquares.CreateRidge(design, !PenalizeIntercept, penaltyRoots);
    }
}

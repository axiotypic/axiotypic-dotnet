// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Learning;

internal static class RidgeRefinement
{
    private enum GroupState
    {
        Unselected,
        Refine,
        Visited,
    }

    internal static RidgeCoefficients Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        RidgeStatistics statistics, MultipleLinearRegressionPredictor? predictor, CancellationToken cancellationToken)
    {
        if (predictor is null)
        {
            return RefineAll(statistics, cancellationToken);
        }

        var groups = statistics.Groups;
        var states = SelectGroups(features, targets, predictor, groups, cancellationToken,
            out var smallIntercept, out var rowCancellation);
        if (states is null)
        {
            return RidgeCoefficients.Expand(predictor, statistics);
        }

        // A fitted row also depends on every non-centered group through the
        // intercept, even a group with a zero entry on that row.
        if (statistics.Shifted && (rowCancellation ||
            (smallIntercept && InterceptCancels(predictor, statistics.Sums, statistics.SumY))))
        {
            for (var group = 0; group < groups.Count; group++)
            {
                if (statistics.Sums[group].MagnitudeExponent != int.MinValue)
                {
                    states[group] = GroupState.Refine;
                }
            }
        }

        return Solve(statistics, states, predictor, smallIntercept, requireExact: false, cancellationToken);
    }

    internal static RidgeCoefficients RefineAll(RidgeStatistics statistics, CancellationToken cancellationToken,
        bool requireExact = false)
    {
        var states = new GroupState[statistics.Groups.Count];
        Array.Fill(states, GroupState.Refine);
        return Solve(statistics, states, null, true, requireExact, cancellationToken);
    }

    private static RidgeCoefficients Solve(RidgeStatistics statistics, GroupState[] states,
        MultipleLinearRegressionPredictor? predictor, bool updateIntercept, bool requireExact,
        CancellationToken cancellationToken)
    {
        var groups = statistics.Groups;
        var equations = new RidgeNormalEquations(statistics, cancellationToken);
        var refined = predictor is null ? new (ExactProductSum, ExactProductSum)[groups.Count]
            : RidgeCoefficients.PredictorSlopes(predictor, groups);
        var queue = new int[groups.Count];
        var exact = true;
        for (var group = 0; group < groups.Count; group++)
        {
            if (states[group] != GroupState.Refine)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var count = FindBlock(statistics, group, states, queue);
            var block = queue.AsSpan(0, count);
            foreach (var member in block)
            {
                updateIntercept |= statistics.Sums[member].MagnitudeExponent != int.MinValue;
            }

            exact &= equations.Solve(block, refined, requireExact);
        }

        // Keep an independent path to the exact slopes if a later query
        // combines groups that never canceled in the training data.
        var retry = Array.IndexOf(states, GroupState.Unselected) >= 0 ? statistics : null;
        if (!updateIntercept && statistics.Shifted && predictor is not null)
        {
            return RidgeCoefficients.FromGroupSlopes(predictor, groups, refined, retry);
        }

        return BackSubstitute(statistics, states, refined, retry, exact, cancellationToken);
    }

    // Compare Σy − Σⱼ wⱼ Σxⱼ against the absolute sum of the terms before
    // rounding. Tiny column means alone need no further coupled solve.
    private static bool InterceptCancels(MultipleLinearRegressionPredictor predictor, ExactProductSum[] sums,
        ExactProductSum sumY)
    {
        var magnitude = new ExactProductSum();
        magnitude.AddMagnitude(sumY);
        for (var group = 0; group < sums.Length; group++)
        {
            if (sums[group].MagnitudeExponent != int.MinValue)
            {
                var term = predictor.ExactSlope(group + (predictor.HasIntercept ? 0 : 1));
                term.Multiply(sums[group]);
                magnitude.AddMagnitude(term);
                term.Multiply(-1);
                sumY.Add(term);
            }
        }

        return magnitude.MagnitudeExponent != int.MinValue
            && sumY.MagnitudeExponent <= magnitude.MagnitudeExponent - 26;
    }

    private static GroupState[]? SelectGroups(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        MultipleLinearRegressionPredictor predictor, RidgeColumns groups,
        CancellationToken cancellationToken, out bool smallIntercept, out bool rowCancellation)
    {
        var penalizeIntercept = !predictor.HasIntercept;
        var effect = penalizeIntercept ? Math.ScaleB(predictor.Slopes[0], groups.InterceptShift) : predictor.Intercept;
        var slopes = penalizeIntercept ? predictor.Slopes[1..] : predictor.Slopes;
        var states = SelectRowContributors(features, effect, slopes, groups, cancellationToken,
            out var maxRowMagnitude);
        rowCancellation = states is not null;

        // |Σy| + Σⱼ |wⱼ Σxⱼ| is bounded by n (max |y| + maxRowMagnitude).
        // The intercept divisor is at least n. Large column means can
        // swamp the target scale even when no individual row cancels.
        var threshold = Math.ScaleB(VectorKernels.MaxAbs(targets), -26);
        smallIntercept = Math.Abs(effect) <= threshold + Math.ScaleB(maxRowMagnitude, -26);
        if (smallIntercept)
        {
            states ??= new GroupState[groups.Count];
        }

        for (var group = 0; group < groups.Count; group++)
        {
            if (states?[group] == GroupState.Refine)
            {
                continue;
            }

            if ((groups.Count == 1 && smallIntercept) || SmallContribution(features, targets,
                groups.Representative(group), slopes[group], threshold, penalizeIntercept, cancellationToken))
            {
                states ??= new GroupState[groups.Count];
                states[group] = GroupState.Refine;
            }
        }

        return states;
    }

    // Large slopes can cancel on a training row even when none is small
    // in isolation. Screen with the provisional coefficients, then refine
    // the contributing groups together with their connected neighbors.
    private static GroupState[]? SelectRowContributors(in ReadOnlyTensorSpan<double> features, double effect,
        ReadOnlySpan<double> slopes, RidgeColumns groups, CancellationToken cancellationToken,
        out double maxRowMagnitude)
    {
        GroupState[]? states = null;
        double[]? buffer = null;
        maxRowMagnitude = 0;
        for (var i = 0; i < features.Lengths[0]; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = DenseData.ReadRow(features, i, ref buffer);
            var fitted = effect;
            var magnitude = 0.0;
            for (var group = 0; group < slopes.Length; group++)
            {
                var term = row[groups.Representative(group)] * slopes[group];
                fitted += term;
                magnitude += Math.Abs(term);
            }

            maxRowMagnitude = Math.Max(maxRowMagnitude, magnitude);
            magnitude += Math.Abs(effect);
            if (magnitude == 0 || Math.Abs(fitted) > Math.ScaleB(magnitude, -26))
            {
                continue;
            }

            states ??= new GroupState[groups.Count];
            for (var group = 0; group < groups.Count; group++)
            {
                if (row[groups.Representative(group)] != 0)
                {
                    states[group] = GroupState.Refine;
                }
            }
        }

        return states;
    }

    // A shifted column changes the intercept even when its slope is independent
    // of every other slope. Substitute the full fractions before division by W.
    private static RidgeCoefficients BackSubstitute(RidgeStatistics statistics, GroupState[] states,
        (ExactProductSum Numerator, ExactProductSum Denominator)[] refined, RidgeStatistics? retry,
        bool exact, CancellationToken cancellationToken)
    {
        var groups = statistics.Groups;
        var sums = statistics.Sums;
        var sumY = statistics.SumY;
        var weight = statistics.Weight;
        var interceptResolved = true;
        var divisor = BigInteger.One;
        for (var group = 0; group < groups.Count; group++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sums[group].MagnitudeExponent == int.MinValue)
            {
                continue;
            }

            // Only groups with a nonzero column sum can change the intercept.
            interceptResolved &= states[group] == GroupState.Visited;
            var (numerator, denominator) = refined[group];
            numerator.Multiply(-1);
            numerator.Multiply(groups.GroupNormSquared(group));
            numerator.Multiply(sums[group]);
            sumY.AddQuotient(numerator, denominator, ref divisor);
        }

        weight.Multiply(ExactProductSum.FromFixedPoint(divisor, 0));
        // An all-zero query uses the stored intercept directly. Resolve a
        // midpoint here even if other, centered groups still have QR slopes.
        if (!exact && statistics.Shifted && interceptResolved &&
            !RidgeNormalEquations.TryRoundPrediction(sumY, weight, out _))
        {
            return RefineAll(statistics, cancellationToken, requireExact: true);
        }

        return RidgeCoefficients.FromGroupSlopes(groups, sumY, weight, refined, retry, interceptResolved,
            exactRetry: exact || retry is not null ? null : statistics);
    }

    private static bool SmallContribution(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        int column, double slope, double threshold, bool penalizeIntercept, CancellationToken cancellationToken)
    {
        // A free intercept can absorb the common offset of a shifted column.
        var origin = features[0, column];
        var smallRaw = true;
        var smallShifted = !penalizeIntercept;
        // A badly resolved pair can acquire large opposing slopes even when
        // the columns have support only on rows with small responses.
        var smallResponses = true;
        for (var i = 0; i < features.Lengths[0]; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var x = features[i, column];
            smallRaw &= Math.Abs(x * slope) <= threshold;
            smallShifted &= Math.Abs((x - origin) * slope) <= threshold;
            smallResponses &= x == 0 || Math.Abs(targets[i]) <= threshold;
            if (!smallRaw && !smallShifted && !smallResponses)
            {
                return false;
            }
        }

        return true;
    }

    // A small effect needs the whole connected block, including large slopes.
    private static int FindBlock(RidgeStatistics statistics, int first, GroupState[] states, int[] queue)
    {
        states[first] = GroupState.Visited;
        queue[0] = first;
        var count = 1;
        for (var i = 0; i < count; i++)
        {
            for (var other = 0; other < states.Length; other++)
            {
                // Visited members belong to this block or an earlier independent block.
                if (states[other] == GroupState.Visited
                    || statistics.Cross(queue[i], other).MagnitudeExponent == int.MinValue)
                {
                    continue;
                }

                states[other] = GroupState.Visited;
                queue[count++] = other;
            }
        }

        return count;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the values of the items that make the expected answers most likely.</summary>
internal static class ItemUpdate
{
    // Each round only has to improve the values, so a few steps are enough.
    private const int MaximumSteps = 5;
    private const int MaximumHalvings = 30;
    private const double Settled = 1e-9;

    /// <summary>Updates each item alone.</summary>
    internal static ItemValues UpdateEach(FitData data, MarginalLikelihood likelihood, ItemValues values, int workers,
        CancellationToken cancellationToken)
    {
        var slopes = new double[values.Count];
        var intercepts = new double[values.Count];
        ReplicateLoop.Run(values.Count, workers, () => data, (item, _) =>
        {
            var (slope, intercept) = (values.Slopes[item], values.Intercepts[item]);
            var sums = Add(data, likelihood, item, slope, intercept);
            for (var step = 0; step < MaximumSteps; step++)
            {
                var determinant = sums.SlopeInformation * sums.InterceptInformation -
                    sums.CrossInformation * sums.CrossInformation;
                var slopeStep = (sums.InterceptInformation * sums.SlopeGradient -
                    sums.CrossInformation * sums.InterceptGradient) / determinant;
                var interceptStep = (sums.SlopeInformation * sums.InterceptGradient -
                    sums.CrossInformation * sums.SlopeGradient) / determinant;
                if (!double.IsFinite(slopeStep) || !double.IsFinite(interceptStep))
                {
                    break;
                }

                // The function is concave, so a short enough step always improves it.
                var gain = sums.SlopeGradient * slopeStep + sums.InterceptGradient * interceptStep;
                var share = 1.0;
                var next = Add(data, likelihood, item, slope + slopeStep, intercept + interceptStep);
                for (var halving = 0; !(next.Value >= sums.Value) && gain > Settled && halving < MaximumHalvings; halving++)
                {
                    share /= 2;
                    next = Add(data, likelihood, item, slope + share * slopeStep, intercept + share * interceptStep);
                }

                if (!(next.Value >= sums.Value) && gain > Settled)
                {
                    break;
                }

                (slope, intercept, sums) = (slope + share * slopeStep, intercept + share * interceptStep, next);
                if (gain <= Settled)
                {
                    break;
                }
            }

            (slopes[item], intercepts[item]) = (slope, intercept);
        }, finish: null, progress: null, cancellationToken);
        return new ItemValues(slopes, intercepts);
    }

    /// <summary>Updates one slope that all the items share, together with their intercepts.</summary>
    internal static ItemValues UpdateShared(FitData data, MarginalLikelihood likelihood, ItemValues values, int workers,
        CancellationToken cancellationToken)
    {
        var sums = AddAll(data, likelihood, values, workers, cancellationToken);
        var value = sums.Sum(item => item.Value);
        for (var step = 0; step < MaximumSteps; step++)
        {
            // Remove each intercept from the equations, which leaves one equation for the slope.
            var (gradient, information) = (0.0, 0.0);
            foreach (var item in sums)
            {
                gradient += item.SlopeGradient - item.CrossInformation * item.InterceptGradient / item.InterceptInformation;
                information += item.SlopeInformation - item.CrossInformation * item.CrossInformation / item.InterceptInformation;
            }

            var slopeStep = gradient / information;
            var gain = slopeStep * sums.Sum(item => item.SlopeGradient);
            var interceptSteps = new double[sums.Length];
            for (var item = 0; item < sums.Length; item++)
            {
                interceptSteps[item] = (sums[item].InterceptGradient - sums[item].CrossInformation * slopeStep) /
                    sums[item].InterceptInformation;
                gain += interceptSteps[item] * sums[item].InterceptGradient;
            }

            if (!double.IsFinite(gain))
            {
                break;
            }

            var share = 1.0;
            var (next, nextSums, nextValue) = Move(share);
            for (var halving = 0; !(nextValue >= value) && gain > Settled && halving < MaximumHalvings; halving++)
            {
                share /= 2;
                (next, nextSums, nextValue) = Move(share);
            }

            if (!(nextValue >= value) && gain > Settled)
            {
                break;
            }

            (values, sums, value) = (next, nextSums, nextValue);
            if (gain <= Settled)
            {
                break;
            }

            (ItemValues, ItemSums[], double) Move(double part)
            {
                var slopes = new double[values.Count];
                Array.Fill(slopes, values.Slopes[0] + part * slopeStep);
                var moved = new ItemValues(slopes,
                    [.. values.Intercepts.Select((intercept, item) => intercept + part * interceptSteps[item])]);
                var movedSums = AddAll(data, likelihood, moved, workers, cancellationToken);
                return (moved, movedSums, movedSums.Sum(item => item.Value));
            }
        }

        return values;
    }

    internal static ItemSums[] AddAll(FitData data, MarginalLikelihood likelihood, ItemValues values, int workers,
        CancellationToken cancellationToken)
    {
        var sums = new ItemSums[values.Count];
        ReplicateLoop.Run(values.Count, workers, () => data,
            (item, _) => sums[item] = Add(data, likelihood, item, values.Slopes[item], values.Intercepts[item]),
            finish: null, progress: null, cancellationToken);
        return sums;
    }

    private static ItemSums Add(FitData data, MarginalLikelihood likelihood, int item, double slope, double intercept) =>
        ItemSums.Create(likelihood.Abilities, likelihood.ExpectedCounts.AsSpan(item * likelihood.NodeCount, likelihood.NodeCount),
            data.YesCounts[item], likelihood.AbilitySums[item], slope, intercept);
}

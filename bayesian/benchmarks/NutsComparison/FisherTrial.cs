// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Sampling;

namespace Axiotypic.Bayesian.Comparison;

internal sealed record FisherTrial(string Estimator, Fit[] Checkpoints, long GradientBudget, Fit? AtBudget,
    string? BudgetFailure)
{
    // A transient pass followed by a failure does not establish the cost to meet the accuracy criteria.
    public int? AccuracyDraws => Checkpoints.Reverse().TakeWhile(fit => fit.Passed).LastOrDefault()?.Settings.Draws;

    internal static FisherTrial Measure(Target target, ulong seed, bool fisher, CancellationToken token)
    {
        // Rounded total costs of the original 1,000-draw controls. Fix the caps independently of the new seeds.
        var budget = target.Name switch
        {
            "centered" => 200000,
            "noncentered" => 40000,
            "independent" => 28000,
            "rotated" => 90000,
            PublishedRadon.Name => 30000,
            _ => throw new ArgumentException("No gradient budget for this target.", nameof(target)),
        };
        var estimator = fisher ? "Fisher" : "Position";
        var mode = fisher ? MassAdaptationMode.WindowedFisher : MassAdaptationMode.Position;
        var options = Fit.Options(seed);
        Fit[] checkpoints = [
            Fit.Measure(target, options with { Draws = 500 }, mode, out _, token),
            Fit.Measure(target, options, mode, out _, token),
            Fit.Measure(target, options with { Draws = 2000 }, mode, out var longest, token),
        ];

        if (longest is null || checkpoints[^1].Results is not { } result)
        {
            return new(estimator, checkpoints, budget, null, "Cannot measure the longest prefix.");
        }

        var remaining = budget - checkpoints[^1].StartAttempts - result.Work.WarmupCalls;
        var draws = AffordableDraws(longest, remaining);
        if (draws < 4)
        {
            return new(estimator, checkpoints, budget, null, "Too few draws for split diagnostics.");
        }

        var fit = Fit.Measure(target, options with { Draws = draws }, mode, out _, token);
        var failure = fit.CountedCalls > budget ? "The rerun exceeded the gradient budget." : null;
        return new(estimator, checkpoints, budget, fit, failure);
    }

    // Buy one complete draw per chain at a time. A step that fails before evaluation makes this conservative.
    internal static int AffordableDraws(NutsSample sample, long remaining)
    {
        for (var i = 0; i < sample.Options.Draws; i++)
        {
            foreach (var chain in sample.Chains)
            {
                remaining -= chain.Diagnostics[i].LeapfrogSteps;
            }

            if (remaining < 0)
            {
                return i;
            }
        }

        return sample.Options.Draws;
    }
}

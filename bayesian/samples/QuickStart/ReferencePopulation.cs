// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

internal static class ReferencePopulation
{
    // The unit is one trial. Each cell of the population names a group and says how many of the trials belong to it.
    // The result is a probability per trial. Multiply it by the total to get the expected number of successes.
    //
    // The draws hold no rate for a group that the model did not fit. Such a cell is refused unless newGroupRate says
    // which rate to use for every group of that kind.
    internal static Expr RatePerTrial(Expr fittedRates, ReadOnlySpan<(int Group, int Trials)> population, Expr? newGroupRate = null)
    {
        // Every unfitted cell points to the same appended entry. A vector would silently lose all but its first rate.
        if (newGroupRate is { Length: not 1 })
        {
            throw new ArgumentException("Supply one rate per draw for the unfitted cells.", nameof(newGroupRate));
        }

        var total = 0L;
        foreach (var (group, trials) in population)
        {
            if (group < 0 || trials < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(population), $"Group {group} has {trials} trials. Neither number can be negative.");
            }

            if (group >= fittedRates.Length && newGroupRate is null)
            {
                throw new ArgumentException($"The model did not fit group {group}. Pass newGroupRate to say which rate to use.", nameof(population));
            }

            total += trials;
        }

        if (total == 0)
        {
            throw new ArgumentException("The population has no trials.", nameof(population));
        }

        // These weights add up to one over the cells. They are the same in every draw, and are not the draw weights.
        var share = new double[population.Length];
        var index = new int[population.Length];
        for (var i = 0; i < share.Length; i++)
        {
            share[i] = population[i].Trials / (double)total;
            index[i] = Math.Min(population[i].Group, fittedRates.Length);
        }

        var rates = newGroupRate is null ? fittedRates : Functions.Concat(fittedRates, newGroupRate);
        return Functions.Sum(Expr.Constant(share) * Functions.Gather(rates, index));
    }

    // An example to check by hand. Two groups have rates (0.2, 0.8) in the first draw and (0.8, 0.2) in the second.
    // The first draw has three times the weight of the second.
    internal static UpdatedPosterior TwoDraws(ReadOnlySpan<(int Group, int Trials)> population)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(2, seed: 1);
        var x = prior["x"].Draws();
        var next = prior.Reweight(draw => Math.Log(draw.Draw == 0 ? 3 : 1)).BeginUpdate();

        // This is 0 in the first draw and 1 in the second, whatever the two values of x are.
        var second = (next.Fitted("x") - x[0]) / (x[1] - x[0]);

        // The log odds of 0.8 are log 4, and those of 0.2 are -log 4. Average the rates, not the log odds.
        var logOdds = (1 - (2 * second)) * Expr.Constant([-Math.Log(4), Math.Log(4)]);
        next.Deterministic("average", RatePerTrial(Functions.Logistic(logOdds), population));
        return next.Update();
    }
}

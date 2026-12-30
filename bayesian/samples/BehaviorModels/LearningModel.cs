// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>What one group of people did in a task with two options. Each array has one row per trial.</summary>
/// <param name="TookFirst">1 for each person who took the first option on that trial, and 0 for the others.</param>
/// <param name="Reward">1 for each person whose choice paid on that trial, and 0 for the others.</param>
internal sealed record Choices(double[][] TookFirst, double[][] Reward);

/// <summary>
/// People choose between two options many times, and learn from each reward how often the option pays. README.md
/// describes the task and the model.
/// </summary>
internal static class LearningModel
{
    internal static Model Build(Choices data)
    {
        var people = data.Reward[0].Length;
        var model = new Model();
        var center = model.Parameter("center", new Normal(-1, 1));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var sensitivity = model.Parameter("sensitivity", new LogNormal(1, 0.5));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("person", people));
        var rate = model.Deterministic("rate", Logistic(center + (spread * z)));
        model.Deterministic("typical", Logistic(center));

        // Every person starts with a value of 0.5 for both options. Only the option that they take changes its value.
        var half = Expr.Constant([.. Enumerable.Repeat(0.5, people)]);
        Expr[] value = [half, half];
        var logOdds = new Expr[data.Reward.Length];
        for (var t = 0; t < logOdds.Length; t++)
        {
            // The choice comes before the reward, so it depends on the values from the earlier trials.
            logOdds[t] = sensitivity * (value[0] - value[1]);
            double[][] took = [data.TookFirst[t], [.. data.TookFirst[t].Select(first => 1 - first)]];
            for (var k = 0; k < 2; k++)
            {
                value[k] += took[k] * rate * (data.Reward[t] - value[k]);
            }
        }

        int[] tookFirst = [.. data.TookFirst.SelectMany(trial => trial).Select(took => (int)took)];
        model.Observe("tookFirst", new Binomial(Logistic(Concat(logOdds))), Response.Bernoulli(tookFirst));
        return model;
    }

    /// <summary>Plays the task. The first option pays with this chance on each trial, and the second with the rest.</summary>
    internal static Choices Play(double[] rate, double sensitivity, double[] firstPays, IRandomSource random)
    {
        var took = new double[firstPays.Length][];
        var reward = new double[firstPays.Length][];
        double[][] value = [[.. rate.Select(_ => 0.5)], [.. rate.Select(_ => 0.5)]];
        for (var t = 0; t < firstPays.Length; t++)
        {
            took[t] = new double[rate.Length];
            reward[t] = new double[rate.Length];
            for (var i = 0; i < rate.Length; i++)
            {
                var first = random.NextDouble() < Chance(sensitivity * (value[0][i] - value[1][i]));
                var pays = random.NextDouble() < (first ? firstPays[t] : 1 - firstPays[t]);
                took[t][i] = first ? 1 : 0;
                reward[t][i] = pays ? 1 : 0;
                ref var changed = ref value[first ? 0 : 1][i];
                changed += rate[i] * (reward[t][i] - changed);
            }
        }

        return new(took, reward);
    }

    internal static double Chance(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
}

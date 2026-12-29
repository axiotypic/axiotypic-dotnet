// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Samples;

internal static class ChangeYearModel
{
    internal static Model Build(int?[] annual)
    {
        // Every year is a candidate. Only years with known counts contribute observations.
        var observed = new List<int>();
        var earlier = new int[annual.Length];
        for (var i = 0; i < annual.Length; i++)
        {
            earlier[i] = observed.Count;
            if (annual[i] is int count)
            {
                observed.Add(count);
            }
        }

        var model = new Model();
        var before = model.Parameter("before", new Exponential(1));
        var after = model.Parameter("after", new Exponential(1));
        var counts = Response.Poisson([.. observed]);
        var early = new Poisson(before).LogProbabilities(counts);
        var late = new Poisson(after).LogProbabilities(counts);

        // Start with every row at the late rate. Each step moves one observed row to the early rate.
        // Gather repeats the same split when the preceding year has no count.
        var changes = CumulativeSum(Concat(0, early - late));
        var joint = Sum(late) + Gather(changes, earlier) - Math.Log(earlier.Length);
        var total = LogSumExp(joint);
        model.AddLogDensity(total);
        model.Deterministic("year", Exp(joint - total));
        return model;
    }
}

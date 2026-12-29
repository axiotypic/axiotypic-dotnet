// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

internal static class Growth
{
    internal static ModelCandidate Linear(int batches) => Candidate(null, batches);
    internal static ModelCandidate Capped(int batches, double lowerCap) => Candidate(lowerCap, batches);

    private static ModelCandidate Candidate(double? lowerCap, int batches)
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Uniform(0.75, 1.25));
        var cap = lowerCap is double low ? model.Parameter("cap", new Uniform(low, low + 2)) : null;
        Expr Height(double[] weeks) => cap is null ? rate * weeks : Functions.Min(rate * weeks, cap);

        model.Observe("early", new Normal(Height([1, 2]), 0.35), [1.0, 2.0]);
        model.IdentifyObservations(new("early", ["week1", "week2"], "cm", "baseline"));
        if (batches == 2)
        {
            model.Observe("late", new Normal(Height([3, 4]), 0.35), [3.0, 3.2]);
            model.IdentifyObservations(new("late", ["week3", "week4"], "cm", "through week 2"));
        }

        double[] future = [5, 6];
        model.Deterministic("potential", rate * future);
        model.Outcome("height", new Normal(Height(future), 0.35), 2);
        var history = batches == 1 ? "through week 2" : "through week 4";
        return new ModelCandidate(cap is null ? "linear" : "capped", 1, model.Compile(),
            cap is null ? 82301UL : 82302UL, "identity",
            [new("height", ["week5", "week6"], "cm", history), new("potential", ["week5", "week6"], "cm", history)]);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

internal static class GroupPrediction
{
    // Use the same calculation before and after fitting. No new observations change the weights of the draws.
    internal static UpdatedPosterior Predict(ParameterDraws draws)
    {
        var next = draws.BeginUpdate();
        var average = next.Fitted("average");
        var spread = next.Fitted("spread");
        next.Retain("rate");
        next.Deterministic("zeroRate", Functions.Logistic(average));

        // One fresh deviation per joint draw. The interval includes the variation between groups.
        var deviation = next.Parameter("newDeviation", new Normal(0, 1));
        next.Deterministic("newRate", Functions.Logistic(average + (spread * deviation)));

        // Integrate within each draw. On this evenly spaced grid the weights are proportional to the normal
        // density. The interval for the resulting mean reflects uncertainty about the population alone.
        var z = Expr.Constant([.. Enumerable.Range(-80, 161).Select(i => i / 10.0)]);
        var density = Functions.Exp(-0.5 * z * z);
        var weights = density / Functions.Sum(density);
        var p = Functions.Logistic(average + (spread * z));
        next.Deterministic("populationRate", Functions.Sum(weights * p));

        // All ten trials share one group. Compute p^10 + (1-p)^10 before averaging over groups.
        var all = Functions.Exp(10 * Functions.Log(p));
        var none = Functions.Exp(10 * Functions.Log(1 - p));
        next.Deterministic("allOrNone", Functions.Sum(weights * (all + none)));
        return next.Update();
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Reconstruct the detailed --steps trace from the same replay used by --adam.
// After a restart the next transition uses the new search result. Sampling uses the last estimate.
internal readonly record struct StepUpdate(int Iteration, double Step, double Acceptance, double Next, double? Estimate)
{
    internal static StepUpdate[] Trace(IReadOnlyList<WarmupStep> path)
    {
        var trace = new StepUpdate[path.Count];
        for (var i = 0; i < path.Count; i++)
        {
            var point = path[i];
            var next = i + 1 < path.Count ? path[i + 1].StepSize : point.SmoothedStepSize!.Value;
            trace[i] = new(i + 1, point.StepSize, point.MeanAcceptance, next, point.SmoothedStepSize);
        }

        return trace;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Benchmarking.Suite;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics.SciPyComparison;

/// <summary>
/// Calculates a bias-corrected and accelerated bootstrap interval for the mean of a skewed sample, from 9,999 resamples.
/// </summary>
internal sealed class BootstrapCase : Case
{
    internal override string Name => "bootstrap";

    internal override string Unit => "observations";

    internal override int[] Sizes => [100, 1_000];

    /// <summary>
    /// The libraries draw different resamples, so the ends of their intervals differ by chance. The standard deviation of that
    /// difference is between 1% and 1.5% of the width with 9,999 resamples. See the README of this directory.
    /// </summary>
    internal override double Tolerance => 0.06;

    internal override bool UsesThreads => true;

    internal override Dictionary<string, double[]> Inputs(int size)
    {
        var rng = new FixedRandom(438);
        return new() { ["sample"] = [.. Enumerable.Range(0, size).Select(_ => -Math.Log(1 - rng.Next()))] };
    }

    internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads)
    {
        var sample = inputs["sample"];
        return Calculation.Of(
            () => Bootstrap.ConfidenceInterval<double>(sample, Stats.Mean, 9_999, seed: 729, maxDegreeOfParallelism: threads,
                method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated),
            interval => [interval.Lower, interval.Upper]);
    }

    /// <summary>
    /// The larger difference between two ends, divided by the width of the second interval. It is infinite when an
    /// interval does not end above its start.
    /// </summary>
    internal override double Gap(double[] ours, double[] theirs) =>
        ours[0] < ours[1] && theirs[0] < theirs[1]
            ? Math.Max(Math.Abs(ours[0] - theirs[0]), Math.Abs(ours[1] - theirs[1])) / (theirs[1] - theirs[0])
            : double.PositiveInfinity;
}

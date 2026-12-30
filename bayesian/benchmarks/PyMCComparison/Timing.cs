
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Times one gradient with each engine. The engines take turns, and the order rotates.</summary>
internal sealed class GradientTimer(IReadOnlyList<IEngine> engines, IReadOnlyList<Dictionary<string, double[]>> points)
{
    private const int Recent = 8;
    private int _round;

    /// <summary>
    /// Runs until no engine is still getting faster. A new .NET process can take 40 times as long for a gradient until
    /// the JIT has optimized it, which takes seconds.
    /// </summary>
    internal void WarmUp()
    {
        var timings = Rounds(20);
        while (timings[0].Count < 200 && timings.Any(t => t[^Recent..].Min() < 0.95 * t[..^Recent].Min()))
        {
            AddRound(timings);
        }
    }

    /// <summary>Returns the seconds for each engine.</summary>
    internal double[] Measure() => [.. Rounds(24).Select(Quartile)];

    /// <summary>
    /// The lower quartile. Other work on the machine can only add time, so the median moves with it, and the minimum
    /// depends on one lucky timing.
    /// </summary>
    internal static double Quartile(List<double> timings) => timings.Order().ElementAt(timings.Count / 4);

    private List<double>[] Rounds(int count)
    {
        List<double>[] timings = [.. engines.Select(_ => new List<double>())];
        for (var i = 0; i < count; i++)
        {
            AddRound(timings);
        }

        return timings;
    }

    private void AddRound(List<double>[] timings)
    {
        for (var k = 0; k < engines.Count; k++)
        {
            var next = (_round + k) % engines.Count;
            timings[next].Add(engines[next].GradientSeconds(points, 0.05));
        }

        _round++;
    }
}


// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Benchmarking;

/// <summary>Times one call of each of several programs. The programs take turns, and the order rotates.</summary>
/// <param name="timings">For each program, takes about 0.05 seconds and returns the seconds for one call.</param>
internal sealed class TurnTimer(IReadOnlyList<Func<double>> timings)
{
    private const int Recent = 8;
    private int _round;

    /// <summary>
    /// Runs until no program is still getting faster. A new .NET process can take 40 times as long for a call until the
    /// JIT has optimized it, which takes seconds.
    /// </summary>
    internal void WarmUp()
    {
        var rounds = Rounds(20);
        while (rounds[0].Count < 200 && rounds.Any(t => t[^Recent..].Min() < 0.95 * t[..^Recent].Min()))
        {
            AddRound(rounds);
        }
    }

    /// <summary>Returns the seconds for each program.</summary>
    internal double[] Measure() => [.. Rounds(24).Select(Quartile)];

    /// <summary>
    /// The lower quartile. Other work on the machine can only add time, so the median moves with it, and the minimum
    /// depends on one lucky timing.
    /// </summary>
    internal static double Quartile(List<double> timings) => timings.Order().ElementAt(timings.Count / 4);

    /// <summary>
    /// Returns the seconds for one call: the median over 11 batches that share the time, or over fewer when a call is
    /// slow. Doubling the size of a batch also gives the JIT time to optimize.
    /// </summary>
    /// <param name="batch">Makes that many calls and returns the seconds for all of them.</param>
    /// <param name="seconds">The time that the batches share.</param>
    /// <param name="fewest">The smallest number of batches, however long they take.</param>
    internal static double SecondsPerCall(Func<int, double> batch, double seconds, int fewest = 1)
    {
        var calls = 1;
        double elapsed;
        while ((elapsed = batch(calls)) < seconds / 22)
        {
            calls *= 2;
        }

        var batches = Math.Clamp((int)(seconds / elapsed), fewest, 11);
        return Enumerable.Range(0, batches).Select(_ => batch(calls) / calls).Order().ElementAt(batches / 2);
    }

    private List<double>[] Rounds(int count)
    {
        List<double>[] rounds = [.. timings.Select(_ => new List<double>())];
        for (var i = 0; i < count; i++)
        {
            AddRound(rounds);
        }

        return rounds;
    }

    private void AddRound(List<double>[] rounds)
    {
        for (var k = 0; k < timings.Count; k++)
        {
            var next = (_round + k) % timings.Count;
            rounds[next].Add(timings[next]());
        }

        _round++;
    }
}

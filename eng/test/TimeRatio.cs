// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Testing;

/// <summary>Compares the times of two calls, for a test that asserts how the time of some code grows.</summary>
/// <remarks>
/// A limit in seconds also counts the time in which other programs hold the processor, so it fails on a busy machine.
/// </remarks>
internal static class TimeRatio
{
    /// <summary>
    /// Asserts that <paramref name="call"/> takes at most <paramref name="limit"/> times as long as
    /// <paramref name="reference"/>.
    /// </summary>
    /// <remarks>
    /// Choose a reference that takes at least as long as a correct call. Other programs then slow the call no more than
    /// the reference. Do not compare one small input with one large input. The small one can end before another program
    /// gets the processor, and the large one cannot, so the ratio grows with the load. Compare many small inputs with one
    /// large input of the same total size.
    /// </remarks>
    /// <param name="limit">The largest ratio that passes. Check that the slow code gives a much larger one.</param>
    /// <param name="call">The code to check.</param>
    /// <param name="reference">The code to compare it with.</param>
    /// <param name="referenceRuns">
    /// How many times the reference runs. The ratio is to the time of all the runs. If a correct call takes only a few
    /// milliseconds, use enough runs to take tens of milliseconds. One wait for the processor, or the time to compile the
    /// code, can be longer than such a call.
    /// </param>
    public static void AssertAtMost(double limit, Action call, Action reference, int referenceRuns = 1)
    {
        // The load can change between the two times, so a high ratio counts only if it happens every time.
        var ratio = double.PositiveInfinity;
        for (var attempt = 0; attempt < 3 && ratio > limit; attempt++)
        {
            // The call goes first, so that the time to compile the code cannot hide a slow call.
            var watch = Stopwatch.StartNew();
            call();
            var time = watch.Elapsed;
            watch.Restart();
            for (var run = 0; run < referenceRuns; run++)
            {
                reference();
            }

            ratio = Math.Min(ratio, time / watch.Elapsed);
        }

        Assert.InRange(ratio, 0, limit);
    }
}

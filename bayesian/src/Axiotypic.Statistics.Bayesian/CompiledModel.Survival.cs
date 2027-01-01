// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Compares the survival curve of observed times until an event with the curves of simulated times.</summary>
    /// <param name="source">Prior or posterior draws of this model.</param>
    /// <param name="name">
    /// The name of a response with one time per person. <see cref="ValueRange.Exactly"/> means that the event happened
    /// then, and <see cref="ValueRange.Above"/> that the person was last seen then without one.
    /// </param>
    /// <param name="seed">The seed. Simulate gives the same times with the same seed.</param>
    /// <param name="cancellationToken">Cancels the simulation between draws.</param>
    /// <remarks>
    /// A simulation draws the underlying time of everyone, so its curve has nobody who leaves early. Both kinds of curve
    /// estimate the same chances only if people who left early had the same prospects as those who stayed. Even then, the
    /// observed curve varies more, because it rests on fewer people once some have left. If predictors
    /// affect both the times and how long people were followed, such as the arm of a trial, give each group a response of
    /// its own and check each one.
    /// </remarks>
    /// <exception cref="ArgumentException">The draws do not match the model.</exception>
    /// <exception cref="InvalidOperationException">
    /// There is no such response, or its rows are not times of zero or more from a continuous distribution. An event is
    /// known only to lie between two times or before one. Truncation limits differ between rows. The model simulated a
    /// negative time.
    /// </exception>
    public SurvivalCheck CheckSurvival(ParameterDraws source, string name, ulong seed,
        CancellationToken cancellationToken = default)
    {
        var observed = ObservedSurvival(FindObservation(_observations, source, name, cancellationToken));
        return new SurvivalCheck(name, observed, Simulate(source, seed, cancellationToken), cancellationToken);
    }

    private static SurvivalCurve ObservedSurvival(ObservedFactor factor)
    {
        if (factor.Continuous is not { } distribution)
        {
            throw new InvalidOperationException($"'{factor.Name}' does not have one continuous time per row.");
        }

        if (distribution is Truncated { Selection.Length: > 1 })
        {
            throw new InvalidOperationException($"The truncation limits of '{factor.Name}' differ between rows. A survival " +
                "curve needs everyone to be at risk from the same time.");
        }

        // Without ranges, every row is exact.
        var times = factor.Data;
        var hadEvent = new bool[times.Length];
        for (var i = 0; i < times.Length; i++)
        {
            var report = factor.Ranges is { } ranges ? ranges[i] : new ValueRange(times[i]);
            hadEvent[i] = report.Lower == report.Upper;
            if (!hadEvent[i] && !double.IsPositiveInfinity(report.Upper))
            {
                var known = double.IsNegativeInfinity(report.Lower)
                    ? FormattableString.Invariant($"at or before {report.Upper}")
                    : FormattableString.Invariant($"between {report.Lower} and {report.Upper}");
                throw new InvalidOperationException($"The event at row {i} of '{factor.Name}' is known only to lie {known}. " +
                    "A Kaplan-Meier curve needs the time of each event.");
            }

            if (report.Lower < 0)
            {
                throw new InvalidOperationException($"The time at row {i} of '{factor.Name}' is negative.");
            }
        }

        return SurvivalCurve.KaplanMeier<double>(times, hadEvent);
    }
}

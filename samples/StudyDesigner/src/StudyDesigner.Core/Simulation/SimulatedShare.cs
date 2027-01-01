// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace StudyDesigner.Core.Simulation;

/// <summary>
/// The share of the simulated studies that reached a goal. A study without a sound fit has no answer. It could have reached the
/// goal or not, so the share then has a lowest and a highest value.
/// </summary>
/// <param name="Lowest">The share if no study without an answer reached the goal.</param>
/// <param name="Highest">The share if every study without an answer that could have reached the goal did.</param>
/// <param name="Lower">The lower end of a 95% interval for the simulation error.</param>
/// <param name="Upper">The upper end of that interval.</param>
public sealed record SimulatedShare(double Lowest, double Highest, double Lower, double Upper)
{
    /// <summary>Halfway between the lowest and the highest share, which are the same if every study has an answer.</summary>
    public double Middle => (Lowest + Highest) / 2;

    /// <summary>Counts the studies that reached a goal.</summary>
    /// <param name="report">The simulated studies of one size.</param>
    /// <param name="goal">Whether an answer reaches the goal.</param>
    /// <param name="allows">Whether the goal can be reached at all with this true gain. The analysis does not know it.</param>
    internal static SimulatedShare Count(
        StudySimulationReport<StudyAnswer> report, Func<StudyAnswer, bool> goal, Func<double, bool>? allows = null)
    {
        allows ??= static _ => true;
        var rate = report.GetRate((answer, gain) => allows(gain) && goal(answer));
        var ruledOut = report.Outcomes.Count(outcome =>
            outcome.Status != StudyStatus.Completed && outcome.Truth is { } gain && !allows(gain));
        var most = rate.Met + rate.Missing - ruledOut;
        return new(rate.LowestRate, (double)most / rate.Studies, rate.Lower, ProportionInterval.Wilson(most, rate.Studies).Upper);
    }
}

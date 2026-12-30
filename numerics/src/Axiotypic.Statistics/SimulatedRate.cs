// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The share of simulated studies that met a goal, with an interval for its random error.</summary>
/// <remarks>
/// A simulation runs a limited number of studies, so its rate differs a little from the rate of the plan itself. The interval
/// from <see cref="Lower"/> to <see cref="Upper"/> says by how much it could differ.
/// </remarks>
public readonly record struct SimulatedRate
{
    internal SimulatedRate(int met, int missing, int scheduled, double level)
    {
        (Met, Missing, Scheduled, Level) = (met, missing, scheduled, level);
        Lower = ProportionInterval.Wilson(met, scheduled, level).Lower;
        Upper = ProportionInterval.Wilson(met + missing, scheduled, level).Upper;
    }

    /// <summary>Gets the number of studies that met the goal.</summary>
    public int Met { get; }

    /// <summary>Gets the number of studies without a result, because they failed or the run was canceled.</summary>
    public int Missing { get; }

    /// <summary>Gets the number of studies that the simulation was asked for.</summary>
    public int Scheduled { get; }

    /// <summary>Gets the confidence level of the interval.</summary>
    public double Level { get; }

    /// <summary>Gets the share of studies that met the goal. It is NaN if any study is missing.</summary>
    /// <remarks>
    /// Studies can fail for a reason that has to do with the goal. An analysis that fails on hard data sets is one example. A
    /// rate over the other studies could then mislead, so use <see cref="LowestRate"/> and <see cref="HighestRate"/>.
    /// </remarks>
    public double Rate => Missing == 0 ? LowestRate : double.NaN;

    /// <summary>Gets the rate if none of the missing studies met the goal.</summary>
    public double LowestRate => (double)Met / Scheduled;

    /// <summary>Gets the rate if all of the missing studies met the goal.</summary>
    public double HighestRate => ((double)Met + Missing) / Scheduled;

    /// <summary>Gets the lower end of the interval.</summary>
    /// <remarks>
    /// This is the Wilson interval of <see cref="ProportionInterval"/>. If studies are missing, it runs from the lower end for
    /// <see cref="LowestRate"/> to the upper end for <see cref="HighestRate"/>. It then allows for everything that the missing
    /// studies could have found.
    /// </remarks>
    public double Lower { get; }

    /// <summary>Gets the upper end of the interval.</summary>
    /// <remarks><inheritdoc cref="Lower" path="/remarks"/></remarks>
    public double Upper { get; }
}

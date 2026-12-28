// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An observation that contributes to the test of predictive percentiles.</summary>
public sealed class PitContribution
{
    internal PitContribution(int position, double pit, double contribution) =>
        (Position, Pit, Contribution) = (position, pit, contribution);

    /// <summary>Gets the zero-based observation position, or the original <see cref="LooPitValue.Unit"/> for LOO.</summary>
    public int Position { get; }

    /// <summary>Gets the PIT value after correction for the finite number of simulations.</summary>
    public double Pit { get; }

    /// <summary>Gets the observation's share of the test statistic, in the units of that statistic.</summary>
    public double Contribution { get; }
}

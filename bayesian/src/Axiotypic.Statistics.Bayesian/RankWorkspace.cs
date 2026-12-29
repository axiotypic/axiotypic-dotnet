// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Buffers for the diagnostics of one quantity after another, all with the same chains and draws.</summary>
/// <remarks>Also keeps the normal scores of the ranks, which depend only on the shape. Not safe for two threads.</remarks>
internal sealed class RankWorkspace(int chains, int draws)
{
    private readonly int _length = checked(chains * draws);

    /// <summary>Gets a buffer for the caller's own [chain, draw] values. The diagnostics do not change it.</summary>
    internal double[] Values => field ??= new double[_length];

    /// <summary>Gets the draws in ascending order, if <see cref="IsSorted"/>.</summary>
    internal double[] Sorted => field ??= new double[_length];

    /// <summary>Gets or sets whether the last diagnostics had finite draws, and enough of them, to sort.</summary>
    internal bool IsSorted { get; set; }

    /// <summary>Gets the position of each sorted draw.</summary>
    internal int[] Indices => field ??= new int[_length];

    /// <summary>Gets a buffer for the sorted draws that remain, and then for their distances from the median.</summary>
    internal double[] Distances => field ??= new double[_length];

    /// <summary>Gets a buffer for the scores or indicators in the order of the draws.</summary>
    internal double[] Transformed => field ??= new double[_length];

    /// <summary>Gets a buffer for the two centered halves of each chain. An odd chain leaves out its middle draw.</summary>
    internal double[] Centered => field ??= new double[2 * chains * (draws / 2)];

    /// <summary>Gets the normal scores of the ranks without a tie. Zero means that the score is not known yet.</summary>
    internal double[] Scores => field ??= new double[2 * chains * (draws / 2)];
}

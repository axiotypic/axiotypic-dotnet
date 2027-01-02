// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The history of imported draws, as far as their file tells it.</summary>
/// <remarks>
/// The settings, the energies, the reasons to stop and the warm-up are unknown. The statistics describe the original
/// draws, so do not match them with the rows after an update.
/// </remarks>
public sealed class ImportedRun
{
    private readonly ImportedDrawDiagnostics[][] _chains;

    internal ImportedRun(uint updateCount, int moveCount, ImportedDrawDiagnostics[][] chains) =>
        (UpdateCount, MoveCount, _chains) = (updateCount, moveCount, chains);

    /// <summary>Gets the number of updates before the import.</summary>
    public uint UpdateCount { get; }

    /// <summary>Whether the file leaves out how some of the updates went.</summary>
    /// <remarks>
    /// A file describes only the last update. If there were more, an earlier one can have failed its weight check and
    /// moved the draws. Nothing in the file shows that.
    /// </remarks>
    public bool HasUnknownUpdates => UpdateCount > 1;

    /// <summary>Gets how often the last update moved each draw, or 0 if it did not select and move them.</summary>
    /// <remarks>
    /// <para>
    /// NetMC does this when the weights are too uneven. Each chain selects from its own draws, so R-hat can compare the
    /// chains if there are several, and a high value warns that they disagree.
    /// <see cref="UpdateModel.ResampleAndMove"/> keeps the chains apart in the same way. Such draws have no effective
    /// sample size.
    /// </para>
    /// <para>
    /// The file has no other record of the moves. It does not say which draws descend from the same one, so the weight
    /// check of a later update counts each as separate and can look better than it should.
    /// </para>
    /// </remarks>
    public int MoveCount { get; }

    /// <summary>Gets the number of draws per chain in the original fit.</summary>
    public int Draws => _chains[0].Length;

    /// <summary>Gets the statistics of the original draws in one chain.</summary>
    /// <param name="chain">The zero-based chain.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain.</exception>
    public ReadOnlySpan<ImportedDrawDiagnostics> Statistics(int chain)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, _chains.Length);
        return _chains[chain];
    }

    /// <summary>Gets the number of divergent draws in the original fit, excluding warm-up.</summary>
    public int Divergences => _chains.Sum(chain => chain.Count(draw => draw.Diverged));

    internal int Chains => _chains.Length;

    // Without moves, copies of an original draw are neighbors. After them, nothing says which rows are copies.
    internal int SourceDraws(int draws) => MoveCount > 0 ? draws : Draws;
}

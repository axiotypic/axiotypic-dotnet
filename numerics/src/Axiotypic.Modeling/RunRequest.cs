// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>What one run of a plan adds to it: the random seed, and the grid that this study was designed to have.</summary>
public sealed class RunRequest
{
    private RunRequest(ulong seed, BinomialGrid? expectedGrid) => (Seed, ExpectedGrid) = (seed, expectedGrid);

    /// <summary>Gets the seed for a method that draws random numbers.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the grid of the study, or null if the request has none.</summary>
    public BinomialGrid? ExpectedGrid { get; }

    /// <summary>Requests the first analysis of a study.</summary>
    public static RunRequest Original(ulong seed) => new(seed, null);

    /// <summary>Returns a copy with the grid that the protocol of the study sets.</summary>
    /// <exception cref="InvalidOperationException">The request already has a grid.</exception>
    public RunRequest WithExpectedGrid(BinomialGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return ExpectedGrid is null ? new RunRequest(Seed, grid)
            : throw new InvalidOperationException("The request already has a grid.");
    }
}

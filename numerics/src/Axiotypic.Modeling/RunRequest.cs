// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>The choices for one run of a plan that differ between studies. A request never changes.</summary>
public sealed class RunRequest
{
    private RunRequest(ulong seed, BinomialGrid? expectedGrid) => (Seed, ExpectedGrid) = (seed, expectedGrid);

    /// <summary>Gets the seed for every method that draws random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the rows that the study planned to have, or null if the request gives none.</summary>
    public BinomialGrid? ExpectedGrid { get; }

    /// <summary>Requests a first analysis of a study, which refers to no earlier run.</summary>
    /// <param name="seed">The seed for the methods. Choose it before you look at the outcomes.</param>
    public static RunRequest Original(ulong seed) => new(seed, null);

    /// <summary>Copies the request with the rows that the study planned to have.</summary>
    /// <param name="grid">The grid from the protocol of this study.</param>
    public RunRequest WithExpectedGrid(BinomialGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return new RunRequest(Seed, grid);
    }
}

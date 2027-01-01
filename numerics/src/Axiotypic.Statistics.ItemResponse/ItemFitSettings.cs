// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The numbers that steer a fit. Only tests change them.</summary>
internal sealed record ItemFitSettings
{
    internal static ItemFitSettings Default { get; } = new();

    /// <summary>
    /// The number of nodes at the start on each side of 0, up to <see cref="MarginalLikelihood.Range"/>.
    /// </summary>
    internal int Half { get; init; } = 30;

    /// <summary>Whether the fit adds nodes when they are too far apart.</summary>
    internal bool AddsNodes { get; init; } = true;

    /// <summary>The fewest yes answers and the fewest no answers that an item needs.</summary>
    internal int FewestAnswers { get; init; } = 5;

    /// <summary>
    /// A direction is flat if the answers hold less than this share of the information that they would hold with known
    /// abilities. In a trial, the flat directions held at most 4e-8 and all others at least 2e-5.
    /// </summary>
    internal double FlatShare { get; init; } = 1e-6;

    /// <summary>
    /// The answers settle a shape if they say at least as much about it as this many people of known ability would. With less,
    /// the shape and the steepest item can move together. In a trial of the two-parameter model, one fit gave an item a
    /// discrimination of 88 instead of 2.3 with a value of 2.
    /// </summary>
    internal double FewestPeopleBehindShape { get; init; } = 5;

    /// <summary>Runs on the calling thread after each round of updates. The Newton steps do not count as rounds.</summary>
    internal Action? RoundFinished { get; init; }
}

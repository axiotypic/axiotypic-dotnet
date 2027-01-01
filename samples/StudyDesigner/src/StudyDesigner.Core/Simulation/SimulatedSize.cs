// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Simulation;

/// <summary>What the simulated studies of one size found.</summary>
public sealed record SimulatedSize
{
    /// <summary>The number of people in each group.</summary>
    public required int Size { get; init; }

    /// <summary>How often a study claims a gain if there is none.</summary>
    public required SimulatedShare FalseClaims { get; init; }

    /// <summary>How often a study claims a gain if the gain is exactly the one that is expected.</summary>
    public required SimulatedShare Claims { get; init; }

    /// <summary>How often such a study also has a narrow interval.</summary>
    public required SimulatedShare NarrowClaims { get; init; }

    /// <summary>How often such a study has a narrow interval, with or without a claim.</summary>
    public required SimulatedShare Narrow { get; init; }

    /// <summary>
    /// The probability of success: how often a study claims a gain that is there, if the gain is uncertain. It is null if the gain
    /// is not uncertain.
    /// </summary>
    public SimulatedShare? Success { get; init; }

    /// <summary>How often a study claims a gain and has a narrow interval, if the gain is uncertain.</summary>
    public SimulatedShare? UncertainNarrowClaims { get; init; }

    /// <summary>The number of studies without a sound fit.</summary>
    public required int WithoutAnswer { get; init; }

    /// <summary>The number of simulated studies of this size.</summary>
    public required int Studies { get; init; }
}

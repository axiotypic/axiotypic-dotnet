// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Simulation;

namespace StudyDesigner.Core;

/// <summary>Results of a simulation that did not run.</summary>
internal static class Results
{
    /// <summary>Results of 200 studies for each truth.</summary>
    /// <param name="size">The size of the studies.</param>
    /// <param name="claims">The share that claims a gain. The other shares follow from it.</param>
    /// <param name="withoutAnswer">The number of studies without an answer.</param>
    public static SimulatedSize Create(int size, double claims, int withoutAnswer = 0) => new()
    {
        Size = size,
        FalseClaims = Share(claims / 40),
        Claims = Share(claims),
        NarrowClaims = Share(claims / 2),
        Narrow = Share(0.9),
        Success = Share(claims * 0.9),
        UncertainNarrowClaims = Share(claims * 0.4),
        WithoutAnswer = withoutAnswer,
        Studies = 600,
    };

    private static SimulatedShare Share(double value) =>
        new(value, value, double.Max(0, value - 0.05), double.Min(1, value + 0.05));
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One observation's leave-one-out probability integral transform and importance sampling diagnostic.</summary>
/// <param name="Unit">The zero-based row number.</param>
/// <param name="Value">The estimated predictive percentile, between zero and one.</param>
/// <param name="ParetoK">The same tail shape as for the row's LOO score.</param>
/// <param name="HasWarning">Whether the importance sampling estimate may be unreliable.</param>
public readonly record struct LooPitValue(int Unit, double Value, double ParetoK, bool HasWarning)
{
    /// <summary>Gets whether the row has no trials, so that its count can only be 0.</summary>
    /// <remarks>
    /// <see cref="Value"/> is then the uniform draw supplied for the row. It says nothing about the model, so
    /// <see cref="LooPitExtensions.CheckCalibration(IReadOnlyList{LooPitValue}, int, ReadOnlySpan{double})"/> leaves it out.
    /// </remarks>
    public bool HasNoTrials { get; init; }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One fit of a series of repairs, without its draws.</summary>
public sealed class RepairAttempt
{
    internal RepairAttempt(int? parent, RepairChange change, NutsOptions options,
        IReadOnlyDictionary<string, ParameterCoordinates> coordinates) =>
        (Parent, Change, Options, Coordinates) = (parent, change, options, coordinates);

    /// <summary>Gets the position of the fit that this one changed, or null for the first fit.</summary>
    /// <remarks>It is the best fit so far, and not always the one before.</remarks>
    public int? Parent { get; }

    /// <summary>Gets what this fit changed.</summary>
    public RepairChange Change { get; }

    /// <summary>Gets the settings of the sampler.</summary>
    public NutsOptions Options { get; }

    /// <summary>Gets the form in which the sampler moved the values of each declaration that has two forms.</summary>
    /// <remarks>
    /// For group effects, <see cref="ParameterCoordinates.Values"/> stands for <see cref="GroupCoordinates.GroupMeans"/>. For effects
    /// that add up to zero, it stands for <see cref="ZeroSumCoordinates.EffectScale"/>. Each key is the name of a declaration. If group
    /// effects share their name with something else in the model, their key is the name of their first effect, such as
    /// <c>school.intercept.effect</c>.
    /// </remarks>
    public IReadOnlyDictionary<string, ParameterCoordinates> Coordinates { get; }

    /// <summary>Gets whether every check passed.</summary>
    public bool Passed { get; internal init; }

    /// <summary>Gets the checks that found a problem or could not run, each once. It is empty if <see cref="Failure"/> is not null.</summary>
    public IReadOnlyList<SamplingDiagnostic> Warnings { get; internal init; } = [];

    /// <summary>Gets the lowest bulk or tail effective sample size of any quantity, or NaN if none is known.</summary>
    public double LowestEffectiveSampleSize { get; internal init; } = double.NaN;

    /// <summary>Gets how many leapfrog steps all chains took, with their warm-up. Each step needs one gradient.</summary>
    /// <remarks>If <see cref="Failure"/> is not null, it also counts the gradients that found a starting point and a step size.</remarks>
    public long LeapfrogSteps { get; internal init; }

    /// <summary>Gets why the fit gave no draws, or null if it did.</summary>
    public Exception? Failure { get; internal init; }

    // How many gradients a repair needed in all, with those for its starting points and step sizes. The first fit has no count.
    internal long Work { get; init; }

    // How many effective draws of the slowest quantity each gradient gave.
    internal double Efficiency => LowestEffectiveSampleSize / LeapfrogSteps;

    // Where each chain was, if the fit failed.
    internal ChainRegion[] Regions { get; init; } = [];
}

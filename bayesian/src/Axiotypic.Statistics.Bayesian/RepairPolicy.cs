// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What <see cref="Model.SampleWithRepairs(NutsOptions, RepairPolicy, CancellationToken)"/> may change, and how much work it may do.</summary>
/// <remarks>No policy lets it change the model. Priors, likelihoods and data stay as you declared them.</remarks>
public sealed class RepairPolicy
{
    /// <summary>Gets whether the sampler may move values in another form than the one that the model declares.</summary>
    /// <remarks>
    /// This applies to <see cref="ParameterCoordinates"/>, <see cref="GroupCoordinates"/> and <see cref="ZeroSumCoordinates"/>. The
    /// two forms describe the same posterior, and the draws that you get are always in the form of the model.
    /// </remarks>
    public bool AllowCoordinates { get; init; } = true;

    /// <summary>Gets whether the sampler may use other settings.</summary>
    /// <remarks>These are the target acceptance, the depth limit, and the numbers of warm-up steps and draws. The seed never changes.</remarks>
    public bool AllowSettings { get; init; } = true;

    /// <summary>Gets the most fits to run, with the first one. The default is 6.</summary>
    public int MaxAttempts { get; init; } = 6;

    /// <summary>Gets the most work that the later fits may do together, as a multiple of the work of the first. The default is 10.</summary>
    /// <remarks>
    /// Each leapfrog step is one unit of work, because it needs one gradient. The few gradients that find a starting point and a step
    /// size for a later fit count too. A fit that reaches the limit stops. The first fit has no limit. If it has fewer steps than the
    /// defaults of 500 and 1,000, its work is scaled up to that length.
    /// </remarks>
    public double MaxRelativeWork { get; init; } = 10;

    /// <summary>Gets the limits that a fit must meet.</summary>
    public SamplingCheckOptions Checks { get; init; } = new();

    internal void Check(string name)
    {
        ArgumentNullException.ThrowIfNull(Checks, $"{name}.{nameof(Checks)}");
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxAttempts, 1, $"{name}.{nameof(MaxAttempts)}");
        if (!(MaxRelativeWork >= 0))
        {
            throw new ArgumentOutOfRangeException($"{name}.{nameof(MaxRelativeWork)}", MaxRelativeWork, "Use zero or a positive number.");
        }
    }
}

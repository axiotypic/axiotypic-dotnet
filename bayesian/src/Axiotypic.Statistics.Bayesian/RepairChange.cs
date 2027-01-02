// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What one fit of a series changed, compared with the fit that it started from.</summary>
public enum RepairChange
{
    /// <summary>Nothing. This is the first fit.</summary>
    None,
    /// <summary>The form in which the sampler moves some values.</summary>
    Coordinates,
    /// <summary>More warm-up steps, because there were too few to learn a scale for each coordinate.</summary>
    Warmup,
    /// <summary>A higher target acceptance, which makes the steps smaller.</summary>
    TargetAcceptance,
    /// <summary>A higher limit on the length of a trajectory.</summary>
    MaxDepth,
    /// <summary>More warm-up steps and more draws.</summary>
    Length,
}

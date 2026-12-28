// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The quantity and scale of a standardized comparison row.</summary>
public enum EffectMeasure
{
    /// <summary>Mean probability under the control intervention.</summary>
    ControlProbability,

    /// <summary>Mean probability under the treated intervention.</summary>
    TreatedProbability,

    /// <summary>Treated minus control on the probability scale.</summary>
    ProbabilityDifference,

    /// <summary>Mean outcome under the control intervention, in response units.</summary>
    ControlMean,

    /// <summary>Mean outcome under the treated intervention, in response units.</summary>
    TreatedMean,

    /// <summary>Treated minus control in response units.</summary>
    MeanDifference,
}

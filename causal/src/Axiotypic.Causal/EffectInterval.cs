// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The interpretation of the interval on an effect row.</summary>
public enum EffectInterval
{
    /// <summary>A point estimate only.</summary>
    None,

    /// <summary>A frequentist confidence interval.</summary>
    Confidence,

    /// <summary>A posterior credible interval.</summary>
    Credible,
}

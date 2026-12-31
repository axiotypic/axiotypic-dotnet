// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>What a <see cref="GlmSpec"/> assumes about its response, which settles the solver, the dispersion and the likelihood.</summary>
internal enum GlmKind
{
    /// <summary>One of the three models of <see cref="GeneralizedLinearModel"/>.</summary>
    Ordinary,
    /// <summary>Binomial data with a probit or complementary log-log link.</summary>
    Binomial,
    /// <summary>Gamma data with an unknown shape.</summary>
    Gamma,
    /// <summary>Gamma data with a shape of one.</summary>
    Exponential,
    /// <summary>Only a mean and a variance.</summary>
    Quasi,
}

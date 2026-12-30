// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The function mapping a response mean to its linear predictor.</summary>
/// <remarks>
/// The linear predictor is the sum of predictor values times their coefficients plus any
/// offset. Applying the inverse link returns the mean on the response scale. For binomial
/// data this mean is the success probability per trial.
/// </remarks>
public enum Link
{
    /// <summary>The mean equals the linear predictor.</summary>
    Identity,
    /// <summary>For success probability p, the linear predictor is log(p / (1 − p)).</summary>
    Logit,
    /// <summary>For a Poisson model, exponentiate the linear predictor to get the expected count.</summary>
    Log,
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The function mapping a response mean to its linear predictor.</summary>
public enum Link
{
    /// <summary>The mean equals the linear predictor.</summary>
    Identity,
    /// <summary>The log odds equal the linear predictor.</summary>
    Logit,
    /// <summary>The natural logarithm of the expected count.</summary>
    Log,
}

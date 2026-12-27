// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning.Explainability;

/// <summary>How the contributions were calculated.</summary>
public enum ShapMethod
{
    /// <summary>Every subset of inputs, averaged over all supplied reference rows.</summary>
    Exact,
}

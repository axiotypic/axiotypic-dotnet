// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The role of a term in a design.</summary>
public enum TermKind
{
    /// <summary>A column of ones.</summary>
    Intercept,
    /// <summary>A centered or scaled numeric predictor.</summary>
    Continuous,
    /// <summary>A set of coded factor columns.</summary>
    Categorical,
    /// <summary>Products of two encoded main effects.</summary>
    Interaction,
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>Where a source occurs in a regression specification.</summary>
public enum SourceRole
{
    /// <summary>The observed response.</summary>
    Response,

    /// <summary>A population design input.</summary>
    Predictor,

    /// <summary>A group index for varying coefficients.</summary>
    Group,

    /// <summary>A local design input.</summary>
    VaryingPredictor,

    /// <summary>An offset or exposure.</summary>
    Offset,

    /// <summary>An explicit trial count column.</summary>
    Trials,
}

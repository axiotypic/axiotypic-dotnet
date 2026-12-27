// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The part of the specification that uses a source.</summary>
public enum SourceRole
{
    /// <summary>The response.</summary>
    Response,
    /// <summary>An input to a population term.</summary>
    Predictor,
    /// <summary>The grouping key of a varying block.</summary>
    Group,
    /// <summary>An input to a term in a local design.</summary>
    Varying,
    /// <summary>A fixed offset or log exposure.</summary>
    Offset,
    /// <summary>A named column of binomial denominators.</summary>
    Trials,
}

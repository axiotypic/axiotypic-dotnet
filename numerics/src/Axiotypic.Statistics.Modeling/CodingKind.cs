// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>How the levels of a factor determine the columns of its main effect.</summary>
public enum CodingKind
{
    /// <summary>One column per non-reference level.</summary>
    Treatment,
    /// <summary>The last level has value minus one in every column.</summary>
    Sum,
    /// <summary>One column per level, without an intercept.</summary>
    Indicators,
}

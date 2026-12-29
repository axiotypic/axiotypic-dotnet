// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Why <see cref="Glm"/> produced no estimates.</summary>
public enum ExtendedGlmError
{
    /// <summary>The specification has missing values.</summary>
    MissingData,
    /// <summary>The columns are linearly dependent or too close to it, or there are more columns than observed rows.</summary>
    RankDeficient,
    /// <summary>The likelihood has no finite maximum.</summary>
    Separated,
    /// <summary>The solver stopped at its iteration limit, or rounding prevented a reliable fit.</summary>
    NotConverged,
}

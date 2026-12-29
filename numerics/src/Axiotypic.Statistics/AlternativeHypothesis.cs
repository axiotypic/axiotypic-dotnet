// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says which differences a test counts as evidence against its null hypothesis.</summary>
/// <remarks>
/// The null hypothesis specifies the value or pattern to test. Choose the alternative before seeing the results.
/// For a difference x − y tested against zero, <see cref="Greater"/> looks for x above y, <see cref="Less"/> for x
/// below y, and <see cref="TwoSided"/> for either direction.
/// </remarks>
public enum AlternativeHypothesis
{
    /// <summary>The value is different from the one tested, in either direction.</summary>
    TwoSided = 0,

    /// <summary>The value is greater than the one tested.</summary>
    Greater = 1,

    /// <summary>The value is less than the one tested.</summary>
    Less = 2,
}

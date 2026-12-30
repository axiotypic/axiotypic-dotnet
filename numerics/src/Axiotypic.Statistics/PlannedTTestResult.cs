// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>What to expect from a t-test if the true effect is a given one.</summary>
/// <remarks>
/// The result holds everything that it was calculated from, so that someone else can repeat it. Its text gives all of these
/// values.
/// </remarks>
public readonly record struct PlannedTTestResult
{
    /// <summary>Gets a description of the test, its direction and its level.</summary>
    public required string Test { get; init; }

    /// <summary>
    /// Gets the number of values, of pairs, or of values in each group, or null if the plan started from a standard error.
    /// </summary>
    public required int? Size { get; init; }

    /// <summary>Gets the true effect that the plan assumes, in the units of the data.</summary>
    public required double Effect { get; init; }

    /// <summary>Gets the standard error of the estimate for the standard deviation that the plan assumes.</summary>
    public required double StandardError { get; init; }

    /// <summary>Gets the degrees of freedom of the test, which are infinite if it uses the normal distribution.</summary>
    public required double DegreesOfFreedom { get; init; }

    /// <summary>Gets the alternative hypothesis.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public required double Level { get; init; }

    /// <summary>
    /// Gets the chance of a significant result. For a two-sided test this includes results in the wrong direction.
    /// </summary>
    public required double Power { get; init; }

    /// <summary>
    /// Gets the chance that the estimate has the wrong sign if it is significant. It is NaN if the effect is zero.
    /// </summary>
    /// <remarks>Gelman and Carlin (2014) call this the type S error rate.</remarks>
    public required double WrongSignRate { get; init; }

    /// <summary>
    /// Gets the average size of a significant estimate, whatever its sign, as a multiple of the true effect. It is NaN if the
    /// effect is zero.
    /// </summary>
    /// <remarks>
    /// Only estimates that are far enough from zero are significant. In a small study of a small effect, that leaves mostly
    /// estimates that are too large. Gelman and Carlin (2014) call this the exaggeration ratio, or type M error.
    /// </remarks>
    public required double Exaggeration { get; init; }
}

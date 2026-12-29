// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>What to expect from a test of one term of a Gaussian regression if the plan is right.</summary>
/// <remarks>
/// The result does not hold the planned rows or the means expected in them. Report those with it. The other values are enough
/// to calculate the power again.
/// </remarks>
public readonly record struct PlannedTermTestResult
{
    /// <summary>
    /// Gets a description of the test, its level, the standard deviation, the rows of one copy and the share that the term
    /// explains.
    /// </summary>
    public required string Test { get; init; }

    /// <summary>Gets the number of copies of the planned rows.</summary>
    public required int Size { get; init; }

    /// <summary>Gets the number of rows in all the copies.</summary>
    public required long RowCount { get; init; }

    /// <summary>Gets the number of coefficients that the test is about.</summary>
    public required int NumeratorDegreesOfFreedom { get; init; }

    /// <summary>Gets the number of rows minus the number of coefficients in the model.</summary>
    public required long DenominatorDegreesOfFreedom { get; init; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public required double Level { get; init; }

    /// <summary>Gets the standard deviation that the plan assumes for the outcome around its mean in each row.</summary>
    public required double StandardDeviation { get; init; }

    /// <summary>
    /// Gets the sum of the squared differences between the expected means and those of the closest model without the term,
    /// divided by the variance of the noise.
    /// </summary>
    public required double Noncentrality { get; init; }

    /// <summary>
    /// Gets the share of the variation that the term explains, out of what the model without it leaves. It does not depend on
    /// the size.
    /// </summary>
    /// <remarks>
    /// This is the noncentrality divided by its sum with the number of rows. Other names are partial eta squared and partial
    /// R², for the population and not for a sample. Cohen's f² is the share divided by one minus the share.
    /// </remarks>
    public required double ExplainedShare { get; init; }

    /// <summary>Gets the chance of a significant result.</summary>
    public required double Power { get; init; }

    /// <summary>
    /// Gets the chance that the estimate has the wrong sign if it is significant. It is NaN if the term has more than one
    /// coefficient, or if its effect is zero.
    /// </summary>
    /// <remarks>Gelman and Carlin (2014) call this the type S error rate.</remarks>
    public required double WrongSignRate { get; init; }

    /// <summary>
    /// Gets the average size of a significant estimate, whatever its sign, as a multiple of the true effect. It is NaN if the
    /// term has more than one coefficient, or if its effect is zero.
    /// </summary>
    /// <remarks>
    /// Only estimates that are far enough from zero are significant. In a small study of a small effect, that leaves mostly
    /// estimates that are too large. Gelman and Carlin (2014) call this the exaggeration ratio, or type M error.
    /// </remarks>
    public required double Exaggeration { get; init; }
}

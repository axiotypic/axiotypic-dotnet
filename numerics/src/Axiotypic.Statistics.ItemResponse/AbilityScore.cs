// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>A person's score, with its error, its method and the number of answers behind it.</summary>
/// <remarks>
/// The error treats the values of the items as exact. If they came from a fit to a small group of people, the true error is
/// larger.
/// </remarks>
public sealed class AbilityScore
{
    internal AbilityScore(double value, double standardError, ScoreMethod method, int answerCount)
    {
        Value = value;
        StandardError = standardError;
        Method = method;
        AnswerCount = answerCount;
    }

    /// <summary>Gets the score, or <see cref="double.NaN"/> if the method has no finite score for these answers.</summary>
    public double Value { get; }

    /// <summary>
    /// Gets the standard error of the score, or <see cref="double.NaN"/> if there is no finite score.
    /// </summary>
    /// <remarks>
    /// It leaves out the doubt about the item values. It can be infinite. That happens if the error is too large for a
    /// <see cref="double"/>, because the items are all very far from the score. It also happens for
    /// <see cref="ScoreMethod.PosteriorMode"/> if the posterior is flat at its highest point.
    /// </remarks>
    public double StandardError { get; }

    /// <summary>Gets the method that gave the score.</summary>
    public ScoreMethod Method { get; }

    /// <summary>Gets the number of items that the person answered.</summary>
    public int AnswerCount { get; }

    /// <summary>
    /// Gets whether there is a finite score. Maximum likelihood has none if all the answers are the same. It and weighted
    /// likelihood have none if there are no answers.
    /// </summary>
    public bool HasValue => !double.IsNaN(Value);

    /// <summary>Gets an interval around the score, from a normal curve with the score's standard error.</summary>
    /// <remarks>
    /// <para>
    /// The normal curve is an approximation, so the true rate depends on the items and the population. For the 15 items in
    /// the tests of this library and a normal prior, 95% intervals from <see cref="ScoreMethod.PosteriorMean"/> held the
    /// true ability of about 95% of 20,000 simulated people. The rate was for all of them together. It is lower for people
    /// far from the average, and higher near the average.
    /// </para>
    /// <para>
    /// The rate can be much lower if several separate abilities fit the answers. That happens if the prior mixes groups
    /// that lie apart and the items cannot tell them apart. To find the rate for your own items and prior, use
    /// <see cref="ItemBank.Simulate"/>.
    /// </para>
    /// </remarks>
    /// <param name="level">The rate at which intervals should hold the true ability, such as 0.95.</param>
    /// <returns>The two ends. Both are <see cref="double.NaN"/> if there is no finite score.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetInterval(double level)
    {
        StudentTInference.ValidateLevel(level);

        return HasValue
            ? StudentTInference.GetCentralInterval(
                Value, StandardError, StudentTInference.GetCentralQuantile(NormalDistribution.Standard, level))
            : (double.NaN, double.NaN);
    }

    /// <summary>Writes the score and its error in the invariant culture.</summary>
    public override string ToString() => HasValue
        ? FormattableString.Invariant($"{Value:F2} with an error of {StandardError:F2}")
        : "no finite score";
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// How to estimate a quantile from a sample. These are the nine methods of Hyndman and Fan (1996), "Sample
/// Quantiles in Statistical Packages", The American Statistician 50(4), with the names NumPy gives them.
/// </summary>
/// <remarks>
/// <para>
/// For a sorted sample of <c>n</c> values and a probability <c>p</c>, the first three methods after
/// <see cref="Linear"/> return a sample value, or the mean of two. The others interpolate between the values
/// either side of a position, given here counting from one. A position outside the sample takes the smallest or
/// largest value.
/// </para>
/// <para>
/// A decimal probability is rarely exact, so <c>np</c> can round just past a whole number. For 100 values and a
/// probability of 0.07, <see cref="InvertedCdf"/> then returns the eighth value and not the seventh, as NumPy
/// does. <c>Quantiles</c> at equal intervals keeps the fraction whole and returns the seventh.
/// </para>
/// </remarks>
public enum QuantileMethod
{
    /// <summary>Interpolates at <c>(n - 1)p + 1</c> (type 7). The default in NumPy and R.</summary>
    Linear,

    /// <summary>Takes the first value whose cumulative share of the sample is at least <c>p</c> (type 1).</summary>
    InvertedCdf,

    /// <summary>
    /// As <see cref="InvertedCdf"/>, with the mean of two neighbors where <c>np</c> is whole (type 2).
    /// </summary>
    AveragedInvertedCdf,

    /// <summary>Takes the value nearest to <c>np</c>, and the even position when two are as near (type 3).</summary>
    ClosestObservation,

    /// <summary>Interpolates at <c>np</c> (type 4).</summary>
    InterpolatedInvertedCdf,

    /// <summary>Interpolates at <c>np + 1/2</c> (type 5).</summary>
    Hazen,

    /// <summary>Interpolates at <c>(n + 1)p</c> (type 6).</summary>
    Weibull,

    /// <summary>
    /// Interpolates at <c>(n + 1/3)p + 1/3</c> (type 8). Close to median-unbiased for any distribution.
    /// </summary>
    MedianUnbiased,

    /// <summary>
    /// Interpolates at <c>(n + 1/4)p + 3/8</c> (type 9). Close to unbiased for a normal distribution.
    /// </summary>
    NormalUnbiased,
}

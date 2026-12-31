// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How well the chains agree about the rows of one named observation.</summary>
public sealed class RowComparison
{
    internal RowComparison(string name, double rHat, int row, double? expectedRHat, int? expectedRow) =>
        (Name, RHat, Row, ExpectedRHat, ExpectedRow) = (name, rHat, row, expectedRHat, expectedRow);

    /// <summary>Gets the name of the observation.</summary>
    public string Name { get; }

    /// <summary>Gets the largest R-hat over the log likelihoods of the rows. It is near 1 if all chains fit each row equally well.</summary>
    public double RHat { get; }

    /// <summary>Gets the zero-based row with the largest R-hat.</summary>
    public int Row { get; }

    /// <summary>Gets the largest R-hat over the expected values of the rows, or null if the model has no expected values for them.</summary>
    /// <remarks>
    /// It is near 1 if all chains expect the same value for a new observation of each row. An observation that supplies only
    /// log likelihoods has no expected value. Neither does a distribution without a mean, such as a Cauchy distribution.
    /// </remarks>
    public double? ExpectedRHat { get; }

    /// <summary>Gets the zero-based expected value with the largest R-hat, or null if there are none.</summary>
    /// <remarks>If a row has several measurements, each has its own expected value.</remarks>
    public int? ExpectedRow { get; }
}

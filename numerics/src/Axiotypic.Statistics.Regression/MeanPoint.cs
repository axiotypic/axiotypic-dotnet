// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>The mean of one linear predictor.</summary>
/// <param name="Mean">The mean, or NaN if the link has none for this predictor.</param>
/// <param name="Derivative">The derivative of the mean by the linear predictor.</param>
/// <remarks>
/// The rates are derivatives of logarithms. They keep their digits where the mean or its complement rounds to zero, which the
/// derivative and the mean on their own do not. Only a probability has a complement.
/// </remarks>
internal readonly record struct MeanPoint(double Mean, double Derivative)
{
    internal static MeanPoint None { get; } = new(double.NaN, double.NaN);

    /// <summary>Gets the derivative divided by the mean.</summary>
    internal double Rate { get; init; }
    /// <summary>Gets one minus the mean.</summary>
    internal double Complement { get; init; }
    /// <summary>Gets the derivative divided by the complement.</summary>
    internal double ComplementRate { get; init; }
    /// <summary>Gets the log of the mean.</summary>
    internal double Log { get; init; }
    /// <summary>Gets the log of the complement.</summary>
    internal double LogComplement { get; init; }

    /// <summary>Fills in the other quantities from a mean and its derivative.</summary>
    internal static MeanPoint Create(double mean, double derivative) => new(mean, derivative)
    {
        Rate = derivative / mean,
        Complement = 1 - mean,
        ComplementRate = derivative / (1 - mean),
        Log = Math.Log(mean),
        LogComplement = GammaFunctions.LogOnePlus(-mean),
    };
}

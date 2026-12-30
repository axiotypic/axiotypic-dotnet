// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Diagnostics of one training row.</summary>
/// <param name="Probability">Fitted probability of success on one trial.</param>
/// <param name="Expected">Expected number of successes.</param>
/// <param name="Leverage">Diagonal of the weighted projection.</param>
/// <param name="StandardizedPearson">Pearson residual divided by √(1 − leverage), or null at unit leverage.</param>
/// <param name="StandardizedDeviance">Signed deviance residual divided by the same factor, or null at unit leverage.</param>
public readonly record struct LogitRow(double Probability, double Expected, double Leverage,
    double? StandardizedPearson, double? StandardizedDeviance);

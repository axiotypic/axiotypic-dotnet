// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>One point of a precision-recall curve.</summary>
/// <param name="Threshold">The point selects the rows with this score or a higher one.</param>
/// <param name="Precision">The share of the selected rows that are positive.</param>
/// <param name="Recall">The share of all positive rows that the point selects.</param>
public readonly record struct PrecisionRecallPoint(double Threshold, double Precision, double Recall);

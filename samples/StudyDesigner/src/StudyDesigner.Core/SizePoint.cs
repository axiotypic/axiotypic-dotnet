// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The chances of a study of one size.</summary>
/// <param name="Size">The number of people in each group.</param>
/// <param name="Power">The chance of a significant result if the gain is exactly the one that is expected.</param>
/// <param name="Success">The probability of success, or null if the gain is not uncertain.</param>
/// <param name="Narrow">The chance of a narrow interval, or null if the interval has only one end.</param>
public readonly record struct SizePoint(int Size, double Power, double? Success, double? Narrow);

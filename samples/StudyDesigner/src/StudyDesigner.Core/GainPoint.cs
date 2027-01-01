// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The power to find one gain, for three standard deviations of the scores.</summary>
/// <param name="Gain">The true gain.</param>
/// <param name="SmallerSpread">The power if the scores vary less than planned.</param>
/// <param name="AsPlanned">The power with the planned standard deviation.</param>
/// <param name="LargerSpread">The power if the scores vary more than planned.</param>
public readonly record struct GainPoint(double Gain, double SmallerSpread, double AsPlanned, double LargerSpread);

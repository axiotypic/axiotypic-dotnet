// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>How plausible one gain is, and how much of that the planned study would find.</summary>
/// <param name="Gain">The true gain.</param>
/// <param name="Density">The density of the plausible gains.</param>
/// <param name="Found">That density times the chance that the study finds the gain. It is zero if the gain does not matter.</param>
public readonly record struct PlausibleGain(double Gain, double Density, double Found);

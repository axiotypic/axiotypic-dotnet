// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Simulation;

/// <summary>What is kept from the analysis of one simulated study.</summary>
/// <param name="ProbabilityOfGain">The posterior probability that there is a gain.</param>
/// <param name="Width">The width of the 95% interval for the gain.</param>
internal readonly record struct StudyAnswer(double ProbabilityOfGain, double Width);

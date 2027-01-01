// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A regression of the front-door analysis.</summary>
/// <param name="Regression">The regression, such as "tar ~ smoking".</param>
/// <param name="Keep">The coefficients that the analysis uses.</param>
public sealed record FrontDoorRow(string Regression, string Keep);

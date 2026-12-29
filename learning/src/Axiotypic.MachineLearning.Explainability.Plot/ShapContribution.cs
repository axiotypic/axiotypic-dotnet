// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>One input's unrounded change in the displayed units.</summary>
/// <param name="Input">Zero-based input index in the result.</param>
/// <param name="Name">Input name.</param>
/// <param name="Value">Signed change.</param>
public sealed record ShapContribution(int Input, string Name, double Value);

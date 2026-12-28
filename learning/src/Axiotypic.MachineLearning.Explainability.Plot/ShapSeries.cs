// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>The signed changes for one input in the displayed units.</summary>
/// <param name="Input">Zero-based input index in the result.</param>
/// <param name="Name">Input name.</param>
/// <param name="MeanAbsoluteContribution">Average of the magnitudes across query rows.</param>
/// <param name="Values">Unrounded signed changes in query order.</param>
public sealed record ShapSeries(int Input, string Name, double MeanAbsoluteContribution, ImmutableArray<double> Values);

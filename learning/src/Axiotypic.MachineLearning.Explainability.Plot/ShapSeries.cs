// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>One row of a <see cref="ShapDistribution"/>, covering the same input for every query.</summary>
/// <param name="Input">Zero-based index in the original explanation. Sorting the chart preserves this index.</param>
/// <param name="Name">Original name of the input, which can represent a group of columns.</param>
/// <param name="MeanAbsoluteContribution">Sum of the absolute values divided by the number of queries.
/// For changes of +2 and -4 the mean magnitude is <c>(2 + 4) / 2 = 3</c>.</param>
/// <param name="Values">Signed changes in query order, in chart units before label rounding.
/// For probabilities, these changes are in percentage points.</param>
public sealed record ShapSeries(int Input, string Name, double MeanAbsoluteContribution, ImmutableArray<double> Values);

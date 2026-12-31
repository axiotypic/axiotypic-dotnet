// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Two inputs and the average size of their interaction over the explained rows.</summary>
/// <param name="First">Zero-based feature column of the input that comes first in
/// <see cref="TreeShapInteractions.Inputs"/>.</param>
/// <param name="Second">Zero-based feature column of the other input.</param>
/// <param name="MeanAbsolute">The mean absolute interaction in prediction units. For each row, add the two equal
/// cells for the pair and ignore the sign. Then average over the rows.</param>
public readonly record struct TreeShapPair(int First, int Second, double MeanAbsolute);

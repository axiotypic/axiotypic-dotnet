// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>One prediction for a test row. The three zero-based indices together identify it.</summary>
/// <param name="Repetition">The draw of the splitting rule.</param>
/// <param name="Split">The split within that repetition.</param>
/// <param name="Row">The row in the original data.</param>
/// <param name="Value">The predicted value or probability of the positive label.</param>
public readonly record struct TestPrediction(int Repetition, int Split, int Row, double Value);

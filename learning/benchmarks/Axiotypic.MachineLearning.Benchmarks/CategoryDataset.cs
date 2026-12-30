// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>A batch of categorical features for tree benchmarks.</summary>
/// <param name="Rows">Training rows.</param>
/// <param name="Levels">Distinct codes per column.</param>
/// <param name="Spacing">Distance between codes, or zero for irregular codes.</param>
/// <param name="QueryRows">Size of a separate prediction batch with missing and unseen values.
/// By default, score the training rows.</param>
public sealed record CategoryDataset(int Rows, int Levels, int Spacing = 0, int? QueryRows = null)
{
    /// <inheritdoc/>
    public override string ToString() => Spacing == 0 ? $"{Rows}x{Levels} irregular" : $"{Rows}x{Levels} step {Spacing}";
}

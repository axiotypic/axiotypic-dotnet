// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>The size of a design. The coefficients include the intercept.</summary>
/// <param name="Observations">The number of rows.</param>
/// <param name="Coefficients">The number of columns.</param>
/// <param name="Categorical">
/// Whether the design has one continuous and one categorical predictor. Otherwise every predictor is continuous.
/// </param>
public sealed record DesignSize(int Observations, int Coefficients, bool Categorical = false)
{
    // BenchmarkDotNet shows no more than 20 characters.
    public override string ToString() => $"{Observations}x{Coefficients}{(Categorical ? " category" : "")}";
}

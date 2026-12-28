// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Reference;

/// <summary>Three independent observations with an intercept and a centered predictor.</summary>
internal static class GaussianExample
{
    internal static ReadOnlySpan<double> X => [-1, 0, 1];
    internal static ReadOnlySpan<double> Y => [1, 4, 4];
    internal static ReadOnlySpan<double> Design => [1, -1, 1, 0, 1, 1];
    internal static ReadOnlySpan<double> Prediction => [1, 2];
    internal static ReadOnlySpan<double> LeastSquares => [3, 1.5];
    internal static ReadOnlySpan<double> PosteriorMean => [2.25, 1];
    internal const double MeanAtTwo = 17.0 / 4;
    internal const double MeanVarianceAtTwo = 19.0 / 12;
    internal const double ObservationVarianceAtTwo = 31.0 / 12;
}
